using System.CommandLine;

namespace WhereWasI.Cli.Commands;

internal static class CommonOptions
{
    public const string Text = "text";
    public const string Json = "json";

    public static Option<string[]> Roots() => new("--root", "-r")
    {
        Description = "Root folder to scan (repeatable). Overrides the configured root folders for this run.",
        HelpName = "path",
    };

    public static Option<string[]> Emails() => new("--email")
    {
        Description = "Additional e-mail that counts as you for this run (repeatable).",
        HelpName = "email",
    };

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
