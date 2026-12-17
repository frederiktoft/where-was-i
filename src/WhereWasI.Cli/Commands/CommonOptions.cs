using System.CommandLine;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Factories for options shared by the <c>timeline</c> and <c>status</c> commands. Each call returns a new
/// instance, because a System.CommandLine option belongs to the single command it is added to.
/// </summary>
internal static class CommonOptions
{
    /// <summary>Value of <c>--format</c> for human-readable, colored console output (the default).</summary>
    public const string Text = "text";

    /// <summary>Value of <c>--format</c> for machine-readable output: only JSON is written to stdout.</summary>
    public const string Json = "json";

    /// <summary>
    /// Creates the repeatable <c>--root</c>/<c>-r</c> option. When given, these folders replace the configured
    /// root folders for this run only; the saved settings are not changed.
    /// </summary>
    public static Option<string[]> Roots() => new("--root", "-r")
    {
        Description = "Root folder to scan (repeatable). Overrides the configured root folders for this run.",
        HelpName = "path",
    };

    /// <summary>
    /// Creates the repeatable <c>--email</c> option: extra author e-mails that count as "you" for this run,
    /// added to the configured ones.
    /// </summary>
    public static Option<string[]> Emails() => new("--email")
    {
        Description = "Additional e-mail that counts as you for this run (repeatable).",
        HelpName = "email",
    };

    /// <summary>
    /// Creates the <c>--format</c> option, restricted to <see cref="Text"/> (default) and <see cref="Json"/>.
    /// </summary>
    public static Option<string> Format()
    {
        var option = new Option<string>("--format")
        {
            Description = "Output format.",
            DefaultValueFactory = _ => Text,
        };
        option.AcceptOnlyFromAmong(Text, Json);
        return option;
    }
}
