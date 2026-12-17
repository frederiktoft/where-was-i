using System.Text.Json.Serialization;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Commands;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

internal sealed record TimelineDocument(
    DateTimeOffset GeneratedAt,
    RangeDto Range,
    IdentityDto Identity,
    bool OnlyMine,
    FiltersDto? Filters,
    IReadOnlyList<DayDto> Days,
    IReadOnlyList<ScanErrorDto> Errors);

internal sealed record RangeDto(DateTimeOffset From, DateTimeOffset To);

internal sealed record IdentityDto(IReadOnlyList<string> Emails);

internal sealed record FiltersDto(IReadOnlyList<string>? Kinds, string? Repository, string? Search);

internal sealed record DayDto(DateOnly Date, string DayOfWeek, IReadOnlyList<RepositoryEventsDto> Repositories);

internal sealed record RepositoryEventsDto(string Name, string Path, IReadOnlyList<EventDto> Events);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CommitEventDto), "commit")]
[JsonDerivedType(typeof(ChangeEventDto), "change")]
[JsonDerivedType(typeof(StashEventDto), "stash")]
internal abstract record EventDto([property: JsonPropertyOrder(-1)] DateTimeOffset Timestamp);

/// <param name="Pushed">False when the commit is not on any remote yet.</param>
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

internal sealed record FileDto(string Path, FileChangeKind Kind, string? OldPath, int? LinesAdded, int? LinesDeleted);

/// <param name="TimestampIsApproximate">True for deleted files (time of the nearest existing parent folder) and when the scan time had to be used.</param>
internal sealed record ChangeEventDto(
    DateTimeOffset Timestamp,
    bool TimestampIsApproximate,
    WorkingTreeArea Area,
    FileChangeKind Kind,
    string Path,
    string? OldPath) : EventDto(Timestamp);

internal sealed record StashEventDto(DateTimeOffset Timestamp, string Ref, string Message, string? Branch) : EventDto(Timestamp);

internal sealed record ScanErrorDto(string Repository, string Path, string Error);

internal static class TimelineJson
{
    public static TimelineDocument Map(Timeline timeline, ScanResult scan, TimelineQuery query, TimeZoneInfo timeZone)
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
            _ => throw new InvalidOperationException($"Unknown event type {activity.GetType().Name}."),
        };

        var hasFilters = query.Kinds is not null || query.RepositoryFilter is not null || query.SearchText is not null;
        return new TimelineDocument(
            Local(scan.ScannedAt),
            new RangeDto(Local(timeline.Range.From), Local(timeline.Range.To)),
            new IdentityDto([.. scan.Identity.Emails.Order(StringComparer.OrdinalIgnoreCase)]),
            query.OnlyMine,
            hasFilters
                ? new FiltersDto(query.Kinds?.Select(k => TimelineCommand.KindNames.First(n => n.Value == k).Key).Order().ToArray(), query.RepositoryFilter, query.SearchText)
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
