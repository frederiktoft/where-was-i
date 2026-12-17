using System.Text;

namespace WhereWasI.Presentation.Launching;

/// <summary>
/// Decides which program to start, with which arguments, to open a folder in the editor, a terminal or
/// Explorer on Windows. Pure logic over an environment-variable reader and a file-exists check, so it can
/// be unit tested without starting anything; a front end's <see cref="IFolderLauncher"/> runs the result.
/// </summary>
/// <remarks>
/// <para>
/// Programs are found like cmd.exe finds them: each PATH folder in order, trying the extensions in
/// PATHEXT. Unlike cmd.exe the current folder is never searched, so a repository cannot plant a
/// <c>code.cmd</c> that runs instead of the real editor. Relative PATH entries are skipped for the same reason.
/// </para>
/// <para>
/// A batch file (.cmd, .bat) cannot be started without a shell. Visual Studio Code's <c>bin\code.cmd</c>
/// is replaced by the <c>Code.exe</c> it wraps (one folder up), which needs no shell. Other batch files
/// run through cmd.exe with every argument in double quotes; arguments containing <c>"</c> or <c>%</c>
/// are refused because cmd.exe would interpret them even inside quotes.
/// </para>
/// </remarks>
/// <param name="getEnvironmentVariable">Reads an environment variable (PATH, PATHEXT, SystemRoot); returns null when it is not set.</param>
/// <param name="fileExists">Tells whether a file exists at a full path.</param>
public sealed class LaunchCommandResolver(Func<string, string?> getEnvironmentVariable, Func<string, bool> fileExists)
{
    /// <summary>PATHEXT used when the variable is not set: the Windows default executable extensions.</summary>
    private const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD";

    /// <summary>Creates a resolver over the current process's environment and file system.</summary>
    public static LaunchCommandResolver ForCurrentProcess() => new(Environment.GetEnvironmentVariable, File.Exists);

    /// <summary>The command that opens <paramref name="folder"/> in the editor.</summary>
    /// <param name="folder">Full path of the folder; passed as the editor's only argument.</param>
    /// <param name="editorCommand">
    /// A program name found over the PATH (e.g. <c>code</c>, <c>notepad++</c>) or a full path to a program,
    /// optionally in quotes; null or blank means Visual Studio Code (<c>code</c>).
    /// </param>
    /// <exception cref="FolderLaunchException">The program was not found or cannot be started safely.</exception>
    /// <remarks>
    /// A batch file runs in its own folder, not in <paramref name="folder"/>: cmd.exe looks for the commands a batch
    /// file runs in the current folder before the PATH, so starting it inside a repository would let the repository
    /// plant programs (e.g. a <c>node.exe</c> that an npm-style shim calls).
    /// </remarks>
    public LaunchCommand Editor(string folder, string? editorCommand)
    {
        var automatic = string.IsNullOrWhiteSpace(editorCommand);
        var command = automatic ? "code" : editorCommand!.Trim().Trim('"');
        var program = FindProgram(command) ?? throw new FolderLaunchException(automatic
            ? "Visual Studio Code was not found on the PATH. Install it, or set an editor command in Settings."
            : $"The editor '{command}' was not found. Check the editor command in Settings.");

        var extension = Path.GetExtension(program);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || extension.Equals(".com", StringComparison.OrdinalIgnoreCase))
        {
            return new LaunchCommand(program, QuoteArgument(folder), folder);
        }

