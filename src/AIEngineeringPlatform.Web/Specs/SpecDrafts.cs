namespace AIEngineeringPlatform.Web.Specs;

/// <summary>
/// O que a pessoa está digitando na página da spec. Fica fora dos componentes das abas para não se perder
/// ao trocar de aba, e para a página saber que não pode trocar o conteúdo sozinha.
/// </summary>
public sealed class SpecDrafts
{
    public Dictionary<Guid, string> Answers { get; } = [];

    public string Question { get; set; } = "";

    public string SignatureComment { get; set; } = "";

    public string? EditText { get; set; }

    public string EditReason { get; set; } = "";

    public string CriticalityJustification { get; set; } = "";

    public string DiscardReason { get; set; } = "";

    public bool HasAny =>
        Answers.Values.Any(value => !string.IsNullOrWhiteSpace(value))
        || EditText is not null
        || new[] { Question, SignatureComment, CriticalityJustification, DiscardReason }.Any(value => !string.IsNullOrWhiteSpace(value));

    public void Clear()
    {
        Answers.Clear();
        Question = "";
        SignatureComment = "";
        EditText = null;
        EditReason = "";
        CriticalityJustification = "";
        DiscardReason = "";
    }
}
