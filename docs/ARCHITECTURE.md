# Architecture and development notes

How Where was I? is built, and what to know when changing it. For what the app does and how to use it,
see the [README](../README.md); for what is planned, see the [roadmap](ROADMAP.md).

## Layers

Clean Architecture (ports and adapters). Dependencies point inwards; the user interfaces are
replaceable.

```
 WhereWasI.Desktop (WPF views)      WhereWasI.Cli
          │                              │
 WhereWasI.Presentation (view models)    │
          │                              │
          └──────► WhereWasI.Application ◄────── WhereWasI.Infrastructure
                   (use cases + ports)           (git CLI, file system, JSON settings)
                           │
                    WhereWasI.Domain
```

| Project | Responsibility |
|---|---|
| `WhereWasI.Domain` | Immutable records: repositories, commits, working tree entries, branches, stashes, reflog entries, timeline, overview. No dependencies. |
| `WhereWasI.Application` | Ports (`IRepositoryDiscovery`, `IWorkingTreeReader`, `IBranchReader`, `IGitHistoryReader`, `IReflogReader`, `IGitIdentityReader`, `ISettingsStore`) and use cases: `IActivityScanner` (parallel scan, per-repository error isolation), `TimelineBuilder`, `RepositoryOverviewBuilder`, `WorkSessionEstimator`, `TicketGrouper`, `MarkdownExporter`. |
| `WhereWasI.Infrastructure` | Adapters: runs the `git` command line and parses its machine-readable output, discovers repositories on disk, stores settings as JSON. |
| `WhereWasI.Presentation` | MVVM view models (CommunityToolkit.Mvvm). No WPF references, so another XAML front end (Avalonia, MAUI) could reuse them; UI services (folder picker, clipboard, launching an editor or terminal) are ports. |
| `WhereWasI.Desktop` | WPF views and composition root (Generic Host). Builds `WhereWasI.GUI.exe`. |
| `WhereWasI.Cli` | Command-line host. `--format json` is meant for scripts and LLM tooling. |

Design decisions:

- **git command line instead of LibGit2Sharp**: behaves exactly like your own git (config,
  `safe.directory`, newer repository formats), and `status --porcelain=v2`, `for-each-ref` and
  `log --branches --not --remotes` give the needed answers directly.
- **"Unpushed"** is relative to the remote state your repository last fetched.
- **Commits are placed by author date**, so rebased work stays where it was written.
- **Uncommitted changes are placed by file modification time.** Deleted files have none and use the
  modification time of their nearest existing parent folder (flagged as approximate).
- **Only your commits by default**: e-mails from `git config user.email` (global and per repository)
  plus any configured extra addresses.
- **Reflog entries are always yours** (the reflog is local). Plain commits are left out of them, a
  rebase shows once, and an amend, cherry-pick or merge commit already on the timeline is not repeated.
- **Work time is an estimate**: events no more than the session gap apart (30 minutes by default) form a
  session, and each session counts 15 extra minutes before its first event. Only your own activity
  counts; files with approximate times do not.
- **Ticket IDs** are found in branch names (ignoring case) and commit messages (upper case only, so
  prose like `covid-19` does not match). Common non-tickets such as `UTF-8` and `SHA-256`, version
  numbers (`node-18.2`) and Dependabot or Renovate branches are ignored. Branch switches count for
  the branch switched to, not the one left.
  A custom regular expression can replace the built-in pattern.

## Building and testing

- **Requirements:** the .NET 11 SDK (the version is pinned in `global.json`) and git on `PATH`. The
  desktop app needs Windows; the rest builds anywhere .NET runs.
- **Run the apps from source:**
  - `dotnet run --project src/WhereWasI.Desktop`
  - `dotnet run --project src/WhereWasI.Cli -- timeline --since 7d`
- **Tests:** `dotnet test WhereWasI.slnx`.
- **Formatting:** apply `.editorconfig` with `dotnet format whitespace WhereWasI.slnx`.
- **Build settings:** warnings fail the build, and every type and member has XML documentation.

## Continuous integration and releases

- **CI:** `.github/workflows/ci.yml` builds in Release, runs the tests and checks formatting
  (`dotnet format whitespace WhereWasI.slnx --verify-no-changes`). It runs on every push to `main` and
  every pull request, on Windows because of WPF.
- **Dependabot** opens weekly update pull requests for NuGet packages and GitHub Actions.
- **Portable build:** `./eng/publish-portable.ps1 -Version 0.1.0` builds
  `artifacts/portable/WhereWasI-0.1.0-win-x64.zip`, with both apps self-contained and single-file.
  WPF's native DLLs and its mixed-mode `DirectWriteForwarder.dll` sit next to the desktop exe, because
  they cannot be loaded from inside the bundle.
- **Releases:**
  - Pushing a `v*` tag makes `.github/workflows/release.yml` build the zip and publish it as a GitHub
    Release; a version with a suffix (`0.2.0-beta.1`) is marked as a pre-release.
  - A manual run of the workflow only uploads the zip as a workflow artifact.
  - GitHub's generated release notes only list merged pull requests, so write a summary by hand.
- **Third-party notices:** `THIRD-PARTY-NOTICES.txt` lists every third-party component in the executables
  and reproduces its license; the publish script ships it in the zip. It is kept by hand: when a package
  is added, add its copyright notice and license (from the package's nuspec and repository, and any
  notices file it carries). Version bumps need no change.

## The trimmed CLI and JSON

- **Trimmed:** the portable CLI has unused .NET code removed (39 MB down to 12 MB), so reflection-based
  JSON would break.
- **Source-generated JSON:** the CLI's output (`JsonOutput.CliJsonContext`) and the settings file
  (`SettingsJsonContext`) use compile-time metadata instead.
- **Adding an output document:** a new output document type (named `…Document`, in
  `WhereWasI.Cli.Output`) must be added to `JsonOutput.CliJsonContext`; a test fails when one is
  missing.
- **Guarding the trim:** the Domain, Application and Infrastructure projects are marked `IsTrimmable`,
  and the CLI enables the trim analyzer, so code that would break the trimmed build fails the normal
  build.
