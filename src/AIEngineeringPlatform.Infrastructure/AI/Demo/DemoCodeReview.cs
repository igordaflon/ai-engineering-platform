using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

/// <summary>Os achados resultam de verificações sobre as etapas anteriores, e não de uma lista fixa.</summary>
internal static class DemoCodeReview
{
    /// <param name="forceChangesRequired">Inclui um achado High, para exercitar a rodada de correção.</param>
    public static CodeReviewResult Create(FeatureDeliveryContext context, bool forceChangesRequired = false)
    {
        var requirements = DemoText.Require(context.Requirements, AgentIds.Requirements);
        var architecture = DemoText.Require(context.Architecture, AgentIds.Architecture);
        var implementation = DemoText.Require(context.Implementation, AgentIds.Developer);
        var qa = DemoText.Require(context.Qa, AgentIds.QA);

        var findings = new List<ReviewFinding>();

        void Add(FindingSeverity severity, string category, string description, string justification, string recommendation) =>
            findings.Add(new($"CR-{findings.Count + 1:00}", severity, category, description, justification, recommendation));

        var required = DemoText.Ids(requirements.FunctionalRequirements.Concat(requirements.BusinessRules));
        var missingInArchitecture = required.Except(architecture.Components.SelectMany(component => component.RequirementIds)).ToList();
        var missingInImplementation = required.Except(implementation.Steps.SelectMany(step => step.RequirementIds)).ToList();
        var missingInQa = qa.Coverage.Where(item => !item.IsCovered).Select(item => item.RequirementId).ToList();

        if (forceChangesRequired)
        {
            Add(FindingSeverity.High, "Qualidade", "Achado simulado para exercitar a rodada de correção (AI:Demo:ForceChangesRequired).",
                "Valida que o workflow devolve o trabalho ao Developer quando a revisão pede ajustes.",
                "Nenhuma ação: o achado existe só na simulação.");
        }

        if (context.Verification is { Succeeded: false } verification)
        {
            var failed = verification.Checks.First(check => !check.Succeeded);
            Add(FindingSeverity.Critical, "Qualidade", $"O comando {failed.Name} ({failed.Command}) falhou na verificação.",
                "Código que não compila ou não passa nos testes não pode seguir para revisão humana.",
                "Corrigir o erro indicado na saída da verificação.");
        }

        if (missingInArchitecture.Count > 0)
        {
            Add(FindingSeverity.High, "Arquitetura", $"Sem componente responsável: {string.Join(", ", missingInArchitecture)}.",
                "Requisitos sem responsável tendem a ser esquecidos.", "Atribuir cada requisito a um componente.");
        }

        if (missingInImplementation.Count > 0)
        {
            Add(FindingSeverity.High, "Requisitos", $"Sem passo de implementação: {string.Join(", ", missingInImplementation)}.",
                "A proposta não atende integralmente à especificação.", "Incluir passos para os requisitos pendentes.");
        }

        var hasAuthorization = implementation.CodeSamples.Any(
            sample => sample.Code.Contains("RequireAuthorization", StringComparison.Ordinal));
        if (!hasAuthorization)
        {
            Add(FindingSeverity.Medium, "Segurança", "O endpoint proposto não exige autorização.",
                "Um endpoint aberto por omissão pode expor a operação.",
                "Confirmar se o acesso é público; caso contrário, exigir autorização.");
        }

        if (missingInQa.Count > 0)
        {
            Add(FindingSeverity.Medium, "Qualidade", $"Sem cenário de validação: {string.Join(", ", missingInQa)}.",
                "Sem critério de validação, não há como comprovar o atendimento.",
                "Definir como medir esses requisitos, por exemplo com teste de carga e inspeção de logs.");
        }

        if (requirements.Ambiguities.Count > 0)
        {
            Add(FindingSeverity.Medium, "Requisitos",
                $"Há {requirements.Ambiguities.Count} ambiguidades em aberto. Exemplo: {requirements.Ambiguities[0]}",
                "As respostas podem alterar o contrato e gerar retrabalho.",
                "Esclarecer os pontos com o solicitante antes de codificar.");
        }

        if (!implementation.CodeSamples.Any(sample => sample.Code.Contains("ILogger", StringComparison.Ordinal)))
        {
            Add(FindingSeverity.Low, "Manutenção", "Os exemplos de código não demonstram o registro de logs.",
                "A rastreabilidade consta nos requisitos não funcionais.", "Incluir logs estruturados no serviço.");
        }

        var verdict = findings.Any(finding => finding.Severity >= FindingSeverity.High) ? ReviewVerdict.ChangesRequired
            : findings.Count > 0 ? ReviewVerdict.ApprovedWithRemarks
            : ReviewVerdict.Approved;

        List<string> strengths = [];
        if (missingInArchitecture.Count == 0 && missingInImplementation.Count == 0)
        {
            strengths.Add($"Os {required.Count} requisitos funcionais e regras têm componente e passo de implementação associados.");
        }

        if (hasAuthorization)
        {
            strengths.Add("A autorização foi considerada no exemplo de endpoint.");
        }

        strengths.Add($"As {architecture.Decisions.Count} decisões de arquitetura estão justificadas.");

        return new CodeReviewResult(
            $"{DemoText.SimulatedPrefix} Revisão de {architecture.Components.Count} componentes, {implementation.Steps.Count} passos e "
            + $"{qa.Scenarios.Count} cenários: {findings.Count} achados.",
            verdict,
            strengths,
            findings,
            architecture.Risks);
    }
}
