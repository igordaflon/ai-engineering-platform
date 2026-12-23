namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>Quem faz uma ação na spec: uma pessoa autenticada ou a própria plataforma.</summary>
/// <param name="Id">Identificador estável da pessoa (o object id do Entra ID), ou "system".</param>
/// <param name="Name">Nome para exibição e auditoria.</param>
/// <param name="Roles">Papéis da pessoa. A plataforma não tem papéis.</param>
public sealed record SpecActor(string Id, string Name, IReadOnlySet<PlatformRole> Roles)
{
    public const string SystemId = "system";

    public static SpecActor System { get; } = new(SystemId, "AI Squad", new HashSet<PlatformRole>());

    public bool IsSystem => Id == SystemId;

    public bool HasRole(PlatformRole role) => Roles.Contains(role);

    public static SpecActor Person(string id, string name, params PlatformRole[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (id == SystemId)
        {
            throw new ArgumentException($"O id \"{SystemId}\" é reservado para a plataforma.", nameof(id));
        }

        return new SpecActor(id.Trim(), name.Trim(), roles.ToHashSet());
    }
}

/// <summary>Uma regra da spec foi violada. A mensagem é adequada para ser exibida ao usuário.</summary>
public sealed class SpecificationRuleException(string message) : InvalidOperationException(message);

/// <summary>Outra pessoa alterou a spec ao mesmo tempo. Recarregue e tente de novo.</summary>
public sealed class SpecificationConcurrencyException(Exception? innerException = null)
    : Exception("A spec foi alterada por outra pessoa enquanto você trabalhava. Recarregue a página e tente de novo.", innerException);
