using System.CommandLine;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Factories for options shared by the <c>timeline</c>, <c>sessions</c>, <c>tickets</c> and <c>status</c> commands.
/// Each call returns a new instance, because a System.CommandLine option belongs to the single command it is added to.
/// </summary>
internal static class CommonOptions
{
    /// <summary>Value of <c>--format</c> for human-readable, colored console output (the default).</summary>
    public const string Text = "text";

    /// <summary>Value of <c>--format</c> for machine-readable output: only JSON is written to stdout.</summary>
    public const string Json = "json";

    /// <summary>Value of <c>--format</c> for Markdown to paste into a standup or status note (<c>timeline</c> only).</summary>
    public const string Markdown = "markdown";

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

    /// <summary>Creates the <c>--repo</c> option: only repositories whose name contains the text (case-insensitive).</summary>
    public static Option<string> Repository() => new("--repo")
    {
        Description = "Only repositories whose name contains this text.",
        HelpName = "filter",
    };

    /// <summary>Creates the <c>--all-authors</c> flag: include commits by other authors.</summary>
    public static Option<bool> AllAuthors() => new("--all-authors") { Description = "Include commits by other authors." };

    /// <summary>
    /// Creates the <c>--format</c> option, restricted to <see cref="Text"/> (default), <see cref="Json"/> and any
    /// <paramref name="additional"/> formats the command supports.
    /// </summary>
    /// <param name="additional">Further accepted values, e.g. <see cref="Markdown"/>.</param>
    public static Option<string> Format(params string[] additional)
    {
        var option = new Option<string>("--format")
        {
            Description = "Output format.",
            DefaultValueFactory = _ => Text,
        };
        option.AcceptOnlyFromAmong([Text, Json, .. additional]);
        return option;
    }
}
