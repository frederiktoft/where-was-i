using System.Diagnostics;
using System.Globalization;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>
/// A new, empty folder under <c>%TEMP%\wwi-tests</c> for one test class instance. Disposing deletes it with all its
/// contents, so tests never share files or leave any behind.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    /// <summary>Creates the folder with a unique (GUID) name.</summary>
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wwi-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>Full path of the folder.</summary>
    public string Path { get; }

    /// <summary>Returns the path of <paramref name="parts"/> below the folder, without creating anything.</summary>
    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    /// <summary>Creates the folder <paramref name="parts"/> (and any missing parents) below the folder.</summary>
    /// <returns>The full path of the created folder.</returns>
    public string CreateFolder(params string[] parts) => Directory.CreateDirectory(Combine(parts)).FullName;

    /// <summary>Deletes the folder, clearing read-only attributes first; does nothing if it is already gone.</summary>
    public void Dispose()
    {
        if (!Directory.Exists(Path))
        {
            return;
        }

        // git object files are read-only on Windows.
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Path, recursive: true);
    }
}

/// <summary>Creates repositories with git isolated from the developer's own configuration.</summary>
/// <remarks>
/// Every git call made through this class ignores the system config, uses <c>isolated.gitconfig</c> in the parent
/// folder (normally absent) as its global config, and commits with a fixed identity and fixed dates, so results are
/// deterministic. The readers under test still run git with the developer's real configuration.
/// </remarks>
internal sealed class TestRepo
{
    /// <summary>Author and committer date used when a test does not pass its own.</summary>
    public static readonly DateTimeOffset DefaultDate = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Wraps an existing or future repository folder; use <see cref="Init"/> or <see cref="Open"/>.</summary>
    private TestRepo(string path) => Path = path;

    /// <summary>Full path of the repository's working tree.</summary>
    public string Path { get; }

    /// <summary>The repository as the readers under test expect it, named after its folder.</summary>
    public RepositoryInfo Info => new(System.IO.Path.GetFileName(Path), Path);

    /// <summary>Creates the folder and runs <c>git init</c> with <c>main</c> as the initial branch.</summary>
    /// <param name="path">The repository folder; created if missing.</param>
    /// <param name="extraArguments">Additional <c>git init</c> arguments, e.g. <c>--bare</c>.</param>
    public static TestRepo Init(string path, params string[] extraArguments)
    {
        Directory.CreateDirectory(path);
        var repo = new TestRepo(path);
        repo.Git(["init", "-q", "-b", "main", .. extraArguments]);
        return repo;
    }

    /// <summary>Wraps a folder without initialising it, e.g. a clone target or a folder to run commands in.</summary>
    public static TestRepo Open(string path) => new(path);

    /// <summary>Writes a text file in the working tree, creating its folders.</summary>
    public void Write(string relativePath, string content)
    {
        var fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    /// <summary>Writes a binary file in the working tree; its folder must exist.</summary>
    public void WriteBytes(string relativePath, byte[] content) =>
        File.WriteAllBytes(System.IO.Path.Combine(Path, relativePath), content);

    /// <summary>Deletes a file from the working tree without telling git.</summary>
    public void Delete(string relativePath) => File.Delete(System.IO.Path.Combine(Path, relativePath));

    /// <summary>Stages everything and commits it; an empty commit is allowed.</summary>
    /// <param name="message">The commit message.</param>
    /// <param name="authorDate">Author date; defaults to <see cref="DefaultDate"/>.</param>
    /// <param name="commitDate">Committer date; defaults to <paramref name="authorDate"/>.</param>
    /// <returns>The SHA of the new commit.</returns>
    public string CommitAll(string message, DateTimeOffset? authorDate = null, DateTimeOffset? commitDate = null)
    {
        Git("add", "-A");
        Run(["commit", "-q", "--allow-empty", "-m", message], authorDate, commitDate);
        return Git("rev-parse", "HEAD").Trim();
    }

    /// <summary>Runs an isolated git command in the repository with the default dates.</summary>
    /// <returns>The command's standard output.</returns>
    public string Git(params string[] arguments) => Run(arguments, null, null);

    /// <summary>
    /// Runs an isolated git command in the repository with author and committer date <paramref name="date"/>; the
    /// committer date is also the time git writes into reflog entries.
    /// </summary>
    /// <returns>The command's standard output.</returns>
    public string GitAt(DateTimeOffset date, params string[] arguments) => Run(arguments, date, date);

    /// <summary>Runs git in the repository with isolated configuration, a fixed identity and the given dates.</summary>
    /// <returns>The command's standard output.</returns>
    /// <exception cref="InvalidOperationException">git exited with a non-zero code; the message has its error output.</exception>
    private string Run(IReadOnlyList<string> arguments, DateTimeOffset? authorDate, DateTimeOffset? commitDate)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        startInfo.Environment["GIT_CONFIG_GLOBAL"] = System.IO.Path.Combine(Path, "..", "isolated.gitconfig");
        startInfo.Environment["GIT_AUTHOR_NAME"] = "Test Author";
        startInfo.Environment["GIT_AUTHOR_EMAIL"] = "author@example.com";
        startInfo.Environment["GIT_COMMITTER_NAME"] = "Test Author";
        startInfo.Environment["GIT_COMMITTER_EMAIL"] = "author@example.com";
        startInfo.Environment["GIT_AUTHOR_DATE"] = Format(authorDate ?? DefaultDate);
        startInfo.Environment["GIT_COMMITTER_DATE"] = Format(commitDate ?? authorDate ?? DefaultDate);

        using var process = Process.Start(startInfo)!;
        var errorTask = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {errorTask.Result}");
        }

        return output;
    }

    /// <summary>Formats a date for <c>GIT_AUTHOR_DATE</c> and <c>GIT_COMMITTER_DATE</c> (ISO 8601 with offset).</summary>
    private static string Format(DateTimeOffset date) =>
        date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