        if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            return VisualStudioCodeExecutable(program) is { } codeExe
                ? new LaunchCommand(codeExe, QuoteArgument(folder), folder)
                : new LaunchCommand(
                    Path.Combine(WindowsFolder(), "System32", "cmd.exe"),
                    $"/d /v:off /s /c \"{QuoteForCmd(program)} {QuoteForCmd(folder)}\"",
                    Path.GetDirectoryName(program) ?? folder);
        }

        throw new FolderLaunchException($"The editor '{program}' cannot be started directly. Use an .exe, .cmd or .bat file as the editor command.");
    }

    /// <summary>
    /// The command that opens a terminal in <paramref name="folder"/>: Windows Terminal (<c>wt -d</c>) when it
    /// is on the PATH, otherwise PowerShell 7 (<c>pwsh</c>) or Windows PowerShell started in the folder.
    /// </summary>
    /// <param name="folder">Full path of the folder to start in.</param>
    /// <exception cref="FolderLaunchException">None of these terminals is on the PATH.</exception>
    /// <remarks>
    /// Windows Terminal splits its command line at <c>;</c> (a new tab or pane per part), even inside quotes, so
    /// semicolons in the folder are escaped as <c>\;</c>.
    /// </remarks>
    public LaunchCommand Terminal(string folder)
    {
        if (FindProgram("wt") is { } windowsTerminal)
        {
            return new LaunchCommand(windowsTerminal, $"-d {QuoteArgument(folder.Replace(";", "\\;", StringComparison.Ordinal))}", folder);
        }

        var powerShell = FindProgram("pwsh") ?? FindProgram("powershell")
            ?? throw new FolderLaunchException("Neither Windows Terminal nor PowerShell was found on the PATH.");
        return new LaunchCommand(powerShell, string.Empty, folder);
    }

    /// <summary>The command that shows <paramref name="folder"/> in Explorer (<c>%SystemRoot%\explorer.exe</c>).</summary>
    /// <param name="folder">Full path of the folder to show.</param>
    public LaunchCommand Explorer(string folder) =>
        new(Path.Combine(WindowsFolder(), "explorer.exe"), QuoteArgument(folder), folder);

    /// <summary>
    /// Finds a program like cmd.exe does: <paramref name="command"/> as is when its extension is in PATHEXT,
    /// otherwise with each PATHEXT extension appended; in the given folder when it contains a path, otherwise
    /// in each fully qualified PATH folder in order.
    /// </summary>
    /// <returns>The full path of the first match, or null when there is none.</returns>
    private string? FindProgram(string command)
    {
        var extensions = (getEnvironmentVariable("PATHEXT") is { Length: > 0 } pathExt ? pathExt : DefaultPathExt)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string[] candidates = extensions.Contains(Path.GetExtension(command), StringComparer.OrdinalIgnoreCase)
            ? [command]
            : [.. extensions.Select(extension => command + extension)];

        if (command.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal) || command.Contains(Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
        {
            return candidates.FirstOrDefault(candidate => Path.IsPathFullyQualified(candidate) && fileExists(candidate));
        }

        var folders = (getEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"'))
            .Where(Path.IsPathFullyQualified);
        return folders
            .SelectMany(folder => candidates.Select(candidate => Path.Combine(folder, candidate)))
            .FirstOrDefault(fileExists);
    }

    /// <summary>
    /// For Visual Studio Code's <c>&lt;install&gt;\bin\code.cmd</c>, the <c>&lt;install&gt;\Code.exe</c> it wraps,
    /// when that file exists; otherwise null.
    /// </summary>
    private string? VisualStudioCodeExecutable(string batchFile)
    {
        if (!Path.GetFileName(batchFile).Equals("code.cmd", StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(batchFile) is not { } bin
            || !Path.GetFileName(bin).Equals("bin", StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(bin) is not { } install)
        {
            return null;
        }

        var executable = Path.Combine(install, "Code.exe");
        return fileExists(executable) ? executable : null;
    }

    /// <summary>The Windows folder (SystemRoot), which holds explorer.exe and System32\cmd.exe.</summary>
    private string WindowsFolder() =>
        getEnvironmentVariable("SystemRoot") ?? getEnvironmentVariable("windir") ?? @"C:\Windows";

    /// <summary>
    /// Quotes one argument by the C runtime rules most Windows programs parse their command line with:
    /// always in double quotes, embedded quotes escaped, backslashes doubled only where they precede a quote.
    /// </summary>
    private static string QuoteArgument(string argument)
    {
        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            quoted.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes).Append(c);
            backslashes = 0;
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    /// <summary>
    /// Quotes one argument for a cmd.exe command line: inside double quotes <c>&amp; | &lt; &gt; ^ ( )</c> are
    /// literal; <c>!</c> is literal because delayed expansion is turned off with <c>/v:off</c>.
    /// </summary>
    /// <exception cref="FolderLaunchException">The value contains <c>"</c> or <c>%</c>, which cannot be passed through cmd.exe safely.</exception>
    private static string QuoteForCmd(string value) =>
        value.Contains('"', StringComparison.Ordinal) || value.Contains('%', StringComparison.Ordinal)
            ? throw new FolderLaunchException($"'{value}' contains \" or %, which cannot be passed safely to a .cmd or .bat editor. Use an .exe as the editor command.")
            : $"\"{value}\"";
}
