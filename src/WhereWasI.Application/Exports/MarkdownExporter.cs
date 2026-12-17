using System.Globalization;
using System.Text;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Application.Exports;

/// <summary>
/// Turns a <see cref="Timeline"/> into short Markdown for pasting into a standup or a status note. Used by the
/// command line (<c>--format markdown</c>) and the desktop app ("Copy as Markdown").
/// </summary>
/// <remarks>
/// <para>
/// A pure function: no I/O, invariant culture, <c>\n</c> line endings, the same output for the same input. The
/// output has a level-2 heading per day (in timeline order, newest first), a level-3 heading per repository (in
/// timeline order), then one bullet per event, newest first, prefixed with its local time:
/// </para>
/// <list type="bullet">
/// <item>Commits: subject, short hash, the branch unless it is <c>main</c> or <c>master</c>, and the author's name
/// when it is not one of the user's addresses (only possible when "only mine" is off).</item>
/// <item>Reflog entries in plain words: "Switched to <c>feature/x</c>", "Rebased <c>feature/x</c>", "Amended …",
/// "Reset to …", "Merged …", "Pulled …", "Cherry-picked …".</item>
/// <item>Stashes: "Stashed: " and the stash message.</item>
/// <item>Uncommitted changes: not one bullet per file, but one summary bullet per repository and day, after the
/// other bullets, with the number of distinct files and the first <see cref="MaxListedPaths"/> paths (newest
/// first).</item>
/// </list>
/// <para>
/// Hashes, branch names and paths are written as code spans; commit subjects, stash messages, author and
/// repository names are written as text with Markdown special characters backslash-escaped. Line breaks inside
/// user-provided text become spaces, so a value can never break the structure. Example:
/// </para>
/// <code>
/// ## Thursday 17 Dec 2026
///
/// ### Stuff/where-was-i
///
/// - 14:05 Fix login redirect (`a1b2c3d` on `feature/login`)
/// - 13:40 Switched to `feature/login`
/// - 11:20 Update \_config docs (`1234567`, by Jane Doe)
/// - 10:02 Stashed: WIP on main: 1234567 Update docs
/// - 4 uncommitted files: `src/a.cs`, `src/b.cs`, `README.md` and 1 more
/// </code>
/// <para>An empty timeline gives a single line: <c>_No activity in this period._</c>.</para>
/// </remarks>
public static class MarkdownExporter
{
    /// <summary>How many paths the uncommitted-changes summary lists before "and N more".</summary>
    /// <remarks>A standup reader wants to know roughly what is in progress, not every file.</remarks>
    public const int MaxListedPaths = 3;

    /// <summary>The text for a timeline without any days.</summary>
    private const string NoActivityText = "_No activity in this period._\n";

    /// <summary>Branch names that are left out of commit bullets because nearly every repository has them.</summary>
    private static readonly HashSet<string> MainBranchNames = new(StringComparer.Ordinal) { "main", "master" };

    /// <summary>Reflog wording as Markdown: names and hashes as code spans, git's text escaped.</summary>
    private static readonly ReflogFormat ReflogMarkdown = new(CodeSpan, CodeSpan, EscapeText);

    /// <summary>Writes <paramref name="timeline"/> as Markdown.</summary>
    /// <param name="timeline">The (already filtered) timeline to export.</param>
    /// <param name="identity">
    /// Who counts as the user; commits by any other address get "by Author Name". Pass the scan's identity.
    /// </param>
    /// <param name="timeZone">
    /// Time zone for the event times; pass the zone the timeline was built for, so times match the day headings.
    /// </param>
    /// <returns>The Markdown text, ending with a single <c>\n</c>.</returns>
    public static string Export(Timeline timeline, AuthorIdentity identity, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(timeZone);

        if (timeline.Days.Count == 0)
        {
            return NoActivityText;
        }

        var blocks = new List<string>();
        foreach (var day in timeline.Days)
        {
            blocks.Add("## " + day.Date.ToString("dddd d MMM yyyy", CultureInfo.InvariantCulture));
            foreach (var repository in day.Repositories)
            {
                blocks.Add("### " + EscapeText(repository.Repository.Name));
                blocks.Add(string.Join('\n', RepositoryBullets(repository, identity, timeZone)));
            }
        }

        return string.Join("\n\n", blocks) + "\n";
    }

