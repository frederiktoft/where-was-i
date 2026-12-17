using System.Diagnostics;
using System.Globalization;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wwi-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string CreateFolder(params string[] parts) => Directory.CreateDirectory(Combine(parts)).FullName;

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
internal sealed class TestRepo
{
    public static readonly DateTimeOffset DefaultDate = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private TestRepo(string path) => Path = path;

    public string Path { get; }

    public RepositoryInfo Info => new(System.IO.Path.GetFileName(Path), Path);

    public static TestRepo Init(string path, params string[] extraArguments)
    {
        Directory.CreateDirectory(path);
        var repo = new TestRepo(path);
        repo.Git(["init", "-q", "-b", "main", .. extraArguments]);
        return repo;
    }

    public static TestRepo Open(string path) => new(path);

    public void Write(string relativePath, string content)
    {
        var fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    public void WriteBytes(string relativePath, byte[] content) =>
        File.WriteAllBytes(System.IO.Path.Combine(Path, relativePath), content);

    public void Delete(string relativePath) => File.Delete(System.IO.Path.Combine(Path, relativePath));

    public string CommitAll(string message, DateTimeOffset? authorDate = null, DateTimeOffset? commitDate = null)
    {
        Git("add", "-A");
        Run(["commit", "-q", "--allow-empty", "-m", message], authorDate, commitDate);
        return Git("rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] arguments) => Run(arguments, null, null);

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

    private static string Format(DateTimeOffset date) =>
        date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
