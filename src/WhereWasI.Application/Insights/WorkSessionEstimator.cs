using WhereWasI.Domain;

namespace WhereWasI.Application.Insights;

/// <summary>
/// A stretch of continuous work: events across all repositories where each is at most the session gap after the
/// previous one.
/// </summary>
/// <param name="Start">Timestamp of the first event in the session, with the offset git or the file system reported.</param>
/// <param name="End">Timestamp of the last event in the session; equals <paramref name="Start"/> for a single event.</param>
/// <param name="EstimatedDuration"><c>End - Start</c> plus the lead-in; see <see cref="WorkSessionEstimator"/>.</param>
/// <param name="Repositories">Repositories with events in the session, most recently active first; never empty.</param>
/// <param name="EventCount">How many counted events the session contains.</param>
public sealed record WorkSession(
    DateTimeOffset Start,
    DateTimeOffset End,
    TimeSpan EstimatedDuration,
    IReadOnlyList<RepositoryInfo> Repositories,
    int EventCount);

/// <summary>The estimated time spent in one repository on one day, for timesheets.</summary>
/// <param name="Repository">The repository.</param>
/// <param name="EstimatedDuration">
/// Sum of the sessions built from this repository's events alone, each with the lead-in.
/// </param>
/// <param name="SessionCount">How many sessions this repository's events form on their own.</param>
/// <param name="EventCount">How many counted events the repository has that day.</param>
public sealed record RepositoryWorkTime(
    RepositoryInfo Repository,
    TimeSpan EstimatedDuration,
    int SessionCount,
    int EventCount);

/// <summary>The work sessions and per-repository time estimates of one local day.</summary>
/// <param name="Date">The day, as on the <see cref="TimelineDay"/> it was computed from.</param>
/// <param name="Sessions">Sessions across all repositories, earliest first; never empty.</param>
/// <param name="EstimatedDuration">Sum of the estimated durations of <paramref name="Sessions"/>.</param>
/// <param name="Repositories">
/// Time per repository, largest first. Each is computed from that repository's events alone, so they can add up to
/// more than <paramref name="EstimatedDuration"/> when work in several repositories interleaves.
/// </param>
public sealed record WorkDay(
    DateOnly Date,
    IReadOnlyList<WorkSession> Sessions,
    TimeSpan EstimatedDuration,
    IReadOnlyList<RepositoryWorkTime> Repositories);

/// <summary>
/// Estimates time spent per day and per repository from a timeline, by grouping events that are close together
/// into work sessions.
/// </summary>
/// <remarks>
/// <para>
/// A pure function of its inputs, like <see cref="Timelines.TimelineBuilder"/>, so front ends compute it again
/// whenever filters change.
/// </para>
/// <para>
/// Only the user's own activity counts: commits by authors outside the <see cref="AuthorIdentity"/> are skipped
/// (the timeline contains them when "only mine" is off), and so are uncommitted changes whose timestamp is
/// approximate. Reflog and stash events always count, because both are local to the user's machine.
/// </para>
/// <para>
/// An event marks the end of some work: a commit is made after writing the change, a file is saved after editing
/// it. So a session's estimated duration is its last minus its first event plus a lead-in for the work before the
/// first event, and a session with one event still counts as the lead-in.
/// </para>
/// <para>
/// Sessions are computed per <see cref="TimelineDay"/>, so a session that runs past midnight is split into two.
/// </para>
/// </remarks>
public static class WorkSessionEstimator
{
    /// <summary>The lead-in used when none is given: time assumed to precede the first event of a session.</summary>
    public static readonly TimeSpan DefaultLeadIn = TimeSpan.FromMinutes(15);

    /// <summary>Groups the counted events of each timeline day into sessions and estimates the time spent.</summary>
    /// <param name="timeline">The timeline to analyse, as built by <see cref="Timelines.TimelineBuilder"/>.</param>
    /// <param name="identity">Who counts as the user; commits by anyone else are skipped.</param>
    /// <param name="maxGap">
    /// Longest pause between two consecutive events of one session (inclusive), normally
    /// <see cref="Abstractions.AppSettings.SessionGapMinutes"/>.
    /// </param>
    /// <param name="leadIn">Time added to every session for the work before its first event; null for <see cref="DefaultLeadIn"/>.</param>
    /// <returns>
    /// One entry per timeline day that has counted events, in the timeline's order (newest first). Days whose events
    /// are all skipped are left out.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxGap"/> or <paramref name="leadIn"/> is negative.</exception>
    public static IReadOnlyList<WorkDay> Estimate(Timeline timeline, AuthorIdentity identity, TimeSpan maxGap, TimeSpan? leadIn = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxGap, TimeSpan.Zero);
        var lead = leadIn ?? DefaultLeadIn;
        ArgumentOutOfRangeException.ThrowIfLessThan(lead, TimeSpan.Zero, nameof(leadIn));

