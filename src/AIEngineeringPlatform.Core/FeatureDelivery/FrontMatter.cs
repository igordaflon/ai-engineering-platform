namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>
/// Lê o bloco "---" no início de um Markdown, com pares "chave: valor" de uma linha. Não é um parser
/// YAML: listas e valores em várias linhas são ignorados.
/// </summary>
public static class FrontMatter
{
    private const string Delimiter = "---";

    public static IReadOnlyDictionary<string, string> Read(string markdown)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(markdown);

        if (reader.ReadLine()?.Trim() != Delimiter)
        {
            return values;
        }

        while (reader.ReadLine() is { } line && line.Trim() != Delimiter)
        {
            var separator = line.IndexOf(':');
            if (separator <= 0 || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            var value = line[(separator + 1)..].Trim().Trim('"', '\'');
            if (value.Length > 0)
            {
                values[line[..separator].Trim()] = value;
            }
        }

        return values;
    }
}
