using System.Text.Json.Serialization;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Commands;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>Root of the <c>wherewasi timeline --format json</c> output.</summary>
/// <param name="GeneratedAt">When the scan ran; local time with UTC offset.</param>
/// <param name="Range">The period covered by the timeline.</param>
/// <param name="Identity">The e-mail addresses that count as "you".</param>
/// <param name="OnlyMine">
/// True when only commits authored by one of <see cref="IdentityDto.Emails"/> are listed; false with
/// <c>--all-authors</c>. Uncommitted changes, stashes and reflog entries are always listed.
/// </param>
/// <param name="Filters">The filters applied (<c>--kind</c>, <c>--repo</c>, <c>--search</c>, <c>--ticket</c>); omitted when none.</param>
/// <param name="Days">Local days with activity, newest first. Days without activity are omitted.</param>
/// <param name="Errors">Repositories that could not be scanned; their activity is missing from <paramref name="Days"/>.</param>
internal sealed record TimelineDocument(
    DateTimeOffset GeneratedAt,
    RangeDto Range,
    IdentityDto Identity,
    bool OnlyMine,
    FiltersDto? Filters,
    IReadOnlyList<DayDto> Days,
    IReadOnlyList<ScanErrorDto> Errors);

/// <summary>A half-open period; local times with UTC offset.</summary>
/// <param name="From">Inclusive start.</param>
/// <param name="To">
/// Exclusive end. Without <c>--until</c> this is the start of tomorrow, so all of today is included.
/// </param>
internal sealed record RangeDto(DateTimeOffset From, DateTimeOffset To);

/// <summary>Who "you" are for this run.</summary>
/// <param name="Emails">
/// Author e-mails that count as you, sorted: <c>git config user.email</c> (global and per repository) plus
/// configured and <c>--email</c> addresses. Compared case-insensitively.
/// </param>
internal sealed record IdentityDto(IReadOnlyList<string> Emails);

/// <summary>Filters that narrowed the timeline; each is omitted when not used.</summary>
/// <param name="Kinds">Event kinds included (<c>commit</c>, <c>change</c>, <c>stash</c>, <c>reflog</c>), sorted.</param>
/// <param name="Repository">Only repositories whose name contains this text (case-insensitive).</param>
/// <param name="Search">
/// Only events whose commit subject, file path, branch, stash message or reflog message contains this text
/// (case-insensitive), or commits and reflog entries whose hash starts with it.
/// </param>
/// <param name="Ticket">
/// Only events that mention this ticket ID, in upper case (matched case-insensitively): in a commit's subject or
/// branch, a stash's message or branch, a reflog message, or the current branch for uncommitted changes.
/// </param>
internal sealed record FiltersDto(IReadOnlyList<string>? Kinds, string? Repository, string? Search, string? Ticket);

/// <summary>All activity on one local calendar day.</summary>
/// <param name="Date">The day, <c>yyyy-MM-dd</c>.</param>
/// <param name="DayOfWeek">English day name, e.g. <c>Monday</c>.</param>
/// <param name="Repositories">Repositories with activity that day, most recently active first.</param>
internal sealed record DayDto(DateOnly Date, string DayOfWeek, IReadOnlyList<RepositoryEventsDto> Repositories);

/// <summary>The activity in one repository on one day.</summary>
/// <param name="Name">Display name: path relative to the root folder it was found under, forward slashes.</param>
/// <param name="Path">Full path of the repository's working tree.</param>
/// <param name="Events">The events, newest first.</param>
internal sealed record RepositoryEventsDto(string Name, string Path, IReadOnlyList<EventDto> Events);

/// <summary>
/// One timeline event. The <c>type</c> property says which kind: <c>commit</c> (<see cref="CommitEventDto"/>),
/// <c>change</c> (<see cref="ChangeEventDto"/>), <c>stash</c> (<see cref="StashEventDto"/>) or <c>reflog</c>
/// (<see cref="ReflogEventDto"/>).
/// </summary>
/// <param name="Timestamp">When it happened; local time with UTC offset. Written first after <c>type</c>.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CommitEventDto), "commit")]
[JsonDerivedType(typeof(ChangeEventDto), "change")]
[JsonDerivedType(typeof(StashEventDto), "stash")]
[JsonDerivedType(typeof(ReflogEventDto), "reflog")]
internal abstract record EventDto([property: JsonPropertyOrder(-1)] DateTimeOffset Timestamp);

