# Where was I?

Scans folders full of git repositories and shows what you have been working on: a timeline of your
commits, uncommitted (staged, unstaged, untracked) changes and stashes, plus an overview of work that
is not safe yet (unpushed commits, branches without upstream, deleted upstreams, missing remotes).

It only reads. It never fetches, and runs git with `GIT_OPTIONAL_LOCKS=0` so scanning does not touch
your repositories' index.

## Requirements

- .NET 11 SDK
- git on `PATH`
- Windows for the desktop app (the command line works anywhere .NET runs)

## Run

```powershell
dotnet run --project src/WhereWasI.Desktop
```

```powershell
dotnet run --project src/WhereWasI.Cli -- timeline --root C:\Git --since 7d
```

```powershell
dotnet test WhereWasI.slnx
```

### Command line

| Command | Purpose |
|---|---|
| `wherewasi timeline` | What you worked on, day by day. Options: `--root`, `--since 7d\|12h\|2w\|today\|yesterday\|2026-12-01`, `--until`, `--all-authors`, `--repo`, `--search`, `--kind commit\|change\|stash`, `--email`, `--format text\|json`. |
| `wherewasi status` | Current state of each repository and what is not safe yet. |
| `wherewasi config show\|add-root\|remove-root\|add-email\|remove-email` | Edit the saved settings. |

All commands accept `--settings <path>`. `--format json` writes only JSON to stdout.

Settings are stored in `%APPDATA%\WhereWasI\settings.json` (root folders, extra e-mail addresses that
count as "you", discovery depth, excluded folder names, default number of days).

## Architecture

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
| `WhereWasI.Domain` | Immutable records: repositories, commits, working tree entries, branches, stashes, timeline, overview. No dependencies. |
| `WhereWasI.Application` | Ports (`IRepositoryDiscovery`, `IWorkingTreeReader`, `IBranchReader`, `IGitHistoryReader`, `IGitIdentityReader`, `ISettingsStore`) and use cases: `IActivityScanner` (parallel scan, per-repository error isolation), `TimelineBuilder`, `RepositoryOverviewBuilder`. |
| `WhereWasI.Infrastructure` | Adapters: runs the `git` command line and parses its machine-readable output, discovers repositories on disk, stores settings as JSON. |
| `WhereWasI.Presentation` | MVVM view models (CommunityToolkit.Mvvm). No WPF references, so another XAML front end (Avalonia, MAUI) could reuse them. |
| `WhereWasI.Desktop` | WPF views and composition root (Generic Host). |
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
