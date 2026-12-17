using System.CommandLine;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// The <c>--since</c> and <c>--until</c> options of the commands that look at a period (<c>timeline</c>,
/// <c>sessions</c>, <c>tickets</c>), and how they resolve to a <see cref="DateRange"/>. Create one instance per
/// command, because a System.CommandLine option belongs to the single command it is added to.
/// </summary>
/// <remarks>
/// The period is half-open: <c>--since</c> is inclusive and <c>--until</c> exclusive (a day given to
/// <c>--until</c> is included by ending at the start of the next day). Without <c>--since</c> it starts at the
/// configured number of whole days ago, today included; without <c>--until</c> it ends at the start of tomorrow.
/// </remarks>
internal sealed class PeriodOptions
{
    /// <summary>Creates both options with validators, so unparseable values are command-line errors (exit code 2).</summary>
    public PeriodOptions()
    {
        Since = new Option<string>("--since")
        {
            Description = $"Start of the period ({TimeRangeParser.Help}). Default: the configured number of days, today included.",
            HelpName = "when",
        };
        Until = new Option<string>("--until")
        {
            Description = $"End of the period ({TimeRangeParser.Help}); a day is included. Default: end of today.",
            HelpName = "when",
        };
        AddTimeValidator(Since, TimeRangeParser.TryParseSince);
        AddTimeValidator(Until, TimeRangeParser.TryParseUntil);
    }

    /// <summary>Signature shared by <see cref="TimeRangeParser.TryParseSince"/> and <see cref="TimeRangeParser.TryParseUntil"/>.</summary>
    private delegate bool TimeParser(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset result);

    /// <summary>The <c>--since</c> option: inclusive start of the period.</summary>
    public Option<string> Since { get; }

    /// <summary>The <c>--until</c> option: end of the period (a day is included).</summary>
    public Option<string> Until { get; }

    /// <summary>
    /// Resolves the period from the parsed options, or the defaults. Prints an error to stderr when
    /// <c>--until</c> resolves to before <c>--since</c>; the caller then exits with 2.
    /// </summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="defaultDays">The configured number of days for the default start.</param>
    /// <param name="now">The current time.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    /// <returns>The period, or <see langword="null"/> when it is invalid.</returns>
    public DateRange? Resolve(ParseResult parseResult, int defaultDays, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var from = parseResult.GetValue(Since) is { } sinceText && TimeRangeParser.TryParseSince(sinceText, now, timeZone, out var s)
            ? s
            : TimeRangeParser.StartOfRecentDays(now, timeZone, defaultDays);
        var to = parseResult.GetValue(Until) is { } untilText && TimeRangeParser.TryParseUntil(untilText, now, timeZone, out var u)
            ? u
            : TimeRangeParser.StartOfTomorrow(now, timeZone);
        if (to < from)
        {
            Console.Error.WriteLine("--until must not be before --since.");
            return null;
        }

        return new DateRange(from, to);
    }

    /// <summary>
    /// Adds a validator that rejects values <paramref name="parser"/> cannot parse, so an invalid
    /// <c>--since</c>/<c>--until</c> is reported as a command-line error (exit code 2) before any scanning.
    /// </summary>
    /// <param name="option">The <c>--since</c> or <c>--until</c> option.</param>
    /// <param name="parser">The parser that defines which values are valid.</param>
    private static void AddTimeValidator(Option<string> option, TimeParser parser) =>
        option.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string>() is { } value && !parser(value, DateTimeOffset.Now, TimeZoneInfo.Local, out _))
            {
                result.AddError($"Invalid {option.Name} value '{value}'. Use {TimeRangeParser.Help}.");
            }
        });
}
