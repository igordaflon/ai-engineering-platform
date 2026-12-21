using AIEngineeringPlatform.Core.Configuration;

namespace AIEngineeringPlatform.Core.Executions;

/// <summary>Execução de um agente dentro de um workflow: o que recebeu, o que produziu e com qual provedor.</summary>
public sealed class AgentExecution
{
    private AgentExecution()
    {
    }

    public Guid Id { get; private set; }

    public Guid ExecutionId { get; private set; }

    public int Sequence { get; private set; }

    public string AgentId { get; private set; } = string.Empty;

    public string Provider { get; private set; } = string.Empty;

    public string Model { get; private set; } = string.Empty;

    public bool IsSimulated { get; private set; }

    public ExecutionStatus Status { get; private set; }

    public string Input { get; private set; } = string.Empty;

    public string? Output { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public TokenUsage Usage { get; private set; } = new();

    public TimeSpan? Duration => CompletedAt - StartedAt;

    internal static AgentExecution Start(
        Guid executionId, int sequence, string agentId, AgentProviderInfo provider, string input) => new()
    {
        Id = Guid.CreateVersion7(),
        ExecutionId = executionId,
        Sequence = sequence,
        AgentId = agentId,
        Provider = provider.Provider,
        Model = provider.Model,
        IsSimulated = provider.IsSimulated,
        Status = ExecutionStatus.Running,
        Input = input,
        StartedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>
    /// Registra a resposta bruta antes de validá-la: se ela estiver fora do contrato, a etapa falha,
    /// mas o conteúdo e o consumo continuam disponíveis para diagnóstico.
    /// </summary>
    public void RecordResponse(string output, TokenUsage usage)
    {
        EnsureRunning();
        Output = output;
        Usage = usage;
    }

    public void Complete()
    {
        EnsureRunning();
        Finish(ExecutionStatus.Completed);
    }

    internal void Fail(string errorMessage)
    {
        EnsureRunning();
        ErrorMessage = errorMessage;
        Finish(ExecutionStatus.Failed);
    }

    internal void Cancel()
    {
        EnsureRunning();
        Finish(ExecutionStatus.Cancelled);
    }

    private void Finish(ExecutionStatus status)
    {
        Status = status;
        CompletedAt = DateTimeOffset.UtcNow;
    }

    private void EnsureRunning()
    {
        if (Status != ExecutionStatus.Running)
        {
            throw new InvalidOperationException($"A etapa {AgentId} não está em execução (status atual: {Status}).");
        }
    }
}
