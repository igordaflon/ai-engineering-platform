using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal static class DemoRequirements
{
    public static RequirementsResult Create(FeatureDeliveryContext context)
    {
        var demand = DemandAnalysis.Analyze(context.OriginalRequest);

        var functional = demand.Capabilities.SelectMany(FunctionalFor)
            .Concat((context.AcceptanceCriteria ?? []).Select(criterion => $"Atender ao critério de aceite do card: {criterion}"))
            .Append("Retornar mensagens de erro claras quando a solicitação for inválida.");

        var rules = demand.Capabilities.Select(RuleFor).ToList();
        List<string> nonFunctional =
        [
            "Responder em até 2 segundos no percentil 95 (valor a confirmar).",
            "Registrar logs estruturados com identificador de correlação.",
        ];
        List<string> risks = ["Regras de negócio não detalhadas na demanda podem gerar retrabalho."];

        if (demand.HandlesSensitiveData)
        {
            rules.Add("Somente usuários autorizados podem acessar os dados envolvidos.");
            nonFunctional.Add("Proteger dados sensíveis em trânsito e não expô-los em logs (LGPD).");
            risks.Add("Exposição indevida de dados sensíveis.");
        }

        if (demand.IsUserInterface)
        {
            nonFunctional.Add("Oferecer interface acessível e responsiva.");
        }

        return new RequirementsResult(
            $"{DemoText.SimulatedPrefix} Especificação para: {demand.Subject}.",
            $"A demanda indica a necessidade de oferecer \"{demand.Subject}\" de forma confiável e rastreável.",
            DemoText.Number("RF", functional),
            DemoText.Number("RNF", nonFunctional),
            DemoText.Number("RN", rules),
            ["Seguir os padrões de autenticação e publicação já adotados pela organização."],
            [
                "Os dados necessários já existem em um sistema de origem acessível.",
                "O volume inicial é compatível com uma única instância da aplicação.",
            ],
            [.. demand.Capabilities.Select(AmbiguityFor), "Qual é o volume esperado de uso e o tempo de resposta aceitável?"],
            risks);
    }

    internal static string[] FunctionalFor(Capability capability) => capability switch
    {
        Capability.Query => ["Permitir a consulta a partir de um identificador informado.", "Informar quando nenhum registro for encontrado."],
        Capability.Create => ["Permitir o registro de novos dados com validação dos campos obrigatórios.", "Retornar o identificador do registro criado."],
        Capability.Update => ["Permitir a alteração de um registro existente, preservando o histórico da mudança."],
        Capability.Delete => ["Permitir a exclusão de um registro existente."],
        Capability.Integration => ["Trocar dados com o sistema externo envolvido, tratando indisponibilidade."],
        Capability.Notification => ["Notificar os destinatários quando o evento de negócio ocorrer."],
        Capability.Report => ["Gerar a visão consolidada dos dados com filtro por período."],
        Capability.Authentication => ["Autenticar o usuário e encerrar a sessão de forma segura."],
        Capability.Import => ["Importar os registros em lote e informar o resultado de cada item."],
        _ => ["Executar a operação descrita na demanda e retornar o resultado ao solicitante."],
    };

    internal static string RuleFor(Capability capability) => capability switch
    {
        Capability.Query => "A consulta deve refletir a informação vigente no momento da solicitação.",
        Capability.Create => "Não deve haver registros duplicados para a mesma chave de negócio.",
        Capability.Update => "Registros encerrados não podem ser alterados.",
        Capability.Delete => "Registros com vínculos ativos não podem ser excluídos.",
        Capability.Integration => "O mesmo evento recebido mais de uma vez deve ser processado uma única vez.",
        Capability.Notification => "Cada evento deve gerar no máximo uma notificação por destinatário.",
        Capability.Report => "Os totais devem corresponder à soma dos registros detalhados.",
        Capability.Authentication => "O acesso deve ser bloqueado temporariamente após tentativas inválidas consecutivas.",
        Capability.Import => "Um item inválido não deve impedir a importação dos demais.",
        _ => "A operação só pode ser concluída com todos os dados obrigatórios informados.",
    };

    internal static string AmbiguityFor(Capability capability) => capability switch
    {
        Capability.Query => "Quais filtros e campos devem estar disponíveis na consulta?",
        Capability.Create => "Quais campos são obrigatórios e qual é a chave que identifica duplicidade?",
        Capability.Update => "Quais campos podem ser alterados e por quem?",
        Capability.Delete => "A exclusão deve ser física ou lógica?",
        Capability.Integration => "Qual sistema é a fonte oficial da informação em caso de divergência?",
        Capability.Notification => "Quais canais de notificação devem ser atendidos?",
        Capability.Report => "Quais formatos de saída são esperados?",
        Capability.Authentication => "Existe um provedor de identidade corporativo a ser utilizado?",
        Capability.Import => "Qual é o formato e o tamanho máximo do arquivo?",
        _ => "Quais são as entradas e as saídas esperadas da operação?",
    };
}
