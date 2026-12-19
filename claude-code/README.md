# Claude Code integration: `/ds-*` commands

Twelve commands to use the DoStack without leaving Claude Code (SPEC §7.4, step C1):

| Command | What it does |
|---|---|
| `/ds-add [text]` | Adds a task to the Inbox |
| `/ds-later [text]` | Adds a low-priority finding to the Inbox (shown with ⬇ in the panel) |
| `/ds-now` | Shows what is in #1 Now |
| `/ds-next` | "What's next?": Now and Next with notes, source and link, then offers to start |
| `/ds-stack` | The whole stack, waiting and inbox |
| `/ds-done [T17]` | Marks a task done |
| `/ds-wait [T17] <on whom>` | Moves a task to Waiting |
| `/ds-note [T17] [text]` | Appends a note to a task |
| `/ds-place [T17] now\|parallel\|next\|bottom` | Moves a task, like the panel keys `1` to `4`. Into Now only when you typed the command; a full Now (3 tasks) refuses `parallel` |
| `/ds-drop [T17]` | Drops a task (discards it without doing it) |
| `/ds-edit T17 <new title>` | Changes the title (fix a typo) |
| `/ds-move [T17] up\|down` | One step up or down the stack, like `Alt+↑/↓`. A move that changes what is in Now needs you to have typed it |

A task is named by its short number (`T17`, shown on every row and in every `ds` report). Numbers can be reused after a
wrap, so the change commands re-read the queue first and pass `--expect <word from the title>`: `ds` refuses if the
number now belongs to another task. Each change is journaled as made "via Claude Code", and `Ctrl+Z` in the panel undoes it.
Because they change your queue, Claude Code asks permission the first time you run each (allow it permanently if you like).
They need the app running and are never spooled.

`/ds-add` and `/ds-later` in detail:

- `/ds-add Need to fix SQL urgently` adds the text as typed.
- `/ds-add` with no text makes Claude write a title and notes from what you were just discussing.
- If DoStack is running, the task appears at once. If not, `ds` leaves it in
  `$env:LOCALAPPDATA\DoStack\spool` and the app adds it at its next start (it tells you with a balloon).
- `/ds-add` and `/ds-later` land in the Inbox. Only `/ds-place` and `/ds-move` reorder tasks, and anything that changes what is in Now happens only because you typed the command.
- `/ds-now`, `/ds-next` and `/ds-stack` only read, and need the app running (it holds the merged queue); if it is not running they say so.

## One-time setup (per machine)

Commands are for PowerShell. The `dotnet publish` and `Copy-Item` lines use paths relative to the repository root, so start with `cd` to your clone of this repository (a fresh terminal tab opens in your home folder). The PATH line works from anywhere.

1. Publish the command line tool to a folder on your PATH, and add that folder to your user PATH:
   ```powershell
   $bin = "$env:LOCALAPPDATA\DoStack\bin"
   dotnet publish src/DoStack.Cli -c Release -o $bin
   $user = [Environment]::GetEnvironmentVariable('Path','User')
   [Environment]::SetEnvironmentVariable("Path", (($user, $bin | Where-Object { $_ }) -join ';'), "User")
   ```
   Open a new terminal, then check with `ds add "test"` (it says Added, or Queued if the app is closed).
2. Copy the commands so they work in every repository (repeat after pulling new commands):
   ```powershell
   New-Item -ItemType Directory -Force "$env:USERPROFILE\.claude\commands" | Out-Null
   Copy-Item claude-code/commands/*.md "$env:USERPROFILE\.claude\commands\"
   ```

The app must be a build that includes the pipe server; restart it with `--replace`.

## How it works

`ds add`, `ds now`, `ds next`, `ds stack`, the change verbs and every MCP tool send one JSON line over the named pipe `DoStack.Agent.<user>` (current user only). The app validates it,
adds it on the UI thread and replies. The app stays the only writer of the queue. Only `https://` links are kept.

## MCP tools (`ds mcp`)

Besides the commands, `ds.exe` is an MCP server (SPEC §7.4 C4). With it, Claude uses the stack as tools when the
conversation calls for it, without a slash command: "what's next?", "add that to my stack", "mark T15 done".
The commands keep working; use whichever you like.

Set it up once per machine (it needs `ds` on the PATH, which the MSI installer does):

```powershell
claude mcp add --scope user dostack -- ds mcp
claude mcp list
```

`claude mcp list` should show `dostack: ds mcp - ✓ Connected`. In a session, `/mcp` lists its tools:

| Tool | What it does |
|---|---|
| `add_to_inbox` | Adds a task to the Inbox (`later: true` for a low-priority finding). Queued when the app is not running |
| `get_now`, `get_next`, `list_stack` | Read Now, Now and Next, or the whole stack |
| `append_note` | Appends a note to a task |
| `mark_done`, `set_waiting`, `place`, `move`, `drop`, `edit` | Change a task, like `/ds-done`, `/ds-wait`, `/ds-place`, `/ds-move`, `/ds-drop`, `/ds-edit` |

The same rules apply as for the commands. Tasks are named by number with an `expect` word from the title. Moving a
task into or out of Now needs `instructed_by_user`, which Claude sets only when you asked for the change. Every
change can be undone with `Ctrl+Z` in the panel. Reads and changes need the app running.

**Permissions.** Claude Code asks the first time each tool is used. The tools that only read or add to the Inbox can
be allowed for good (SPEC §7.4: Claude may read and add on its own). Keep the prompt for the tools that change tasks:
it is the lock. Add these to the `allow` list under `permissions` in `$env:USERPROFILE\.claude\settings.json`:

```json
"mcp__dostack__get_now", "mcp__dostack__get_next", "mcp__dostack__list_stack", "mcp__dostack__add_to_inbox"
```

In **auto mode** Claude Code does not prompt for a call that matches what you asked for, so "drop T18" runs at once without a prompt (seen 2026-12-19). The prompt then guards only the changes you did not ask for, and DoStack's own checks still apply: the `expect` word, and Now only with `instructed_by_user`.

## Upgrading from the old `wq` / `/wq-*` names

The app was renamed DoStack. The tool now lives in `DoStack\bin`, and since 2026-12-18 the data folders and the pipe are called DoStack too, so an old `ds.exe` cannot reach a new app: re-publish it whenever you update the app.
Publish it, move the PATH entry, and replace the old command files (PowerShell, from the repository root):

```powershell
$bin = "$env:LOCALAPPDATA\DoStack\bin"
$old = "$env:LOCALAPPDATA\WorkQueue\bin"
dotnet publish src/DoStack.Cli -c Release -o $bin
$user = [Environment]::GetEnvironmentVariable('Path','User') -split ';' | Where-Object { $_ -and $_ -ne $old -and $_ -ne $bin }
[Environment]::SetEnvironmentVariable("Path", (($user + $bin) -join ';'), "User")
Remove-Item $old -Recurse
Remove-Item "$env:USERPROFILE\.claude\commands\wq-*.md"
Copy-Item claude-code/commands/*.md "$env:USERPROFILE\.claude\commands\"
```

Open a new terminal tab and check with `Get-Command ds`, then start a new Claude Code session.
