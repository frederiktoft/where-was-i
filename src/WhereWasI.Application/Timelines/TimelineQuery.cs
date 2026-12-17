using WhereWasI.Domain;

namespace WhereWasI.Application.Timelines;

/// <summary>Filters for building a timeline from a scan; all of them can change without rescanning.</summary>
/// <param name="OnlyMine">Only commits whose author e-mail matches the identity. Uncommitted changes, stashes and reflog entries are always "mine".</param>
/// <param name="Kinds">Event kinds to include; null means all.</param>
/// <param name="RepositoryFilter">Case-insensitive substring of the repository name; null means all.</param>
/// <param name="SearchText">
/// Case-insensitive substring of commit subject, file path, branch, stash message or reflog message, or a commit or
/// reflog SHA prefix; null means all.
/// </param>
public sealed record TimelineQuery(
    bool OnlyMine = true,
    IReadOnlySet<ActivityKind>? Kinds = null,
    string? RepositoryFilter = null,
    string? SearchText = null);
