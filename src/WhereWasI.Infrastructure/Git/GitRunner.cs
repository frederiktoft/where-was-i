using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Outcome of a git call that exited with 0 or with one of the caller's accepted exit codes.</summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="Output">Everything git wrote to standard output, decoded as UTF-8.</param>
internal sealed record GitResult(int ExitCode, string Output);

/// <summary>
/// Runs git without a shell and captures its output; the single place where the git readers start processes.
/// </summary>
/// <remarks>
/// <para>
/// Read-only use: <c>GIT_OPTIONAL_LOCKS=0</c> stops commands such as <c>git status</c> from taking
/// <c>index.lock</c> to refresh the index as a side effect, so scanning never rewrites the index or competes with
/// the user's own git and IDE. <c>GIT_TERMINAL_PROMPT=0</c> makes git fail instead of waiting for credentials.
/// </para>
/// <para>Arguments are passed as a list, so they never need quoting. Stateless and thread-safe.</para>
/// </remarks>
internal static class GitRunner
{
    /// <summary>
    /// Config overrides for every call, so output stays parseable whatever the user's config: non-ASCII paths are
    /// not quoted, no colour escape codes, and no GPG signature output mixed into <c>git log</c>.
    /// </summary>
    private static readonly string[] GlobalOptions =
        ["-c", "core.quotepath=off", "-c", "color.ui=never", "-c", "log.showSignature=false"];

    /// <summary>Runs git with <paramref name="arguments"/> and returns its exit code and standard output.</summary>
    /// <param name="repositoryPath">Passed as <c>-C</c>; null runs outside any repository.</param>
    /// <param name="arguments">The git command and its arguments, e.g. <c>status --porcelain=v2</c>.</param>
    /// <param name="cancellationToken">Cancels the call; a running git process is killed with its child processes.</param>
    /// <param name="acceptedExitCodes">Non-zero exit codes that are meaningful results rather than failures.</param>
    /// <returns>The exit code (0 or an accepted code) and the complete standard output.</returns>
    /// <exception cref="GitNotFoundException">The git executable could not be started.</exception>
    /// <exception cref="GitCommandException">git exited with a code that is neither 0 nor accepted.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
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

        // Drain both streams concurrently so git never blocks on a full pipe; they end when the process exits.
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

    /// <summary>
    /// Kills a cancelled git process and its child processes, ignoring the race where it has already exited.
    /// </summary>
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
