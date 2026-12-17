namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// Thrown when the <c>git</c> executable cannot be started, typically because git is not installed or not on
/// <c>PATH</c>.
/// </summary>
/// <remarks>Unlike <see cref="GitCommandException"/>, this affects every repository, not just the one being read.</remarks>
/// <param name="innerException">The exception raised when starting the process.</param>
public sealed class GitNotFoundException(Exception innerException)
    : Exception("The git executable was not found. Install git and make sure it is on PATH.", innerException);

/// <summary>
/// Thrown when a git command exits with a code the caller did not declare as accepted. The message contains the
/// arguments, the exit code and git's error output.
/// </summary>
/// <param name="arguments">The git arguments that failed, without the global options and <c>-C</c> path.</param>
/// <param name="exitCode">The process exit code.</param>
/// <param name="standardError">Everything git wrote to standard error.</param>
public sealed class GitCommandException(IReadOnlyList<string> arguments, int exitCode, string standardError)
    : Exception($"git {string.Join(' ', arguments)} failed with exit code {exitCode}: {standardError.Trim()}")
{
    /// <summary>The git arguments that failed, without the global options and <c>-C</c> path.</summary>
    public IReadOnlyList<string> Arguments { get; } = arguments;

    /// <summary>The process exit code, e.g. 128 when the folder is not a git repository.</summary>
    public int ExitCode { get; } = exitCode;

    /// <summary>Everything git wrote to standard error, untrimmed.</summary>
    public string StandardError { get; } = standardError;
}
