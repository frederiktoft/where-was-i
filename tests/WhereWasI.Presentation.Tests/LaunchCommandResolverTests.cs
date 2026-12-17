using WhereWasI.Presentation.Launching;

namespace WhereWasI.Presentation.Tests;

/// <summary>
/// Tests of <see cref="LaunchCommandResolver"/> over a fake environment and file system: PATH and PATHEXT
/// search, Visual Studio Code's code.cmd, batch files through cmd.exe, terminals and Explorer. Nothing is started.
/// </summary>
public sealed class LaunchCommandResolverTests
{
    /// <summary>The folder being opened in every test; contains a space, so quoting matters.</summary>
    private const string Folder = @"C:\src\my repo";

    /// <summary>Visual Studio Code's install folder in the fake file system.</summary>
    private const string VsCode = @"C:\Users\me\AppData\Local\Programs\Microsoft VS Code";

    /// <summary>
    /// The fake environment variables; PATH is set per test. Found programs carry PATHEXT's spelling of the
    /// extension (e.g. "wt.EXE"), as they do on Windows.
    /// </summary>
    private readonly Dictionary<string, string> _environment = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PATHEXT"] = ".COM;.EXE;.BAT;.CMD",
        ["SystemRoot"] = @"C:\Windows",
    };

    /// <summary>The files that "exist" in the fake file system.</summary>
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A resolver over <see cref="_environment"/> and <see cref="_files"/>.</summary>
    private LaunchCommandResolver Resolver() =>
        new(name => _environment.GetValueOrDefault(name), _files.Contains);

    /// <summary>Sets PATH to <paramref name="folders"/> and makes each of <paramref name="files"/> exist.</summary>
    private void Given(string[] folders, params string[] files)
    {
        _environment["PATH"] = string.Join(';', folders);
        _files.UnionWith(files);
    }

    [Fact]
    public void Automatic_editor_uses_the_Code_exe_next_to_bin_code_cmd()
    {
        Given([@"C:\Windows\System32", $@"{VsCode}\bin"], $@"{VsCode}\bin\code", $@"{VsCode}\bin\code.cmd", $@"{VsCode}\Code.exe");

        var command = Resolver().Editor(Folder, editorCommand: null);

        Assert.Equal(new LaunchCommand($@"{VsCode}\Code.exe", "\"C:\\src\\my repo\"", Folder), command);
    }

    [Fact]
    public void Code_cmd_without_Code_exe_runs_through_cmd_exe_with_both_paths_quoted()
    {
        Given([@"C:\tools\bin"], @"C:\tools\bin\code.cmd");

        var command = Resolver().Editor(Folder, "  ");

        Assert.Equal(@"C:\Windows\System32\cmd.exe", command.FileName);
        Assert.Equal("/d /v:off /s /c \"\"C:\\tools\\bin\\code.CMD\" \"C:\\src\\my repo\"\"", command.Arguments);
        Assert.Equal(@"C:\tools\bin", command.WorkingDirectory);
    }

    [Fact]
    public void A_batch_editor_refuses_a_folder_with_a_percent_sign()
    {
        Given([@"C:\tools"], @"C:\tools\edit.bat");

        var error = Assert.Throws<FolderLaunchException>(() => Resolver().Editor(@"C:\src\100%done", "edit"));

        Assert.Contains("%", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Automatic_editor_without_Visual_Studio_Code_reports_a_clear_error()
    {
        Given([@"C:\Windows\System32"], @"C:\Windows\System32\notepad.exe");

        var error = Assert.Throws<FolderLaunchException>(() => Resolver().Editor(Folder, null));

        Assert.Contains("Visual Studio Code was not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_configured_editor_that_is_not_found_names_the_command()
    {
        Given([@"C:\Windows\System32"]);

        var error = Assert.Throws<FolderLaunchException>(() => Resolver().Editor(Folder, "subl"));

        Assert.Contains("'subl'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_configured_editor_is_searched_over_PATH_in_order_with_PATHEXT()
    {
        Given([@"C:\first", @"C:\second"], @"C:\second\notepad++.exe", @"C:\second\notepad++.cmd", @"C:\first\notepad++.bat");

        var command = Resolver().Editor(Folder, "notepad++");

        Assert.Equal(@"C:\Windows\System32\cmd.exe", command.FileName);
        Assert.Contains(@"C:\first\notepad++.BAT", command.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void A_configured_editor_with_a_full_path_in_quotes_is_used_directly()
    {
        Given([]);
        _files.Add(@"C:\Program Files\Editor\editor.exe");

        var command = Resolver().Editor(Folder, "\"C:\\Program Files\\Editor\\editor.exe\"");

        Assert.Equal(@"C:\Program Files\Editor\editor.exe", command.FileName);
        Assert.Equal("\"C:\\src\\my repo\"", command.Arguments);
    }

    [Fact]
    public void Relative_PATH_entries_are_not_searched()
    {
        Given([".", @"bin"], @".\code.cmd", @"bin\code.cmd");

        Assert.Throws<FolderLaunchException>(() => Resolver().Editor(Folder, null));
    }

    [Fact]
    public void An_editor_that_is_not_a_program_is_refused()
    {
        Given([@"C:\tools"]);
        _environment["PATHEXT"] = ".COM;.EXE;.BAT;.CMD;.VBS";
        _files.Add(@"C:\tools\edit.vbs");

        var error = Assert.Throws<FolderLaunchException>(() => Resolver().Editor(Folder, "edit"));

        Assert.Contains("cannot be started directly", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Arguments_follow_the_C_runtime_quoting_rules()
    {
        Given([@"C:\tools"], @"C:\tools\edit.exe");

        var command = Resolver().Editor(@"C:\a ""b""\c\", "edit");

        Assert.Equal(@"""C:\a \""b\""\c\\""", command.Arguments);
    }

    [Fact]
    public void Terminal_prefers_Windows_Terminal_with_the_starting_folder()
    {
        var windowsApps = @"C:\Users\me\AppData\Local\Microsoft\WindowsApps";
        Given([@"C:\Windows\System32\WindowsPowerShell\v1.0", windowsApps], $@"{windowsApps}\wt.exe", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe");

        var command = Resolver().Terminal(Folder);

        Assert.Equal(new LaunchCommand($@"{windowsApps}\wt.EXE", "-d \"C:\\src\\my repo\"", Folder), command);
    }

    [Fact]
    public void Terminal_escapes_semicolons_so_Windows_Terminal_does_not_split_the_folder()
    {
        Given([@"C:\Windows"], @"C:\Windows\wt.exe");

        var command = Resolver().Terminal(@"C:\src\a; cmd");

        Assert.Equal("-d \"C:\\src\\a\\; cmd\"", command.Arguments);
        Assert.Equal(@"C:\src\a; cmd", command.WorkingDirectory);
    }

    [Fact]
    public void Terminal_falls_back_to_PowerShell_started_in_the_folder()
    {
        Given([@"C:\Windows\System32\WindowsPowerShell\v1.0"], @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe");

        var command = Resolver().Terminal(Folder);

        Assert.Equal(new LaunchCommand(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.EXE", string.Empty, Folder), command);
    }

    [Fact]
    public void Terminal_without_any_terminal_reports_an_error()
    {
        Given([@"C:\Windows\System32"]);

        Assert.Throws<FolderLaunchException>(() => Resolver().Terminal(Folder));
    }

    [Fact]
    public void Explorer_runs_explorer_exe_from_the_Windows_folder()
    {
        var command = Resolver().Explorer(Folder);

        Assert.Equal(new LaunchCommand(@"C:\Windows\explorer.exe", "\"C:\\src\\my repo\"", Folder), command);
    }
}