/// <summary>A commit (<c>type</c> = <c>commit</c>).</summary>
/// <param name="Timestamp">Author date, so rebased or amended work stays where it was written; local time with UTC offset.</param>
/// <param name="Sha">Full commit hash.</param>
/// <param name="ShortSha">Abbreviated commit hash.</param>
/// <param name="Subject">First line of the commit message.</param>
/// <param name="AuthorName">Author name.</param>
/// <param name="AuthorEmail">Author e-mail.</param>
/// <param name="Branch">Local branch the commit was reached from, e.g. <c>main</c>; omitted when unknown.</param>
/// <param name="Pushed">
/// False when the commit is not on any remote yet (as of the last fetch), and always false when the repository
/// has no remote.
/// </param>
/// <param name="LinesAdded">Total lines added across <paramref name="Files"/> (binary files count as 0).</param>
/// <param name="LinesDeleted">Total lines deleted across <paramref name="Files"/> (binary files count as 0).</param>
/// <param name="Files">The files the commit touched.</param>
internal sealed record CommitEventDto(
    DateTimeOffset Timestamp,
    string Sha,
    string ShortSha,
    string Subject,
    string AuthorName,
    string AuthorEmail,
    string? Branch,
    bool Pushed,
    int LinesAdded,
    int LinesDeleted,
    IReadOnlyList<FileDto> Files) : EventDto(Timestamp);

/// <summary>A file touched by a commit.</summary>
/// <param name="Path">Repository-relative path, forward slashes.</param>
/// <param name="Kind">
/// Change as a camelCase string: <c>added</c>, <c>modified</c>, <c>deleted</c>, <c>renamed</c>, <c>copied</c>,
/// <c>typeChanged</c>, <c>unmerged</c> or <c>untracked</c>.
/// </param>
/// <param name="OldPath">Previous path for renames and copies; omitted otherwise.</param>
/// <param name="LinesAdded">Lines added; omitted for binary files.</param>
/// <param name="LinesDeleted">Lines deleted; omitted for binary files.</param>
internal sealed record FileDto(string Path, FileChangeKind Kind, string? OldPath, int? LinesAdded, int? LinesDeleted);

/// <summary>
/// An uncommitted change in the working tree (<c>type</c> = <c>change</c>). A file with both staged and unstaged
/// changes appears twice, once per area.
/// </summary>
/// <param name="Timestamp">File modification time; local time with UTC offset.</param>
/// <param name="TimestampIsApproximate">
/// True for deleted files (time of the nearest existing parent folder) and when the scan time had to be used.
/// </param>
/// <param name="Area">Where the change is: <c>staged</c>, <c>unstaged</c>, <c>untracked</c> or <c>conflicted</c>.</param>
/// <param name="Kind">Change as a camelCase string; same values as <see cref="FileDto.Kind"/>.</param>
/// <param name="Path">Repository-relative path, forward slashes.</param>
/// <param name="OldPath">Previous path for renames and copies; omitted otherwise.</param>
internal sealed record ChangeEventDto(
    DateTimeOffset Timestamp,
    bool TimestampIsApproximate,
    WorkingTreeArea Area,
    FileChangeKind Kind,
    string Path,
    string? OldPath) : EventDto(Timestamp);

/// <summary>A stash entry (<c>type</c> = <c>stash</c>).</summary>
/// <param name="Timestamp">When the stash was created; local time with UTC offset.</param>
/// <param name="Ref">Stash reference, e.g. <c>stash@{0}</c>, usable with <c>git stash show</c>.</param>
/// <param name="Message">Stash message as git shows it, e.g. "WIP on main: abc1234 subject".</param>
/// <param name="Branch">Branch the stash was made on; omitted when unknown.</param>
internal sealed record StashEventDto(DateTimeOffset Timestamp, string Ref, string Message, string? Branch) : EventDto(Timestamp);

/// <summary>
/// Something you did locally that moved HEAD, from the repository's reflog (<c>type</c> = <c>reflog</c>). Always
/// yours, because the reflog is local. Plain commits are not listed (they are <c>commit</c> events), a rebase appears
/// once, and an amend, cherry-pick or merge commit that is already listed as a <c>commit</c> event is left out.
/// </summary>
/// <param name="Timestamp">When the action happened; local time with UTC offset.</param>
/// <param name="Action">
/// What happened, as a camelCase string: <c>checkout</c> (branch switch or detached checkout), <c>reset</c>,
/// <c>rebase</c>, <c>amend</c>, <c>merge</c>, <c>pull</c> or <c>cherryPick</c>.
/// </param>
/// <param name="Sha">Full hash of the commit HEAD pointed to after the action.</param>
/// <param name="ShortSha">Abbreviated <paramref name="Sha"/>.</param>
/// <param name="Message">The reflog message as git wrote it, e.g. <c>checkout: moving from main to feature/x</c>.</param>
internal sealed record ReflogEventDto(DateTimeOffset Timestamp, ReflogAction Action, string Sha, string ShortSha, string Message) : EventDto(Timestamp);

