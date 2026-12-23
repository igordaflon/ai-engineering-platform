using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Uma versão do conteúdo da spec. Nunca é alterada: cada mudança gera uma revisão nova. O hash é calculado
/// sobre o texto gravado, e é a ele que as assinaturas se referem.
/// </summary>
public sealed class SpecRevision
{
    private SpecRevision()
    {
    }

    public Guid Id { get; private set; }

    public Guid SpecificationId { get; private set; }

    /// <summary>Número da revisão, a partir de 1.</summary>
    public int Number { get; private set; }

    /// <summary>O <see cref="SpecDocument"/> em JSON, exatamente como foi assinado.</summary>
    public string Content { get; private set; } = string.Empty;

    /// <summary>SHA-256 de <see cref="Content"/> em UTF-8, em hexadecimal minúsculo.</summary>
    public string ContentHash { get; private set; } = string.Empty;

    public string AuthorId { get; private set; } = string.Empty;

    public string AuthorName { get; private set; } = string.Empty;

    /// <summary>Por que a revisão foi criada, como "Respostas incorporadas" ou o motivo da edição.</summary>
    public string Reason { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public SpecDocument Document =>
        JsonSerializer.Deserialize<SpecDocument>(Content, FeatureDeliveryJson.Options)
        ?? throw new InvalidOperationException($"A revisão {Number} não tem conteúdo.");

    /// <summary>Confere que o conteúdo gravado ainda corresponde ao hash, ou seja, que não foi alterado no banco.</summary>
    public bool HasIntegrity() => string.Equals(ComputeHash(Content), ContentHash, StringComparison.Ordinal);

    public static string ComputeHash(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    internal static SpecRevision Create(Guid specificationId, int number, SpecDocument document, SpecActor author, string reason)
    {
        var content = JsonSerializer.Serialize(document, FeatureDeliveryJson.Options);
        return new SpecRevision
        {
            Id = Guid.CreateVersion7(),
            SpecificationId = specificationId,
            Number = number,
            Content = content,
            ContentHash = ComputeHash(content),
            AuthorId = author.Id,
            AuthorName = author.Name,
            Reason = reason,
            CreatedAt = DateTimeOffset.UtcNow,
        };
    }
}
