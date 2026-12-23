using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Core.Executions;

/// <summary>Execução completa de um workflow. O <see cref="Id"/> é o identificador de correlação.</summary>
public sealed class Execution
{
    private readonly List<AgentExecution> _agentExecutions = [];

    private Execution()
    {
    }

    public Guid Id { get; private set; }

    public string WorkflowName { get; private set; } = string.Empty;

    public string OriginalRequest { get; private set; } = string.Empty;

    public ExecutionStatus Status { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Repositório alvo informado (pasta local ou URL). Nulo quando a execução não usou repositório.</summary>
    public string? Repository { get; private set; }

    /// <summary>Branch criada para as alterações da squad.</summary>
    public string? BranchName { get; private set; }

    /// <summary>Pasta da cópia de trabalho, mantida após a execução para inspeção.</summary>
    public string? WorkspacePath { get; private set; }

    /// <summary>Commit com as alterações da squad. Nulo quando nada foi alterado.</summary>
    public string? CommitSha { get; private set; }

    /// <summary>Card de origem da demanda (Jira), como KAN-12.</summary>
    public string? WorkItemKey { get; private set; }

    /// <summary>Pull request aberto com o commit da squad.</summary>
    public string? PullRequestUrl { get; private set; }

    public bool? PullRequestIsDraft { get; private set; }

    /// <summary>Spec aprovada de onde a execução de desenvolvimento partiu.</summary>
    public Guid? SpecificationId { get; private set; }

    /// <summary>Hash da revisão aprovada que a execução recebeu: liga o código às assinaturas.</summary>
    public string? SpecContentHash { get; private set; }

    public IReadOnlyList<AgentExecution> AgentExecutions => _agentExecutions;

    public TimeSpan? Duration => CompletedAt - StartedAt;

    public bool IsSimulated => _agentExecutions.Any(agent => agent.IsSimulated);

    /// <summary>Consumo somado de todas as etapas.</summary>
    public TokenUsage TotalUsage => TokenUsage.Sum(_agentExecutions.Select(agent => agent.Usage));

    public static Execution Create(
        string workflowName,
        string originalRequest,
        string? workItemKey = null,
        Guid? specificationId = null,
        string? specContentHash = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workflowName);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalRequest);
        if ((specificationId is null) != string.IsNullOrWhiteSpace(specContentHash))
        {
            throw new ArgumentException("A spec e o hash da revisão aprovada vêm juntos.", nameof(specContentHash));
        }

        return new Execution
        {
            Id = Guid.CreateVersion7(),
            WorkflowName = workflowName,
            OriginalRequest = originalRequest.Trim(),
            WorkItemKey = string.IsNullOrWhiteSpace(workItemKey) ? null : workItemKey.Trim(),
            SpecificationId = specificationId,
            SpecContentHash = specContentHash,
            Status = ExecutionStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow,
        };
    }

    public void Start()
    {
        if (Status != ExecutionStatus.Pending)
        {
            throw new InvalidOperationException($"A execução já foi iniciada (status atual: {Status}).");
        }

        Status = ExecutionStatus.Running;
        StartedAt = DateTimeOffset.UtcNow;
    }

    public void AttachWorkspace(RepositoryWorkspace workspace)
    {
        EnsureRunning();
        Repository = workspace.Repository;
        BranchName = workspace.BranchName;
        WorkspacePath = workspace.RootPath;
    }

    public void RecordCommit(string commitSha)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commitSha);
        if (WorkspacePath is null)
        {
            throw new InvalidOperationException("A execução não tem cópia de trabalho.");
        }

        CommitSha = commitSha;
    }

    public void RecordPullRequest(string url, bool isDraft)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (CommitSha is null)
        {
            throw new InvalidOperationException("A execução não tem commit para o pull request.");
        }

        PullRequestUrl = url;
        PullRequestIsDraft = isDraft;
    }

    public AgentExecution StartAgent(string agentId, AgentProviderInfo provider, string input)
    {
        EnsureRunning();
        var agentExecution = AgentExecution.Start(Id, _agentExecutions.Count + 1, agentId, provider, input);
        _agentExecutions.Add(agentExecution);
        return agentExecution;
    }

    public void Complete()
    {
        EnsureRunning();
        Finish(ExecutionStatus.Completed);
    }

    /// <summary>Encerra a execução e a etapa em andamento, se houver, como falha.</summary>
    public void Fail(string errorMessage)
    {
        EnsureRunning();
        RunningAgent?.Fail(errorMessage);
        ErrorMessage = errorMessage;
        Finish(ExecutionStatus.Failed);
    }

    /// <summary>Encerra a execução e a etapa em andamento, se houver, como canceladas.</summary>
    public void Cancel()
    {
        EnsureRunning();
        RunningAgent?.Cancel();
        Finish(ExecutionStatus.Cancelled);
    }

    private AgentExecution? RunningAgent =>
        _agentExecutions.LastOrDefault(agent => agent.Status == ExecutionStatus.Running);

    private void Finish(ExecutionStatus status)
    {
        Status = status;
        CompletedAt = DateTimeOffset.UtcNow;
    }

    private void EnsureRunning()
    {
        if (Status != ExecutionStatus.Running)
        {
            throw new InvalidOperationException($"A execução não está em andamento (status atual: {Status}).");
        }
    }
}
