# DoStack: handover and TODO

Written 2026-12-18 so a new Claude Code session (or a person) can continue after the working folder was renamed. Read this, then `spec/SPEC.md` (the decision log is §10) and `CLAUDE.md` (code layout and coding rules).

## What this is

**DoStack** (formerly "Work Queue") is a Windows 11 system-tray app for one person who juggles many tasks a day. Everything new lands in an **Inbox**; the user arranges tasks into a **stack of levels** (#1 Now, #2 Next, then the rest, 1–3 equal-priority tasks per level, a hard limit). Stack: .NET SDK 10, WPF with a WinForms `NotifyIcon`, UI in code (no XAML), xUnit. The solution is `DoStack.slnx`.

## Where things stand (2026-12-18; 285 tests pass: 139 Core, 146 Infrastructure)

Built, committed and **live-tested by the user in the real app**:

- Stack model, Undo (`Ctrl+Z`), drag and drop, edit, https-only links (click or `O` opens them), pin, draft keeping, right-click menu, quit commands (`/exit`, `/restart` typed in the New task box, `Ctrl+Q`).
- **Shared multi-device storage** in the company OneDrive: per-device op logs merged by hybrid logical clock, live updates (file watcher plus a 60 s poll). The folder is changeable in Settings (`Ctrl+,`).
- **Short task numbers** (`T17`, a rolling counter that wraps at 99 and skips live tasks; SPEC §10.21).
- **Claude Code integration**: `ds.exe` talks to the running app over a named pipe (`add` falls back to a spool folder when the app is not running). Commands `/ds-add`, `/ds-later`, `/ds-now`, `/ds-next`, `/ds-stack`, `/ds-done`, `/ds-wait`, `/ds-note`, `/ds-place`, `/ds-drop`, `/ds-edit`, `/ds-move`. Setup: `claude-code/README.md`.
- **Light and dark theme**; the default follows Windows live; Settings can force either.
- **Naming**: user-facing words are "New task" (not "capture") and "Open stack" (not "Open queue") (SPEC §10.22). The app, projects and commands are DoStack, `ds.exe`, `/ds-*` (§10.23).
- Logo and tray icon (`img/dostack.ico`, embedded in `DoStack.exe`), `README.md`.
- **Every name on disk and in Windows is DoStack** (SPEC §10.25): `<OneDrive>\Apps\DoStack`, `%LOCALAPPDATA%\DoStack`, pipe `DoStack.Agent.<user>`. The first start copied the old `WorkQueue` folders over (verified: no data lost, settings and window placement kept). The old folders are still on disk for the user to delete. `ds.exe` must be re-published whenever the app is updated, because an old one cannot reach a new app.
- **Compaction and purge** (SPEC §6.5, decision §10.24): one shared `snapshot.json` in the data folder's root, written by whichever device compacts; done and dropped tasks older than 30 days go to `archive\done-<year>.jsonl` and leave History; closed-month op files that the *previous* snapshot contained are deleted (any device's). Runs at startup when the snapshot is missing or 30 days old, on `/compact` in the New task box, and with **Compact now** in Settings. Op files of the current month are never deleted, so the first deletions happen in January 2027. Live-tested: startup run, `/compact`, the Settings button, `/restart`.

## Deliberate quirks: do not "fix"

- The only `WorkQueue` names left are the *legacy* ones in `AppFolders.LegacyName`, used once by `LegacyMigration` to copy old data into the `DoStack` folders (SPEC §10.25). Everything else (`<OneDrive>\Apps\DoStack`, `%LOCALAPPDATA%\DoStack`, pipe `DoStack.Agent.<user>`, mutex) is DoStack. The old `WorkQueue` folders are left in place for the user to delete.
- Internal names still say "capture" (`CaptureWindow`, `Capture()`); only the UI words changed.
- Only the `ds add` verb spools. Change commands need the app and are never pre-allowed in the command files' `allowed-tools`; Claude Code's permission prompt is the lock.
- Moving a task into or out of Now through Claude Code works only because the user typed the command (`--by-user`).

## How the user wants to work (Claude Code memory is tied to the old folder path, so it is repeated here and in `CLAUDE.md`)

