namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    /// <summary>Caminho do arquivo SQLite. Vazio usa a pasta de dados locais do usuário.</summary>
    public string? DatabasePath { get; set; }

    /// <summary>
    /// O padrão fica fora do repositório de propósito: pastas sincronizadas (OneDrive, Dropbox)
    /// podem bloquear ou corromper o arquivo enquanto ele está em uso.
    /// </summary>
    public string ResolveDatabasePath() => string.IsNullOrWhiteSpace(DatabasePath)
        ? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AIEngineeringPlatform",
            "platform.db")
        : Path.GetFullPath(Environment.ExpandEnvironmentVariables(DatabasePath));
}
