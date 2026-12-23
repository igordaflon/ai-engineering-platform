using AIEngineeringPlatform.Core.Configuration;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>Quais papéis assinam cada criticidade e quantas rodadas de quality são permitidas.</summary>
public sealed class ApprovalPolicy
{
    public const int DefaultMaxQualityRounds = 3;

    private readonly IReadOnlyDictionary<Criticality, IReadOnlyList<PlatformRole>> _requiredRoles;

    private ApprovalPolicy(IReadOnlyDictionary<Criticality, IReadOnlyList<PlatformRole>> requiredRoles, int maxQualityRounds)
    {
        _requiredRoles = requiredRoles;
        MaxQualityRounds = maxQualityRounds;
    }

    /// <summary>Baixa: Tech Lead. Média: Tech Lead e Arquitetura. Alta: Tech Lead, Arquitetura e Segurança.</summary>
    public static ApprovalPolicy Default { get; } = new(
        new Dictionary<Criticality, IReadOnlyList<PlatformRole>>
        {
            [Criticality.Low] = [PlatformRole.TechLead],
            [Criticality.Medium] = [PlatformRole.TechLead, PlatformRole.Architecture],
            [Criticality.High] = [PlatformRole.TechLead, PlatformRole.Architecture, PlatformRole.Security],
        },
        DefaultMaxQualityRounds);

    public int MaxQualityRounds { get; }

    public IReadOnlyList<PlatformRole> RequiredRoles(Criticality criticality) => _requiredRoles[criticality];

    /// <exception cref="InvalidOperationException">A configuração é inválida; a mensagem lista os problemas.</exception>
    public static ApprovalPolicy FromOptions(ApprovalOptions options)
    {
        if (Validate(options) is { Count: > 0 } errors)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        if (options.RequiredRoles.Count == 0)
        {
            return options.MaxQualityRounds == DefaultMaxQualityRounds
                ? Default
                : new ApprovalPolicy(Default._requiredRoles, options.MaxQualityRounds);
        }

        var roles = options.RequiredRoles.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<PlatformRole>)pair.Value.Distinct().Order().ToList());
        return new ApprovalPolicy(roles, options.MaxQualityRounds);
    }

    /// <returns>Os problemas da configuração, em texto para o usuário. Vazia quando ela é válida.</returns>
    public static IReadOnlyList<string> Validate(ApprovalOptions options)
    {
        var errors = new List<string>();
        if (options.MaxQualityRounds is < 1 or > 10)
        {
            errors.Add("Approval:MaxQualityRounds deve ficar entre 1 e 10.");
        }

        if (options.RequiredRoles.Count == 0)
        {
            return errors;
        }

        foreach (var criticality in Enum.GetValues<Criticality>())
        {
            if (!options.RequiredRoles.TryGetValue(criticality, out var roles) || roles.Count == 0)
            {
                errors.Add($"Approval:RequiredRoles:{criticality} precisa de pelo menos um papel.");
                continue;
            }

            // Só um Tech Lead que assinou pode iniciar o desenvolvimento.
            if (!roles.Contains(PlatformRole.TechLead))
            {
                errors.Add($"Approval:RequiredRoles:{criticality} precisa incluir {PlatformRole.TechLead}.");
            }
        }

        // Uma criticidade maior exige ao menos as assinaturas da menor. Sem isso, subir o nível poderia dispensar alguém.
        var levels = Enum.GetValues<Criticality>().Order().ToList();
        for (var index = 1; index < levels.Count; index++)
        {
            if (options.RequiredRoles.TryGetValue(levels[index - 1], out var lower)
                && options.RequiredRoles.TryGetValue(levels[index], out var higher)
                && lower.Except(higher).ToList() is { Count: > 0 } missing)
            {
                errors.Add($"Approval:RequiredRoles:{levels[index]} deve incluir os papéis de {levels[index - 1]} ({string.Join(", ", missing)}).");
            }
        }

        return errors;
    }
}
