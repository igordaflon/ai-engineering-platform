using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>Emitido imediatamente antes de a etapa começar, com o conteúdo exato que ela recebe.</summary>
/// <param name="stepId">Identificador gravado no histórico (ver StepIds).</param>
/// <param name="agentId">Agente que executa a etapa, ou nulo numa etapa da plataforma.</param>
internal sealed class AgentStepStartedEvent(string stepId, string? agentId, string input) : WorkflowEvent(input)
{
    public string StepId { get; } = stepId;

    public string? AgentId { get; } = agentId;

    public string Input { get; } = input;
}

/// <summary>Emitido quando a etapa responde, antes da validação do contrato de saída.</summary>
internal sealed class AgentRespondedEvent(string stepId, string output, UsageDetails? usage) : WorkflowEvent(output)
{
    public string StepId { get; } = stepId;

    public string Output { get; } = output;

    public UsageDetails? Usage { get; } = usage;
}