- **PowerShell only.** Commands and docs for the user are PowerShell 7 (`$env:LOCALAPPDATA`, `Copy-Item`), never `%VAR%`. (An old `%LOCALAPPDATA%` in the README once created a literal folder in the repo.)
- **Live-test, then commit.** After implementing: build, run unit tests, give the user exact live-test steps, wait for "tested working", only then commit. Do not ask "commit now?" first. Say plainly what was only compiled.
- **One design question at a time**, with a recommendation; apply the answer to every affected spec section before the next one.
- **Never stop or replace the user's running instance** (global hotkeys, possible unsaved state). Build to a scratch folder instead: `dotnet build src/DoStack.App -o <scratch>`. A full `dotnet build` fails (MSB3027) while the app runs. Moving or renaming project folders needs the app closed: ask.
- Never run `ds` change commands against the live stack as a test. Never write to the real spool (`%LOCALAPPDATA%\DoStack\spool`, or the old `%LOCALAPPDATA%\WorkQueue\spool`). Tests use temp folders; `Environment.GetFolderPath` ignores a changed `LOCALAPPDATA`. Never point a test at the real OneDrive folder.
- Commit only when asked. Trailer: `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Screenshots in the repo root (`*.png`) are never committed. The line-ending (LF to CRLF) warnings are harmless.
- No `Ctrl+Alt` hotkeys (AltGr on Finnish layouts). Only https links. Secrets only in Windows Credential Manager.
- The user is not a native English speaker: prefer plain, common words in the UI and docs.

## First things to do in a new session

1. Rebuild and run the tests: `dotnet test` (PowerShell, from the repo root).
2. If the repo folder was renamed, the app's old build output paths are stale: run `dotnet run --project src/DoStack.App -- --replace` (the user starts it). Check that the tray icon, the hotkeys (`Win+Alt+Q` New task, `Win+Shift+Q` panel) and `ds stack` still work.
3. The user's `ds.exe` lives in `%LOCALAPPDATA%\DoStack\bin` (on PATH). The command files are in `$env:USERPROFILE\.claude\commands\ds-*.md`; re-copy them from `claude-code/commands/` after any change.

## Not verified yet (needs the user's live check)

- **OneDrive pin**: `OneDriveLocator.TryPin` sets "Always keep on this device" on the data folder. Whether `attrib` shows `P` on the real folder was never confirmed.
- **Drag and drop** with the real mouse, and **behaviour on a real second machine** (the shared merge is only tested with several `QueueStorage` instances on one folder).
- Refusal paths of the Claude Code change commands in the real app (they are unit-tested): `/ds-move` on a task not in the stack, `/ds-place parallel` into a full Now, a wrong `--expect` word.
- **Fluent theme**: the themed controls use WPF's `ThemeMode`, which is marked experimental in .NET 10. If it misbehaves after an SDK update, remove the `ThemeMode` line in `Theme.cs`; the app falls back to the old look with only our own colours themed.
- Windows **high-contrast** themes are not handled.
- **Compaction on the real OneDrive folder** with several devices: a second device loading the snapshot, and the first real deletion of a closed month (January 2027).

## Known risks

- A host with a changing machine name creates one device folder per name.
- Compaction assumes two devices do not compact at the same moment (SPEC §10.24). If they do, OneDrive keeps a conflict copy of `snapshot.json`; a crossed compaction is detected and refused with "restart and try again".
- The purge period (30 days) is a constant and the archive cannot be switched off, although SPEC §6.5 first called both configurable.
- Old builds misread new op fields: update every machine together.
- A task number can be reused after a wrap or change after a simultaneous clash. The mitigations are the `--expect` word and a fresh `ds stack` read before every change.
- `NotifyIcon.Text` is limited to 63 characters.

## Backlog (nothing here is requested yet; pick with the user)

1. **MCP server**: `ds mcp` (stdio) so Claude Code can use the stack as tools instead of slash commands (SPEC §7.4 C4).
2. **Jira integration** (SPEC §7.5, §7.6): polling with an API token; status role plus board rank; never touches #1 Now. Site `m-files.atlassian.net`.
3. **Time tracking** (§6.3) and **history / "oops" recovery** (§6.4).
4. **Teams, Outlook and calendar through Graph** (§7.4): **blocked on an Entra app registration**, which is the user's own action, awaiting an admin go-ahead. Do not plan it until they report approval. New Outlook has no COM.
5. **Triage view** (§5.5): pre-select Bottom for low-priority (⬇) items.
6. Small UX ideas: a short grace delay before the panel hides on deactivation; editing notes in a detail pane; an optional clipboard-link suggestion in the New task box.
7. **GitHub PRs** from an explicit list of repositories (§7.4).
8. WPF versus WinUI 3 is still open (SPEC §8); no WinUI workload is installed here.

## Housekeeping ideas

- Task T1 in the user's stack is still titled "Develop Work Queue app" (task text, not code). `/ds-edit T1 Develop DoStack app` fixes it.
- Tidy the remaining "queue" wording in the docs (CLAUDE.md, SPEC) toward "stack", where it means the user's stack. The storage code legitimately says "queue" (`QueueStorage`, `QueueReport`).
- Consider `.gitignore` entries for the screenshots the user drops in the repo root.
- The repository has no remote.
