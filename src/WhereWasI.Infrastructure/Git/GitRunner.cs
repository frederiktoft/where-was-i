using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace WhereWasI.Infrastructure.Git;

internal sealed record GitResult(int ExitCode, string Output);

/// <summary>Runs git without a shell. Read-only use: optional locks are disabled so the index is never rewritten.</summary>
internal static class GitRunner
{
    private static readonly string[] GlobalOptions =
        ["-c", "core.quotepath=off", "-c", "color.ui=never", "-c", "log.showSignature=false"];

    /// <param name="repositoryPath">Passed as <c>-C</c>; null runs outside any repository.</param>
    /// <param name="acceptedExitCodes">Non-zero exit codes that are meaningful results rather than failures.</param>
    public static async Task<GitResult> RunAsync(
        string? repositoryPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        params int[] acceptedExitCodes)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        startInfo.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var option in GlobalOptions)
        {
            startInfo.ArgumentList.Add(option);
        }

        if (repositoryPath is not null)
        {
            startInfo.ArgumentList.Add("-C");
            startInfo.ArgumentList.Add(repositoryPath);
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new GitNotFoundException(ex);
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0 && !acceptedExitCodes.Contains(process.ExitCode))
        {
            throw new GitCommandException(arguments, process.ExitCode, error);
        }

        return new GitResult(process.ExitCode, output);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
    }
}
