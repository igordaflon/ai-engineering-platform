namespace AIEngineeringPlatform.Infrastructure.Projects;

/// <summary>Configuração da squad (seção "Squad").</summary>
internal sealed class SquadOptions
{
    public const string SectionName = "Squad";

    /// <summary>Pasta dos perfis de stack. Vazia usa a pasta "profiles" ao lado do executável.</summary>
    public string? ProfilesPath { get; set; }

    /// <summary>Pasta das cópias de trabalho. Vazia usa "ai-squad" na pasta temporária do sistema.</summary>
    public string? WorkspacesPath { get; set; }

    /// <summary>Tempo máximo de cada comando (build, test...).</summary>
    public int CommandTimeoutMinutes { get; set; } = 15;

    /// <summary>Autor dos commits da squad.</summary>
    public string GitAuthorName { get; set; } = "AI Squad";

    public string GitAuthorEmail { get; set; } = "ai-squad@users.noreply.local";

    public string ResolveProfilesPath() =>
        ProfilesPath is { Length: > 0 } path ? Path.GetFullPath(path) : Path.Combine(AppContext.BaseDirectory, "profiles");

    public string ResolveWorkspacesPath() =>
        WorkspacesPath is { Length: > 0 } path ? Path.GetFullPath(path) : Path.Combine(Path.GetTempPath(), "ai-squad");
}
