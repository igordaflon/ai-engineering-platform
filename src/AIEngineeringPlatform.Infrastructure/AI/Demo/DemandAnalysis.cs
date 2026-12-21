using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal enum Capability
{
    Query,
    Create,
    Update,
    Delete,
    Integration,
    Notification,
    Report,
    Authentication,
    Import,
    Processing,
}

/// <summary>
/// Leitura superficial da demanda por palavras-chave. Dá contexto à simulação, sem pretender
/// compreender o texto: essa é a parte que um modelo real substituirá.
/// </summary>
internal sealed partial class DemandAnalysis
{
    private static readonly (Capability Capability, Regex Pattern)[] CapabilityPatterns =
    [
        (Capability.Query, Keywords("consult", "buscar", "pesquis", "listar", "listagem", "visualiz", "exib", "obter")),
        (Capability.Create, Keywords("cadastr", "incluir", "inclusao", "registr", "criacao", "abertura", "solicit")),
        (Capability.Update, Keywords("atualiz", "alterar", "alteracao", "editar", "edicao")),
        (Capability.Delete, Keywords("exclu", "remover", "remocao", "apagar")),
        (Capability.Integration, Keywords("integr", "sincroniz", "webhook")),
        (Capability.Notification, Keywords("notific", "alerta", "e-?mail", "sms")),
        (Capability.Report, Keywords("relatorio", "dashboard", "export", "indicador")),
        (Capability.Authentication, Keywords("login", "autentic", "senha", "mfa")),
        (Capability.Import, Keywords("importar", "importacao", "lotes?\\b", "planilha", "csv")),
    ];

    private static readonly Regex SensitivePattern = Keywords(
        "credito", "cpf", "cnpj", "cliente", "pagamento", "cartao", "cartoes", "senha", "salario", "contas?\\b",
        "pix\\b", "boleto", "paciente", "login", "saldo", "usuario");

    private static readonly HashSet<string> IgnoredNameWords = new(StringComparer.Ordinal)
    {
        "uma", "dos", "das", "para", "por", "com", "nos", "nas", "que", "aos", "pelo", "pela", "via",
        "api", "rest", "endpoint", "servico", "tela", "pagina", "sistema", "funcionalidade", "modulo",
        "novo", "nova", "novos", "novas", "permitir", "permita",
    };

    private DemandAnalysis(
        string subject, string entityName, IReadOnlyList<Capability> capabilities, bool isUserInterface, bool handlesSensitiveData)
    {
        Subject = subject;
        EntityName = entityName;
        Capabilities = capabilities;
        IsUserInterface = isUserInterface;
        HandlesSensitiveData = handlesSensitiveData;
    }

    /// <summary>Trecho que descreve o que deve ser feito, sem o "implementar uma API para" inicial.</summary>
    public string Subject { get; }

    /// <summary>Nome em PascalCase derivado da demanda, usado nos componentes e no código.</summary>
    public string EntityName { get; }

    public IReadOnlyList<Capability> Capabilities { get; }

    public bool IsUserInterface { get; }

    public bool HandlesSensitiveData { get; }

    public static DemandAnalysis Analyze(string request)
    {
        var text = Whitespace().Replace(request, " ").Trim();
        var content = LeadingRequest().Replace(text, string.Empty, 1);
        if (content.Trim('.', ' ', '!').Length == 0)
        {
            content = text;
        }

        var subject = content.Split(". ", 2)[0].TrimEnd('.', ' ', '!');
        var searchable = Normalize(content);
        var capabilities = CapabilityPatterns
            .Where(item => item.Pattern.IsMatch(searchable))
            .Select(item => item.Capability)
            .DefaultIfEmpty(Capability.Processing)
            .ToList();

        return new DemandAnalysis(
            subject.Length <= 140 ? subject : subject[..140].TrimEnd() + "...",
            CreateEntityName(subject),
            capabilities,
            UserInterfacePattern().IsMatch(Normalize(text)),
            SensitivePattern.IsMatch(searchable));
    }

    private static string CreateEntityName(string subject)
    {
        var words = NonWord().Split(Normalize(subject))
            .Where(word => word.Length > 2 && !char.IsDigit(word[0]) && !IgnoredNameWords.Contains(word))
            .ToList();
        var nouns = words.Where(word => !CapabilityPatterns.Any(item => item.Pattern.IsMatch(word))).ToList();
        var selected = (nouns.Count > 0 ? nouns : words).Take(2).ToList();

        return selected.Count == 0
            ? "Demanda"
            : string.Concat(selected.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    private static Regex Keywords(params string[] stems) =>
        new($@"\b(?:{string.Join('|', stems)})", RegexOptions.CultureInvariant);

    /// <summary>Minúsculas e sem acentos.</summary>
    private static string Normalize(string text) => string.Concat(text
        .ToLowerInvariant()
        .Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonWord();

    [GeneratedRegex(@"\b(telas?|paginas?|frontend|front-end|interface|portal|formulario)\b")]
    private static partial Regex UserInterfacePattern();

    /// <summary>Abertura genérica do pedido: "Preciso criar uma nova API REST para a ...".</summary>
    [GeneratedRegex(
        """
        ^(?:(?:eu\s+)?(?:preciso|precisamos|quero|queremos|gostaria)\s+(?:de\s+)?)?
        (?:(?:implementar|desenvolver|criar|construir|fazer|adicionar|implemente|desenvolva|crie)\s+)?
        (?:(?:um|uma|o|a)\s+)?
        (?:(?:nova|novo)\s+)?
        (?:(?:api|endpoint|serviço|servico|funcionalidade|tela|página|pagina|módulo|modulo|sistema)(?:\s+rest)?\s+(?:para|de|que\s+permita|que)\s+)?
        (?:(?:um|uma|o|a|os|as)\s+)?
        """,
        RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex LeadingRequest();
}