        var days = new List<WorkDay>();
        foreach (var day in timeline.Days)
        {
            var events = day.Repositories
                .SelectMany(r => r.Events)
                .Where(e => Counts(e, identity))
                .OrderBy(e => e.Timestamp)
                .ToList();
            if (events.Count == 0)
            {
                continue;
            }

            var sessions = Split(events, maxGap).Select(s => ToSession(s, lead)).ToList();
            var repositories = events
                .GroupBy(e => e.Repository)
                .Select(repo => ToRepositoryTime(repo.Key, Split(repo.ToList(), maxGap), lead))
                .OrderByDescending(r => r.EstimatedDuration)
                .ThenBy(r => r.Repository.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            days.Add(new WorkDay(
                day.Date,
                sessions,
                Sum(sessions.Select(s => s.EstimatedDuration)),
                repositories));
        }

        return days;
    }

    /// <summary>Whether an event counts as the user's own activity with a reliable time.</summary>
    /// <param name="activity">The event to test.</param>
    /// <param name="identity">Who counts as the user.</param>
    /// <returns>
    /// <see langword="false"/> for commits by other authors and for uncommitted changes with an approximate time;
    /// otherwise <see langword="true"/>.
    /// </returns>
    private static bool Counts(ActivityEvent activity, AuthorIdentity identity) => activity switch
    {
        CommitEvent c => identity.Matches(c.Commit.AuthorEmail),
        WorkingChangeEvent w => !w.TimestampIsApproximate,
        _ => true,
    };

    /// <summary>Splits events into runs where each event is at most <paramref name="maxGap"/> after the previous one.</summary>
    /// <param name="events">Events ordered by timestamp, oldest first; not empty.</param>
    /// <param name="maxGap">Longest pause inside a run (inclusive).</param>
    /// <returns>The runs, oldest first, each ordered oldest first and never empty.</returns>
    private static List<List<ActivityEvent>> Split(List<ActivityEvent> events, TimeSpan maxGap)
    {
        var runs = new List<List<ActivityEvent>> { new() { events[0] } };
        for (var i = 1; i < events.Count; i++)
        {
            if (events[i].Timestamp - events[i - 1].Timestamp > maxGap)
            {
                runs.Add([]);
            }

            runs[^1].Add(events[i]);
        }

        return runs;
    }

    /// <summary>Turns a run of events into a session with its estimated duration and repositories.</summary>
    /// <param name="run">The session's events, oldest first; not empty.</param>
    /// <param name="leadIn">Time added for the work before the first event.</param>
    /// <returns>The session.</returns>
    private static WorkSession ToSession(List<ActivityEvent> run, TimeSpan leadIn)
    {
        var start = run[0].Timestamp;
        var end = run[^1].Timestamp;
        var repositories = run
            .GroupBy(e => e.Repository)
            .OrderByDescending(g => g.Max(e => e.Timestamp))
            .Select(g => g.Key)
            .ToList();

        return new WorkSession(start, end, end - start + leadIn, repositories, run.Count);
    }

    /// <summary>Sums the sessions one repository's events form on their own.</summary>
    /// <param name="repository">The repository.</param>
    /// <param name="runs">Sessions built from this repository's events alone.</param>
    /// <param name="leadIn">Time added to every session.</param>
    /// <returns>The repository's time for the day.</returns>
    private static RepositoryWorkTime ToRepositoryTime(RepositoryInfo repository, List<List<ActivityEvent>> runs, TimeSpan leadIn) =>
        new(
            repository,
            Sum(runs.Select(r => r[^1].Timestamp - r[0].Timestamp + leadIn)),
            runs.Count,
            runs.Sum(r => r.Count));

    /// <summary>Adds up durations; <see cref="Enumerable.Sum(IEnumerable{int})"/> has no <see cref="TimeSpan"/> overload.</summary>
    /// <param name="durations">The durations to add.</param>
    /// <returns>Their total, or zero when there are none.</returns>
    private static TimeSpan Sum(IEnumerable<TimeSpan> durations) =>
        durations.Aggregate(TimeSpan.Zero, (total, d) => total + d);
}
