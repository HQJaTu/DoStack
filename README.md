<p align="center">
  <img src="img/Logo%20ver3/DoableStack%20App%20Logo.png" alt="DoableStack logo" width="300">
</p>

# DoableStack

A Windows 11 system-tray app for people who juggle many tasks in a day. Work arrives from Teams, email, Jira and Claude Code; DoableStack keeps it in one personal **stack** so you always know what to do now and what comes next.

## How it works

- **Everything new lands in the Inbox.** Press `Win+Alt+Q` from anywhere, type one line, press Enter. Links are recognised (https only) and the window you came from is remembered as the source.
- **You decide the order.** The panel (`Win+Shift+Q`) shows the stack as levels: **#1 Now**, **#2 Next**, then the rest. A level holds 1–3 tasks of equal priority, a hard limit of three. When Now is empty, Next moves up.
- **Move tasks with one key**: `1` Now alone, `2` Now in parallel, `3` Next, `4` bottom, `D` done, `W` waiting on someone, `Del` drop, `E` edit, `Alt+↑/↓` move, `Ctrl+Z` undo. Drag and drop works too. Everything is reachable from the keyboard.
- **Every task has a short number** (`T17`) you can use in commands.
- **Shared across your PCs.** The stack is stored in your OneDrive (the company one on a work PC) and merged live between devices. Each device writes only its own files, so there are no sync conflicts.
- **Light and dark theme**, following Windows by default.

<p align="center">
  <img src="img/DoableStack%20-%20screenshot%201.png" alt="The DoableStack panel with one task in Now and eight in the Inbox" width="380">
  &nbsp;
  <img src="img/DoableStack%20-%20screenshot%202.png" alt="The DoableStack panel with the full stack: Now, two tasks side by side in Next, three more levels and the Inbox" width="380">
</p>
<p align="center"><em>Left: new tasks wait in the Inbox. Right: the same tasks placed in the stack.</em></p>

## Install

**[Get DoableStack from the Microsoft Store](https://apps.microsoft.com/detail/9NWSQGTCDX9G)**. This is the easiest way: the Store package is signed, so there is no SmartScreen warning, and the Store keeps it up to date.

Or install the MSI: download `DoableStack-<version>.msi` from the [latest release](https://github.com/HQJaTu/DoableStack/releases/latest) and run it. **Install** sets it up for you alone, with no admin rights (**Advanced** installs it for everyone). It adds a Start menu entry, starts with Windows, and puts `ds.exe` on your PATH for Claude Code. The MSI is not signed yet, so Windows SmartScreen may warn: choose *More info* → *Run anyway*. Upgrading is installing a newer MSI over it; uninstalling keeps your tasks.

Use one or the other, not both: two installed copies compete for the keyboard shortcuts and for `ds`.

## Claude Code

Claude Code can read and change your stack, in two ways. Both talk to the running app through `ds.exe` and follow the same rules: new tasks land in the Inbox, Claude changes what is in Now only when you ask, and `Ctrl+Z` in the panel undoes any change.

- **MCP server** (`ds mcp`): Claude uses the stack as tools whenever the conversation calls for it, with no special command. Ask "what's next?", "add that to my stack" or "mark T15 done". With DoableStack installed, set it up once:

  ```powershell
  claude mcp add --scope user doablestack -- ds mcp
  ```

  Start a new Claude Code session; `/mcp` lists the DoableStack tools.
- **Slash commands**: `/ds-add`, `/ds-later`, `/ds-now`, `/ds-next`, `/ds-stack`, `/ds-done`, `/ds-wait`, `/ds-note`, `/ds-place`, `/ds-drop`, `/ds-edit` and `/ds-move`, for when you want to say exactly what happens. They are files you copy from this repository.

Setup, the list of tools and commands, and which permissions to allow are in [claude-code/README.md](claude-code/README.md).

## Build and run from source

You need the .NET 10 SDK. In PowerShell, from the repository root:

```powershell
dotnet test
dotnet run --project src/DoableStack.App -- --replace
```

`--replace` asks a running copy to exit and takes over, so a rebuild is never blocked. The app has no console window; it lives in the tray.

## Project status

The local version (milestone M1) is in daily use and stable: the stack, the panel, quick add, the shared OneDrive storage, the MSI installer, and Claude Code through both the commands and the MCP server work. Some M1 features are still missing: time tracking, history and "oops" recovery, and recognising what kind of link was pasted. Not built yet: the Jira, Teams and Outlook integrations.

## More

- [spec/SPEC.md](spec/SPEC.md): the full specification and the decision log.
- [spec/TODO.md](spec/TODO.md): the handover: current state, what is unverified, what comes next.
- [DEVELOPMENT.md](DEVELOPMENT.md): for developers: pull requests, version tags and releases.
- [PRIVACY.md](PRIVACY.md): the privacy policy: what the app stores, where, and how to delete it.
- [CLAUDE.md](CLAUDE.md): guidance for working on the code with Claude Code.
- [claude-code/README.md](claude-code/README.md): Claude Code setup: the MCP server and the `/ds-*` commands.

The app icon is `img/Logo ver3/doablestack.ico`; the logo is [img/Logo ver3/DoableStack App Logo.png](img/Logo%20ver3/DoableStack%20App%20Logo.png). An earlier logo set, not in use, is in `img/Logo ver2`. The screenshots are `img/DoableStack - screenshot *.png`.
