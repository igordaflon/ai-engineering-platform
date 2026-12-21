using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Workspaces;
using AIEngineeringPlatform.Infrastructure.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.Integrations.GitHub;

/// <summary>
/// Envia a branch com o git da máquina e abre o pull request pela API REST do GitHub.
/// O token vai para o git por variável de ambiente, nunca pela linha de comando ou pela URL do remote.
/// </summary>
internal sealed partial class GitHubPullRequestPublisher(IOptions<GitHubOptions> options, ILogger<GitHubPullRequestPublisher> logger)
    : IPullRequestPublisher, IDisposable
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(60) };

    private sealed record GitHubRepository(string Owner, string Name)
    {
        public override string ToString() => $"{Owner}/{Name}";
    }

    public async Task EnsureReadyAsync(string repository, CancellationToken cancellationToken)
    {
        var target = await ResolveRepositoryAsync(repository, cancellationToken);
        var (status, content) = await SendAsync(HttpMethod.Get, $"repos/{target}", null, cancellationToken);
        if (status != HttpStatusCode.OK)
        {
            throw new IntegrationException(ErrorMessage(status, content, target));
        }

        logger.LogInformation("Acesso ao repositório {Repository} no GitHub confirmado.", target);
    }

    public async Task<PullRequestInfo> PublishAsync(
        RepositoryWorkspace workspace, PullRequestDraft pullRequest, CancellationToken cancellationToken)
    {
        var target = await ResolveRepositoryAsync(workspace.Repository, cancellationToken);
        await PushAsync(workspace, target, cancellationToken);
        return await CreatePullRequestAsync(workspace, target, pullRequest, cancellationToken);
    }

    private async Task PushAsync(RepositoryWorkspace workspace, GitHubRepository target, CancellationToken cancellationToken)
    {
        var token = Token();
        var header = "AUTHORIZATION: basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"x-access-token:{token}"));
        var environment = new Dictionary<string, string>
        {
            // Equivale a "git -c chave=valor", sem expor o token nos argumentos do processo.
            ["GIT_CONFIG_COUNT"] = "2",
            ["GIT_CONFIG_KEY_0"] = "http.https://github.com/.extraheader",
            ["GIT_CONFIG_VALUE_0"] = header,
            // Sem gerenciador de credenciais: com token inválido, o push falha em vez de abrir uma janela de login.
            ["GIT_CONFIG_KEY_1"] = "credential.helper",
            ["GIT_CONFIG_VALUE_1"] = string.Empty,
            ["GCM_INTERACTIVE"] = "never",
        };

        try
        {
            await GitCli.RunWithEnvironmentAsync(
                workspace.RootPath, cancellationToken, environment,
                "push", "--quiet", $"https://github.com/{target}.git", $"HEAD:refs/heads/{workspace.BranchName}");
        }
        catch (InvalidOperationException exception)
        {
            throw new IntegrationException(
                $"Falha ao enviar a branch {workspace.BranchName} para {target}: {exception.Message.Replace(token, "***", StringComparison.Ordinal)} "
                + "Confira se o GITHUB_TOKEN tem acesso ao repositório e a permissão Contents: Read and write.",
                exception);
        }

        logger.LogInformation("Branch {Branch} enviada para {Repository}.", workspace.BranchName, target);
    }

    private async Task<PullRequestInfo> CreatePullRequestAsync(
        RepositoryWorkspace workspace, GitHubRepository target, PullRequestDraft pullRequest, CancellationToken cancellationToken)
    {
        var path = $"repos/{target}/pulls";
        var payload = new Dictionary<string, object>
        {
            ["title"] = pullRequest.Title,
            ["head"] = workspace.BranchName,
            ["base"] = workspace.BaseBranch,
            ["body"] = pullRequest.Body,
            ["draft"] = pullRequest.IsDraft,
        };

        var (status, content) = await SendAsync(HttpMethod.Post, path, payload, cancellationToken);

        // Rascunho não é permitido em repositórios privados de alguns planos. O PR é aberto normalmente,
        // com o aviso no título, para a revisão humana não confundir com um PR aprovado pela squad.
        if (pullRequest.IsDraft && status == HttpStatusCode.UnprocessableEntity
            && content.Contains("draft", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("O repositório {Repository} não aceita PR em rascunho; abrindo PR normal com aviso no título.", target);
            payload["draft"] = false;
            payload["title"] = $"[Requer ajustes] {pullRequest.Title}";
            (status, content) = await SendAsync(HttpMethod.Post, path, payload, cancellationToken);
        }

        if (status != HttpStatusCode.Created)
        {
            throw new IntegrationException(ErrorMessage(status, content, target));
        }

        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        var info = new PullRequestInfo(
            root.GetProperty("number").GetInt32(),
            root.GetProperty("html_url").GetString() ?? string.Empty,
            root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True);
        logger.LogInformation("Pull request #{Number} aberto em {Repository}.", info.Number, target);
        return info;
    }

    /// <summary>O repositório do GitHub: GitHub:Repository, a URL informada ou o remote origin da pasta local.</summary>
    private async Task<GitHubRepository> ResolveRepositoryAsync(string repository, CancellationToken cancellationToken)
    {
        if (options.Value.Repository is { Length: > 0 } configured)
        {
            return Parse(configured) ?? throw new IntegrationException(
                $"GitHub:Repository deve estar no formato dono/nome ou ser a URL do repositório no GitHub. Valor atual: {configured}");
        }

        if (Parse(repository) is { } fromUrl)
        {
            return fromUrl;
        }

        if (Directory.Exists(repository))
        {
            string origin;
            try
            {
                origin = (await GitCli.RunAsync(repository, cancellationToken, "remote", "get-url", "origin")).Trim();
            }
            catch (InvalidOperationException)
            {
                origin = "(nenhum)";
            }

            return Parse(origin) ?? throw new IntegrationException(
                $"O remote origin de {repository} não é um repositório do GitHub: {origin}. "
                + "Informe GitHub:Repository (dono/nome) ou use a URL do GitHub em --repo.");
        }

        throw new IntegrationException(
            $"Não foi possível identificar o repositório do GitHub a partir de {repository}. Informe GitHub:Repository (dono/nome).");
    }

    private static GitHubRepository? Parse(string value)
    {
        var match = RepositoryUrl().Match(value.Trim());
        if (!match.Success)
        {
            match = OwnerAndName().Match(value.Trim());
        }

        return match.Success ? new GitHubRepository(match.Groups["owner"].Value, match.Groups["name"].Value) : null;
    }

    private async Task<(HttpStatusCode Status, string Content)> SendAsync(
        HttpMethod method, string path, object? payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("AIEngineeringPlatform", "1.0"));
        if (payload is not null)
        {
            request.Content = JsonContent.Create(payload);
        }

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new IntegrationException($"Não foi possível acessar a API do GitHub: {exception.Message}", exception);
        }
    }

    private static string ErrorMessage(HttpStatusCode status, string content, GitHubRepository target) => status switch
    {
        HttpStatusCode.Unauthorized => "O GitHub recusou o GITHUB_TOKEN: ele está inválido ou expirou.",
        HttpStatusCode.NotFound =>
            $"Repositório {target} não encontrado, ou o GITHUB_TOKEN não tem acesso a ele. "
            + "Num token fine-grained, inclua o repositório em Repository access.",
        HttpStatusCode.Forbidden =>
            $"O GITHUB_TOKEN não tem permissão para esta operação em {target}. {Details(content)} "
            + "São necessárias as permissões Contents e Pull requests (Read and write).",
        _ => $"O GitHub respondeu {(int)status} ({status}) em {target}. {Details(content)}".TrimEnd(),
    };

    /// <summary>"message" e a lista "errors" da resposta de erro do GitHub.</summary>
    private static string Details(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            var messages = new List<string>();
            if (root.TryGetProperty("message", out var message) && message.GetString() is { } text)
            {
                messages.Add(text.TrimEnd('.') + ".");
            }

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                foreach (var error in errors.EnumerateArray())
                {
                    if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var detail))
                    {
                        messages.Add(detail.GetString() ?? string.Empty);
                    }
                    else if (error.ValueKind == JsonValueKind.Object)
                    {
                        messages.Add(error.GetRawText());
                    }
                }
            }

            return string.Join(" ", messages.Where(item => item.Length > 0));
        }
        catch (JsonException)
        {
            return content.Length > 300 ? content[..300] : content;
        }
    }

    private string Token() => options.Value.ResolveToken() ?? throw new IntegrationException(
        "Defina GITHUB_TOKEN com um token fine-grained com acesso ao repositório e as permissões Contents e Pull requests (Read and write).");

    [GeneratedRegex(@"^(?:https?://(?:[^@/]+@)?github\.com/|git@github\.com:|ssh://git@github\.com/)(?<owner>[A-Za-z0-9-]+)/(?<name>[A-Za-z0-9._-]+?)(?:\.git)?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex RepositoryUrl();

    [GeneratedRegex(@"^(?<owner>[A-Za-z0-9-]+)/(?<name>[A-Za-z0-9._-]+)$")]
    private static partial Regex OwnerAndName();

    public void Dispose() => _http.Dispose();
}
