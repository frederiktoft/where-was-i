namespace WhereWasI.Application.Abstractions;

public sealed record AppSettings
{
    public IReadOnlyList<string> RootFolders { get; init; } = [];

    /// <summary>E-mails that count as "me" in addition to those in git config.</summary>
    public IReadOnlyList<string> AdditionalEmails { get; init; } = [];

    public int DiscoveryMaxDepth { get; init; } = 4;

    public IReadOnlyList<string> ExcludedFolderNames { get; init; } =
        ["node_modules", "bin", "obj", ".vs", ".idea", ".vscode", "packages", "dist", "build", "target", "out", ".venv", "venv"];

    public int DefaultDays { get; init; } = 7;

    public int MaxParallelism { get; init; } = Math.Max(2, Environment.ProcessorCount / 2);
}

public interface ISettingsStore
{
    /// <summary>Returns defaults when no settings have been saved yet.</summary>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}