    /// <summary>The bullets for one repository on one day: one per event, then the uncommitted-changes summary.</summary>
    /// <param name="repository">The repository's events that day, newest first.</param>
    /// <param name="identity">Who counts as the user.</param>
    /// <param name="timeZone">Time zone for the event times.</param>
    /// <returns>Bullet lines without line endings; never empty because a repository day always has an event.</returns>
    private static IEnumerable<string> RepositoryBullets(RepositoryActivity repository, AuthorIdentity identity, TimeZoneInfo timeZone)
    {
        foreach (var activity in repository.Events)
        {
            var text = activity switch
            {
                CommitEvent c => DescribeCommit(c.Commit, identity),
                ReflogEvent r => ReflogDescriber.Describe(r.Entry, ReflogMarkdown),
                StashEvent s => "Stashed: " + EscapeText(s.Stash.Message),
                _ => null,
            };
            if (text is not null)
            {
                var time = TimeZoneInfo.ConvertTime(activity.Timestamp, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
                yield return $"- {time} {text}";
            }
        }

        var changes = repository.Events.OfType<WorkingChangeEvent>().ToList();
        if (changes.Count > 0)
        {
            yield return "- " + DescribeChanges(changes);
        }
    }

    /// <summary>
    /// Describes a commit: subject, then short hash, branch (unless <c>main</c>/<c>master</c>) and author (unless
    /// the user) in one parenthesis, e.g. <c>Fix login (`a1b2c3d` on `feature/x`, by Jane Doe)</c>.
    /// </summary>
    /// <param name="commit">The commit.</param>
    /// <param name="identity">Who counts as the user.</param>
    /// <returns>The bullet text without time.</returns>
    private static string DescribeCommit(Commit commit, AuthorIdentity identity)
    {
        var details = CodeSpan(commit.ShortSha);
        if (commit.Branch is not null && !MainBranchNames.Contains(commit.Branch))
        {
            details += " on " + CodeSpan(commit.Branch);
        }

        if (!identity.Matches(commit.AuthorEmail))
        {
            details += ", by " + EscapeText(commit.AuthorName);
        }

        return $"{EscapeText(commit.Subject)} ({details})";
    }

    /// <summary>
    /// Summarizes uncommitted changes, e.g. <c>4 uncommitted files: `a.cs`, `b.cs`, `c.cs` and 1 more</c>.
    /// </summary>
    /// <param name="changes">The repository's change events that day, newest first; at least one.</param>
    /// <returns>The bullet text.</returns>
    /// <remarks>
    /// Counts distinct paths, because a file with both staged and unstaged changes has two entries. The summary
    /// carries no time: the changes may span the whole day.
    /// </remarks>
    private static string DescribeChanges(IReadOnlyList<WorkingChangeEvent> changes)
    {
        var paths = changes.Select(c => c.Entry.Path).Distinct(StringComparer.Ordinal).ToList();
        var listed = string.Join(", ", paths.Take(MaxListedPaths).Select(CodeSpan));
        var more = paths.Count > MaxListedPaths
            ? string.Create(CultureInfo.InvariantCulture, $" and {paths.Count - MaxListedPaths} more")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{paths.Count} uncommitted file{(paths.Count == 1 ? "" : "s")}: {listed}{more}");
    }

    /// <summary>
    /// Escapes user-provided text for use as Markdown inline content: backslash before every character that could
    /// start emphasis, a link, an HTML tag or entity, a table cell, strikethrough or a heading's closing sequence.
    /// </summary>
    /// <param name="text">The raw text, e.g. a commit subject.</param>
    /// <returns>The escaped text on one line.</returns>
    /// <remarks>
    /// Characters that only matter at the start of a line (<c>-</c>, <c>+</c>, <c>1.</c>) are left alone: the text
    /// always follows a bullet, time or heading marker. Parentheses are safe once <c>[</c> and <c>]</c> are escaped.
    /// </remarks>
    private static string EscapeText(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in SingleLine(text))
        {
            if (ch is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '|' or '~' or '#' or '&')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Wraps text in a code span, using a backtick fence longer than any backtick run inside it, as CommonMark
    /// requires, and padding with spaces when the text starts or ends with a backtick.
    /// </summary>
    /// <param name="text">The raw text, e.g. a path or branch name.</param>
    /// <returns>The code span on one line.</returns>
    private static string CodeSpan(string text)
    {
        text = SingleLine(text);
        var longestRun = 0;
        var run = 0;
        foreach (var ch in text)
        {
            run = ch == '`' ? run + 1 : 0;
            longestRun = Math.Max(longestRun, run);
        }

        var fence = new string('`', longestRun + 1);
        var padding = text.StartsWith('`') || text.EndsWith('`') ? " " : string.Empty;
        return fence + padding + text + padding + fence;
    }

    /// <summary>Replaces line breaks with spaces, so user-provided text cannot end a bullet or heading early.</summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The text on one line.</returns>
    private static string SingleLine(string text) => text.ReplaceLineEndings(" ");

}
