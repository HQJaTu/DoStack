# DoableStack: handover and TODO

Written 2026-12-18 so a new Claude Code session (or a person) can continue after the working folder was renamed. Read this, then `spec/SPEC.md` (the decision log is §10) and `CLAUDE.md` (code layout and coding rules).

## What this is

**DoableStack** (formerly DoStack, and before that "Work Queue") is a Windows 11 system-tray app for one person who juggles many tasks a day. Everything new lands in an **Inbox**; the user arranges tasks into a **stack of levels** (#1 Now, #2 Next, then the rest, 1–3 equal-priority tasks per level, a hard limit). Stack: .NET SDK 10, WPF with a WinForms `NotifyIcon`, UI in code (no XAML), xUnit. The solution is `DoableStack.slnx`.

## Where things stand (2026-12-21; 305 tests pass: 139 Core, 166 Infrastructure)

**Released: DoableStack 0.2.0** (2026-12-21, tag `v0.2.0`): the first release under the new name and the one submitted to the **Microsoft Store**, which approved it (reported 2026-12-23): https://apps.microsoft.com/detail/9NWSQGTCDX9G, linked from `README.md` and the website. The user installed the MSI and it works. Its notes are the current pattern for release notes (Highlights, Also in this release, Upgrading with the folder renames and the MCP re-registration).

**Renamed DoStack → DoableStack** (2026-12-20, SPEC §10.30): DoStack is reserved in the Microsoft Store. Every name changed (projects, namespaces, exe, installer, data folders, pipe, mutex, MCP server `doablestack`, the GitHub repository) except `ds.exe`, `/ds-*`, the op-log format and the MSI `UpgradeCode`. No migration code: the user renamed the folders by hand. The rename's screenshots and logos are done (2026-12-21): the screenshots show DoableStack, and the logo set is `img/Logo ver3`. The SonarQube Cloud project key was renamed to `HQJaTu_DoableStack` on 2026-12-21 (history kept).

Built, committed and **live-tested by the user in the real app**:

- Stack model, Undo (`Ctrl+Z`), drag and drop, edit, https-only links (click or `O` opens them), pin, draft keeping, right-click menu, quit commands (`/exit`, `/restart` typed in the New task box, `Ctrl+Q`).
- **Shared multi-device storage** in the detected OneDrive (company first, else personal, SPEC §10.26): per-device op logs merged by hybrid logical clock, live updates (file watcher plus a 60 s poll). The folder is changeable in Settings (`Ctrl+,`).
- **Short task numbers** (`T17`, a rolling counter that wraps at 99 and skips live tasks; SPEC §10.21).
- **Claude Code integration**: `ds.exe` talks to the running app over a named pipe (`add` falls back to a spool folder when the app is not running). Commands `/ds-add`, `/ds-later`, `/ds-now`, `/ds-next`, `/ds-stack`, `/ds-done`, `/ds-wait`, `/ds-note`, `/ds-place`, `/ds-drop`, `/ds-edit`, `/ds-move`. Setup: `claude-code/README.md`.
- **Light and dark theme**; the default follows Windows live; Settings can force either.
- **Naming**: user-facing words are "New task" (not "capture") and "Open stack" (not "Open queue") (SPEC §10.22). The app, projects and commands are DoableStack, `ds.exe`, `/ds-*` (§10.23).
- Logo and tray icon (`img/Logo ver3/doablestack.ico`, embedded in `DoableStack.exe`, used by the MSI and scaled into the MSIX package's logos), `README.md`. The logo set in use is one line, `DoableStackLogoDir` in `Directory.Build.props`. **Ver3** (2026-12-21, the user's design; ver1 deleted): `DoableStack App Logo.png` (icon above the wordmark, 1536×1024, on white; the README logo), `DoableStack logo for GitHub.jpg` (1280×640, for the repository's social preview, uploaded by hand in GitHub Settings), `DoableStack logo.psd` (the source). `doablestack.ico` (16–256 px) and `DoableStack Logo.png` (1024 px, the icon alone) are cut out of the App Logo: the rounded square at x 471–1064, y 57–638 with a transparent background. `img/Logo ver2` is an earlier set, not in use. To switch sets: change `DoableStackLogoDir`, the README logo link and the two `DoableStack.slnx` entries.
- **Every name on disk and in Windows is DoableStack** (SPEC §10.25): `<OneDrive>\Apps\DoableStack`, `%LOCALAPPDATA%\DoableStack`, pipe `DoableStack.Agent.<user>`. The first start copied the old `WorkQueue` folders over (verified: no data lost, settings and window placement kept). That migration code was removed on 2026-12-19; the old folders can be deleted by hand.
- **Compaction and purge** (SPEC §6.5, decision §10.24): one shared `snapshot.json` in the data folder's root, written by whichever device compacts; done and dropped tasks older than 30 days go to `archive\done-<year>.jsonl` and leave History; closed-month op files that the *previous* snapshot contained are deleted (any device's). Runs at startup when the snapshot is missing or 30 days old, on `/compact` in the New task box, and with **Compact now** in Settings. Op files of the current month are never deleted, so the first deletions happen in January 2027. Live-tested: startup run, `/compact`, the Settings button, `/restart`.
- **MSI installer and GitHub releases** (`src/DoableStack.Installer`, `.github/workflows`, see "Installer and release" below): tested working on the machine with GitHub access (reported by the user 2026-12-19). CI passed on `windows-latest` (2026-12-18), MSI built. The release flow was rewritten for immutable releases (below); `v0.1.1` was its first run and worked.
- **OneDrive detection, personal or company** (SPEC §10.26): a signed-in business account wins, then `%OneDriveCommercial%`, then a signed-in personal account, then local. Unit-tested. Live-checked on the reference laptop: it has a personal `OneDrive` folder (not signed in) and the company one, and the app still uses the company one.

Built and **live-tested** (2026-12-19):

- **MCP server** (`ds mcp`, SPEC §10.28): eleven tools over stdio with the official C# SDK, each the same pipe request as its `ds` verb. Unit-tested (`AgentToolsTests`) and smoke-tested over stdio here with read-only calls (`initialize`, `tools/list`, `get_now` against the live app, a refused bad number). Not yet used from a real Claude Code session. Live-tested 2026-12-19 in a new Claude Code session: `/mcp` shows 11 tools, `get_next` and `list_stack` read the live stack, `add_to_inbox` added a task and `drop` (with `expect`) dropped it. In auto mode no permission prompt appeared for the requested drop.

## Installer and release

- **Build locally:** `./build/Build-Msi.ps1 -Version 1.2.3` (PowerShell, repo root). It publishes `DoableStack.exe` and `ds.exe` self-contained for win-x64 into `artifacts\publish`, builds the MSI with WiX and copies it to `artifacts\DoableStack-1.2.3.msi`. The WiX SDK comes from NuGet; nothing is installed on the machine. The installer project is not in `DoableStack.slnx` on purpose, so `dotnet build` and `dotnet test` do not need it.
- **The package** is dual-purpose (`Scope="perUserOrMachine"`, WixUI_Advanced):
  - Double-click → **Install** installs for the current user with **no admin rights**, into `%LOCALAPPDATA%\Programs\DoableStack`. **Advanced** lets the user choose "everyone" (Windows asks for elevation) and the folder; that goes to `Program Files\DoableStack`.
  - Silent: `msiexec /i DoableStack-1.2.3.msi /qn` is per user; add `ALLUSERS=1` (as admin) for everyone.
  - It installs: the app folder; a Start menu shortcut; autostart (`HKMU\...\Run\DoableStack`); and `ds.exe` on PATH (the user's PATH per user, the system PATH for everyone). It offers "Start DoableStack" on the last page.
  - Before an upgrade or uninstall it runs `DoableStack.exe --quit`, which asks the running app to exit the normal way, and waits up to 10 s.
  - Uninstall never touches the data (`<OneDrive>\Apps\DoableStack`, `%LOCALAPPDATA%\DoableStack`).
  - `UpgradeCode` `b964a6e8-e6db-407a-8c6f-d963dbbfe339` must never change. Every release must have a higher version, or MajorUpgrade will not replace the old one.
- **Working with pull requests** (since 2026-12-19): `main` is protected. Every change goes through a pull request from a branch; CI (`Build and test`, `Build MSI`) must pass, and the pull request is squash-merged (the only merge method; the branch is deleted on merge). No approval is required (one developer), but nobody pushes to `main` directly, admins included. The bundle workflow still works, from a branch: see CLAUDE.md, "Pull requests, tags and releases".
- **Tagging:** `tag.yml` tags every merge to `main`; the pull request's labels pick the version (`.github/scripts/next-version.sh`): `major-release` → next major (`v1.0.0`), `minor-release` → next minor (`v0.2.0`), `no-tag` → no tag (the change ships with the next tagged merge), none of these → next patch (`v0.1.5` after `v0.1.4`). The label must be on the pull request before it is merged. More than one of them fails the required *Version label* check (`check-labels.yml`). A tag pushed by hand on the merge commit wins. Not every tag is released (`v0.1.4` was not).
- **Releasing:** on GitHub, *Draft a new release*, pick an existing tag (usually the newest), write the notes (see *Release notes* below), and **Publish**. `release.yml` then builds that tag and attaches `DoableStack-X.Y.Z.msi`, a few minutes later. Releasing a later tag bundles every merge since the last release. Tick *Set as the latest release*; there are no pre-releases.
- **Release notes:** written by hand for each release: a short summary of what changed for the user and anything to do after upgrading, then GitHub's generated list of pull requests (grouped by label, `.github/release.yml`). The 0.2.0 notes are the pattern (0.1.3 before that).
- **Versioning:** the version comes from the release tag. Tag `v1.2.3` → MSI `1.2.3`, and the exes get the same version. CI builds (not releases) are `0.0.<run number>`, so they always sort below a real release.
- **Not signed.** There is no code-signing certificate, so SmartScreen and some corporate policies will warn about or block the MSI. Signing is a later step: it needs a certificate and a secret in GitHub.
- **WiX licence:** WiX Toolset 6 is free under the Open Source Maintenance Fee terms, which ask commercial users above a revenue threshold to pay a fee. Check whether that applies before the MSI is used for company-wide distribution.

### Handover: testing the pipelines on a machine with GitHub access

The code was written on a machine that cannot reach `https://github.com/HQJaTu/DoableStack`. On the other machine:

1. Compare with what the GitHub repository already has (README, workflows, branch protection, existing releases and tags), and merge rather than overwrite.
2. `ci.yml` runs on a push to `main`, on pull requests to `main`, and by hand (`workflow_dispatch`). It runs `dotnet test`, then builds an MSI `0.0.<run number>` and keeps it as a workflow artifact (30 days on `main`, 5 days otherwise). Check that both jobs pass on `windows-latest`, and download and install the artifact once.
3. *Superseded 2026-12-18:* ~~`release.yml` runs when a GitHub release is **published** and attaches the MSI afterwards.~~ The repository has GitHub **immutable releases** on, so a published release takes no more files: `v0.1.0` was published that way and failed to attach its MSI (`HTTP 422: Cannot upload assets to an immutable release`). It stays as an empty pre-release on purpose (its tag cannot be reused; kept for history). `v0.1.0` and `v0.1.1` are immutable. *2026-12-18, later (superseded):* ~~the user turned immutable releases **off**, so a pre-release can be promoted to latest by hand.~~ `v0.1.2` was promoted that way. *2026-12-18, last:* every release is now published straight as **latest**, 0.x included, and the user turned immutable releases back **on**. The draft-then-publish flow stays, because a release is locked the moment it is published.
   *2026-12-19 (supersedes the tag-push flow below):* the user turned immutable releases **off for good**: every merge gets a tag, releases are made by hand on a tag with written notes, and `release.yml` runs when a release is **published** and attaches the MSI afterwards (the release is public without its MSI for a few minutes; accepted). A rerun by hand with the tag replaces the MSI.
   ~~**Then:** `release.yml` runs when a tag `vX.Y.Z` is **pushed** (any other `v*` tag fails with a clear message), or by hand with a `tag` input. It checks out the tag, runs the tests, builds the MSI, keeps it as a run artifact, creates a **draft** release (notes generated), uploads `DoableStack-X.Y.Z.msi`, and only then publishes it as the **latest** release (0.x too; no pre-releases). A rerun reuses the draft and replaces its MSI; a tag whose release is already published fails on purpose, so a shipped MSI is never replaced: tag a new version. It needs `contents: write`, which the workflow asks for itself (the repository default is read-only).~~
4. The actions are pinned to commit SHAs (checkout v6.0.3, setup-dotnet v5.3.0, upload-artifact v7.0.1), copied from another repository of the user's. Check that they still resolve.
5. Make a test release (`v0.1.1`, pre-release; `v0.1.0` is the empty one above). Check that the MSI is attached.
5. **Test the installer on that machine** with the MSI from the release (it has never been installed anywhere): install per user without admin rights; check the app folder, the Start menu, autostart and `ds` on PATH (in a new terminal); install a second release over it, which must quit the running app and replace it; uninstall it; and if possible install for everyone through Advanced.

### Privacy policy and website (2026-12-20)

- **`PRIVACY.md`** in the repository root is the source of the privacy policy (required by the Microsoft Store). It must stay true to the code: §5 describes the one window title the New task shortcut reads, §3 that OneDrive is optional but recommended, §8 *Delete all my data* and the keep-or-delete choice when the data folder moves (SPEC §10.29). Change the policy whenever the app starts storing, reading or sending something new.
- **The website** is `website/`: plain HTML for doablestack.com, served by **Nginx on the user's own VM** (not GitHub Pages: the user's decision). Each policy version is a dated page (`privacy-YYYY-MM-DD.html`) and `/privacy` is a symlink to the newest; `website/README.md` has the Nginx settings and deployment. The user deploys it. The site is text-only until the new logo exists.
- **`privacy@doablestack.com`** is the contact in the policy; tested working 2026-12-20.

### SonarQube Cloud

- Project `HQJaTu_DoableStack` (organisation `hqjatu`); its quality gate *SonarCloud Code Analysis* is a **required check** since 2026-12-19. 0 open issues on `main` as of 2026-12-21.
- The repository's SHA-256 object ids break the scanner's git library (JGit): `ci.yml` disables its `.gitignore` reading everywhere and its blame on pushes to `main`. Pull requests keep blame, which is how new code is found. See the comments in `ci.yml`.
- `DoableStack.App` is left out of the coverage figure (not out of the analysis): the shell is thin and has no unit tests by design.
- A pull request's analysis can miss a finding that the analysis of `main` reports after the merge (it happened once, #8 → #9). Check `main` after merging.
- **Known flaky tests:** the named-pipe tests in `AgentTests.cs` (`AgentPipeTests`, `AgentViewTests`, `WritePipeTests`) sometimes get a null reply on GitHub's Windows runners (three times so far); they never failed locally. The user's decision (2026-12-20): **re-run the failed job** (`gh run rerun <id> --failed`) and say so; no fix unless it gets frequent.

## Deliberate quirks: do not "fix"

- No `WorkQueue` names are left in the code (SPEC §10.25). The `Legacy*` op types in `OpTypes` are not about the rename: they replay the first journal format and stay.
- Internal names still say "capture" (`CaptureWindow`, `Capture()`); only the UI words changed.
- Only the `ds add` verb spools. Change commands need the app and are never pre-allowed in the command files' `allowed-tools`; Claude Code's permission prompt is the lock.
- Moving a task into or out of Now through Claude Code works only because the user typed the command (`--by-user`).

## How the user wants to work (Claude Code memory is tied to the old folder path, so it is repeated here and in `CLAUDE.md`)

- **PowerShell only.** Commands and docs for the user are PowerShell 7 (`$env:LOCALAPPDATA`, `Copy-Item`), never `%VAR%`. (An old `%LOCALAPPDATA%` in the README once created a literal folder in the repo.)
- **Live-test, then commit.** After implementing: build, run unit tests, give the user exact live-test steps, wait for "tested working", only then commit. Do not ask "commit now?" first. Say plainly what was only compiled.
- **One design question at a time**, with a recommendation; apply the answer to every affected spec section before the next one.
- **Never stop or replace the user's running instance** (global hotkeys, possible unsaved state). Build to a scratch folder instead: `dotnet build src/DoableStack.App -o <scratch>`. A full `dotnet build` fails (MSB3027) while the app runs. Moving or renaming project folders needs the app closed: ask.
- Never run `ds` change commands against the live stack as a test. Never write to the real spool (`%LOCALAPPDATA%\DoableStack\spool`). Tests use temp folders; `Environment.GetFolderPath` ignores a changed `LOCALAPPDATA`. Never point a test at the real OneDrive folder.
- Commit only when asked. Trailer: `Co-Authored-By: Claude <model> <noreply@anthropic.com>`, naming the model that actually wrote the commit (e.g. `Claude Opus 5.5`). Screenshots in the repo root (`*.png`) are never committed. The line-ending (LF to CRLF) warnings are harmless.
- No `Ctrl+Alt` hotkeys (AltGr on Finnish layouts). Only https links. Secrets only in Windows Credential Manager.
- The user is not a native English speaker: prefer plain, common words in the UI and docs.
- **Live-test steps: short.** Three or four steps, one action each, and any answer that matters (Yes/No in a dialog) written *inside* that step, never in a warning above the list. Set up throwaway folders so a wrong click cannot touch the real stack. (A long list led to a wrong answer on 2026-12-20.)
- **Where development happens:** mostly on the user's Windows machine. A Linux machine with push access was used as an intermediary for bundles, CI and SonarQube work (2026-12-18 to 12-21); its `bin`/`obj` must never be shared with Visual Studio's (build there with `--artifacts-path` in a scratch folder).
- **Pull requests:** give every one a release-note label (`enhancement`, `bug`, `documentation`) and, for workflow or docs changes, `no-tag`. Merge only when the user says so.

## First things to do in a new session

1. Rebuild and run the tests: `dotnet test` (PowerShell, from the repo root).
2. If the repo folder was renamed, the app's old build output paths are stale: run `dotnet run --project src/DoableStack.App -- --replace` (the user starts it). Check that the tray icon, the hotkeys (`Win+Alt+Q` New task, `Win+Shift+Q` panel) and `ds stack` still work.
3. The user's `ds.exe` lives in `%LOCALAPPDATA%\DoableStack\bin` (on PATH). The command files are in `$env:USERPROFILE\.claude\commands\ds-*.md`; re-copy them from `claude-code/commands/` after any change.

## Not verified yet (needs the user's live check)

- **OneDrive pin**: `OneDriveLocator.TryPin` sets "Always keep on this device" on the data folder. Whether `attrib` shows `P` on the real folder was never confirmed.
- **Drag and drop** with the real mouse, and **behaviour on a real second machine** (the shared merge is only tested with several `QueueStorage` instances on one folder).
- Refusal paths of the Claude Code change commands in the real app (they are unit-tested): `/ds-move` on a task not in the stack, `/ds-place parallel` into a full Now, a wrong `--expect` word.
- **Fluent theme**: the themed controls use WPF's `ThemeMode`, which is marked experimental in .NET 10. If it misbehaves after an SDK update, remove the `ThemeMode` line in `Theme.cs`; the app falls back to the old look with only our own colours themed.
- Windows **high-contrast** themes are not handled.
- **Compaction on the real OneDrive folder** with several devices: a second device loading the snapshot, and the first real deletion of a closed month (January 2027).
- **The MCP tools in Claude Code's default permission mode** (the prompt on the first change) and whether Claude refrains from changes nobody asked for; the refusals of `place`/`move` into Now without `instructed_by_user` in the real app (unit-tested only).
- **A personal OneDrive** being picked (SPEC §10.26) **cannot be tested on the reference laptop**: its personal OneDrive is not signed in, so only the "company wins, leftover ignored" case could be checked there. Test the personal case on a machine where a personal account is signed in and no company one is: Settings should show "Personal OneDrive" and `<OneDrive>\Apps\DoableStack`.

## Known risks

- A host with a changing machine name creates one device folder per name.
- Compaction assumes two devices do not compact at the same moment (SPEC §10.24). If they do, OneDrive keeps a conflict copy of `snapshot.json`; a crossed compaction is detected and refused with "restart and try again".
- The purge period (30 days) is a constant and the archive cannot be switched off, although SPEC §6.5 first called both configurable.
- Old builds misread new op fields: update every machine together.
- A task number can be reused after a wrap or change after a simultaneous clash. The mitigations are the `--expect` word and a fresh `ds stack` read before every change.
- `NotifyIcon.Text` is limited to 127 characters (63 in old .NET Framework); long Now titles are cut.

## Backlog (nothing here is requested yet; pick with the user)

1. **Jira integration** (SPEC §7.5, §7.6): polling with an API token; status role plus board rank; never touches #1 Now. Site `m-files.atlassian.net`.
2. **Time tracking** (§6.3) and **history / "oops" recovery** (§6.4).
3. **Teams, Outlook and calendar through Graph** (§7.4): **blocked on an Entra app registration**, which is the user's own action, awaiting an admin go-ahead. Do not plan it until they report approval. New Outlook has no COM.
4. **Triage view** (§5.5): pre-select Bottom for low-priority (⬇) items.
5. Small UX ideas: a short grace delay before the panel hides on deactivation; editing notes in a detail pane; an optional clipboard-link suggestion in the New task box.
6. **GitHub PRs** from an explicit list of repositories (§7.4).
7. WPF versus WinUI 3 is still open (SPEC §8); no WinUI workload is installed here.

## Housekeeping ideas

- Tidy the remaining "queue" wording in the docs (CLAUDE.md, SPEC) toward "stack", where it means the user's stack. The storage code legitimately says "queue" (`QueueStorage`, `QueueReport`).
- Consider `.gitignore` entries for the screenshots the user drops in the repo root.
- The repository's home is `https://github.com/HQJaTu/DoableStack`, cloned here as `origin`. This machine can read it but not push, so work goes one way: commit on a local branch, ship it as a bundle, push it as a pull request on the machine with GitHub access, then `git pull` `main` here and delete the branch (CLAUDE.md, "Pull requests, tags and releases").
