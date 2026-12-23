using System.Globalization;
using System.Text;
using System.Text.Json;
using AIEngineeringPlatform.Agents.Tools;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Executa o workflow e registra o andamento. É o único ponto que traduz eventos do Agent Framework
/// em persistência e progresso; os agentes não conhecem nenhum dos dois.
/// </summary>
public sealed class FeatureDeliveryService
{
    /// <summary>Provedor gravado nas etapas executadas pela própria plataforma, sem modelo.</summary>
    private static readonly AgentProviderInfo PlatformStep = new("Plataforma", "-", IsSimulated: false);

    private readonly SoftwareFeatureDeliveryWorkflow _workflow;
    private readonly IExecutionRepository _repository;
    private readonly IProjectContextLoader _projectLoader;
    private readonly IWorkspaceManager _workspaceManager;
    private readonly ICommandRunner _commandRunner;
    private readonly IWorkItemTracker _workItemTracker;
    private readonly IPullRequestPublisher _pullRequestPublisher;
    private readonly IServiceProvider _services;
    private readonly ILogger<FeatureDeliveryService> _logger;

    public FeatureDeliveryService(
        IExecutionRepository repository,
        IProjectContextLoader projectLoader,
        IWorkspaceManager workspaceManager,
        ICommandRunner commandRunner,
        IWorkItemTracker workItemTracker,
        IPullRequestPublisher pullRequestPublisher,
        IServiceProvider services,
        ILogger<FeatureDeliveryService> logger)
    {
        _workflow = new SoftwareFeatureDeliveryWorkflow(services);
        _repository = repository;
        _projectLoader = projectLoader;
        _workspaceManager = workspaceManager;
        _commandRunner = commandRunner;
        _workItemTracker = workItemTracker;
        _pullRequestPublisher = pullRequestPublisher;
        _services = services;
        _logger = logger;
    }

