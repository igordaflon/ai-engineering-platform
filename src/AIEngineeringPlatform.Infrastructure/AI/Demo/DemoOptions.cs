namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal sealed class DemoOptions
{
    public const string SectionName = "AI:Demo";

    /// <summary>Pausa artificial por resposta, apenas para tornar o progresso visível na CLI.</summary>
    public int ResponseDelayMilliseconds { get; set; }

    /// <summary>Id de um agente que deve falhar, para validar manualmente o tratamento de erros.</summary>
    public string? FailAgent { get; set; }

    /// <summary>
    /// Faz a primeira revisão pedir ajustes, para validar e demonstrar a rodada de correção.
    /// A revisão final segue as regras normais.
    /// </summary>
    public bool ForceChangesRequired { get; set; }
}
