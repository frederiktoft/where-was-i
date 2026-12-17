# Where was I?

Scans folders full of git repositories and shows what you have been working on: a timeline of your
commits, uncommitted (staged, unstaged, untracked) changes, stashes and branch activity from the reflog
(switches, rebases, amends, resets, merges, pulls, cherry-picks), plus an overview of work that is not
safe yet (unpushed commits, branches without upstream, deleted upstreams, missing remotes).

It also estimates time spent per repository and day, groups activity by ticket IDs such as `ABC-123`,
exports the timeline as Markdown for standups, and opens a repository in your editor, a terminal or
Explorer.

It only reads. It never fetches, and runs git with `GIT_OPTIONAL_LOCKS=0` so scanning does not touch
your repositories' index.

## Requirements

- .NET 11 SDK (pinned in `global.json`)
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

### Portable version

```powershell
./eng/publish-portable.ps1 -Version 0.1.0
```

This builds `artifacts/portable/WhereWasI-0.1.0-win-x64.zip` (about 63 MB). Unzip it anywhere and run
`WhereWasI.Desktop.exe` or `wherewasi.exe`; no .NET installation is needed. The CLI is trimmed, so
JSON uses source-generated metadata: a new output document type (named `…Document`, in
`WhereWasI.Cli.Output`) must be added to `JsonOutput.CliJsonContext`; a test fails when one is missing. Because the zip contains a
`portable` file, settings are kept in `settings.json` next to the executables. Without that file they
go to `%APPDATA%\WhereWasI\settings.json`. Pushing a `v*` tag (e.g. `v0.1.0`) makes
`.github/workflows/release.yml` publish the zip as a GitHub Release.

GitHub Actions (`.github/workflows/ci.yml`) builds in Release, runs the tests and checks formatting
(`dotnet format whitespace WhereWasI.slnx --verify-no-changes`) on every push to `main` and every pull
request.

### Command line

| Command | Purpose |
|---|---|
| `wherewasi timeline` | What you worked on, day by day. Options: `--root`, `--since 7d\|12h\|2w\|today\|yesterday\|2026-12-01`, `--until`, `--all-authors`, `--repo`, `--search`, `--kind commit\|change\|stash\|reflog`, `--ticket ABC-123`, `--email`, `--format text\|json\|markdown`. |
| `wherewasi sessions` | Estimated time per day and repository, for timesheets. Same period, root, repository and e-mail options as `timeline`; `--format text\|json`. |
| `wherewasi tickets` | Ticket IDs found in branch names and commit messages, with activity per ticket. `--format text\|json`. |
| `wherewasi status` | Current state of each repository and what is not safe yet. |
| `wherewasi config show\|add-root\|remove-root\|add-email\|remove-email\|set-session-gap\|set-ticket-pattern\|clear-ticket-pattern\|set-editor\|clear-editor` | Edit the saved settings. |

All commands accept `--settings <path>`. `--format json` writes only JSON to stdout, and
`--format markdown` gives a summary ready to paste into a standup.

If the built-in ticket pattern picks up things that are not tickets (a branch named `umbraco-13`,
for example), set your own: `wherewasi config set-ticket-pattern "(ABC|XYZ)-\d+"`.

Settings are stored in `%APPDATA%\WhereWasI\settings.json` (root folders, extra e-mail addresses that
count as "you", discovery depth, excluded folder names, default number of days, work session gap,
ticket pattern, editor command). A portable copy keeps them in `settings.json` next to the
executables instead (see above).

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
| `WhereWasI.Domain` | Immutable records: repositories, commits, working tree entries, branches, stashes, reflog entries, timeline, overview. No dependencies. |
| `WhereWasI.Application` | Ports (`IRepositoryDiscovery`, `IWorkingTreeReader`, `IBranchReader`, `IGitHistoryReader`, `IReflogReader`, `IGitIdentityReader`, `ISettingsStore`) and use cases: `IActivityScanner` (parallel scan, per-repository error isolation), `TimelineBuilder`, `RepositoryOverviewBuilder`, `WorkSessionEstimator`, `TicketGrouper`, `MarkdownExporter`. |
| `WhereWasI.Infrastructure` | Adapters: runs the `git` command line and parses its machine-readable output, discovers repositories on disk, stores settings as JSON. |
| `WhereWasI.Presentation` | MVVM view models (CommunityToolkit.Mvvm). No WPF references, so another XAML front end (Avalonia, MAUI) could reuse them; UI services (folder picker, clipboard, launching an editor or terminal) are ports. |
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
