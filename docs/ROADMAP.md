# Roadmap

## Where it stands

| Phase | Content | Status |
|---|---|---|
| 1 | Solution skeleton, Clean Architecture layers, central package management | Done (`1834122`) |
| 2 | Domain, git adapters, scanner, timeline and overview builders, `wherewasi` CLI | Done (`1834122`, `beac5ff`) |
| 3 | WPF desktop app: timeline, repository overview, filters, settings | Done (`1834122`, `beac5ff`) |
| 4 | Reflog events, work-time estimates, ticket grouping, Markdown export, open in editor/terminal/Explorer | Done (`6b9481c`) |
| — | Review fixes for Phase 4 | Done (`3ad4469`) |
| 5 | Claude skill on top of `--format json`; optional MCP server | Planned |
| 6 | Continuous integration with GitHub Actions | Done (`553fe88`, `286c225`); Linux job, branch protection and CodeQL not done |
| 7 | Portable release builds | Done (`04d34d8`, `3907bd6`); released as `v0.1.0` |

## Phase 4 review fixes

All seven findings from the Phase 4 review are fixed:

- A `.cmd`/`.bat` editor now runs from its own folder, not the repository's.
- `;` in a folder is escaped for Windows Terminal.
- The default ticket pattern skips version numbers (`node-18.2`) and Dependabot or Renovate branches.
- Reflog entries count only the branch moved to and the subject they quote.
- A reflog that cannot be read no longer fails the whole repository.
- Custom ticket patterns are limited to 100 ms per match.

Branch names that merely look like tickets (`umbraco-13`) still count; a custom pattern is the way out.

Known limitations, not scheduled: scanning makes about seven git calls per repository (around 0.4 s
each, run in parallel); very long timelines are rendered without paging.

## Phase 5: Claude skill (and optionally an MCP server)

**Goal:** ask Claude "where was I?" and get an answer from your real git activity: a standup note, a
"pick up where you left off" brief for a repository, or a weekly summary, without pasting anything.

**Why the CLI first:** `wherewasi … --format json` already is the integration point. Its output is
made of CLI-owned DTOs, documented field by field, so the skill does not depend on internal types.

### 5a. Skill

A Claude Code skill in the repository, `.claude/skills/where-was-i/SKILL.md`, later packaged as a
plugin so it works outside this repository.

- **What it runs:**
  - `wherewasi timeline --format json`
  - `wherewasi status --format json`
  - `wherewasi sessions --format json`
  - `wherewasi tickets --format json`
- **When it uses them:** the skill text tells Claude which command answers which question, which
  options to use (`--since`, `--repo`, `--ticket`) and how to read the JSON.
- **Standup:** yesterday and today, grouped by repository or ticket, with blockers taken from `status`
  warnings (unpushed work, deleted upstreams).
- **Resume brief** for one repository:
  - current branch, plus uncommitted and stashed work;
  - the last commits and branch switches;
  - what is not pushed;
  - a suggested next step.
- **Weekly summary:** estimated time per repository from `sessions`, plus the main themes from commit
  subjects and tickets.
- **Finding the tool:** `wherewasi` on `PATH`; otherwise `dotnet run --project src/WhereWasI.Cli --`
  inside this repository. Phase 7 makes the `PATH` case easy.

Work needed in the code:

- **Schema version:** add `schemaVersion` to every JSON document, so the skill can detect a format it
  does not know.
- **Field documentation:** a short `docs/json-output.md` that the skill can point to, generated from
  or checked against the DTO doc comments.
- **Performance:** a `--since` default that keeps output small. A summary of 30 days across 40
  repositories is large, so the skill should ask for narrow ranges and use `--repo`.
- **Tests:** a few recorded JSON samples, so later changes do not break the contract by accident.

**Privacy:** the scan stays local, but commit subjects, branch names and file paths end up in the
conversation. The skill should say so the first time it is used.

**Done when:**
- `/where-was-i standup`, `/where-was-i resume <repo>` and `/where-was-i week` give useful answers on
  real repositories.
- The JSON carries a schema version.
- The skill's instructions are short enough to load quickly.

### 5b. MCP server (optional, can wait)

A fourth front end, `WhereWasI.Mcp`, using the official C# MCP SDK (`ModelContextProtocol` package)
over stdio. It would offer the same four queries as tools (`get_timeline`, `get_status`,
`get_sessions`, `get_tickets`) and reuse the scanner directly, so it doesn't need to start a process
per call.

