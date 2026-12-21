# Where was I?

**Where was I?** answers the question you ask yourself after a weekend, a long meeting or a week on
another project. It looks through all the git repositories in your folders and shows what you worked on,
day by day, and what you left unfinished: changes you didn't commit, commits you didn't push, and
branches you were in the middle of.

It comes as a Windows desktop app and as a command-line tool, `wherewasi`.

![The main window: repositories with warnings on the left, and today's uncommitted files, commits and branch switches on the timeline](docs/screenshots/timeline.png)

## What it's useful for

- **Picking up where you left off:** see the last things you did in each repository, including
  uncommitted files and branch switches, before you start again.
- **Standups and status notes:** copy the timeline for yesterday as Markdown and paste it into chat.
- **Timesheets:** get an estimate of how long you worked in each repository on each day.
- **Not losing work:** before you switch machines or go on holiday, see every repository with unpushed
  commits, uncommitted changes, stashes or branches without a remote.
- **Following a ticket:** see all the activity for a ticket ID such as `ABC-123` across repositories.

## What it shows

- **Your commits**, across every repository under the folders you choose. Only your own commits by
  default; it recognises you by the e-mail address in your git config.
- **Uncommitted changes:** staged, unstaged and untracked files, placed on the timeline at the time you
  last changed them.
- **Stashes.**
- **Branch activity** from git's reflog: switches, rebases, amends, resets, merges, pulls and
  cherry-picks.
- **Work that isn't safe yet:** unpushed commits, branches without an upstream, upstream branches that
  were deleted, and repositories without a remote.
- **Estimated time** per day and repository, worked out from the gaps between your activity.
- **Ticket IDs** found in branch names and commit messages.

It only reads your repositories. It never fetches, pulls or changes anything, and it runs git in a way
that doesn't touch the repository's index, so it is safe to run while you work.

## Getting it

Download the zip from the [latest release](https://github.com/frederiktoft/where-was-i/releases/latest),
unzip it anywhere and run the app. Nothing needs installing apart from git.

- **Requirements:** 64-bit Windows, and [git](https://git-scm.com/) on your `PATH`.
- **What's in the zip:** `WhereWasI.GUI.exe` (the desktop app) and `wherewasi.exe` (the command
  line), plus a few supporting DLLs, this README, the license and the third-party notices.
- **SmartScreen:** the executables aren't signed, so Windows may warn the first time you run them.
  Choose **More info → Run anyway**. To check the download, compare its SHA-256 with the `.sha256` file
  attached to the release.
- **Using the command line from anywhere:** add the unzipped folder to your `PATH`.

## The desktop app

1. **Add your folders.** On first start, choose **Add folders…** and pick the folders that contain your
   repositories (for example `C:\Git`). Subfolders are searched too.
2. **Read the timeline.** Activity is grouped by day and then by repository, newest first. Each
   repository shows its estimated time for that day.
3. **Narrow it down:**
   - pick a range: today, yesterday, the last few days, or custom dates;
   - switch commits, changes, stashes and branch activity on or off;
   - switch off **Only mine** to include other people's commits;
   - search commits, files and branches, or filter by repository or ticket.
4. **Check what's not safe.** The **Repositories** list shows each repository's branch, changes and
   warnings, such as unpushed commits or a deleted upstream.
5. **Jump into a repository.** Hover over it or right-click it to open it in your editor, a terminal or
   Explorer.
6. **Share it.** **Copy as Markdown** copies the timeline as shown, ready for a standup or status note.

**Settings** (the gear icon) hold your folders, extra e-mail addresses that count as you, how deep to
search for repositories, the default range, the session gap used for time estimates, a custom ticket
pattern and your editor.

![The timeline filtered to the ticket SHOP-142, showing its commits, uncommitted files, a rebase and a branch switch over several days](docs/screenshots/ticket-filter.png)

The screenshots show invented demo repositories.

## The command line

Tell it where your repositories are once:

```powershell
wherewasi config add-root C:\Git
```

Then:

```powershell
wherewasi timeline --since yesterday
```

```powershell
wherewasi timeline --since yesterday --format markdown
```

```powershell
wherewasi status
```

```powershell
wherewasi sessions --since 7d
```

```powershell
wherewasi tickets --since 2w
```

| Command | What it shows |
|---|---|
| `wherewasi timeline` | What you worked on, day by day. |
| `wherewasi status` | Each repository's current state and what isn't safe yet. |
| `wherewasi sessions` | Estimated time per day and repository. |
| `wherewasi tickets` | Activity grouped by ticket ID. |
| `wherewasi config` | View and change the saved settings (`config show` lists them). |

**Options:**

| Option | Commands | Meaning |
|---|---|---|
| `--root <folder>` | all | Scan this folder instead of the saved ones, for one run (repeatable). |
| `--format` | all | `text` (default) or `json`; `timeline` also has `markdown`. |
| `--since`, `--until` | timeline, sessions, tickets | The period: `12h`, `7d`, `2w`, `today`, `yesterday` or a date such as `2026-12-01`. |
| `--repo <text>` | timeline, sessions, tickets | Only repositories whose name contains this text. |
| `--all-authors` | timeline, tickets | Include other people's commits. |
| `--search <text>` | timeline | Match commit messages, files, branches or commit hashes. |
| `--kind commit\|change\|stash\|reflog` | timeline | Only these kinds of activity (repeatable). |
| `--ticket ABC-123` | timeline | Only activity for one ticket. |

Run `wherewasi <command> --help` for every option. With `--format json`, only JSON is written to the
output, so it can feed scripts or other tools.

## Settings

Both apps share the same settings. Change them in the desktop app's settings page or with
`wherewasi config`.

- **Where they're kept:** in `settings.json` next to the executables, because the release zip contains
  a file named `portable`. Delete that file (and `settings.json`) to keep them in
  `%APPDATA%\WhereWasI\settings.json` instead.
- **Seeing which file is used:** run `wherewasi config show`.

## Good to know

- **"Unpushed" uses what git last fetched.** Where was I? never fetches, so fetch yourself if you
  want an up-to-date answer.
- **Commits are placed by when they were written** (the author date), so rebased work stays on the day
  you did it.
- **Times are estimates, not measurements.** Activity no more than 30 minutes apart counts as one
  session (you can change the gap), and each session gets 15 extra minutes at the start for the work
  before your first commit or save.
- **Your commits:** commits by your git `user.email` count as yours. If you also commit with other
  addresses, add them in settings or with `wherewasi config add-email`.
- **Tickets:** IDs like `ABC-123` are found in branch names and commit messages. Common things that
  look similar, such as `UTF-8`, `SHA-256` and version numbers, are ignored. If you still get false
  matches, set your own pattern, for example:

  ```powershell
  wherewasi config set-ticket-pattern "(ABC|XYZ)-\d+"
  ```

## Building from source

You need the .NET 11 SDK. Run the apps with:

```powershell
dotnet run --project src/WhereWasI.Desktop
```

```powershell
dotnet run --project src/WhereWasI.Cli -- timeline --since 7d
```

Run the tests with:

```powershell
dotnet test WhereWasI.slnx
```

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how the code is organised, design decisions, CI and
  how releases are built.
- [docs/ROADMAP.md](docs/ROADMAP.md): what's planned next.

## AI usage disclosure
This application has initially been almost exclusively created with Claude Opus 5.5. With that said, I have been a developer since 2008 and professionally since 2011, it has been created under my strict requirements and guidelines using my long time experience as a developer.

## License

Copyright (c) 2026 Frederik Rex Rytter Toft.

Where was I? is licensed under [GNU GPL version 3 only](LICENSE) (`GPL-3.0-only`). Forks must preserve the
applicable copyright and license notices and clearly distinguish themselves from the original project.

The executables include open-source components under their own licenses (MIT, and BSD for one font); see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