/// <summary>A repository that could not be scanned.</summary>
/// <param name="Repository">Display name of the repository.</param>
/// <param name="Path">Full path of the repository's working tree.</param>
/// <param name="Error">Why the scan failed.</param>
internal sealed record ScanErrorDto(string Repository, string Path, string Error);

/// <summary>Maps a <see cref="Timeline"/> to the <c>timeline</c> JSON document.</summary>
/// <remarks>
/// The JSON uses these CLI-owned DTOs instead of serializing Domain types directly, so the output is a stable,
/// documented contract for scripts and LLM tooling that does not change when the Domain model is refactored.
/// Unlike the text output, every uncommitted change is listed.
/// </remarks>
internal static class TimelineJson
{
    /// <summary>Builds the <c>timeline</c> JSON document; all timestamps are converted to <paramref name="timeZone"/>.</summary>
    /// <param name="timeline">The filtered timeline to write.</param>
    /// <param name="scan">The scan the timeline was built from; supplies generation time, identity and scan errors.</param>
    /// <param name="query">The filters used to build <paramref name="timeline"/>, echoed in the document.</param>
    /// <param name="ticket">The <c>--ticket</c> filter applied after building, echoed in the document; null when none.</param>
    /// <param name="timeZone">Time zone for all timestamps in the document (the local zone).</param>
    /// <exception cref="InvalidOperationException">An event type without a DTO mapping (a programming error).</exception>
    public static TimelineDocument Map(Timeline timeline, ScanResult scan, TimelineQuery query, string? ticket, TimeZoneInfo timeZone)
    {
        DateTimeOffset Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, timeZone);

        EventDto MapEvent(ActivityEvent activity) => activity switch
        {
            CommitEvent c => new CommitEventDto(
                Local(c.Timestamp),
                c.Commit.Sha,
                c.Commit.ShortSha,
                c.Commit.Subject,
                c.Commit.AuthorName,
                c.Commit.AuthorEmail,
                c.Commit.Branch,
                c.IsPushed,
                c.Commit.Files.Sum(f => f.LinesAdded ?? 0),
                c.Commit.Files.Sum(f => f.LinesDeleted ?? 0),
                [.. c.Commit.Files.Select(f => new FileDto(f.Path, f.Kind, f.OldPath, f.LinesAdded, f.LinesDeleted))]),
            WorkingChangeEvent w => new ChangeEventDto(
                Local(w.Timestamp), w.TimestampIsApproximate, w.Entry.Area, w.Entry.Kind, w.Entry.Path, w.Entry.OldPath),
            StashEvent s => new StashEventDto(
                Local(s.Timestamp), $"stash@{{{s.Stash.Index}}}", s.Stash.Message, s.Stash.Branch),
            ReflogEvent r => new ReflogEventDto(
                Local(r.Timestamp), r.Entry.Action, r.Entry.Sha, r.Entry.ShortSha, r.Entry.Message),
            _ => throw new InvalidOperationException($"Unknown event type {activity.GetType().Name}."),
        };

        var hasFilters = query.Kinds is not null || query.RepositoryFilter is not null || query.SearchText is not null || ticket is not null;
        return new TimelineDocument(
            Local(scan.ScannedAt),
            new RangeDto(Local(timeline.Range.From), Local(timeline.Range.To)),
            new IdentityDto([.. scan.Identity.Emails.Order(StringComparer.OrdinalIgnoreCase)]),
            query.OnlyMine,
            hasFilters
                ? new FiltersDto(
                    query.Kinds?.Select(k => TimelineCommand.KindNames.First(n => n.Value == k).Key).Order().ToArray(),
                    query.RepositoryFilter,
                    query.SearchText,
                    ticket)
                : null,
            [.. timeline.Days.Select(day => new DayDto(
                day.Date,
                day.Date.DayOfWeek.ToString(),
                [.. day.Repositories.Select(r => new RepositoryEventsDto(
                    r.Repository.Name, r.Repository.Path, [.. r.Events.Select(MapEvent)]))]))],
            [.. scan.Snapshots
                .Where(s => s.Error is not null)
                .Select(s => new ScanErrorDto(s.Repository.Name, s.Repository.Path, s.Error!))]);
    }
}