Worth it only if the skill turns out to be too slow or too coarse. It also lets Claude Desktop and
other MCP clients use the data.

## Phase 6: Continuous integration with GitHub Actions

**Goal:** every push and pull request is built and tested; tagged versions produce release artifacts
(Phase 7).

The repository is on GitHub (`frederiktoft/where-was-i`).

**Status:** `.github/workflows/ci.yml`, `.github/dependabot.yml` and `global.json` are in place, and CI
passes on GitHub.
- **First run:** it failed two CLI text tests, because Spectre.Console turns ANSI codes on when it
  detects GitHub Actions. The test console now disables that detection (`286c225`).
- **Dependabot:** its first two pull requests (Microsoft.NET.Test.Sdk 18.13.0 and
  xunit.runner.visualstudio 4.0.2) passed CI and are merged.

Not done yet: the Linux job, branch protection and CodeQL. The NuGet cache uses `actions/cache` keyed on
`Directory.Packages.props` and the project files, because `setup-dotnet`'s own cache needs lock files.

### Workflow `ci.yml` (push to `main`, pull requests)

- **Runner:** `windows-latest`, because the WPF project needs Windows.
- **Steps:**
  1. `actions/setup-dotnet` with the version pinned by a new `global.json` (SDK 11.0.x, `rollForward:
     latestFeature`), so local and CI builds use the same SDK.
  2. Restore with the NuGet cache (`setup-dotnet` caching keyed on `Directory.Packages.props`).
     Consider lock files (`RestorePackagesWithLockFile`) for reproducible restores.
  3. `dotnet build WhereWasI.slnx -c Release`. Warnings already fail the build.
  4. `dotnet test WhereWasI.slnx -c Release --no-build` with TRX results uploaded as an artifact,
     and optionally a test summary on the run page.
  5. `dotnet format whitespace WhereWasI.slnx --verify-no-changes`.
- **git on the runner:** the integration tests run real git. The runner has git; the tests already
  isolate config, dates and identity through environment variables.
- **Optional Linux job:** build and test everything except the WPF project on `ubuntu-latest`, to keep
  the CLI and core cross-platform. This needs a solution filter or `-p:EnableWindowsTargeting=true`,
  plus a check that the tests don't assume Windows paths.

### Also

