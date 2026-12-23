namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>Pergunta sobre a spec que só uma pessoa pode responder.</summary>
public sealed class ClarificationQuestion
{
    private ClarificationQuestion()
    {
    }

    public Guid Id { get; private set; }

    public Guid SpecificationId { get; private set; }

    /// <summary>Revisão sobre a qual a pergunta foi feita.</summary>
    public int RevisionNumber { get; private set; }

    public QuestionOrigin Origin { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public string? Answer { get; private set; }

    public string? AnsweredById { get; private set; }

    public string? AnsweredByName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public bool IsOpen => Answer is null;

    internal static ClarificationQuestion Create(Guid specificationId, int revisionNumber, QuestionOrigin origin, string text) => new()
    {
        Id = Guid.CreateVersion7(),
        SpecificationId = specificationId,
        RevisionNumber = revisionNumber,
        Origin = origin,
        Text = text.Trim(),
        CreatedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>Registra ou substitui a resposta. Só vale até as respostas serem enviadas ao agente.</summary>
    internal void RecordAnswer(string answer, SpecActor actor)
    {
        Answer = answer.Trim();
        AnsweredById = actor.Id;
        AnsweredByName = actor.Name;
        AnsweredAt = DateTimeOffset.UtcNow;
    }
}
