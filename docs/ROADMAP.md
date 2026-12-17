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
| 6 | Continuous integration with GitHub Actions | Workflow added; first run on the first push |
| 7 | Portable release builds | Planned |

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

**Status:** `.github/workflows/ci.yml`, `.github/dependabot.yml` and `global.json` are in place, and the
workflow's commands pass locally. It has not run on GitHub yet, because nothing has been pushed.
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

### Builds

| Artifact | How | Approximate size |
|---|---|---|
| Desktop, self-contained | `dotnet publish src/WhereWasI.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true` | 60–80 MB compressed single file |
| CLI, self-contained | Same flags for `src/WhereWasI.Cli`, for `win-x64`, `win-arm64`, `linux-x64` and `osx-arm64` | 30–40 MB each |
| Framework-dependent (optional) | `--self-contained false` single file; needs the .NET 11 (Desktop) Runtime installed | 1–3 MB |

Notes:

- **No trimming for the desktop app:** WPF does not support trimming, so it stays untrimmed.
  ReadyToRun (`-p:PublishReadyToRun=true`) improves startup at the cost of size; measure before
  deciding.
- **Smaller CLI later:** trimming or Native AOT for the CLI would need source-generated JSON
  (`JsonSerializerContext`), because the DTOs are serialized by reflection today, and a check that
  Spectre.Console and System.CommandLine are trim-safe. This is worth doing later for a small, fast
  `wherewasi`.
- **One zip for Windows:** `WhereWasI.exe` and `wherewasi.exe` side by side, plus the README and a
  license.

### Portable settings

- **Today:** settings live in `%APPDATA%\WhereWasI\settings.json`. Both front ends already pass a
  settings path into `AddInfrastructure`, so the change sits only in the composition roots.
- **Rule:** if a `settings.json`, or an empty `portable` marker file, exists next to the executable,
  use it; otherwise use `%APPDATA%`. Desktop and CLI share the rule (a small helper in
  Infrastructure), so both executables in the zip use the same file.
- **Read-only folders:** if the executable's folder is not writable (e.g. under Program Files), fall
  back to `%APPDATA%` and say so in `config show` and the settings page.

### Versioning and releases

- **Version from the git tag:** set the version when publishing (`-p:Version=1.2.3` in the workflow),
  or use a tool such as MinVer. Show it in the window title or about text and in `wherewasi --version`.
- **Release workflow `release.yml`:**
  - trigger: on a `v*` tag;
  - publish the matrix of runtimes;
  - zip each and add SHA-256 checksums;
  - create a GitHub Release with the zips attached.
- **Code signing:** unsigned executables trigger SmartScreen warnings. Options, if it matters:
  Azure Trusted Signing (low cost), or accept the warning for personal use.
- **Later:** `winget` manifest and a Scoop bucket, once releases are regular.

**Done when:**
- Pushing a tag produces a GitHub Release with a Windows zip that runs on a clean machine without
  .NET.
- A `portable` file next to the executables keeps the settings in that folder.

## Decisions to make

| Question | Options | Suggestion |
|---|---|---|
| Should the CLI be cross-platform? | Windows only / also Linux and macOS | Also Linux and macOS: it costs one CI job, and the skill can then run anywhere. |
| Self-contained or framework-dependent? | Self-contained (large, no prerequisites) / framework-dependent (small, needs the runtime) | Self-contained for the release; framework-dependent optional. |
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