    /// <param name="onAgentChanged">Chamado quando uma etapa inicia e quando termina, já persistida.</param>
    /// <param name="onStarted">Chamado logo depois de a execução ser gravada, antes de qualquer etapa.</param>
    /// <returns>A execução encerrada. Falhas e cancelamentos são informados pelo status, não por exceção.</returns>
    public async Task<Execution> RunAsync(
        FeatureDeliveryRequest request,
        Action<AgentExecution>? onAgentChanged = null,
        CancellationToken cancellationToken = default,
        Func<Execution, Task>? onStarted = null)
    {
        var execution = Execution.Create(
            SoftwareFeatureDeliveryWorkflow.Name, request.Request, request.WorkItem?.Key, request.Spec?.SpecificationId, request.Spec?.ContentHash);
        using var scope = _logger.BeginScope("Execution {ExecutionId}", execution.Id);

        execution.Start();
        await _repository.AddAsync(execution, CancellationToken.None);
        _logger.LogInformation("Execução {ExecutionId} iniciada.", execution.Id);
        if (onStarted is not null)
        {
            await onStarted(execution);
        }

        string? failure = null;
        var isCompleted = false;
        try
        {
            await CheckIntegrationsAsync(request, cancellationToken);
            var workspace = await PrepareWorkspaceAsync(execution, request, cancellationToken);
            var project = workspace is null ? null : await _projectLoader.LoadAsync(workspace.RootPath, cancellationToken);
            var resources = workspace is null ? null : CreateResources(workspace, project?.Commands);

            var (error, finalContext) = await ProcessWorkflowAsync(
                execution, request, project, resources, onAgentChanged, cancellationToken);
            failure = error;
            isCompleted = failure is null;

            if (isCompleted && resources is not null && finalContext is not null)
            {
                await WriteApprovedSpecAsync(request, resources.Workspace, cancellationToken);
                await CommitAsync(execution, resources.Workspace, finalContext, cancellationToken);
                if (request.OpenPullRequest)
                {
                    await PublishAsync(execution, request, resources.Workspace, finalContext, onAgentChanged, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Tratado abaixo, junto com o cancelamento reportado pelo próprio workflow.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Erro na execução {ExecutionId}.", execution.Id);
            failure = exception.Message;
            isCompleted = false;
        }

        await FinishAsync(execution, isCompleted, failure, onAgentChanged, cancellationToken.IsCancellationRequested);
        return execution;
    }

    /// <summary>
    /// Confere token, acesso ao repositório e a transição do card antes de a squad trabalhar, para que uma
    /// configuração errada falhe em segundos, e não depois de toda a execução.
    /// </summary>
    private async Task CheckIntegrationsAsync(FeatureDeliveryRequest request, CancellationToken cancellationToken)
    {
        if (!request.OpenPullRequest)
        {
            return;
        }

        if (request.RepositoryPath is not { Length: > 0 } repository)
        {
            throw new InvalidOperationException("Para abrir o pull request, informe o repositório alvo (--repo).");
        }

        await _pullRequestPublisher.EnsureReadyAsync(repository, cancellationToken);
        if (request.WorkItem is { } workItem)
        {
            await _workItemTracker.EnsureCanMoveToReviewAsync(workItem.Key, cancellationToken);
        }
    }

    /// <summary>Clona o repositório numa pasta própria e cria a branch da execução.</summary>
    private async Task<RepositoryWorkspace?> PrepareWorkspaceAsync(
        Execution execution, FeatureDeliveryRequest request, CancellationToken cancellationToken)
    {
        if (request.RepositoryPath is not { Length: > 0 } repository)
        {
            return null;
        }

        var workspace = await _workspaceManager.CreateAsync(repository, BranchName(execution, request.WorkItem), cancellationToken);
        execution.AttachWorkspace(workspace);
        await _repository.SaveChangesAsync(CancellationToken.None);
        _logger.LogInformation("Cópia de trabalho em {Workspace}, branch {Branch}.", workspace.RootPath, workspace.BranchName);
        return workspace;
    }

    private WorkspaceResources CreateResources(RepositoryWorkspace workspace, IReadOnlyDictionary<string, string>? commands)
    {
        commands ??= new Dictionary<string, string>();
        return new WorkspaceResources(
            workspace, commands, new WorkspaceTools(workspace, commands, _commandRunner, _workspaceManager, _logger));
    }

    /// <returns>A mensagem de erro, ou nulo quando o workflow produziu a revisão; e o contexto final.</returns>
    private async Task<(string? Error, FeatureDeliveryContext? FinalContext)> ProcessWorkflowAsync(
        Execution execution,
        FeatureDeliveryRequest request,
        ProjectContext? project,
        WorkspaceResources? resources,
        Action<AgentExecution>? onAgentChanged,
        CancellationToken cancellationToken)
    {
        // Com spec aprovada, os critérios são os CA-xx dela, e não os do card: o que vale é o que foi assinado.
        var criteria = request.Spec?.AcceptanceCriteria ?? request.WorkItem?.AcceptanceCriteria;
        var context = new FeatureDeliveryContext(
            execution.OriginalRequest,
            project,
            AcceptanceCriteria: criteria is { Count: > 0 } ? criteria : null,
            ApprovedSpec: request.Spec?.Document);
        await using var run = await InProcessExecution.RunStreamingAsync(
            _workflow.Build(resources, request.Spec), context, cancellationToken: cancellationToken);

        AgentExecution? current = null;
        string? failure = null;
        FeatureDeliveryContext? finalContext = null;

        await foreach (var workflowEvent in run.WatchStreamAsync(cancellationToken))
        {
            switch (workflowEvent)
            {
                case AgentStepStartedEvent started:
                    var provider = started.AgentId is null
                        ? PlatformStep
                        : _services.GetRequiredKeyedService<AgentProviderInfo>(started.AgentId);
                    current = execution.StartAgent(started.StepId, provider, started.Input);
                    await _repository.SaveChangesAsync(CancellationToken.None);
                    onAgentChanged?.Invoke(current);
                    break;

                case AgentRespondedEvent responded:
                    current!.RecordResponse(responded.Output, ToTokenUsage(responded.Usage));
                    break;

                case ExecutorCompletedEvent when current is { Status: ExecutionStatus.Running }:
                    current.Complete();
                    await _repository.SaveChangesAsync(CancellationToken.None);
                    _logger.LogInformation(
                        "Etapa {StepId} concluída em {DurationMs} ms.", current.AgentId, current.Duration?.TotalMilliseconds);
                    onAgentChanged?.Invoke(current);
                    break;

                case ExecutorFailedEvent failed:
                    var exception = failed.Data as Exception;
                    failure ??= exception?.Message ?? $"Falha na etapa {failed.ExecutorId}.";
                    _logger.LogError("Falha na etapa {StepId}: {Error}", failed.ExecutorId, failure);
                    _logger.LogDebug(exception, "Detalhes da falha na etapa {StepId}.", failed.ExecutorId);
                    break;

                case WorkflowErrorEvent error:
                    failure ??= error.Exception?.GetBaseException().Message ?? "Falha no workflow.";
                    break;

                // A revisão inicial e a final são saídas; a última recebida é a que vale.
                case WorkflowOutputEvent { Data: FeatureDeliveryContext { Review: not null } output }:
                    finalContext = output;
                    break;
            }
        }

        return (failure ?? (finalContext is null ? "O workflow terminou sem produzir a revisão final." : null), finalContext);
    }

    /// <summary>
    /// Grava a spec aprovada na branch, ao lado do código. É gravada depois dos agentes e por cima do que eles
    /// tenham escrito no mesmo caminho: o arquivo é sempre o que foi assinado. Sem alterações dos agentes, nada
    /// é gravado, para que uma execução que não implementou nada não vire um PR só com a spec.
    /// </summary>
    private async Task WriteApprovedSpecAsync(FeatureDeliveryRequest request, RepositoryWorkspace workspace, CancellationToken cancellationToken)
    {
        if (request.Spec is not { } spec || request.WorkItem is not { } card)
        {
            return;
        }

        if ((await _workspaceManager.GetChangesAsync(workspace, cancellationToken)).Count == 0)
        {
            return;
        }

        var path = Path.Combine(workspace.RootPath, spec.FilePath(card.Key));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, spec.Markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
        _logger.LogInformation("Spec aprovada gravada em {Path}.", spec.FilePath(card.Key));
    }

    private async Task CommitAsync(
        Execution execution, RepositoryWorkspace workspace, FeatureDeliveryContext context, CancellationToken cancellationToken)
    {
        var commitSha = await _workspaceManager.CommitAsync(workspace, CommitMessage(execution, context), cancellationToken);
        if (commitSha is null)
        {
            _logger.LogInformation("Nenhuma alteração para registrar na execução {ExecutionId}.", execution.Id);
            return;
        }

        execution.RecordCommit(commitSha);
        await _repository.SaveChangesAsync(CancellationToken.None);
        _logger.LogInformation("Commit {Commit} na branch {Branch}.", commitSha, workspace.BranchName);
    }

    /// <summary>
    /// Envia a branch, abre o PR (rascunho quando a revisão pede ajustes) e move o card para validação.
    /// É registrada como uma etapa da plataforma, como a verificação.
    /// </summary>
    private async Task PublishAsync(
        Execution execution,
        FeatureDeliveryRequest request,
        RepositoryWorkspace workspace,
        FeatureDeliveryContext context,
        Action<AgentExecution>? onAgentChanged,
        CancellationToken cancellationToken)
    {
        if (execution.CommitSha is null)
        {
            _logger.LogWarning("Nenhuma alteração na execução {ExecutionId}: o PR não foi aberto e o card não foi movido.", execution.Id);
            return;
        }

        var isDraft = context.EffectiveReview?.Verdict == ReviewVerdict.ChangesRequired;
        var pullRequest = new PullRequestDraft(
            PullRequestDescription.Title(request, context),
            PullRequestDescription.Body(execution, request, context, isDraft),
            isDraft);

        var input = JsonSerializer.Serialize(new
        {
            repository = workspace.Repository,
            head = workspace.BranchName,
            @base = workspace.BaseBranch,
            title = pullRequest.Title,
            isDraft,
            workItem = request.WorkItem?.Key,
            body = pullRequest.Body,
        }, FeatureDeliveryJson.Options);

        var step = execution.StartAgent(StepIds.Publication, PlatformStep, input);
        await _repository.SaveChangesAsync(CancellationToken.None);
        onAgentChanged?.Invoke(step);

        var published = await _pullRequestPublisher.PublishAsync(workspace, pullRequest, cancellationToken);
        execution.RecordPullRequest(published.Url, published.IsDraft);
        await _repository.SaveChangesAsync(CancellationToken.None);

        string? status = null;
        if (request.WorkItem is { } workItem)
        {
            status = await _workItemTracker.MoveToReviewAsync(workItem.Key, cancellationToken);
            await CommentOnWorkItemAsync(execution, workItem.Key, published, context, cancellationToken);
        }

        var result = new PublicationResult(published.Number, published.Url, published.IsDraft, request.WorkItem?.Key, status);
        step.RecordResponse(JsonSerializer.Serialize(result, FeatureDeliveryJson.Options), new TokenUsage());
        step.Complete();
        await _repository.SaveChangesAsync(CancellationToken.None);
        onAgentChanged?.Invoke(step);
    }

    /// <summary>O comentário é um complemento: se falhar, o PR e o card movido continuam valendo.</summary>
    private async Task CommentOnWorkItemAsync(
        Execution execution, string key, PullRequestInfo pullRequest, FeatureDeliveryContext context, CancellationToken cancellationToken)
    {
        var verdict = context.EffectiveReview?.Verdict switch
        {
            ReviewVerdict.Approved => "aprovada",
            ReviewVerdict.ApprovedWithRemarks => "aprovada com ressalvas",
            ReviewVerdict.ChangesRequired => "requer ajustes",
            _ => "sem parecer",
        };
        var kind = pullRequest.IsDraft ? "o pull request em rascunho" : "o pull request";

        try
        {
            await _workItemTracker.AddCommentAsync(
                key,
                new WorkItemComment(
                    $"A AI Squad implementou a demanda e abriu {kind} para validação. Revisão da squad: {verdict}.",
                    $"PR #{pullRequest.Number}",
                    pullRequest.Url,
                    "Consumo da execução",
                    UsageReport.Lines(execution)),
                cancellationToken);
        }
        catch (IntegrationException exception)
        {
            _logger.LogWarning("Não foi possível comentar no card {Key}: {Error}", key, exception.Message);
        }
    }

    private static string CommitMessage(Execution execution, FeatureDeliveryContext context)
    {
        var subject = context.Requirements?.Summary ?? execution.OriginalRequest;
        subject = subject.ReplaceLineEndings(" ").Trim();
        if (subject.Length > 66)
        {
            subject = subject[..63].TrimEnd() + "...";
        }

        // A chave do card no commit e na branch liga as alterações ao card na integração do Jira com o GitHub.
        var type = execution.WorkItemKey is { } key ? $"feat({key})" : "feat";
        var body = new StringBuilder();
        body.AppendLine($"{type}: {subject}").AppendLine();
        if ((context.Correction ?? context.Implementation)?.Summary is { } implementation)
        {
            body.AppendLine(implementation).AppendLine();
        }

        body.AppendLine($"Revisão da squad: {context.EffectiveReview?.Verdict}");
        body.AppendLine($"Execução: {execution.Id}");
        return body.ToString().TrimEnd();
    }

    /// <summary>
    /// squad/&lt;resumo-da-demanda&gt;-&lt;8 caracteres do id&gt;, em ASCII. Com card, o resumo vem do título,
    /// precedido da chave: squad/KAN-12-&lt;resumo&gt;-&lt;id&gt;.
    /// </summary>
    private static string BranchName(Execution execution, WorkItem? workItem)
    {
        var source = workItem?.Title ?? execution.OriginalRequest;
        var prefix = workItem is null ? string.Empty : $"{workItem.Key}-";
        var normalized = source.Normalize(NormalizationForm.FormD);
        var slug = new StringBuilder();
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(character);
            slug.Append(lower is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? lower : '-');
        }

        var words = slug.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries);
        var name = string.Empty;
        foreach (var word in words)
        {
            if (name.Length + word.Length + 1 > 40)
            {
                break;
            }

            name = name.Length == 0 ? word : $"{name}-{word}";
        }

        return $"squad/{prefix}{(name.Length == 0 ? "feature" : name)}-{execution.Id.ToString("N")[^8..]}";
    }

    private async Task FinishAsync(
        Execution execution, bool isCompleted, string? failure, Action<AgentExecution>? onAgentChanged, bool isCancelled)
    {
        var interrupted = execution.AgentExecutions.LastOrDefault(agent => agent.Status == ExecutionStatus.Running);

        if (isCompleted)
        {
            execution.Complete();
        }
        else if (isCancelled)
        {
            execution.Cancel();
        }
        else
        {
            execution.Fail(failure ?? "A execução foi interrompida.");
        }

        await _repository.SaveChangesAsync(CancellationToken.None);
        _logger.LogInformation("Execução {ExecutionId} encerrada com status {Status}.", execution.Id, execution.Status);

        if (interrupted is not null)
        {
            onAgentChanged?.Invoke(interrupted);
        }
    }

    internal static TokenUsage ToTokenUsage(UsageDetails? usage)
    {
        var extra = usage?.AdditionalCounts;
        return new TokenUsage
        {
            InputTokens = usage?.InputTokenCount,
            OutputTokens = usage?.OutputTokenCount,
            TotalTokens = usage?.TotalTokenCount,
            CacheReadTokens = usage?.CachedInputTokenCount,
            CacheWriteTokens = extra?.TryGetValue(UsageCountKeys.CacheCreationInputTokens, out var cacheWrite) == true ? cacheWrite : null,
            EstimatedCost = extra?.TryGetValue(UsageCountKeys.EstimatedCostNanoUsd, out var nanoUsd) == true
                ? nanoUsd / 1_000_000_000m
                : null,
        };
    }
}