- **Dependabot** for `nuget` and `github-actions`: weekly, grouped minor and patch updates.
- **Branch protection on `main`:** require the CI check. Optional for a personal repository.
- **CodeQL** (C#), if wanted: free for public repositories.

**Done when:** a pull request shows a green build-and-test check, and a broken test or formatting
blocks it.

## Phase 7: Portable version

**Goal:** download a zip, unzip anywhere, run. No .NET installation, no installer, and settings kept
next to the executable when wanted.

**Status:** released as [`v0.1.0`](https://github.com/frederiktoft/where-was-i/releases/tag/v0.1.0)
(17 December 2026).
- **How it was tested:** before tagging, a manual run of the release workflow built the zip on GitHub.
  That zip was downloaded and its checksum checked, and both executables were run from the unzipped
  folder.
- **Release notes:** GitHub's generated notes only list merged pull requests, so they were replaced by
  hand with a summary of the release. Write a summary again for each release, unless changes start
  going through pull requests.

### What is built

- **`eng/publish-portable.ps1`** publishes both front ends self-contained and single-file for
  `win-x64` (or `win-arm64`) into one folder. It adds the README and a `portable` marker, then zips the
  folder and writes a SHA-256 file. It works in Windows PowerShell 5.1 and PowerShell 7.
- **Zip contents (about 63 MB):**
  - `WhereWasI.GUI.exe` (58 MB) and `wherewasi.exe` (12 MB);
  - seven WPF native DLLs next to the desktop exe;
  - `README.md`, `LICENSE` and the `portable` marker.
- **The desktop exe is `WhereWasI.GUI.exe`,** not `WhereWasI.exe`. Windows file names ignore case, so
  `WhereWasI.exe` and `wherewasi.exe` cannot share a folder. The CLI keeps `wherewasi`, the documented
  command name. v0.1.0 shipped it as `WhereWasI.Desktop.exe`; it was renamed afterwards because "GUI"
  says more plainly which of the two opens a window.
- **Why the DLLs sit next to the exe:** WPF's mixed-mode `DirectWriteForwarder.dll` cannot be loaded
  from inside a single-file bundle (the app crashed at startup), so the desktop project publishes it
  next to the exe, together with WPF's native libraries.
  - The alternative, `IncludeAllContentForSelfExtract`, gives one file but unpacks about 140 MB into
    `%TEMP%` and takes 5.5 s on the first start.
  - With the DLLs next to the exe, the window opens in about 1.1 s every time and nothing is written
    elsewhere.
- **Size reductions** (the zip was 93 MB before them):
  - **English-only resources:** .NET's own messages in 13 other languages are left out
    (`SatelliteResourceLanguages=en`). This saves about 3 MB.
  - **Trimmed CLI:** unused .NET code is removed from `wherewasi.exe`, taking it from 39 MB to 12 MB.
    This needed source-generated JSON for the CLI's output (`JsonOutput.CliJsonContext`) and for the
    settings file (`SettingsJsonContext`), because trimming removes what reflection-based JSON needs.
  - **Guarding the trim:** the Domain, Application and Infrastructure projects are marked
    `IsTrimmable` and the CLI has `EnableTrimAnalyzer`, so trim-incompatible code fails the normal build
    and CI.
  - **Tests:** the JSON output is checked against reflection-based serialization for every document
    type. The trimmed exe gave the same output as the untrimmed build for every command and format,
    and for a sequence of config edits.
  - **The desktop app stays untrimmed:** WPF does not support trimming, and almost all of its 58 MB is
    .NET and WPF.
- **Portable settings** (`SettingsLocation` in Infrastructure, shared by both front ends):
  - A `portable` file or an existing `settings.json` next to the executable keeps the settings there;
    otherwise they go to `%APPDATA%\WhereWasI\settings.json`.
  - `wherewasi config show` prints the file in use.
  - There is no fallback for a read-only folder: saving then fails with the usual error.
- **Version:** `-Version` stamps both executables. `wherewasi --version` shows it with the commit
  hash, and Explorer's file properties show it for the desktop exe. The desktop window does not show
  it yet.
- **`release.yml`:**
  - A pushed `v*` tag builds the zip and creates a GitHub Release with the zip and its checksum.
    Versions with a suffix (`0.2.0-beta.1`) are marked as pre-releases.
  - A manual run (`workflow_dispatch`) only uploads the zip as a workflow artifact.

### Not done yet

- **CLI for Linux and macOS:** the CLI targets plain `net11.0`, but it has not been tested off
  Windows. See the decisions below.
- **Release matrix:** only `win-x64` is built; `win-arm64` would be one more entry.
- **Native AOT for the CLI:** now within reach, since the JSON is source-generated and the libraries
  raise no trim warnings. It would mainly make the CLI start faster; the size would be similar.
- **ReadyToRun:** not measured; startup is already about 1 s.
- **Code signing:** unsigned executables trigger SmartScreen warnings. Azure Trusted Signing is a
  low-cost option if it matters.
- **Third-party notices:** the zip ships MIT-licensed code (.NET, WPF, CommunityToolkit.Mvvm,
  Microsoft.Extensions, Spectre.Console, System.CommandLine) without their copyright notices; a
  `THIRD-PARTY-NOTICES` file would cover that.
- **Later:** a `winget` manifest and a Scoop bucket, once releases are regular.

## Decisions to make

| Question | Options | Suggestion |
|---|---|---|
| Should the CLI be cross-platform? | Windows only / also Linux and macOS | Also Linux and macOS: it costs one CI job, and the skill can then run anywhere. |
| Self-contained or framework-dependent? | Self-contained (large, no prerequisites) / framework-dependent (small, needs the runtime) | Decided: self-contained for the release. |
| Sign the executables? | Not now / Azure Trusted Signing | Not now. |
| Where should the skill live? | In this repository / a separate plugin repository | In this repository first; package it as a plugin once it is stable. |
| MCP server? | In Phase 5 / later / never | Later, only if the skill falls short. |

## Ideas for later

- **Background snapshots:** record uncommitted work at intervals, so changes you later threw away
  still show up.
- **Faster scans:** fewer git processes per repository (combine `status` and branch reads), and a
  cache of the last scan for instant startup.
- **A second desktop front end:** Avalonia, reusing the view models, which have no WPF references.
- **Export the work-time estimate:** a CSV of time per repository and day for timesheet tools.
