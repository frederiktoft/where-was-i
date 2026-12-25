# Architecture

How the code is organised and what to know when changing it. For what the app does and how to use it, see
the [README](../README.md).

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
| `WhereWasI.Infrastructure` | Adapters: runs the installed `git` command line, so your own git configuration applies, and parses its machine-readable output; discovers repositories on disk; stores settings as JSON. |
| `WhereWasI.Presentation` | MVVM view models (CommunityToolkit.Mvvm). No WPF references, so another XAML front end (Avalonia, MAUI) could reuse them; UI services (folder picker, clipboard, launching an editor or terminal) are ports. |
| `WhereWasI.Desktop` | WPF views and composition root (Generic Host). Builds `WhereWasI.GUI.exe`. |
| `WhereWasI.Cli` | Command-line host. `--format json` is meant for scripts and LLM tooling. |

## Building and testing

- **Requirements:** the .NET 11 SDK (the version is pinned in `global.json`) and git on `PATH`. The
  desktop app needs Windows; the rest builds anywhere .NET runs.
- **Run the apps from source:**
  - `dotnet run --project src/WhereWasI.Desktop`
  - `dotnet run --project src/WhereWasI.Cli -- timeline --since 7d`
- **Tests:** `dotnet test WhereWasI.slnx`.
- **Formatting:** apply `.editorconfig` with `dotnet format whitespace WhereWasI.slnx`.
- **Build settings:** warnings fail the build, and every type and member has XML documentation.
- **Pull requests:** CI builds in Release, runs the tests and checks the formatting.
- **Portable zip:** `./eng/publish-portable.ps1 -Version 1.2.3` builds the same zip as a release, in
  `artifacts/portable`.

## Adding a package or a JSON document

- **NuGet packages:** if the package ends up in the executables, add its copyright notice and license to
  `THIRD-PARTY-NOTICES.txt`.
- **JSON:** the portable command-line tool is trimmed, so JSON is source-generated instead of using
  reflection. Add a new output document type (named `…Document`, in `WhereWasI.Cli.Output`) to
  `JsonOutput.CliJsonContext`; a test fails when one is missing. The settings file uses
  `SettingsJsonContext`.
