# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project status

**DoableStack** is a Windows 11 system-tray utility: a personal, frictionless work queue fed by Jira, Teams, Outlook and Claude Code. The spec is `SPEC.md`. Implementation is at **M1 (local MVP)**, in daily use and stable but with M1 features missing (time tracking, history/"oops" recovery, clipboard classification): the stack model plus a WPF tray shell with a movable, resizable, pinnable panel and a quick-capture popup. **The queue is shared across devices**: every change is journaled to this device's op log in a OneDrive folder (default: the detected OneDrive, company before personal, changeable in Settings), and the state is the shared snapshot plus the merge of every device's log, updated live from a file watcher. Compaction (monthly at startup, `/compact`, Settings → Compact now) writes the shared `snapshot.json`, archives and purges finished tasks older than 30 days, and deletes old op files (SPEC §6.5, §10.24). Not built yet: the integrations. Claude Code: `/ds-add`, `/ds-later`, `/ds-now`, `/ds-next`, `/ds-stack`, `/ds-done`, `/ds-wait`, `/ds-note`, `/ds-place`, `/ds-drop`, `/ds-edit`, `/ds-move` work, and `ds mcp` serves the same as MCP tools (SPEC §10.28). Next candidate: Jira. Light/dark theme works (default follows Windows; `Theme.cs`, windows paint with `Ds.*` dynamic resources, never hard-coded colours).

## Commands

.NET SDK 10 is installed (`dotnet --list-sdks`). The solution is `DoableStack.slnx`.

- Build all: `dotnet build`
- Run all tests: `dotnet test`
- Run one test: `dotnet test --filter "FullyQualifiedName~Pop_whole_next_level"`
- Build the MSI: `./build/Build-Msi.ps1 -Version 1.2.3` → `artifacts\DoableStack-1.2.3.msi` (installer, CI and release notes: `spec/TODO.md`, "Installer and release")
- Build the MSIX for the Microsoft Store: run the *Store MSIX* workflow by hand with the tag (identity from the repository variables `MSIX_*`), or `./build/Build-Msix.ps1 -Version 1.2.3` with the Partner Center identity → `artifacts\DoableStack-1.2.3.msix`; test installs and Developer Mode: `DEVELOPMENT.md`, "Developing the MSIX package" (SPEC §10.31)
- Run the tray app: `dotnet run --project src/DoableStack.App -- --replace` (in Visual Studio, put `--replace` under Debug → Launch profile → Command line arguments). The app is single-instance and holds the global hotkeys. **`--replace` asks the running instance to exit and takes over**, so a running copy never blocks a rebuild (it locks its DLLs) and nobody has to reach the tray icon, which Windows toasts can cover. Without the flag a second launch exits with code 1. The app has no console, so a startup crash only shows up as a CLR20r3 event in the Windows *Application* event log.

## Working agreements with the user

