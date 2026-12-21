using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AIEngineeringPlatform.Core.Integrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.Integrations.Jira;

/// <summary>
/// Jira Cloud pela API REST v3, com e-mail e token de API (autenticação Basic).
/// A configuração só é validada quando um card é usado: execuções sem Jira não exigem credenciais.
/// </summary>
internal sealed class JiraWorkItemTracker(IOptions<JiraOptions> options, ILogger<JiraWorkItemTracker> logger)
    : IWorkItemTracker, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public async Task<WorkItem> GetAsync(string key, CancellationToken cancellationToken)
    {
        using var document = await SendAsync(
            HttpMethod.Get, $"rest/api/3/issue/{Uri.EscapeDataString(key)}?fields=summary,description,status", null, key, cancellationToken);
        var root = document!.RootElement;
        var fields = root.GetProperty("fields");
        var canonicalKey = root.GetProperty("key").GetString() ?? key;

        var description = fields.TryGetProperty("description", out var adf) ? AdfConverter.ToMarkdown(adf) : string.Empty;
        var criteria = AcceptanceCriteriaParser.Extract(description);
        logger.LogInformation("Card {Key} lido do Jira, com {Count} critérios de aceite.", canonicalKey, criteria.Count);

        return new WorkItem(
            canonicalKey,
            fields.GetProperty("summary").GetString() ?? canonicalKey,
            description,
            criteria,
            StatusName(fields),
            $"{BaseUri()}browse/{canonicalKey}");
    }

    public async Task EnsureCanMoveToReviewAsync(string key, CancellationToken cancellationToken) =>
        _ = await FindReviewTransitionAsync(key, cancellationToken);

    public async Task<string> MoveToReviewAsync(string key, CancellationToken cancellationToken)
    {
        var (transitionId, status) = await FindReviewTransitionAsync(key, cancellationToken);
        if (transitionId is null)
        {
            logger.LogInformation("Card {Key} já está em {Status}.", key, status);
            return status;
        }

        using var _ = await SendAsync(
            HttpMethod.Post, $"rest/api/3/issue/{Uri.EscapeDataString(key)}/transitions",
            new { transition = new { id = transitionId } }, key, cancellationToken);
        logger.LogInformation("Card {Key} movido para {Status}.", key, status);
        return status;
    }

    public async Task AddCommentAsync(string key, WorkItemComment comment, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(
            HttpMethod.Post, $"rest/api/3/issue/{Uri.EscapeDataString(key)}/comment", new { body = CommentBody(comment) }, key, cancellationToken);
    }

    /// <summary>O corpo do comentário, que na API v3 também é ADF: o parágrafo com o link e a seção em lista.</summary>
    internal static object CommentBody(WorkItemComment comment)
    {
        var content = new List<object>
        {
            new
            {
                type = "paragraph",
                content = new object[]
                {
                    new { type = "text", text = comment.Text + " " },
                    new { type = "text", text = comment.LinkText, marks = new object[] { new { type = "link", attrs = new { href = comment.LinkUrl } } } },
                },
            },
        };

        if (comment.SectionItems is { Count: > 0 } items)
        {
            if (comment.SectionTitle is { Length: > 0 } title)
            {
                content.Add(new
                {
                    type = "paragraph",
                    content = new object[] { new { type = "text", text = title, marks = new object[] { new { type = "strong" } } } },
                });
            }

            content.Add(new
            {
                type = "bulletList",
                content = items.Select(item => new
                {
                    type = "listItem",
                    content = new object[] { new { type = "paragraph", content = new object[] { new { type = "text", text = item } } } },
                }).ToArray(),
            });
        }

        return new { type = "doc", version = 1, content };
    }

    /// <returns>A transição que leva ao status de validação, ou nula quando o card já está nele; e o nome do status.</returns>
    private async Task<(string? TransitionId, string Status)> FindReviewTransitionAsync(string key, CancellationToken cancellationToken)
    {
        var target = options.Value.ReviewStatus;
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new IntegrationException("Configure Jira:ReviewStatus com o status para onde o card vai depois do PR.");
        }

        using (var issue = await SendAsync(
            HttpMethod.Get, $"rest/api/3/issue/{Uri.EscapeDataString(key)}?fields=status", null, key, cancellationToken))
        {
            var current = StatusName(issue!.RootElement.GetProperty("fields"));
            if (SameName(current, target))
            {
                return (null, current);
            }
        }

        using var document = await SendAsync(
            HttpMethod.Get, $"rest/api/3/issue/{Uri.EscapeDataString(key)}/transitions", null, key, cancellationToken);

        var available = new List<string>();
        foreach (var transition in document!.RootElement.GetProperty("transitions").EnumerateArray())
        {
            var id = transition.GetProperty("id").GetString();
            var name = transition.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? string.Empty : string.Empty;
            var to = transition.TryGetProperty("to", out var toValue) && toValue.TryGetProperty("name", out var toName)
                ? toName.GetString() ?? string.Empty
                : name;
            available.Add(to);

            if (id is not null && (SameName(to, target) || SameName(name, target)))
            {
                return (id, to);
            }
        }

        throw new IntegrationException(
            $"O card {key} não pode ir para \"{target}\" a partir do status atual. "
            + $"Status disponíveis: {(available.Count == 0 ? "nenhum" : string.Join(", ", available.Distinct()))}. "
            + "Ajuste Jira:ReviewStatus ou o fluxo do quadro.");
    }

    /// <returns>O JSON da resposta, ou nulo quando ela não tem corpo (204).</returns>
    private async Task<JsonDocument?> SendAsync(
        HttpMethod method, string path, object? payload, string key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(BaseUri(), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Credentials());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (payload is not null)
        {
            request.Content = JsonContent.Create(payload);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new IntegrationException($"Não foi possível acessar o Jira em {BaseUri()}: {exception.Message}", exception);
        }

        using (response)
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new IntegrationException(ErrorMessage(response.StatusCode, content, key));
            }

            return string.IsNullOrWhiteSpace(content) ? null : JsonDocument.Parse(content);
        }
    }

    private static string ErrorMessage(HttpStatusCode status, string content, string key) => status switch
    {
        HttpStatusCode.Unauthorized =>
            "O Jira recusou as credenciais. Confira JIRA_EMAIL e JIRA_API_TOKEN (token criado em id.atlassian.com, Security, API tokens).",
        HttpStatusCode.Forbidden => $"O usuário do token não tem permissão para esta operação no card {key}. {Details(content)}".TrimEnd(),
        HttpStatusCode.NotFound => $"Card {key} não encontrado no Jira, ou o usuário do token não tem acesso a ele.",
        _ => $"O Jira respondeu {(int)status} ({status}) para o card {key}. {Details(content)}".TrimEnd(),
    };

    /// <summary>Mensagens de erro do Jira: "errorMessages" e os valores de "errors".</summary>
    private static string Details(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            var messages = new List<string>();
            if (root.TryGetProperty("errorMessages", out var errorMessages) && errorMessages.ValueKind == JsonValueKind.Array)
            {
                messages.AddRange(errorMessages.EnumerateArray().Select(message => message.GetString()).OfType<string>());
            }

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                messages.AddRange(errors.EnumerateObject().Select(error => $"{error.Name}: {error.Value}"));
            }

            return string.Join(" ", messages);
        }
        catch (JsonException)
        {
            return content.Length > 300 ? content[..300] : content;
        }
    }

    private static string StatusName(JsonElement fields) =>
        fields.TryGetProperty("status", out var status) && status.TryGetProperty("name", out var name)
            ? name.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>Compara nomes de status sem diferenciar maiúsculas e acentos.</summary>
    private static bool SameName(string left, string right) => string.Compare(
        left.Trim(), right.Trim(), CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;

    private Uri BaseUri()
    {
        var value = options.Value.BaseUrl?.Trim();
        if (string.IsNullOrEmpty(value) || !Uri.TryCreate(value.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new IntegrationException("Configure Jira:BaseUrl com o endereço do site, como https://empresa.atlassian.net.");
        }

        return uri;
    }

    private string Credentials()
    {
        var email = options.Value.ResolveEmail();
        var token = options.Value.ResolveApiToken();
        if (email is null || token is null)
        {
            throw new IntegrationException(
                "Credenciais do Jira ausentes. Defina JIRA_EMAIL e JIRA_API_TOKEN (ou Jira:Email e Jira:ApiToken nos User Secrets).");
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{token}"));
    }

    public void Dispose() => _http.Dispose();
}
