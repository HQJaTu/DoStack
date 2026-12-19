<p align="center">
  <img src="img/Logo%20ver1/DoStack%20Logo.png" alt="DoStack logo" width="240">
</p>

# DoStack

A Windows 11 system-tray app for people who juggle many tasks in a day. Work arrives from Teams, email, Jira and Claude Code; DoStack keeps it in one personal **stack** so you always know what to do now and what comes next.

## How it works

- **Everything new lands in the Inbox.** Press `Win+Alt+Q` from anywhere, type one line, press Enter. Links are recognised (https only) and the window you came from is remembered as the source.
- **You decide the order.** The panel (`Win+Shift+Q`) shows the stack as levels: **#1 Now**, **#2 Next**, then the rest. A level holds 1–3 tasks of equal priority, a hard limit of three. When Now is empty, Next moves up.
- **Move tasks with one key**: `1` Now alone, `2` Now in parallel, `3` Next, `4` bottom, `D` done, `W` waiting on someone, `Del` drop, `E` edit, `Alt+↑/↓` move, `Ctrl+Z` undo. Drag and drop works too. Everything is reachable from the keyboard.
- **Every task has a short number** (`T17`) you can use in commands.
- **Shared across your PCs.** The stack is stored in your OneDrive (the company one on a work PC) and merged live between devices. Each device writes only its own files, so there are no sync conflicts.
- **Light and dark theme**, following Windows by default.

<p align="center">
  <img src="img/DoStack%20-%20screenshot%201.png" alt="The DoStack panel with one task in Now and eight in the Inbox" width="380">
  &nbsp;
  <img src="img/DoStack%20-%20screenshot%202.png" alt="The DoStack panel with the full stack: Now, two tasks side by side in Next, three more levels and the Inbox" width="380">
</p>
<p align="center"><em>Left: new tasks wait in the Inbox. Right: the same tasks placed in the stack.</em></p>

## Claude Code

`ds.exe` is a small command line tool that talks to the running app. With the `/ds-*` commands, Claude Code can add tasks to the Inbox (`/ds-add`, `/ds-later`), show what is next (`/ds-now`, `/ds-next`, `/ds-stack`) and, when you ask it to, change the stack (`/ds-done`, `/ds-wait`, `/ds-note`, `/ds-place`, `/ds-drop`, `/ds-edit`, `/ds-move`). Setup is in [claude-code/README.md](claude-code/README.md).

## Build and run

You need the .NET 10 SDK. In PowerShell, from the repository root:

```powershell
dotnet test
dotnet run --project src/DoStack.App -- --replace
```

`--replace` asks a running copy to exit and takes over, so a rebuild is never blocked. The app has no console window; it lives in the tray.

## Project status

An early prototype (M0): the stack, the panel, quick add, the shared OneDrive storage and the Claude Code commands work. Not built yet: Jira, Teams and Outlook integrations, time tracking, history recovery and an MCP server.

## More

- [spec/SPEC.md](spec/SPEC.md): the full specification and the decision log.
- [spec/TODO.md](spec/TODO.md): the handover: current state, what is unverified, what comes next.
- [CLAUDE.md](CLAUDE.md): guidance for working on the code with Claude Code.
- [claude-code/README.md](claude-code/README.md): the Claude Code commands.

The app icon is `img/Logo ver1/dostack.ico`; the logo is [img/Logo ver1/DoStack Logo.png](img/Logo%20ver1/DoStack%20Logo.png). A second logo set, not in use yet, is in `img/Logo ver2`. The screenshots are `img/DoStack - screenshot *.png`.