(Also kept in `spec/TODO.md`; Claude Code's per-user memory is keyed to the folder path and is lost if the folder is renamed.)

- **PowerShell only.** Every command or doc for the user is PowerShell 7 syntax (`$env:LOCALAPPDATA`, `Copy-Item`), never `%VAR%` or bash.
- **Live-test, then commit.** After implementing, build and run the unit tests, then give the user exact live-test steps and wait for "tested working". Commit only then. Do not ask "commit now?" first.
- **One design question at a time**, each with a recommendation; apply the answer everywhere (all affected spec sections) before the next. A later decision supersedes an earlier one by marking it, not deleting it.
- **Never stop or replace the user's running instance.** It holds the global hotkeys. Build to a scratch folder (`dotnet build src/DoableStack.App -o <scratch>`); the user restarts with `--replace`. Renaming folders needs the app closed: ask first.
- **Never run `ds` change commands against the user's live stack as a test**, and never write to the real spool.
- Screenshots (`*.png` in the repo root) are never committed; `img/` holds the real logo assets.

## Naming

The app is **DoableStack** (formerly DoStack, before that Work Queue; renamed 2026-12-20 because DoStack is reserved in the Microsoft Store, SPEC §10.30); the CLI is still `ds.exe` and the Claude Code commands `/ds-*` (the initials), and the MCP server is `doablestack`. Every name on disk and in Windows is DoableStack too (SPEC §10.25, §10.30): `<OneDrive>\Apps\DoableStack`, `%LOCALAPPDATA%\DoableStack`, the pipe `DoableStack.Agent.<user>`, the mutex and quit event. They are defined once in `AppFolders`. The one-time copy from the old `WorkQueue` folders (`LegacyMigration`) was removed on 2026-12-19, and the DoStack rename has no migration code at all: the user renames the folders by hand (SPEC §10.30). Nothing in the code uses an old name. The `Legacy*` op types in `OpTypes` are something else: replay of the first journal format, and they stay.

## Code layout

- `src/DoableStack.Core`: the model, with no UI dependency. `WorkStack` implements the Inbox, the levels, Waiting, History, the hard limit of 3 and Undo. Every spec rule about the stack belongs here and is covered by `tests/DoableStack.Core.Tests`. Add a test for any rule you change.
  - Every successful `WorkStack` change raises `Journal` with an `Op`; `Replay`/`Apply`/`Rebuild` rebuild state from ops. **Ops are id-anchored intent, never positions**, because logs from several devices are merged and a position means something else after interleaving ("join the level that contains X", not "join level 2"). A new mutating method must: resolve anything positional to an id *before* journaling, emit exactly one op and handle it in `Apply`, carry ids and timestamps in the op (never generate them during replay), emit nothing when refused or a no-op, and call `Remember(...)` first so Undo can put the affected tasks back. Undo is itself a journaled `Restore` op, not a snapshot. Inbox/Waiting/History order comes from task timestamps so it does not depend on merge order. Tests: `JournalTests` (round-trip), `MergeSemanticsTests` (interleaving, undo, split).
- `src/DoableStack.Infrastructure` (net10.0-windows): everything that touches disk or the registry, so Core stays pure. `OneDriveLocator` detects the OneDrive from the OneDrive client's signed-in account records (never from folder names; a business account wins, a personal one is used only when there is no business one, SPEC §10.26), `StorageResolver` picks the folder (custom setting → OneDrive → local, with warnings), `FileOpLog` writes this device's ops file and `DevicesReader` reads every device's (cached), `QueueStorage` loads the shared snapshot (`SnapshotFile`) and merges the ops it does not contain in hybrid-clock order (`Hlc`/`HybridClock` live in Core), applies other devices' ops live (watcher + 60 s poll), appends local ops to this device's file only, and compacts (`CompactAsync`: new snapshot, `ArchiveFile`, deletes op files the *previous* snapshot covered; coverage is per-device op sequence numbers, never clock watermarks), `SettingsStore` holds machine-local settings in `%LOCALAPPDATA%\DoableStack\settings.json`. **A device only ever writes op files in its own folder.** The exceptions are compaction's: the shared `snapshot.json`, the shared archive, and deleting closed-month op files of any device (SPEC §10.24). Tests use temp folders, fake clocks and fakes (`IOneDriveSource`), and simulate several machines as several `QueueStorage` instances on one folder; never point a test at the real OneDrive folder.
- `src/DoableStack.Cli` (`ds.exe`): the command line door for Claude Code (`ds add`, `ds now|next|stack`, `ds done|wait|note|place|drop|edit|move`), and `ds mcp`, an MCP server on stdio (`McpHost`, `DsMcpTools`: attributes and descriptions only; the work is in `Infrastructure/Agent/AgentTools`, which is tested). In `ds mcp`, standard output is the protocol: never write anything else to it. It sends to the running app over a named pipe and falls back to a machine-local spool folder; the app stays the only writer. Protocol, spool and argument parsing live in `Infrastructure/Agent` so they are tested. `claude-code/` holds the `/ds-*` command files and setup notes. Reads (`QueueReport`) and changes to existing tasks (`AgentActions`) go through the app on the pipe and never spool (only `add` spools); the write command files deliberately do **not** pre-allow any `ds` verb that changes the queue, so Claude Code's permission prompt is the lock; every request is validated in `AgentPipeServer` before the handler runs. **Tests and manual checks must never write to the real spool** (`%LOCALAPPDATA%\DoableStack\spool`): use temp folders; `Environment.GetFolderPath` ignores a changed `LOCALAPPDATA`.
- `src/DoableStack.App`: WPF shell, built in code (no XAML). `TrayApp` owns the `NotifyIcon` and the global hotkeys (a message-only `HwndSource`, `RegisterHotKey`). `CaptureWindow` is the quick-capture popup, `FlyoutWindow` is the keyboard-driven queue panel, `SettingsWindow` changes the storage folder (tray menu or `Ctrl+,`) and restarts the app via `--replace`.
- `src/DoableStack.Installer` (WiX Toolset 6, not in the solution): one MSI that installs per user without admin rights or, through Advanced, for everyone. `New-InstallerFileFragment.ps1` generates the file list from the publish folder at build time. `build/Build-Msi.ps1` publishes and builds it; `.github/workflows/ci.yml` and `release.yml` run it on GitHub (the release version comes from the tag `vX.Y.Z`, which `tag.yml` puts on every merge to `main`). `DoableStack.exe --quit` is what the installer uses to stop a running app before replacing files.
- `src/DoableStack.Package`: the MSIX manifest for the Microsoft Store (SPEC §10.31). `build/Build-Msix.ps1` puts the same publish output in a package layout, with a startup task instead of the `Run` key and an app execution alias for `ds.exe` instead of PATH.
- WinUI 3 was **not** used because no WinUI templates or workload are installed here. The WPF-vs-WinUI decision stays open until the M0 evaluation (SPEC §8).
- The app uses WinForms only for the tray icon, so the WinForms and `System.Drawing` implicit usings are removed in the csproj to avoid type clashes with WPF. Import them explicitly where needed, as `TrayApp.cs` does.

`spec/SPEC.md` is the source of truth; `spec/TODO.md` is the handover (current state, unverified items, backlog, how the user likes to work). Read both first in a new session. SPEC §10 is a **decision log**: every open question is marked *Resolved* or *Deferred* with a date. A later decision that overrides an earlier one is recorded by marking the earlier one *superseded*, not by deleting it. Keep that convention when changing the spec, and update every section that an answer affects, not only §10.

## Coding rules

These come from what the prototype has already taught us. Follow them for all new code.

**Structure**
- **Rules live in Core, UI stays thin.** Anything that decides *what happens to a task* goes in `DoableStack.Core` and gets an xUnit test first or alongside. `DoableStack.App` only maps keys and clicks to Core calls and renders the result. If a window needs an `if` about the stack rules, that `if` belongs in Core.
- **Core has no UI, Win32, file-system or clock dependencies.** Inject time and storage through interfaces so tests stay deterministic. The planned `ITaskStore` / `IIntegration` seams (see below) are the target; don't call `File.*`, `DateTime.Now` or `HttpClient` from the model.
- **Model operations return a result, not an exception**, for expected refusals (like `PlaceResult.LevelFull`). Exceptions are for bugs. A refused operation must change nothing and create no Undo step (there is a test for this; keep it true).
- **Every state change goes through `Record` for Undo.** New mutating methods on `WorkStack` must snapshot before they change anything, and the UI must refresh from the `Changed` event, not from its own bookkeeping.
- **Don't add configuration for a spec invariant.** The limit of 3 is a constant, not a setting.

**Style**
- C# on the current SDK (`net10.0`), nullable reference types on, file-scoped namespaces, one primary type per file, filename equals type name.
- Prefer `record`s and small immutable values for data passed around; keep mutable state inside `WorkStack`.
- Keep methods short and names in the domain's words (Inbox, Now, Next, Level, Wait, Drop), not generic ones (Item list, Priority, Status).
- Comments explain *why* (a spec rule, a Windows quirk), not what the code does. Cite the spec section when a rule comes from it, e.g. `// SPEC §4.3`.
- No dead code, no speculative abstractions. Build the interface when the second implementation or the test needs it, not before.

**WPF shell**
- Build windows in code, no XAML, until the WPF-vs-WinUI decision is made. Keep each window's logic small so it can be ported.
- **Never block the UI thread** with I/O, network or `Thread.Sleep`. Jira polling, file access and pipe handling are async and marshal back to the dispatcher.
- **Never steal focus unexpectedly.** The New task popup must return focus to the previous window on Enter/Esc. The panel hides on deactivation unless pinned or a modal is open.
- **Every action reachable by keyboard.** The mouse is optional; the app exists to remove friction.
- **The app must be quittable without the tray icon**, because Windows toasts cover it (see `--replace`). Don't add features that make the tray icon the only way to do something.
- Swallow I/O errors only for non-critical preferences such as window placement. Never swallow errors on task data: surface them to the user.
- Hotkey registration can fail (another app owns it). Report it visibly; never fail silently.

**Persistence and integrations (when built)**
- Follow the single-writer, per-device, append-only rules in the architecture section. Never write a file another device writes.
- Secrets (API tokens) go to Windows Credential Manager only: never in OneDrive, the repo, logs, settings files or test fixtures.
- Integrations return proposals to the Core (new Inbox item, reposition planned work); they never mutate #1 Now directly.

**Testing and verification**
- Run `dotnet test` before every commit; all tests must pass. A bug fix starts with a failing test that reproduces it.
- Test names describe behaviour in plain words (`Pop_whole_next_level`), one rule per test.
- UI changes cannot be fully unit-tested: say plainly in the commit message when something was only compiled and not seen running.
- **Never send synthetic keystrokes or mouse input to the desktop without first confirming that the app's own window has focus.** An earlier test script typed text into an unknown window because a helper was missing. Guard every input-sending step and abort if the target isn't foreground.
- Don't stop or replace the user's running instance to test; it holds in-memory tasks that aren't persisted yet. Ask first, or build to a scratch folder.

**Git**
- Small commits with an imperative subject line and a body that says why. Commit only when asked. No secrets, no `bin/` or `obj/`.
- The home of the repo is `https://github.com/HQJaTu/DoableStack` (`origin`; SHA-256 object ids). Never rewrite commits that are already on `origin`. Line-ending warnings (LF→CRLF) are harmless.
- Pull requests, tags and releases: see the next section. The short version for people is `DEVELOPMENT.md`; keep the two in step.

## Pull requests, tags and releases

- **`main` is protected** (ruleset "Protect main", 2026-12-19): every change goes through a pull request from a branch. Squash merge only; required checks *Build and test*, *Build MSI* (`ci.yml`), *Version label* (`check-labels.yml`) and *SonarCloud Code Analysis* (SonarQube Cloud's quality gate, "Sonar way": among others 80% coverage of the lines the pull request changes), and the branch must be up to date. No approval is needed (one developer), and nobody bypasses it, admins included. Never push to `main`.
- **The development machine cannot push to GitHub.** Work happens on a local branch, never on `main`: `git switch -c <branch> origin/main`, commit, then bundle the branch (`git bundle create "$env:USERPROFILE\DoableStack-next.bundle" origin/main..<branch>`). The machine with GitHub access fetches it (`git fetch <bundle> <branch>:<branch>`), pushes the branch and opens a pull request. The squash merge makes a new commit, so the local branch's commits never reach `main` as they are: after the merge, `git switch main`, `git pull` and `git branch -D <branch>` here. A second branch made before the merge needs a rebase on the new `origin/main`.
- **Every merge is tagged** by `tag.yml`. The pull request's labels pick the version (`.github/scripts/next-version.sh`, the one place with the rules):

  | Label | Tag after `v0.1.4` |
  |---|---|
  | `major-release` | `v1.0.0` |
  | `minor-release` | `v0.2.0` |
  | `no-tag` | none: the change ships with the next tagged merge |
  | none of these | `v0.1.5` |

  The label must be on the pull request before the merge. More than one of these fails *Version label*. A tag pushed by hand on the merge commit wins. Use `no-tag` for changes that are not worth a version of their own (workflows, docs).
- **SonarQube Cloud** (`HQJaTu_DoableStack`, organisation `hqjatu`, https://sonarcloud.io/project/overview?id=HQJaTu_DoableStack) analyses every push to `main` and every pull request in the `SonarQube Cloud` job of `ci.yml`, with test coverage from coverlet. `DoableStack.App` and the PowerShell scripts in `build/` are left out of the coverage figure (not of the analysis): the shell stays thin and untested, the rules it would need tests for belong in Core, and the build scripts are run, not unit-tested. The scanner for .NET takes its settings on its `begin` step in the workflow, not from a `sonar-project.properties`. The token is the repository secret `SONAR_TOKEN`. Automatic Analysis is off in SonarQube Cloud on purpose: it would refuse the CI analysis.
- **Release-note labels** are separate: `enhancement`, `bug`, `documentation` group the pull requests in GitHub's generated notes (`.github/release.yml`). Give every pull request one.
- **A tag is not a release.** Releases are made by hand on GitHub on a tag (not every tag is released; `v0.1.4` was not). Publishing it starts `release.yml`, which runs the tests, builds the MSI from the tag and attaches `DoableStack-X.Y.Z.msi` a few minutes later. Immutable releases are **off** on purpose, because an immutable release takes no files after publishing. `v0.1.0` has no MSI and is kept as it is.
- **Release notes** are a short written summary above the generated list: *Highlights* (the main change for users, with any setup command), *Also in this release*, and an *Upgrading* line. The title is `DoableStack X.Y.Z`. `v0.1.3` is the example.
- **Versions only go up**: the MSI's MajorUpgrade replaces only a lower version, and `UpgradeCode` never changes. CI builds of pull requests are `0.0.<run number>`, below any release.

## Core model invariants (enforce these in code; they span several spec sections)

- **Everything new lands in the Inbox**, unprioritized: New-task hotkey entries, Jira tickets, `/ds-add`, Teams. Capture never sets a priority or a destination. (§4.1)
- **The to-do list is a stack of levels.** #1 = **Now** (also "In progress"), #2 = **Next**, #3 and below have no label. A level holds **1–3 tasks of equal priority** (tandem or parallel work). The **limit of 3 is hard and not configurable.** (§4.1–4.3)
  - *Now: solo* (push): the task becomes #1 alone, and every level shifts down one. The old #1 group stays intact as #2.
  - *Pop*: when #1 empties, the whole #2 level becomes #1 automatically.
- **No external integration alters #1 Now.** Integrations may only reposition planned work (#2 and below), never into Now. The exception is actions the user *explicitly asks for* through Claude Code, which count as user actions. (§7.4)
- **Done in Jira is never done in DoableStack.** It only produces a badge and a suggestion. **QA, waiting and done tickets are never positioned automatically.** (§7.4 J2, §7.5)
- **Jira ordering uses status role plus board rank only, compared within one project.** The Jira priority field is ignored in both directions. Board-rank write-back happens only for **own** projects (§7.6), automatically with Undo, one ticket per explicit reorder. Referenced tickets (not assigned to me) are never written to.
- **Only https links exist.** `LinkDetector` is the one place that recognises links; `http://`, `file:`, `javascript:` and links with embedded credentials are plain text: never stored as a task's link, never opened. Anything that launches a URL must check `LinkDetector.IsHttps` first, whatever integration produced it. (SPEC §10.20)
- **Tasks have a short number (T17) besides the id**, claimed on capture and resolved by the merge (SPEC §10.21). Never compare or store numbers as identity: ops and the log use ids; the number is a display and command handle that can be reused after a wrap, and can change after a simultaneous clash. Any new op that brings a task back into the live set must keep numbers unique (`ApplyRestore` shows how).
- **Every automatic change has an Undo.** An undone Jira-driven move *pins* the task and does not write back to Jira.

## Planned architecture (SPEC §6–§7)

- **.NET + WinUI 3** (WPF is the fallback, decided in M0), MVVM. The tray icon comes from H.NotifyIcon. ~~Packaged as a per-user MSIX.~~ Packaged as an MSI (per user or for everyone, `src/DoableStack.Installer`).
- **Layers:**
  - the UI calls an application layer (`TaskService` commands such as NowSolo, NowParallel, Place, Move, Wait and Done, plus queries);
  - that layer goes through interfaces (`ITaskStore`, `IIntegration`, `IJiraAuth`, …) to infrastructure.
  - Command and query shapes mirror a future REST API, so the store can later be swapped for an Azure Function App without UI changes.
- **Back end = files in OneDrive** (`<OneDrive>\Apps\DoableStack\`; the company OneDrive where one is signed in, else a personal one). There is no database:
  - **Never write the same op file from two devices.** Each device has its own append-only `ops-YYYY-MM.jsonl` (event sourcing with hybrid logical clock timestamps) and its own `time-*.jsonl`. One shared `snapshot.json` and `archive\done-<year>.jsonl` are written rarely, by whichever device compacts (SPEC §10.24).
  - State = the shared snapshot + merged replay of the ops it does not contain, held **in memory**.
  - Text edits store full values, which gives task history and "oops" restore.
  - Done and dropped tasks are purged after 30 days.
  - Credentials live in Windows Credential Manager, never in OneDrive.
- **The app is the single writer.** `ds.exe` (CLI and stdio MCP server for Claude Code) talks to it over a named pipe and falls back to a spool file when the app isn't running.
- **Integration priority:**
  1. Jira, polling with an API token (switch to OAuth only if IT requires it).
  2. Claude Code: `/ds-add`, `/ds-later` and `/ds-next` first, full access later.
  3. Teams, Outlook and calendar through Graph. **Blocked on an Entra app registration awaiting admin go-ahead**; the copy/paste model is used until then.
  4. GitHub PRs from an explicit list of repositories.

## Environment notes

- New Outlook (`olk.exe`) has **no COM**. Outlook context comes only from window titles, the clipboard, or Graph later.
- Do not use `Ctrl+Alt` hotkeys: they equal AltGr on Finnish and other layouts. The defaults are `Win+Alt+Q` (capture) and `Win+Shift+Q` (flyout).
- The Jira site is `m-files.atlassian.net`. CTX and CPE share global statuses, and the status → role mapping is in §7.5.
