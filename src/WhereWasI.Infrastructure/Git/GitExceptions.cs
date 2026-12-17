namespace WhereWasI.Infrastructure.Git;

public sealed class GitNotFoundException(Exception innerException)
    : Exception("The git executable was not found. Install git and make sure it is on PATH.", innerException);

public sealed class GitCommandException(IReadOnlyList<string> arguments, int exitCode, string standardError)
    : Exception($"git {string.Join(' ', arguments)} failed with exit code {exitCode}: {standardError.Trim()}")
{
    public IReadOnlyList<string> Arguments { get; } = arguments;

    public int ExitCode { get; } = exitCode;

    public string StandardError { get; } = standardError;
}
