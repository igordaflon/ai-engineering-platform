using System.Text.Json;
using System.Text.Json.Nodes;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Formato de resposta estruturada de um contrato, com o schema JSON sem referências internas.
/// </summary>
/// <remarks>
/// Quando um tipo aparece mais de uma vez no contrato (como <c>RequirementItem</c> em três listas), o gerador
/// de schema do .NET reaproveita a primeira ocorrência com <c>"$ref": "#/properties/..."</c>. A API da
/// Anthropic só aceita referências sob <c>$defs</c> e recusa esse schema com 400. Expandir cada referência
/// no lugar produz um schema equivalente, aceito por qualquer provedor.
/// </remarks>
internal static class StructuredOutput
{
    /// <summary>Profundidade máxima da expansão, que protege contra tipos recursivos.</summary>
    private const int MaxDepth = 32;

    public static ChatResponseFormat For<T>(JsonSerializerOptions serializerOptions)
    {
        var format = ChatResponseFormat.ForJsonSchema<T>(serializerOptions);
        if (format is not ChatResponseFormatJson { Schema: { } schema } json)
        {
            return format;
        }

        var root = JsonNode.Parse(schema.GetRawText())
            ?? throw new InvalidOperationException($"Schema vazio para {typeof(T).Name}.");
        var inlined = Inline(root, root, depth: 0);
        using var document = JsonDocument.Parse(inlined.ToJsonString());

        return ChatResponseFormat.ForJsonSchema(document.RootElement.Clone(), json.SchemaName, json.SchemaDescription);
    }

    /// <summary>
    /// O texto final da resposta. Num loop com ferramentas, o agente pode escrever comentários entre as chamadas:
    /// o resultado é a última mensagem do assistente com texto, e não a concatenação de todas.
    /// </summary>
    public static string FinalText(AgentResponse response) =>
        response.Messages.LastOrDefault(item => item.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(item.Text))?.Text.Trim()
        ?? string.Empty;

    /// <summary>Lê o contrato da resposta. Uma resposta fora dele é um erro da etapa, com a causa na mensagem.</summary>
    /// <param name="stepId">Etapa citada na mensagem de erro.</param>
    public static T Read<T>(AgentResponse response, string output, string stepId)
    {
        if (response.Messages.LastOrDefault()?.Contents.OfType<FunctionCallContent>().Any() == true)
        {
            throw new InvalidOperationException(
                $"O agente da etapa {stepId} atingiu o limite de chamadas de ferramenta sem concluir o trabalho.");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(StripCodeFence(output), FeatureDeliveryJson.Options)
                ?? throw new JsonException("Resposta vazia.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"A resposta da etapa {stepId} não segue o contrato {typeof(T).Name}: {exception.Message}", exception);
        }
    }

    /// <summary>Alguns modelos envolvem o JSON em ```json ... ```, mesmo com saída estruturada.</summary>
    private static string StripCodeFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        var start = text.IndexOf('\n');
        var end = text.LastIndexOf("```", StringComparison.Ordinal);
        return start >= 0 && end > start ? text[(start + 1)..end].Trim() : text;
    }

    private static JsonNode Inline(JsonNode node, JsonNode root, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException("O schema tem referências recursivas e não pode ser expandido.");
        }

        switch (node)
        {
            case JsonObject obj when obj["$ref"] is JsonValue reference && reference.TryGetValue(out string? pointer):
            {
                // A definição referenciada, já expandida, com as palavras-chave vizinhas do $ref por cima.
                var target = Inline(Resolve(root, pointer), root, depth + 1).AsObject();
                foreach (var (key, value) in obj)
                {
                    if (key != "$ref" && value is not null)
                    {
                        target[key] = Inline(value, root, depth + 1);
                    }
                }

                return target;
            }

            case JsonObject obj:
            {
                var copy = new JsonObject();
                foreach (var (key, value) in obj)
                {
                    copy[key] = value is null ? null : Inline(value, root, depth + 1);
                }

                return copy;
            }

            case JsonArray array:
                return new JsonArray(array.Select(item => item is null ? null : Inline(item, root, depth + 1)).ToArray());

            default:
                return node.DeepClone();
        }
    }

    /// <summary>Resolve um JSON Pointer local, como <c>#/properties/functionalRequirements/items</c>.</summary>
    private static JsonNode Resolve(JsonNode root, string pointer)
    {
        if (!pointer.StartsWith('#'))
        {
            throw new InvalidOperationException($"Referência externa não suportada no schema: {pointer}");
        }

        var current = root;
        foreach (var rawSegment in pointer[1..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var segment = Uri.UnescapeDataString(rawSegment).Replace("~1", "/").Replace("~0", "~");
            current = current switch
            {
                JsonObject obj when obj[segment] is { } child => child,
                JsonArray array when int.TryParse(segment, out var index) && index < array.Count && array[index] is { } item => item,
                _ => throw new InvalidOperationException($"Referência inválida no schema: {pointer}"),
            };
        }

        return current;
    }
}
