using System.CommandLine;
using System.Text;
using Spectre.Console;
using WhereWasI.Cli.Commands;

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
if (Console.IsOutputRedirected)
{
    AnsiConsole.Profile.Width = 1000;
}

var settingsOption = new Option<string?>("--settings")
{
    Description = @"Settings file location (default: %APPDATA%\WhereWasI\settings.json).",
    HelpName = "path",
    Recursive = true,
};

var root = new RootCommand("Where was I? Builds a timeline of your work across git repositories.")
{
    settingsOption,
    TimelineCommand.Create(settingsOption),
    StatusCommand.Create(settingsOption),
    ConfigCommand.Create(settingsOption),
};

var parseResult = root.Parse(args);
try
{
    var exitCode = await parseResult.InvokeAsync(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
    return parseResult.Errors.Count > 0 ? 2 : exitCode;
}
catch (OperationCanceledException)
{
    await Console.Error.WriteLineAsync("Cancelled.");
    return 130;
}
#pragma warning disable CA1031 // Any failure becomes a message and exit code 1.
catch (Exception ex)
#pragma warning restore CA1031
{
    await Console.Error.WriteLineAsync($"Error: {ex.Message}");
    return 1;
}
