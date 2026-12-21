namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>Etapa da plataforma após o commit: envio da branch, pull request e atualização do card.</summary>
/// <param name="WorkItemStatus">Status em que o card ficou. Nulo quando a execução não veio de um card.</param>
public sealed record PublicationResult(
    int PullRequestNumber,
    string PullRequestUrl,
    bool IsDraft,
    string? WorkItemKey = null,
    string? WorkItemStatus = null);
