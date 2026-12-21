using System.Text;
using AIEngineeringPlatform.Core.Integrations;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>O que é preciso para iniciar o workflow.</summary>
/// <param name="Request">A demanda, em texto livre.</param>
/// <param name="RepositoryPath">Pasta local ou URL do repositório alvo. Sem ela, os agentes não conhecem o projeto.</param>
/// <param name="WorkItem">Card de origem da demanda. Com ele, o card é movido para validação depois do PR.</param>
/// <param name="OpenPullRequest">Abre um pull request com o commit da squad. Exige repositório.</param>
public sealed record FeatureDeliveryRequest(
    string Request,
    string? RepositoryPath = null,
    WorkItem? WorkItem = null,
    bool OpenPullRequest = false)
{
    /// <summary>Demanda a partir de um card: título e descrição viram o texto da demanda, e o PR é aberto.</summary>
    public static FeatureDeliveryRequest FromWorkItem(WorkItem workItem, string repositoryPath)
    {
        var text = new StringBuilder($"{workItem.Key}: {workItem.Title}");
        if (!string.IsNullOrWhiteSpace(workItem.Description))
        {
            text.AppendLine().AppendLine().Append(workItem.Description.Trim());
        }

        return new FeatureDeliveryRequest(text.ToString(), repositoryPath, workItem, OpenPullRequest: true);
    }
}
