# DoableStack: Product & Technical Specification

**Status:** Draft v0.2 · 2026-12-15 · all open questions resolved or deferred (§10); next step: M0 UX prototype
**Scope of this version:** Windows UX, the OneDrive file back end, and integrations (Jira, Claude Code, later Teams and GitHub). An Azure Function App and assignment by other people are described only so that current decisions don't block them.

---

## 1. Problem

Work requests arrive from many channels: Teams chats, Teams channel posts, email, things said out loud in a Teams meeting, hallway or ad hoc requests. Each channel has its own half-solution (flag an email, save a Teams message, scribble a note during a meeting), so the real list of open work is spread over 3–5 places and nowhere at all. The consequences:

- Requests are forgotten, especially verbal ones from meetings.
- There is no single place to decide *what to do next*.
- When several things run in parallel (waiting on someone, a long build, a review), it's hard to see what is actually in progress versus what is just blocked.
- When something is finally done, finding the original request again (to reply "done") takes time.

## 2. Product vision

A **lightweight, always-there Windows tray utility** that is the single queue for "things I've committed to do". It must be:

1. **Faster to add to than to forget.** A global hotkey opens the New task box in under 200 ms, with one line and Enter.
2. **Source-aware.** Each item remembers where it came from (the email, the Teams message, the meeting) and links back to it in one click.
3. **Priority is a stack, not labels, and it is mine.** What's on top is what I'm doing. Urgent work goes on top, and the interrupted work moves down one place. It never disappears. No "P1/P2/P3" inflation. Working across teams and pods, no project manager or Jira board orders my work as a whole, so **DoableStack is the single source of truth for what I do now and next**.
4. **Honest about parallel work.** Up to 3 tasks can share the top of the stack (#1) and are worked in parallel, all equally top priority. The limit of 3 is hard. Blocked work goes to *Waiting*, off the stack.
5. **Later, shared.** Other people can put requests into my queue. I keep control of the priority and they can see the status.
6. **Every kind of work counts.** Tickets, meeting requests, replies, reviews: a commitment is a task whether or not it has a ticket, and whether or not the ticket is mine (§4.6).
7. **Zero friction: no browser, ever.** The work queue is one hotkey or one tray click away and opens instantly. Daily use never requires opening a web page: no web UI to visit, and no "go to the website to triage". Web pages are only ever *targets* of "Open source". Every design choice is measured against this.

### Non-goals (Phase 1)
- Project management, Gantt charts, sprints, or team boards (Jira, Planner and similar already cover these).
- Rich document editing. Notes are short Markdown.
- Billing or detailed timesheets. Time is tracked automatically (time at #1 while the computer is active, §6.3), with a CSV export for hour reporting, but there is no manual timer UI.
- Mobile clients.

## 3. Users & key scenarios

**Primary user:** a knowledge worker or engineering lead on Windows 11 who lives in Outlook and Teams and has 5–30 open commitments at any time.

| # | Scenario | Expected experience |
|---|----------|---------------------|
| S1 | A colleague asks something in a Teams chat. | User presses the hotkey while the Teams window is in focus. The New task box opens with the source pre-filled as *Teams: chat with <name>*. User types "Send licensing numbers to Mika" and presses Enter. Done in about 3 seconds. |
| S2 | An email requires action. | User presses the hotkey while the email is open in new Outlook. The title is pre-filled from the window title (the subject). Optionally the user copies the email text or link first, and the app offers it from the clipboard. *(Phase 1 is copy/paste only; see §7.4.)* |
| S2b | A Jira issue needs work. | User copies the issue URL (or key, such as `PROJ-123`) and presses the hotkey. The app recognises the Jira link. From M2 on, it fetches the issue title and status. |
| S3 | In a Teams meeting someone says "can you check X by Friday?" | User presses the hotkey without leaving the meeting. The source is pre-filled as *Meeting: <meeting title>*, and the user types "check X fri". The due date is parsed as Friday. The New task box closes and focus returns to the meeting. |
| S4 | Start of the day: what do I do? | User clicks the tray icon. The flyout shows **#1 Now** (what I'm working on), the rest of the **stack**, and a count of untriaged **Inbox** items. User triages the inbox with the keyboard in under a minute. |
| S4b | An urgent request arrives in the middle of work. | User captures it, then presses `1` (*Now: solo*) on it in the flyout. It becomes #1. The two tasks that were in #1 move down together to #2. When the urgent task is done, they pop back up to #1. |
| S5 | A task blocks on someone else. | User marks it **Waiting** and enters "waiting on Anna, follow up Thu". It leaves the stack and frees its slot in #1. On Thursday a toast reminds the user. |
| S6 | A task is finished. | User marks it **Done** in the flyout. It moves to **History**. If it was alone in #1, the #2 level (one or more tasks) becomes the new #1 automatically. The app offers "Open source" to reply in the original thread. |
| S6b | Two intertwined tasks build one feature. | User puts both in the same level (for example, *Now: solo* on the first and *Now: in parallel* on the second), so they are worked in tandem. When both are finished, `Shift+D` marks the whole level done in one go. |
| S7 | Weekly review. | The main window shows History for this week, items older than N days, and Waiting items past their follow-up date. |
| S9 | A team member asks in Teams: "can we meet to review my plan?" The plan is in a Jira ticket assigned to *them*. | User captures it ("Review plan with Matti" plus the Teams link), and the kind is suggested as `meeting`. The Jira key in the message becomes a **reference** (no mirroring, no writes). In triage the user places it at *Next*. When it is worked on, **Create appointment** opens a pre-filled Outlook event. After sending, the task goes to **Waiting until the meeting date** and resurfaces that day. |
| S10 | While fixing a bug in Claude Code, the user notices a flaky retry test in another module. | User types `/ds-later` (no text). Claude writes the task ("Investigate flaky retry in VaultClientTests", with file:line, the failure output and a hypothesis) and puts it in the Inbox with the repository and session as its source. Under 5 s, no context switch. Later, `/ds-next` in a fresh session returns the #1 and #2 tasks with their Jira keys and notes, and Claude starts on #1. |
| S8 *(Phase 2)* | A colleague assigns me a request. | It appears in my Inbox as *Requested by Pekka*. I accept it and place it in my stack, or decline it, optionally with a comment. Pekka sees only its status and my comments. |

## 4. Core concepts

### 4.1 The stack

The to-do list is a **stack**. On a normal working day something is always being worked on. When urgent work arrives it goes on top, and the interrupted work moves down one place. **Nothing disappears.** The interrupted work is simply next in line and gets completed later.

```
            ┌──────────┐
 capture ──►│  Inbox   │  unprioritized, no position
            └────┬─────┘
                 │ triage: the user places it (§4.2)
                 ▼
   ┌───────────────────────────────────────────┐
   │ STACK                                     │
   │  #1  [A] [B] [C]   ← NOW: ≤ 3, all equal  │
   │  #2  [D]           ← NEXT                 │
   │  #3  [E] [F]       ← tandem / interrupted │
   │  #4  [G]                                  │
   │  …                                        │
   └───────┬────────────────────────▲──────────┘
           │ blocked                │ resume: the user places it again
           ▼                        │
      ┌──────────┐                  │
      │ Waiting  │──────────────────┘
      └──────────┘
   any state ──► Done (→ History) | Dropped
```

- **Stack:** an ordered list of **levels** #1, #2, #3, …
- **Level:** **1–3 tasks of equal priority.** Tasks in the same level are not ranked against each other. They are shown in the order they joined. A level is how **parallelism is planned**, at any depth of the stack. Two or three intertwined tasks that must be executed in tandem (for example, parts of one bigger feature) are placed in the same level and move up and down together. A group also forms when an interrupted #1 is pushed down intact.
- **Level labels:**
  - **#1 = Now** (also shown as "In progress"): what I am working on. All tasks in #1 are treated as **equally top priority**. In practice one of them usually gets most of the attention, but the app does not track that (there is no "focused" task).
  - **#2 = Next:** what becomes Now when #1 is finished.
  - **#3 and below:** no label, just their position.
- **Pop:** if #1 becomes empty while the stack still has tasks, the whole #2 level (one or more tasks) automatically becomes the new #1, and #3 becomes Next. There is always something on top.
- **Inbox:** captured but not yet decided. Inbox items are **unprioritized**: no level, no position. **Every new task lands here, always**, whether captured, dropped in, pasted, or (in Phase 2) requested by someone else. Capture never asks for a priority or a destination. *(Decided; see §10.2.)*
- **Waiting:** blocked on a person or event. It has a *waiting on* text and an optional *follow-up date*. A Waiting task is **off the stack**, so it frees its slot in #1. When resumed, the user places it again with the same actions as in triage.
- **Snoozed:** hidden until a date or time ("not before Monday"), then returned to the Inbox. Works from the Inbox or the stack. A snoozed stack task leaves the stack.
- **Done:** moves to **History**, a log of finished tasks with their completion time, source and time spent at #1.
- **Dropped:** also kept in History, marked as dropped. Dropped keeps a reason (optional), so that "I said no" is recorded.

### 4.2 Stack operations

| Operation | Effect |
|---|---|
| **Now: solo** (push) | The task becomes **#1 on its own**. Every level shifts down one place: the old #1 group becomes **#2, intact**, old #2 becomes #3, and so on. This is the "urgent thing arrived" case. |
| **Now: in parallel** (join #1) | The task joins #1 alongside the current tasks, if #1 has fewer than 3. If #1 is full, see §4.3. |
| **Next** | The task becomes its own level at **#2 (Next)**, directly below Now. The previous #2 becomes #3, and lower levels shift down. |
| **Join Next** | The task joins the existing #2 level (tandem with what is already Next), if it has fewer than 3. |
| **Bottom** | The task becomes its own level at the bottom of the stack. |
| **Place…** | The stack is shown. Dropping *between* levels creates a new level there. Dropping *onto* a level joins it (if it has room). |
| **Move up / down** (`Alt+↑/↓`, drag) | A task alone in its level swaps places with the neighbouring level. A task in a group leaves the group and becomes its own level directly above or below. |
| **Join** (drag onto a level) | The task joins that level, if it has fewer than 3 tasks. |
| **Done / Drop / Wait / Snooze** | The task leaves its level (Done and Drop go to History), and an empty level disappears. If #1 becomes empty, **#2 pops up to #1** and a toast shows "Now: …". If #1 still has tasks, nothing is pulled up automatically. |
| **Done: whole level** (`Shift+D`) | Marks every task in the level done at once. Meant for tandem tasks that finish together. On #1 this triggers the pop. |

All of these are available in Triage (for Inbox items), on any row in the flyout, and in the main window.

### 4.3 Parallel limit: hard limit of 3

- **No level may hold more than 3 tasks**, #1 included. Beyond 3, a person can no longer context-switch between the tasks effectively. *(Decided; see §10.3.)*
- The limit is **hard**: the app does not let a 4th task into a level. When the user tries (*Now: in parallel*, a drag, or *Join*), an inline prompt appears instead:

  ```
  #1 already has 3 tasks.
  [Enter] Make this #1 alone; the current three become #2   ← recommended, default
  [2]     Put it at #2 instead
  [Esc]   Cancel
  ```
  For a full level other than #1, the prompt offers "own level directly above" (default) and "own level directly below".
- **Recommended practice:** when something new must be started and #1 is full, make it #1 alone and let the current group drop to #2 as a whole. When it is done, the group pops back up together.
- The limit is **fixed at 3 and is not configurable**, now or later. A human cannot multitask well, and the tool should not make it easy to pretend otherwise.

### 4.4 Other priority rules

- **Due date** is separate from stack position. Items due today or overdue get a visual marker but are *not* moved automatically. The user decides. An optional setting, "float due items to top", exists for people who want that behaviour.
- No priority labels. Tags are allowed for filtering (`#customerX`), not for ranking.

### 4.5 Source

Every task has zero or one **source**:

| Source type | Captured data | "Open source" action |
|---|---|---|
| `email` | Phase 1: subject (window title or pasted), pasted text, an `outlook.office.com` / `outlook.cloud.microsoft` link if pasted. With Graph (§7.4): message id, sender, received time | Opens the pasted link in new Outlook or the browser. Without a link: copies the subject to the clipboard for a quick Outlook search |
| `jira` | issue key, URL, and from M2: summary, status, **board rank**, assignee (mirrored or referenced; see §4.6, §7.4 J1 and §7.5) | Opens the issue in the browser |
| `github_pr` | repository, PR number, title, author, review state (G1, later) | Opens the PR in the browser |
| `claude_code` | repository, branch, working folder, Claude Code session id (from `/ds-add`) | Opens a terminal in that folder and resumes the session (`claude --resume <id>`) |
| `teams_chat` | chat or channel name, sender, message deep link if available | Opens the deep link (`msteams:` or `https://teams.microsoft.com/l/message/...`) |
| `teams_meeting` | meeting title, start time, join/chat link if available | Opens the meeting chat |
| `url` | URL, page title | Opens in the default browser |
| `manual` | none (free-text "from whom" optional) | none |

There is also a **requester** (person) field, separate from source. It answers "who do I owe this to?" In Phase 2 it becomes a real identity.

### 4.6 Not all work is a ticket

DoableStack is **the** list of what to do and what to do next, besides one's own mind. It must hold **every kind of commitment** with the same weight as Jira tickets, for example:
- *"Can we meet to review my plan?"* A team member's request, where the related Jira ticket is **not assigned to me**. My task is to **set up the meeting**.
- Reply to someone, review a document or PR, give feedback, check something, prepare for a meeting.

**Task kinds.** A task has an optional **kind**. The kind changes nothing about priority. It only adds a one-click **next action**:

| Kind | Suggested when the title contains… | Next action |
|---|---|---|
| `task` (default) | n/a | none |
| `meeting` | "meet", "meeting", "call", "review … with", "sync" | **Create appointment:** opens a new event in Outlook (`https://outlook.office.com/calendar/deeplink/compose?subject=…&to=…&body=…`, which works for new Outlook and the web). The subject is the task title, the attendee is the requester's email if known, and the body holds the source and Jira links. With Graph (M5), the event is created directly and free/busy can be checked. |
| `reply` | "reply", "answer", "get back to" | **Open source** (the Teams thread or email) |
| `review` | "review", "check", "comment on" | Opens the linked item (PR, document, Jira ticket) |

**After the next action, the task flows naturally:** once the appointment is created, the app offers "**Scheduled → Waiting until <meeting date>**". The task leaves the stack, and on the meeting day it resurfaces (follow-up reminder). Then the meeting itself, or the follow-ups from it, can be worked on, marked done, or turned into new tasks.

**Jira references on non-ticket work.** A task can *reference* a Jira ticket that is not assigned to me (for example, the plan to review). A **reference** is not a **mirror**:

| | Mirrored ticket (assigned to me) | Referenced ticket (not assigned to me) |
|---|---|---|
| Created by | the J1 mirror, automatically | pasting a key/URL, browser-title detection, or manual linking |
| Jira decides existence and lifecycle (J2) | yes (but never Done → done; see J2) | **no.** The task is mine, and Jira only shows a status chip |
| Automatic positioning by Jira status | yes (planned work only) | **no** |
| **Any write to Jira** (priority, status) | per §7.5 | **never** |
| Becomes mirrored | n/a | automatically, if the ticket later gets assigned to me |


## 5. UX specification (Phase 1 focus)

Design language: **Windows 11 Fluent** (Mica/Acrylic backdrop, rounded corners, Segoe UI Variable, follows the system light/dark theme and accent color). Every action has a keyboard path, and the app is fully usable with the keyboard alone.

### 5.1 Surfaces overview

| Surface | Invoked by | Purpose |
|---|---|---|
| **Tray icon** | always present | Status at a glance, entry point |
| **New task** | global hotkey (default `Win+Alt+Q`, configurable), tray menu, middle-click on tray icon | Add a task in seconds |
| **Flyout** | left-click on tray icon, global hotkey (default `Win+Shift+Q`, configurable) | Daily driver: see and act on #1 Now, the stack, Waiting, Inbox |
| **Main window** | "Open DoableStack" in the flyout or tray menu; no default hotkey (can be assigned in Settings) | Full management: detail editing, search, history, review, settings |

**Hotkey rules** (decided; see §10.1):
- **No `Ctrl+Alt+…` defaults.** On AltGr keyboard layouts (Finnish, German, …) `Ctrl+Alt` is the same as AltGr, so such hotkeys would break typing. For example, `AltGr+Q` types `@` in the Finnish layout. Settings warns if the user picks a `Ctrl+Alt` combination.
- **No defaults that apps use themselves**, such as `Ctrl+Shift+Space` (non-breaking space in Word, parameter info in Visual Studio). A global registration would take the key away from those apps.
- **Fail loudly.** If `RegisterHotKey` fails at startup (the combination is reserved by Windows or taken by another app), show a notification and open the rebind dialog. Never fail silently. The tray menu always works as a fallback.
- Tested on Windows 11 (2026-12): `Win+Alt+Q` and `Win+Shift+Q` are free. `Win+Shift+Space/A/W`, `Win+Alt+W` and `Ctrl+Win+Q` are reserved by the OS. `Win+Alt+Space` is free but is the default for PowerToys Command Palette.
| **Toasts** | scheduled | Due dates, follow-ups, snooze expiry, daily planning nudge |

### 5.2 Tray icon

- The icon shows a **count badge**: the number of untriaged Inbox items, or nothing when the inbox is empty. Overdue items turn the badge red.
- **Tooltip:** three lines: `DoableStack`, `Now: <task 1> · <task 2>`, `2 in Inbox · 1 overdue`. All #1 tasks are listed (maximum 3). Windows allows 127 characters, so only the Now line is shortened; the name and the counts always show *(changed 2026-12-21: the name was missing)*.
- **Left-click** toggles the flyout. **Middle-click** opens New task. **Right-click** opens a context menu: *New task*, *Open stack*, *Pause notifications ▸ (1h / until tomorrow)*, *Settings*, *Exit*.
- Setup includes a hint for pinning the icon so it isn't hidden in the overflow (Windows 11 hides new tray icons by default).

### 5.3 New task

A small, centered, borderless popup (about 560 px wide) in the style of PowerToys Run.

```
┌──────────────────────────────────────────────────────────────┐
│ ＋  Send licensing numbers to Mika fri #sales                │
├──────────────────────────────────────────────────────────────┤
│ 📎 Teams · Chat with Mika Virtanen          [x remove]       │
│ 📅 Due Fri 18 Dec   🏷 sales                     → Inbox     │
└──────────────────────────────────────────────────────────────┘
  Enter = save to Inbox · Tab = more fields · Esc = cancel
```

Behaviour:
- **Context detection:** when the hotkey is pressed, the app records the foreground window *before* showing the popup:
  - **New Outlook** (`olk.exe`, which all users run) or OWA in a browser: parses the subject from the window title (best effort, most reliable when the email is open in its own window) and suggests it as the title if the input is empty. New Outlook has **no COM object model**, so sender and message ids come only from Graph later (§7.4).
  - Teams (new Teams, `ms-teams.exe`): parses the window title for the chat name or meeting title. A meeting window gives `teams_meeting`, otherwise `teams_chat`.
  - Browser: active tab title. The URL is taken only if the clipboard holds one (no browser extension in Phase 1). **Jira in the browser** is recognised from the title pattern `[KEY-123] <summary> - Jira` (confirmed in Edge, 2026-12). This gives a `jira` source with the key and summary without any copying. The issue URL is built from the configured Jira site. Edge's suffixes (`and N more pages - <profile> - Microsoft Edge`) are stripped. GitHub pull request titles (`… by <author> · Pull Request #N · org/repo`) are recognised the same way, as a `url` source.
  - The suggested source appears as a removable chip. It is never forced.
- **Clipboard assist (the main capture mechanism in the MVP):** if the clipboard changed in the last 60 s, the app classifies its content and offers it with one key (`Ctrl+L`):
  - Jira issue URL (`https://<site>.atlassian.net/browse/KEY-123`) or a bare issue key matching a configured project prefix: becomes a `jira` source.
  - Teams message or meeting link (`teams.microsoft.com/l/message/…`, `/l/meetup-join/…`): becomes a `teams_chat` or `teams_meeting` source.
  - Outlook link (`outlook.office.com/mail/…`, `outlook.cloud.microsoft/…`): becomes an `email` source.
  - Any other URL: becomes a `url` source.
  - Plain text (for example, a copied Teams message or email paragraph): the first line is offered as the title and the rest goes to the notes.
- **Inline parsing** (light, predictable, shown as chips so the user sees what was parsed):
  - Dates: `today`, `tomorrow`, `mon`…`sun`, `fri`, `next week`, `18.12.`, `dec 18`, `in 3d`. Locale-aware (Finnish date format supported).
  - `#tag`, `@person` (requester). There is no priority syntax: capture never prioritizes.
  - Parsing can be undone with Backspace on the chip, or escaped with a quote character.
- **Destination:** always the Inbox, with no choice offered. This keeps capture to one decision ("what is it?") and leaves prioritizing to triage. To act at once, the user opens the flyout (`Win+Shift+Q`), where the new item is at the top of the Inbox section, and presses `1` (*Now: solo*) or `2` (*Now: in parallel*).
- **Focus return:** after save or Esc, focus returns to the previous window. This is essential during meetings.
- **Multi-line paste:** pasting several lines offers "Create 4 tasks?"
- **A draft is never lost by leaving** *(decided 2026-12-16)*: clicking away (to copy a link, say) only hides the box. The text, and the source chip of the window it was started from, are kept, and the next open shows "Draft kept from earlier". Only **Enter** (saves) and **Esc** (an explicit discard) clear it.
- **Drag and drop:** the popup and the flyout accept dropped files (`.eml`/`.msg`: subject and sender are parsed), URLs and text. Whether new Outlook supports dragging a message out directly is to be verified in M0. If it doesn't, copy/paste is the path.

Performance target: from hotkey to visible, ready-for-input popup in **≤ 150 ms** (the window is pre-created and kept hidden).

### 5.4 Flyout (daily driver)

Anchored above the tray, like the Windows 11 quick settings. Size about 400 × 640 px, resizable height, remembered.

```
┌─────────────────────────────────────────┐
│ DoableStack                 🔍  ＋  ⤢  ⚙ │
├─────────────────────────────────────────┤
│ #1 NOW                             2/3  │
│ ▸ Review Q1 pricing deck  📎 Email ⏱0:42 │
│ ▸ Fix import bug #1423    📎 Teams ⏱1:10 │
├─────────────────────────────────────────┤
│ #2 NEXT                                 │
│    ┃ Prepare demo env                   │
│    ┃ Update onboarding doc              │
├─────────────────────────────────────────┤
│ #3   Send licensing numbers  📅 Fri  📎   │
│ #4   Reply to partner RFP    📅 today ⚠  │
│ …    +7 more                            │
├─────────────────────────────────────────┤
│ WAITING  2                              │
│ ⏸ Contract review — Anna · f/u Thu       │
├─────────────────────────────────────────┤
│ 📥 Inbox: 4 to triage      [Triage ▸]   │
└─────────────────────────────────────────┘
```

Interactions:
- Section headers: **#1 NOW** and **#2 NEXT** have labels. #3 and below are an unlabelled list. A level with several tasks is drawn as a bracketed group (┃). #1 shows a counter `n/3` and the time each task has spent at #1.
- **Hover or select** a row to show quick actions on the right: ⤒ Now: solo, ⇉ Now: in parallel, ⏳ Wait, ✓ Done, ⋯ (Next, Join Next, Bottom, Place…, Done whole level, Snooze, Drop, Open source, Edit).
- **Keyboard** (the same keys for Inbox and stack rows): ↑/↓ select, `Enter` open details, `1` Now: solo, `2` Now: in parallel, `3` Next (own level at #2), `Shift+3` Join Next, `4` Bottom, `P` Place…, `Alt+↑/↓` move up/down, `D` done, `Shift+D` done whole level, `W` waiting (asks for "on whom / follow-up"), `S` snooze, `O` open source (an https link only, §10.20), `E` or `F2` (or double-click) edit the title, `Del` drop, `/` search, `N` new. Every task row shows its short number (`T17`, §10.21).
- **Right-click menu** (implemented): right-clicking a task selects it and opens a menu with the same commands, each with its key shown beside it (Now alone/parallel, Next, Join Next, Bottom, Done, Done whole level, Waiting, Drop, Edit, Open link, Move up/down), then Add, Undo, Settings and Quit. Right-clicking empty space shows only the last group. A command that is unavailable is greyed out. The menu and the keys share one code path, so they cannot drift apart.
- **Drag** a row *between* levels to make it a level of its own, *onto* a level to join it, or to the Waiting section. The parallel limit (§4.3) applies, and a full level shows a "full" indicator while dragging.
- When #1 empties and #2 pops up, the moved rows highlight briefly so the change is visible.
- Clicking a row expands it in place (accordion) to show notes, source, due date and requester. Editing in place is allowed.
- **Adding must be discoverable** *(decided 2026-12-16)*: the hotkey is not the only way in. The flyout's title bar has a visible **＋ New task** button, and `N` or `+` (main keyboard or numpad) does the same with the panel focused; both open New task. The tray menu and middle-click also open it. A capture started from the flyout has no source chip (the flyout is not a source).
- The flyout is **movable and resizable** *(decided 2026-12-16)*: the bottom-right corner is where virtually all notification toasts appear, so a fixed position is not acceptable. A draggable title bar and resizable edges are required. The position and size are remembered per machine (`%LOCALAPPDATA%\DoableStack\window.json`), and a saved position that is off-screen (an unplugged monitor) falls back to the bottom-right default, which is fine as a default. Open items: remember a position per monitor, and DPI handling on mixed-scaling setups.
- The flyout **hides on focus loss** (like system flyouts). A **pin** button (📌 in the title bar) keeps it open and on top, which is useful during a working session. Esc and the hotkey still close it.
- **Quitting must not depend on the tray icon**, because toasts can cover it. Implemented: `/exit` and `/restart` typed alone in the New task popup (also `/compact`, which runs compaction now, §6.5) (anything longer, like `fix /exit handler`, is an ordinary task), `Ctrl+Q` in the panel, and `--replace` (§7.1). The panel footer and the capture hint show them.
- The **⤢** button opens the main window.

### 5.5 Triage mode

Opened from "Triage ▸". It shows one Inbox item at a time, as a card:

```
┌─────────────────────────────────────────┐
│ Triage  2 / 4                           │
│                                         │
│ Check SSO config for Contoso            │
│ 📎 Meeting · Weekly sync (today 10:00)   │
│ 👤 Pekka                                 │
│                                         │
│ [1] Now: solo     [2] Now: parallel 2/3 │
│ [3] Next (#2)     [4] Bottom of stack   │
│ [P] Place…        [W] Waiting…          │
│ [S] Snooze…       [D] Done already      │
│ [J] Create Jira ticket (assigned to me) │
│ [Del] Drop        [E] Edit   [→] Skip   │
└─────────────────────────────────────────┘
```

Single-key decisions, using the same keys as the flyout. Target: a five-item inbox triaged in under 60 s. "Place…" shows the stack, so the card can be dropped between levels (new level) or onto a level (join). `[2]` shows how full #1 is. When #1 is full, it brings up the limit prompt (§4.3). Skipped items stay in the Inbox.

Inbox items also appear (newest first) in the flyout's Inbox section, which expands from the "📥 Inbox: N" line. There they can be acted on with the same keys without entering Triage mode. This is the fast path for urgent items.

### 5.6 Main window

A standard window (Mica), with a left navigation pane and a list and detail layout.

- **Navigation:** Stack (#1 Now, #2 Next and all levels), Waiting, Inbox, Snoozed, History (Done and Dropped, filterable, grouped by day), All, plus saved filters by tag or requester.
- **List:** dense rows with title, state, source icon, requester, due date and age. Columns can be sorted, but the **Stack view is always in stack order**, with groups bracketed as in the flyout.
- **Detail pane:** title, state, notes (Markdown with a simple preview), checklist (optional subtasks, flat, with no nesting), source card with an "Open" button, requester, due date, follow-up date, tags, and an activity log (state changes with timestamps).
- **Search:** instant full-text search over title, notes, source subject and requester (in memory; the data set is small).
- **Review view:** History for this week, aging items (stack items below #1 that haven't moved for 14 days), Waiting items past follow-up, #1 tasks untouched for more than 2 days, Jira tickets that are *In Progress* in Jira but have been outside #1 for more than 7 days, and tasks with a "Done in Jira" badge still open. This view supports a weekly review habit.
- **Settings:** hotkeys, start with Windows, notification preferences, working hours (toasts only within working hours), daily plan nudge time, theme override, data folder, export and import, and **Integrations** (Jira and GitHub scopes with own/others classification, the status → role mapping, credentials; §7.6).

### 5.7 Notifications (Windows toasts)

| Trigger | Toast | Actions |
|---|---|---|
| Due today (at the start of working hours, combined into one toast) | "3 items due today" | Open, Dismiss |
| Overdue | "Reply to partner RFP is overdue" | Done, Snooze 1h, Tomorrow, Open |
| Follow-up date reached (Waiting) | "Follow up with Anna: Contract review" | Open source, Resume, Snooze |
| Snooze expired | "Back in Inbox: Update onboarding doc" | Open |
| Daily plan nudge (optional) | "4 items in Inbox. Plan your day?" | Triage |
| #1 emptied, #2 popped up | "Now: Prepare demo env, Update onboarding doc" | Open |
| #1 idle (optional) | "Fix import bug has been in #1 for 3 days without changes" | Move down, Open |

Toasts respect Windows Focus / Do Not Disturb, the app's own "pause notifications" setting, and working hours.

### 5.8 Accessibility & polish
- Full keyboard operation and visible focus.
- Screen reader names on all controls (UI Automation).
- High-contrast theme support.
- **Dark and light themes:** built in the prototype (2026-12-18). The default follows the Windows app mode live; Settings can force Light or Dark (stored per machine in `settings.json`). Windows high-contrast themes are still not handled.
- Correct rendering at 100–200% DPI and on multiple monitors (the flyout appears on the monitor that holds the taskbar being clicked).
- English UI first. Strings are externalized for later localization (Finnish).

## 6. Data model and back end

### 6.1 Entities

All entities use **GUID ids**, **UTC timestamps**, a **monotonic `version`**, and **soft delete** (`deleted_at`), so a cloud sync can be added later without migrating identities.

```
Task
  id                GUID
  title             text (required, ≤ 300)
  notes             text (markdown)
  state             enum: inbox | stack | waiting | done | dropped
  level_id          → StackLevel?   -- set if and only if state = stack
  joined_level_at   datetime?       -- display order within a level (no rank inside a level)
  due_at            datetime? (date-only flag)
  snoozed_until     datetime?
  waiting_on        text?
  follow_up_at      datetime?
  drop_reason       text?
  requester_id      → Person?
  owner_id          → Person   -- "me" in Phase 1; real identity in Phase 2
  created_at, updated_at, completed_at?
  first_at_now_at   datetime?       -- first time the task reached #1
  deleted_at?       datetime
  version           int64
  origin            enum: local | jira | agent | remote   -- who created it
  kind              enum: task | meeting | reply | review   -- adds a one-click next action (§4.6)
  jira_key          text?    -- mirrored or referenced Jira ticket
  jira_link_mode    enum?: mirrored | reference   -- reference = not assigned to me: read-only, never written (§4.6)
  jira_rank         text?    -- last known board rank (LexoRank); compared only within one project (§7.5)
  jira_status       text?    -- last known Jira status name
  jira_role         enum?: todo | in_progress | qa | done   -- from the status-role mapping (§7.5)
  pinned            bool     -- user override: exempt from automatic Jira positioning
  jira_synced_at    datetime?

StackLevel
  id                GUID
  rank              text   -- fractional index (LexoRank-style); lowest rank = #1.
                           --   Cheap inserts and merge-friendly sync.
  created_at, updated_at, deleted_at?, version
  -- invariants: 1..3 live tasks per level (hard limit, enforced in TaskService);
  --             an empty level is deleted; position "#n" is derived, never stored

TaskSource (0..1 per task)
  task_id, type (email|teams_chat|teams_meeting|url|manual)
  display_text, link, external_id (EntryID / message-id / Teams message id),
  sender, occurred_at, raw_context (json), attachment_path?

ChecklistItem   id, task_id, text, is_done, rank
Tag             id, name ; TaskTag(task_id, tag_id)
Person          id, display_name, email?, external_id?   -- free text in Phase 1
ActivityEntry   (derived from the op log; §6.2)   at, kind (created|state_changed|edited|moved|entered_now|left_now|popped|...), data
Setting         key, value(json)
IntegrationScope id, integration (jira|github), key (project key | org/repo),
                ownership (own|others), monitored bool   -- §7.6
```

`ActivityEntry` is not stored separately. It is **derived from the operation log** (§6.2), which is the single record of everything that happened.

### 6.2 Back end: files in OneDrive *(decided; see §10.8)*

DoableStack is a **personal tool with a very light back end**: plain files in the user's **OneDrive**: the company one (OneDrive for Business) on a work machine, a personal one on a home machine (§10.26). There is no server, no database engine and no account to create. OneDrive provides off-device durability, multi-device sync and, with the company OneDrive, company-tenant data residency. A real service (an Azure Function App with a REST API) can come later (§7.3) without changing the data model.

**Location:** by default `<detected OneDrive folder>\Apps\DoableStack\` (was `Apps\DoStack` until 2026-12-20, §10.30, and `Apps\WorkQueue` before 2026-12-18, §10.25). The folder is pinned as **"Always keep on this device"** (`attrib +P`), so Files On-Demand never turns the files into cloud-only placeholders. If no signed-in OneDrive is found, the app uses `%LOCALAPPDATA%\DoableStack\data\` and tells the user that nothing syncs. The user can **choose another folder in Settings** (§10.18).

**Which OneDrive folder** *(decided; see §10.18, §10.26)*. The app **detects** a working OneDrive; the user does not have to configure one. A profile can hold two OneDrive folders: a personal one (`OneDrive`, Microsoft account) and the company one (`OneDrive - <Company>`), and either can be a leftover of an account that is no longer signed in. The app never guesses from folder names. It asks the OneDrive client's own record (`HKCU\Software\Microsoft\OneDrive\Accounts\*`); an account counts only if it is listed there and its `UserFolder` exists on disk. In this order:
1. A signed-in **Business** account (`Accounts\Business*`). Several business accounts: the one `%OneDriveCommercial%` names, else the most recent `LastSignInTime`.
2. Otherwise `%OneDriveCommercial%`, if that folder exists.
3. Otherwise a signed-in **personal** account (`Accounts\Personal`): a home machine. Several: the most recent `LastSignInTime`.
4. Otherwise local storage.

So a work machine with both accounts uses the company OneDrive (the work stack stays in the company tenant), and a home machine uses the personal one. A folder called `OneDrive` with no matching account entry is treated as a leftover. Verified on the reference laptop: both folders exist on disk, only `Business1` is registered, and `OneDriveCommercial` agrees.

**Settings** *(machine-specific, `%LOCALAPPDATA%\DoableStack\settings.json`)*: the storage folder (empty = default). Changing it copies the existing data to the new folder, uses data already in the target if it has any (after confirmation), and restarts the app. ~~It leaves the old folder untouched.~~ *Superseded 2026-12-20 (§10.29):* after a copy it asks whether the old folder keeps a copy or is deleted. A custom folder that cannot be written falls back to the default with a visible warning.

**Why not one file or a SQLite database on OneDrive:** OneDrive syncs whole files and does not lock them across devices. A single shared file written from two devices produces conflict copies (`workqueue-LAPTOP2.json`), and a SQLite file can be corrupted by partial sync. The design therefore ensures that **no op file is ever written by more than one device**. The two exceptions are written rarely, by the device that compacts (§6.5): `snapshot.json` and the archive *(decided 2026-12-18, §10.24)*. If two devices ever write one of them at the same moment, OneDrive keeps both as a conflict copy, so nothing is lost:

```
DoableStack\
  devices\<device>\                <device> = the machine name (stable even if local settings are lost)
    device.json                    format version, device name (written once, by this device only)
    ops-2026-12.jsonl              append-only operation log (one file per device per month)
    time-2026-12.jsonl             time segments (§6.3)
  snapshot.json                    shared snapshot written by compaction (§6.5); any device may write it
  archive\done-2026.jsonl          one-line summaries of purged tasks (§6.5), appended by the device that compacts
```

- **Operation log (event sourcing):** every user action and integration change is one JSON line: `{seq, hlc, op:{type, at, id, …}}`. Text edits carry the **full new value** (not a diff), which keeps history trivial (§6.4). `hlc` is a hybrid logical clock (wall-clock milliseconds plus a counter, text form `000000000000-0000` in hex), which gives one total order across devices even when their clocks disagree: a device that has seen another's op always stamps later. The merge order is `(hlc, device name, seq)`. **Ops describe intent in terms of task ids, never positions** *(decided 2026-12-16, §10.19)*: "join the level that contains task X", "place before the level that contains X", "finish the level that contains X", "Now: solo", "join whatever is #1". A position ("level 2") would mean something else once other devices' ops are interleaved; an id cannot. Ids and timestamps are carried in the op, never generated during replay, so every device that replays the same ops reaches the same state. Op types are strings and unknown ones are ignored, so a newer log never breaks an older app. Format-1 lines (no `hlc`, positional ops) still load: the stamp is derived from `at`.
- **State = replay of every device's ops, merged in order** *(implemented)*. This is deterministic, so every device computes the same state. Inbox, Waiting and History are ordered by a timestamp on the task (newest first), not by arrival, so order does not depend on merge order. **Conflicts:** two devices acting on the same task are resolved by merge order (the later op wins). If two devices fill the same level at once, the later task gets **its own level directly below** instead of being lost (the §4.3 split), identically on every device. A capture seen twice is one task. **Undo** is a normal op, `Restore`, listing the tasks it puts back and where they were (their level mates, the level that followed, their slot); it touches only the tasks of the undone action, so it never undoes another device's work (the spec's "compensating ops", §6.4).
- **Writes:** append one line and flush to disk (well under 1 ms); the file is opened and closed per op so OneDrive is never blocked by a long-held handle. Only this device's op files are ever written (compaction also writes the shared snapshot and archive and deletes old op files, §6.5). A line torn by a crash is skipped and counted, and the next op starts on a fresh line. If a write fails, the user is told, the change stays in memory (and in the merged order, so a rebuild keeps it) and is written when saving works again. Startup loads the **shared snapshot** (§6.5) and replays only the ops it does not contain. *(The first plan was a per-device snapshot at a clock watermark; superseded 2026-12-18 by one shared snapshot, §10.24.)*
- **Reads:** the whole state lives **in memory**: hundreds of tasks, a few MB at most. Search is in-memory, so no database or FTS index is needed. A `FileSystemWatcher` on `devices\*` (debounced 1 s) plus a **60 s poll as a fallback** picks up other devices' ops as OneDrive syncs them (seconds to minutes). New ops that sort after everything applied are simply applied; ops that arrive from "before" something already applied (a device that was offline or whose files synced late) rebuild the state from the merged log, keeping the local undo history. Each unchanged file is served from a cache by length and write time, so polling is cheap.
- **Size:** an op is about 300 bytes. At about 200 ops a day that is roughly 60 KB a day before compaction (§6.5).
- **Never in OneDrive:** credentials (they stay in Windows Credential Manager, §7.4).
- **Settings** that should follow the user (UI preferences, integration scopes, status mapping) live in the op log as `SetSetting` ops. Machine-specific settings (hotkeys, window positions) stay in `%LOCALAPPDATA%`.

### 6.3 Time tracking

The back end logs **how much time each task actually got**, excluding time when the laptop was asleep or nobody was at it (nights, weekends, lunch).

- **What counts:** time while a task is in **#1 Now** *and* the computer is **active**.
- **What is excluded automatically:**
  - **sleep and hibernate** (`PowerModeChanged` Suspend/Resume);
  - **a locked session** (`SessionSwitch` Lock/Unlock);
  - **sign-out and shutdown**;
  - **wall-clock gaps** found by a 60 s heartbeat: a jump of more than 2 min means the machine was asleep. This catches Modern Standby cases where events are missed.
- **Idle but unlocked** (no input for more than 15 min, configurable): the clock **holds**. On return, a small prompt asks "Away 42 min. Count it for *Fix import bug* and *Review deck*? [Yes] [No]". It asks rather than assumes, because a meeting without keyboard use is still work.
- **Parallel tasks:** when 2–3 tasks share #1, each one records the full **elapsed time at #1**. Reports also show an **attention share** (elapsed time ÷ number of #1 tasks), so a day doesn't add up to 3× its length.
- **Storage:** segments `{start, end, taskIds[], endReason}` in the per-device `time-*.jsonl`.
- **Where it is shown:** today's time per task in the flyout (⏱), and totals and per-day breakdown in the detail pane.
- **Corrections:** segments can be corrected or added by hand in the detail pane, for example "worked 1 h on this on my phone".
- **Export:** a CSV time report (per day × task, with Jira keys) for hour reporting.

### 6.4 History and "oops" recovery

Because everything is an operation, **every task has a complete history**: when it was created, triaged, moved, put into Now, paused, and every **version of its title and notes**.

- **While editing:** normal multi-level `Ctrl+Z` / `Ctrl+Y` in every text field.
- **"Oops, I removed all the text":**
  - **Guard:** if one edit removes more than 80% of a title or notes, a banner appears for 30 s: "Notes cleared. [Undo]".
  - **Text history:** the detail pane has *Text history*, which lists every saved version of title and notes with timestamps and a preview. One click restores a version. The restore is itself a new edit, so it can be undone too.
  - Versions are saved when focus leaves the field or after 10 s without typing. Bursts of typing coalesce into one version.
- **Undoing actions:** `Ctrl+Z` in the flyout or main window undoes the last action (a move, done, drop, waiting, a Jira-driven reposition), up to 20 steps per session. It works by writing compensating ops; the log is never rewritten.
- **Deleted or dropped tasks** can be restored from History until they are purged (§6.5).

### 6.5 Retention and purge

The back end is kept small by **purging finished work**.

- **Done and Dropped** tasks stay in History for **30 days** and are then purged: they disappear from state at the next compaction, and their ops go when the old op files are deleted. *(The spec said "configurable"; for now it is a constant, `Retention.PurgeAfterDays`. A setting comes only if someone needs it.)*
- **Archive line:** before purging, one line per task is appended to `archive\done-<year>.jsonl`: id, number, title, state, source text and link, created and completed dates (total time is added when time tracking exists, §6.3). That is about 200 bytes a task, so "when did I do that?" still works after the purge. Two devices compacting from the same snapshot can write the same task twice, so readers keep one line per id. *(The "can be switched off" option is not built; it is always on.)*
- **Compaction** *(implemented 2026-12-18; decided in §10.24)* runs at startup when the snapshot is more than 30 days old ("monthly") or missing, and on demand: `/compact` in the New task box, or **Compact now** in Settings (for mouse users). **Any device can compact**; there is one shared snapshot:
  1. Start from the newest `snapshot.json` on disk. If another device wrote a newer one since this device loaded, that one is the starting point. If the two cannot be ordered (each knows ops the other does not, so two compactions crossed), stop and ask the user to restart.
  2. Write a new `snapshot.json` (through a temporary file) with the merged state of every known op, minus the done and dropped tasks to purge, which go to the archive first. The snapshot records, **per device, the last op sequence number it contains** (each device numbers its ops 1, 2, 3 … without gaps). Only an unbroken run of numbers is included: an op after a gap (a file not fully synced) waits for the next compaction.
  3. Delete op files, **of any device**, that the **previous** snapshot (the one on disk before step 2) fully contained, for months before the current one. Nobody appends to a closed month, and deleting one step behind means a file goes only after a snapshot covering it has been on disk for everyone. A file with unreadable lines is kept.
- **Loading:** state = snapshot + every op it does not contain (sequence number above the snapshot's number for that device), replayed in merge order (§6.2). An op that arrives late, from "before" the snapshot, is applied on top of it, never lost. A device whose own files were deleted continues numbering after the snapshot's number for it. A snapshot that exists but cannot be read stops the loading with a visible error, because carrying on without it would show a stack with work missing.
- **Silent devices** do not block anything: compaction does not wait for other devices (this replaces the 90-day retirement). **Older builds** cannot read the snapshot, so op files are kept while a device whose `device.json` declares a format below 3 has written ops in the last 90 days; the result says which device to update.
- **Text history of open tasks** is trimmed to the latest 20 versions per field once a version is older than 90 days.
- **Expected steady size:** well under 10 MB.

## 7. Architecture

### 7.1 Phase 1: local

```
┌────────────────────────── DoableStack.exe (single process) ──────────────────────────┐
│  UI layer (WinUI 3)                                                                 │
│    TrayIcon · QuickCaptureWindow · FlyoutWindow · MainWindow · ToastService         │
│        │ MVVM (CommunityToolkit.Mvvm)                                               │
│  Application layer                                                                  │
│    TaskService (commands: Capture, NowSolo, NowParallel, Place, Move, Wait, Done …) │
│    QueryService · ReminderScheduler · CaptureContextProvider · CaptureParser        │
│        │ interfaces: ITaskStore, IClock, ISourceResolver, IIntegration               │
│  Infrastructure                                                                     │
│    OpLogStore (OneDrive files) · TimeTracker · WindowTitleContextProvider · ClipboardClassifier ·             │
│    GlobalHotkeyService · StartupRegistration · CredentialStore                      │
│    Integrations: JiraAdapter (M2) · AgentPipeServer for ds.exe/MCP (M4) ·           │
│                  GraphAdapter (M5)                                                  │
└─────────────────────────────────────────────────────────────────────────────────────┘
        ▲ named pipe
   ds.exe  (MCP server over stdio for Claude Code, plus CLI)
```

**Single instance and updates:** the app is single-instance. `DoableStack.exe --replace` asks the running instance to exit (named event), waits for it to release the instance lock (named mutex), then takes over. It is used for rebuilds during development and is the hook for a future self-update. A second launch without the flag exits.

**Key rule:** the UI talks only to the application layer, through *commands* and *queries* whose shapes match the future REST API (`POST /tasks/{id}/now-solo`, `POST /tasks/{id}/place {before|onto: levelId}`, and so on). Phase 2 swaps `OpLogStore` (OneDrive files) for an API-backed store that pushes the same ops to the Function App (§7.3), with no UI changes.

### 7.2 Technology choices (proposed)

| Concern | Choice | Notes |
|---|---|---|
| Runtime | .NET 9 (LTS .NET 10 when available) | |
| UI | **WinUI 3 / Windows App SDK** | Native Fluent look, Mica. Tray via **H.NotifyIcon.WinUI**. *Alternative:* WPF + WPF-UI if tray and flyout positioning in WinUI proves painful. Decide after the UX spike (M0). |
| MVVM | CommunityToolkit.Mvvm | |
| Storage | Plain JSON Lines files in the detected OneDrive (§6.2), with the state held in memory | No database engine. `System.Text.Json`. Search is in-memory |
| Global hotkeys | Win32 `RegisterHotKey` | Conflict detection, with a prompt to rebind |
| Outlook context | Window title of new Outlook (`olk.exe`) plus clipboard | New Outlook has no COM. Graph in M5 (§7.4) |
| Teams context | Foreground window title (UI Automation, best effort) plus clipboard | Graph in M5 for real deep links and meeting context |
| Jira | `HttpClient` against the Atlassian Cloud REST API v3 | API token, with OAuth 3LO if required |
| Claude Code | `ds.exe` built with the official C# MCP SDK (`ModelContextProtocol`), talking to the app over a named pipe | Same executable serves as the CLI |
| Microsoft Graph | Microsoft.Graph SDK + MSAL with the WAM broker | Needs an Entra app registration and admin consent for some scopes |
| Secrets | Windows Credential Manager (`CredWrite`/`CredRead` or `PasswordVault`) | Never in the OneDrive files or settings |
| Toasts | Windows App SDK `AppNotificationManager` | Action buttons route back into the app |
| Packaging | ~~MSIX (per-user, no admin), plus winget manifest~~ **MSI** (WiX; per user with no admin rights, or for everyone), built on a GitHub release (§10.27); **MSIX** for the Microsoft Store (§10.31) | ~~Startup task via MSIX `StartupTask`~~ Autostart via the `Run` registry key |
| Single instance | Windows App SDK `AppInstance` redirection | A second launch opens the flyout |
| Logging | Serilog to a rolling file in `%LOCALAPPDATA%\DoableStack\logs` | No telemetry in Phase 1 |

### 7.3 Later: Azure Function App (direction, not commitment)

The OneDrive back end (§6.2) is deliberately the whole back end for the MVP and for personal use. A service is needed only for things a personal OneDrive folder cannot do: **other people requesting tasks from me**, server-side Jira and GitHub webhooks instead of polling, and Teams message-extension callbacks.

```
 DoableStack (Windows)  ──HTTPS/REST (+ push)──►  Azure Function App (company subscription)
   in-memory state                               ├─ REST API: POST /ops, GET /changes?cursor=…
   op log = outbox                               ├─ Storage: Azure Table / Blob (the same op log + snapshots)
                                                 ├─ Entra ID auth (same app registration as M5)
                                                 ├─ Webhooks: Jira, GitHub → change feed
 Teams message extension  ─────────────────────► └─ Notifications to requesters (Teams, email)
```

- **Same model, new transport:** the client already writes ordered ops with HLC timestamps. The Function App stores the same ops and serves a per-user change feed. Migration means uploading the existing op log once. Conflict rules are unchanged (last writer wins per field, level split above 3).
- **Hosting:** the company's Azure subscription and Entra tenant, the same as OneDrive's data boundary.
- **Assignment model:**
  - Anyone in the tenant can **request** a task from me. It lands in my Inbox with `origin = remote` and requester = them.
  - I can **Accept** (I place it in my stack with the usual triage actions) or **Decline** (with a reason). Either way, and at any time later, I can add a **comment** ("I'll get to this after the release", "need the logs first").
  - The requester sees **status plus my comments, nothing else** *(decided; see §10.7)*: *Requested → Accepted / Declined → In progress (at #1) → Waiting → Done*, together with my comments. **No** estimated dates, **no** stack position, **no** queue size, and **no** visibility of my other tasks. The stack is private to the owner.
  - Status changes and new comments notify the requester (in Teams or by email, per their preference). There is **no** manager or team view of my queue.
- **Capture integrations that need the service:** a Teams message extension ("Add to DoableStack" on any message, with a real deep link).
- **Delegation:** I can forward a task to someone else's queue. It becomes their request, and I keep a linked Waiting item.

### 7.4 Integrations (prioritized)

*(Decided; see §10.4.)* All users are on **new Outlook**, which has no COM object model, so there is no local programmatic access to mail. The MVP therefore captures by **copy/paste** (§5.3 clipboard assist) plus window-title context. Real integrations follow in this priority order.

**Where work comes from.** In practice work is assigned in **Jira** or in **Teams**, or asked for in person and in meetings, and much of it is not a ticket of mine at all (§4.6). A Teams request usually means: *"create a Jira ticket for this, assign it to yourself, and work on it at a self-chosen, reasonably high priority."* So **Jira is the system of record for assigned work**, and DoableStack is the **personal ordering layer** on top of it: the stack, #1 Now, tandem levels, Waiting. **Priority is personal.** Project managers rarely set Jira priority. Ordering on a board is one PM's view of one team's work. When working across pods, nobody but me sees the whole picture, so the DoableStack stack, not Jira, is the authority on what I do next. DoableStack also holds everything that is not a ticket assigned to me (§4.6).

**Rules that apply to every integration:**
- Every integration is optional, and the app works fully without any of them. Integrations are adapters behind an `IIntegration` interface and **fail soft**.
- **Everything new lands in the Inbox** (§4.1), including new Jira tickets, `/ds-add` from Claude Code and Teams requests.
- **Ongoing work is untouchable by integrations.** No integration ever adds to, removes from, or reorders **#1 Now**. Integrations may only change **planned work** (#2 Next and below): for example, Jira priority changes move planned tasks according to §7.5. Every promotion into Now and every demotion out of Now is the **user's decision**. When something external happens to a #1 task (priority changed, closed or reassigned in Jira), the task stays in place and gets a **badge** plus a toast with suggested actions. *(Decided; see §10.12.)* *Exception:* actions the user **explicitly asks for** through Claude Code count as user actions, not integration actions (§7.4 Claude Code access model).
- Credentials are kept in **Windows Credential Manager**, never in the OneDrive data files or settings.

#### Priority 1: Jira (Atlassian Cloud, REST API v3 + Agile API), from M2

| Step | Capability |
|---|---|
| J1 Mirror | **Every non-done Jira issue assigned to me is a work item, automatically, in any project.** Work is organised in **pods** that cut across team projects: one's own team project (for example CTX) plus other teams' projects (for example CPE), with the occasional ticket elsewhere. So the mirror is **assignment-based, not board- or project-based**, and needs no project list. The app polls (§7.5). A newly assigned issue appears in the **Inbox** with its key, project, summary, status and board rank. Triage pre-selects a placement by the §7.5 sort key. A pasted issue URL or key, or one detected in a browser title, **links** the issue. If it is assigned to me it is mirrored; otherwise it becomes a read-only **reference** (§4.6). **Issue types:** *Epic* is excluded by default (it is a container, not a work item), and this is configurable. **First sync:** all existing assigned tickets arrive at once, so the first triage offers "**Accept suggested order**" (one key), which places them all by the §7.5 sort key, none into Now. |
| J2 Lifecycle | **Done in Jira is not done in DoableStack.** A closed ticket often still has work left: notifying stakeholders, discussing follow-up tasks. When the issue reaches *Done*, the task **stays where it is** with a "Done in Jira" badge, and the toast offers *Mark done* / *Keep* / *Add follow-up*. Only the user completes it. When the ticket is **reassigned away from me**, a planned task leaves the stack ("reassigned to X", with a toast and *Undo*). A #1 task stays and gets a badge (§7.4 rules). When DoableStack marks a mirrored task Done and the issue is not yet Done, the app offers to transition it (one click; never silent). |
| J3 Status | When a mirrored task enters **#1 Now**, the issue is transitioned to *In Progress* (if the workflow allows it and the issue is still *To Do*). **Default: automatic, with Undo** *(decided; see §10.14)*. Undo also transitions the issue back. Configurable: auto, ask, or off. |
| J4 Priority sync | Superseded by **ordering sync**: the Jira **priority field is ignored** in both directions. Order comes from **status role + board rank** per project (read everywhere). **Board-rank write-back** applies to *own* projects only (automatic with Undo; §10.17). Other teams' tickets are never re-ordered or re-prioritized in Jira. See §7.5. |
| J5 Create | "**Create Jira ticket**" turns any non-Jira task (for example, from Teams or `/ds-add`) into an issue. The **project** is chosen from a short picker of *my pod's projects* (Settings, ordered by recent use; the last used is the default). The type is *Task*, **assignee = me**, priority left at the project default (priority carries no meaning; §7.5), and a description containing the source (Teams message link and text). The task then becomes a mirrored task. Triage key `J`. |

Authentication *(decided; see §10.9)*: start with a personal **API token** (Atlassian account email + token, created at id.atlassian.com → Security → API tokens). It is entered once in Settings → Integrations, validated with `GET /rest/api/3/myself`, and stored in Windows Credential Manager (never in OneDrive). Atlassian tokens expire (maximum one year), so the app warns 14 days before expiry and shows a clear "Jira token expired, renew" state on HTTP 401 instead of failing silently. **Switch to OAuth 2.0 (3LO)** (an Atlassian developer app) only if IT requires it. The Jira client takes an `IJiraAuth` abstraction, so the switch changes no other code.

#### Priority 2: Claude Code, from M4

All software development is done with Claude Code, so Claude Code is the **second front door** to DoableStack after the hotkey. The desired end state is **(nearly) full access**. The most critical capabilities come first: **adding a task** and **"what's next?"**. *(Decided; see §10.11.)*

**Capture in the flow of work.** During development, things constantly come up that must be **checked or investigated later**, or **fixed later at low priority**: a flaky test, a suspicious query, a missing log line, a TODO in someone else's module. Capturing them must cost **seconds and no context switch**:

- **`/ds-add <text>`** adds it as typed: `/ds-add Need to fix SQL urgently`.
- **`/ds-add` with no text means "capture what we were just talking about".** Because a slash command runs as a prompt, **Claude writes the task**: a short title plus notes with the relevant context (file and line, error message, what was tried, the hypothesis). Typing one word saves a well-described task.
- **`/ds-later [text]`** is the same, but marks the item as a *low-priority finding*. Triage then pre-selects **Bottom**, so such items can be accepted in bulk ("Accept suggested order"). They still land in the Inbox (§4.1).
- **Proactive offer (optional, via a plugin skill):** when Claude notices an unrelated issue while working on something else, it **offers** "Add to DoableStack: *Flaky retry test in VaultClientTests*?" instead of going off on a tangent. One "yes" captures it.
- **Every capture gets an automatic source** `claude_code`: repository, branch, working folder, file:line if known, and the session id. "Open source" brings you back to the folder and the session (`claude --resume`).

**"What's next?"**
- **`/ds-next`** (and the MCP tool `get_next`) returns **#1 Now** and **#2 Next** with everything needed to start: title, notes, Jira key and status, source links, and the mapped repository. Claude can then pick up the work directly, for example fetching the Jira ticket and starting on it.
- **`/ds-now`** lists just the #1 tasks. **`/ds-stack`** lists the full stack.

**Access model: the user's word is the user's action.**

| How an action happens | Allowed | Rationale |
|---|---|---|
| **The user asks Claude** in the conversation ("mark CTX-513 done", "put this at Now solo", "move the SQL fix to Next", "this is waiting on Matti") | **Everything** a user can do in the UI: add, edit, place, push to Now, join, move, Waiting, done, drop, notes | It is the user's decision. Claude is just the hands. The §7.4 rule "integrations never alter #1 Now" does **not** apply, because this is not an integration acting on its own. |
| **Claude acts on its own initiative** (not asked) | Read anything. Add to the **Inbox**. Append notes. **Suggest** done or waiting (badge + toast). | Autonomy is limited to capture and suggestions. Ordering and Now stay human decisions. |

- **Enforcement uses Claude Code's own permission system.** Read tools and `add_to_inbox` are pre-allowed in the plugin's settings, so there is no prompt. Every tool that changes the stack, Now or state asks for permission the first time; the user can allow it permanently. Each write tool also carries an `instructed_by_user` flag that DoableStack records in the activity log, together with "via Claude Code".
- **Everything Claude does can be undone** (§6.4) and is visible in the task's history.

| Step | Capability |
|---|---|
| **C1 (first): add and next** | The `ds` CLI and named-pipe API. Plugin commands `/ds-add`, `/ds-later`, `/ds-next`, `/ds-now`. MCP tools `add_to_inbox`, `get_now`, `get_next`. |
| C2 Full access | MCP tools for every stack operation (`place`, `now_solo`, `now_parallel`, `move`, `set_waiting`, `mark_done`, `drop`, `edit`, `append_note`, `list_stack`, `get_task`, `search`), and commands `/ds-done`, `/ds-wait`, `/ds-note`, `/ds-stack`. The access model above applies. |
| C3 "Start in Claude Code" | A task action in the flyout that opens Windows Terminal in the mapped repository (mapping by Jira project key or tag → repository path) and starts `claude` with a prompt built from the task (title, notes, source links, Jira key). |
| C4 Plumbing | `ds.exe` doubles as CLI and MCP server (stdio; `claude mcp add doablestack -- ds mcp`). It talks to the running app over a **named pipe**, so the app remains the single writer (§6.2). If the app is not running, `ds add` writes to a spool file that the app picks up at its next start, so capture never fails. | **Implemented for `add`** (2026-12-16): `ds add` (title as words or `--stdin`, `--source`, `--notes`, `--link`) over the pipe `DoableStack.Agent.<user>` (current user only), spool in `%LOCALAPPDATA%\DoableStack\spool` (machine-local, never OneDrive; one file per task, deleted only after it was added), `/ds-add` as a user-level command file (`claude-code/`). Also implemented (2026-12-17): `/ds-later` (`ds add --later`; the task is flagged `LowPriority`, shown ⬇ in the Inbox, and still lands in the Inbox), and the read-only `/ds-now`, `/ds-next`, `/ds-stack` (`ds now|next|stack`, a rendered text report from the running app; no spooling, so the app must run). Implemented (2026-12-17): the first write commands `/ds-done`, `/ds-wait`, `/ds-note` (`ds done|wait|note <T17> …`). A task is named by its short number (§10.21); `--expect <word>` makes the app refuse when the number now belongs to a task whose title lacks the word, `--by-user` records that the user typed the command (`Op.By = claude_code`, `Op.Instructed`; informational only, not a lock: the lock is Claude Code's permission prompt on `ds done|wait|note`, which the command files deliberately do not pre-allow). They run the same `WorkStack` calls as the panel, so they are journaled, synced and undone with `Ctrl+Z`; they need the app (no spooling). New op `AppendNote` carries only the appended text, so two devices appending at once both survive; undo removes just that block. *Placement* (`/ds-place`, `ds place <T17> now|parallel|next|bottom`, the panel's keys 1 to 4): moving into Now is allowed because the user asked (§7.4), so `now` and `parallel` are **refused unless `--by-user` is given** (still the caller's word, but a deliberate step; `next` and `bottom` are planned work and need no flag); a full #1 refuses `parallel` and changes nothing, it never auto-chooses the solo alternative the panel offers by dialog. *Drop, edit, move* (`/ds-drop`, `/ds-edit`, `/ds-move`; `ds drop|edit|move`): `edit` replaces the whole title (an Edit op with the full value, §6.4) and its `--expect` word is checked against the *current* title; `move` is `Alt+↑/↓` (stack tasks only; at the end it says so and journals nothing) and, like `place`, is **refused unless `--by-user`** when it would change what is in #1 (a task leaving or entering Now). *MCP server* (2026-12-19, §10.28): `ds mcp` serves the tools `add_to_inbox`, `get_now`, `get_next`, `list_stack`, `append_note`, `mark_done`, `set_waiting`, `place`, `move`, `drop` and `edit` over stdio, with the official C# SDK (`ModelContextProtocol`). Each tool sends exactly the pipe request of the matching `ds` verb, so the checks, the `expect` word, the Now rule and the journaling are the same; `instructed_by_user` is `--by-user`. Only `add_to_inbox` spools. Not yet: the tools `get_task` and `search`, the `claude_code` source with session id, and Triage pre-selecting Bottom for low-priority items (there is no Triage view yet).

Privacy note: anything Claude Code reads through these tools becomes part of its model context. By default, task fields and recent history are exposed. The integration can be switched off in Settings.

#### Priority 3: Teams, from M5

- **Flow to support:** *a Teams message asks me to do something*, which becomes a **Jira ticket assigned to me** and a mirrored task in my Inbox. "Reasonably high priority" is expressed by where I place it in my stack (and, for own projects, on the board via rank write-back), not by the Jira priority field. Optionally the app **replies in the Teams thread** with "Tracked as CPE-1234 <link>", so the requester has a reference.
  - **MVP (no Graph):** copy the Teams message text and link, then capture. Triage key `J` creates the Jira ticket (J5). The reply is made by hand.
  - **With Graph:** a pasted Teams link resolves to the sender, text and a stable deep link, and the "reply with ticket link" step is automated.
- **Existing asset:** a proof-of-concept **Python app that reads and writes Teams messages**. It authenticates with a token **borrowed from Graph Explorer**; there is no app registration of its own. That proves the Graph calls work in this tenant and is useful as a reference for *which* endpoints to use. Its **authentication cannot be reused** in the product: Graph Explorer tokens are copied by hand, expire in about an hour, and using another application's client identity is not acceptable for a distributed tool (it may also be blocked by Conditional Access). *(Decided; see §10.5.)*
- **Entra app registration (required for M5; deferred until admin go-ahead):** a **public client** (desktop, no secret) with the WAM broker redirect URI (`ms-appx-web://Microsoft.AAD.BrokerPlugin/<client-id>`) and **delegated** permissions only. Sign-in uses MSAL with the **WAM broker** (single sign-on with the Windows account, so there is no extra login). Permissions by feature:
  - **Base:** `User.Read`.
  - **Read Teams chat messages and links:** `Chat.Read`.
  - **Reply "Tracked as CPE-1234":** `ChatMessage.Send`.
  - **Read channel messages:** `ChannelMessage.Read.All` (**admin consent required**).
  - **Meeting context and creating appointments (§4.6):** `Calendars.ReadWrite`.
  - **Resolve Outlook links:** `Mail.Read`.
  - **Flagged-email import:** `Tasks.Read` (see below).

  Whether the delegated scopes without the admin flag can be user-consented depends on the tenant's consent policy. In an enterprise tenant, assume **admin consent for all of them** and request them in one go. **M5 is gated on admin go-ahead** *(see §10.10)*. Until then, Teams and Outlook are handled with the **copy/paste model** (§5.3), which is fully supported, not a stopgap.
- **Flagged emails as a capture path (via Microsoft To Do):** in new Outlook, **flagging an email** automatically creates a task in the user's *Flagged email* list in **Microsoft To Do**, Microsoft 365's personal task service, which most users never open directly. DoableStack reads that list through Graph (`/me/todo/lists/{flaggedEmails}/tasks`, `Tasks.Read`) and puts each newly flagged email into the **Inbox** with the email as its source. This makes **"flag it in Outlook"** a one-click capture with no copy/paste. It is inbound only. Optionally, unflagging happens when the task is marked done (that needs `Tasks.ReadWrite`, so it is off by default).
- **Teams message extension** ("Add to DoableStack" in a message's ⋯ menu) needs a Teams app with a bot or service back end, so it belongs to the cloud phase (M7).

#### Priority 4: GitHub pull requests (later; after M5)

Development spans **a dozen or so repositories** (for example in the `M-Files-Cloud` organization). Pull-request work is work too, and today it is tracked nowhere except GitHub notifications.

| Step | Capability |
|---|---|
| G1 Monitor | Polls the **monitored repositories** (an explicit list in Settings, §7.6) every 5 min. The polling uses **one GraphQL search** per category across all listed repos (`is:pr is:open repo:a repo:b … review-requested:@me`, likewise `assignee:@me` and `author:@me`), so cost does not grow with the number of repos. Each PR becomes a task in the **Inbox**: kind `review` for review requests, `task` for PRs assigned to me. The source is `github_pr` (repo, number, title, author, link). |
| G2 Own PRs (optional) | For my own open PRs, events that need my action (*changes requested*, *checks failed*, *approved, ready to merge*) create or update an Inbox task. |
| G3 Lifecycle | Like J2: a review request that is fulfilled (my review submitted) or a PR that is merged or closed gives a "**Done in GitHub**" badge and a suggestion. The task is never completed automatically, because there may be follow-up work. #1 tasks are never touched (§7.4 rules). |
| G4 Jira cross-link | A PR whose title or branch contains a Jira key (`CPE-2243: …`) is linked to that ticket's task. A review request can then sit **in the same level** (tandem) as the ticket it belongs to. |

GitHub has no priority concept, so **nothing is ever written** to GitHub. Authentication reuses the GitHub CLI login (`gh auth token`) if it is present, otherwise a fine-grained token in Credential Manager (with SSO authorized for the organization).

### 7.5 Jira sync and ordering

**Polling.** Jira Cloud webhooks need a public endpoint, so the desktop app **polls** until the cloud back end exists. From M6 the back end receives webhooks and pushes changes over SignalR, and polling stops.
- Query every **2 minutes** while the app runs (and on flyout open, throttled to once per 30 s): `assignee = currentUser() AND updated >= "<last sync − 1 min>"`, plus `key in (<mirrored keys>) AND updated >= …` to catch reassignment away from me. A full reconciliation runs once at startup and once an hour (`assignee = currentUser() AND statusCategory != Done`). The hourly run also refreshes **Rank**, in case a board reorder does not bump `updated` (to be verified in M2).
- About 30 small requests an hour is well within Atlassian rate limits. Back off on HTTP 429 and when offline.
- Fields read: key, summary, status and status category, **Rank** (the site's board-order field, `customfield_10019` on m-files.atlassian.net, discovered at runtime), assignee, updated, issue type, parent or epic. Changes are applied as ordered operations and recorded in the task's activity log.

**Principle: board order is the only Jira-side truth about order. Jira priority is ignored.** *(Decided; see §10.16.)*
- The Jira **priority field does not affect the work order at all**: not in triage suggestions, not in positioning, not as a tie-breaker. Priority labels lose meaning in a split second (an incident, a new development), and a "low" maintenance task can turn out to be the key to a critical bugfix. A priority change in Jira is recorded in the activity log and nothing else. The field may be shown as an informational chip in the detail pane.
- When something really changes, people (including me) **reorder the board**. So the **board order (Jira Rank)** is the Jira signal used, together with **status**.
- This supersedes the earlier priority-mapping design (§10.12, §10.13 and §10.15 as originally worded). Their *principles* still hold: automatic with Undo, planned work only, never into Now, own vs others.

**Status roles.** Every Jira status is mapped to one of five **roles**. The mapping is **per status** (statuses are shared across projects on the site), editable in Settings, and has defaults:

| Role | Default mapping | Automatic positioning? |
|---|---|---|
| `in_progress` | status category *In Progress*, except statuses that look like QA or waiting | **Yes**, and it sorts **above** all `todo` tickets of the same project |
| `todo` | status category *To Do* | **Yes** |
| `qa` | statuses named like *QA*, *Review*, *Test*, *Verify*, *Acceptance* (often in category *In Progress*) | **No.** A ticket waiting for confirmation cannot be prioritized automatically |
| `waiting` | statuses named like *Waiting for …*, *Blocked*, *On hold* (often in category *In Progress*) | **No.** Toast *suggests* moving to DoableStack **Waiting**, with *waiting on* pre-filled from the status ("support", "engineering") |
| `done` | status category *Done* | **No.** Done in Jira does not mean done in DoableStack (see J2) |

**Mapping for the m-files.atlassian.net workflow** (verified 2026-12-15). CTX and CPE share the same global statuses, and the CTX board (6826) is a Kanban board with columns To Do / In Progress / QA / Done:

| Jira status | Category | Board column | Role |
|---|---|---|---|
| New | To Do | To Do | `todo` |
| Ready for Development | To Do | To Do | `todo` |
| To Do (for example BTR) | To Do | (n/a) | `todo` |
| In Progress | In Progress | In Progress | `in_progress` |
| Waiting for support | In Progress | In Progress | `waiting` |
| Waiting for Engineering | In Progress | In Progress | `waiting` |
| Quality Assurance | In Progress | QA | `qa` |
| Ready for Release | Done | Done | `done` (release still pending, so it is a typical "Jira done, work left" case) |
| Done | Done | Done | `done` |

The workflow allows **New → In Progress** directly (checked on CTX-405), so J3 (moving to *In Progress* when a task enters #1) works without intermediate steps.

**Observed data** (2026-12-15): 15 open assigned tickets across **4 projects** (CTX 10, CPE 2, USECASE 1, BTR 1). All 15 are *Medium*, which confirms that priority carries no signal. 6 are *In Progress*, 1 is in *QA*, 8 are *New* / *Ready for Development* / *To Do*. **6 tickets are *In Progress* in Jira, but #1 holds at most 3.** Jira "In Progress" means *started*, not *being worked on right now*. DoableStack does not force them into Now. They sort to the top of their project's planned tickets, and the review view (§5.6) flags tickets that have been *In Progress* in Jira but outside #1 for a long time.

**Ordering rule: "planned work follows each project's board, with minimal corrections".**
1. **Invariant, per project:** among Jira tasks of the **same project** with role `in_progress` or `todo` in **planned work (#2 and below)**, the stack order matches **(role, board rank)**: every `in_progress` above every `todo`, then the board order. **Across projects there is no rule.** How a CTX ticket ranks against a CPE ticket is purely my decision, because no board spans my pod. The following are ignored by the check: #1 Now; non-Jira tasks; referenced tickets (§4.6); `qa`, `waiting` and `done` tickets; tasks within one level; tasks the user has *pinned*.
2. **Jira → stack** (applied **automatically, with Undo**, and **only to planned work**; never into Now):
   - *Board reorder* (by me in Jira, or by the team's PM): the affected tasks move to restore their project's board order relative to each other. Tasks from other projects keep their positions, and moved tasks take the nearest slots. **At most to #2 Next.** A toast says "CTX-513 moved above CTX-542 (board order), now #3", with *Undo*.
   - *Status To Do → In Progress:* the task moves up above its project's planned `todo` tickets (at most to #2). *In Progress → To Do:* it moves down among them by board rank.
   - *Status → QA or Waiting:* the task **does not move**. It gets a badge and a suggestion (§ roles table). *Status → Done:* the task **does not move and is not completed**. It gets a "Done in Jira" badge (J2).
   - *Priority change:* **ignored** (activity log only).
   - *Undo* puts the task back and **pins** it: it is exempt from the invariant until the user moves it again, and a badge shows "board says: above CTX-542". Undo never writes to Jira.
   - *Anything happening to a #1 task:* the task **does not move**. It gets a badge only (§7.4 rules).
   - *New ticket:* it goes to the Inbox, and triage pre-selects a placement next to its project siblings by (role, board rank), for example "just below CTX-513, above CTX-405". Placement relative to other projects' tickets is suggested at the nearest such slot, and the user decides.
3. **Stack → Jira:**
   - **No priority writes, ever.** Priority is ignored in both directions.
   - **Board-rank write-back for *own* projects** *(decided; see §10.17)*: when the user moves a task of an own project (for example CTX) so that its order changes relative to another planned task of the same project, the app re-ranks it on the board (`PUT /rest/agile/1.0/issue/rank` with `rankBeforeIssue` or `rankAfterIssue` = the nearest same-project neighbour). This happens **automatically with a 10 s Undo**, and an inline note shows "CTX board: CTX-513 now above CTX-542". Undo reverts both the move and the re-rank. Only the moved ticket is re-ranked, never a batch. Pushing to Now, popping, or moving to Waiting does not re-rank: only explicit reordering among planned tasks does. This keeps "board order is the truth" and "the stack is my truth" consistent for my own team. If the API call fails (permissions, board filter), the move stays local and the task is pinned, with a "board not updated" badge. Others' projects and referenced tickets: **never written**; their order lives only in DoableStack.
   - Moving a task across the role boundary (a `todo` above an `in_progress` of the same project) writes nothing and **pins** the task as an explicit override. Status changes only through J3.

**Alternatives considered:**
- **Jira priority ↔ stack mapping** (the earlier draft): rejected after review, because priority is rarely set, goes stale instantly, and does not reflect what people actually do (reorder the board).
- **Fixed bands** (#1–#2 = Highest, …): rejected; constant writes and watcher spam.
- **One cross-project order derived from Rank** (Rank values are comparable site-wide): rejected. Rank is only meaningful within one board, and cross-project order is personal.

### 7.6 Integration scopes: "own" vs "others"

Each integration works on **scopes** (Jira projects, GitHub repositories), and each scope is classified as **own** or **others**. *(Decided; see §10.15.)*

| | Jira | GitHub (later) |
|---|---|---|
| Scope unit | project key (for example `CTX`) | repository (`org/repo`) |
| Which items are picked up | **all** tickets assigned to me, in any project (assignment-based mirror, J1). The scope list only sets ownership | **only listed repositories** are monitored (a dozen or so) |
| **Own** scopes (for example my team's `CTX`) | read + status transition (J3) + **board-rank write-back** (automatic with Undo; §10.17). **No priority writes** | read only |
| **Others** (every Jira project not listed as own, for example `CPE`) | read + status transition (J3) on tickets assigned to me. **No writes to order or priority**, because that board's order belongs to another team | read only |
| Referenced, not assigned to me (§4.6) | **never any write**, in any scope | n/a |

Settings has an **Integrations** page with one list per integration: add a scope (by key or URL), mark it *own* or *others*, and enable or disable it. The "Create Jira ticket" picker (J5) lists own projects first, then recently used other projects.

## 8. Milestones

| Milestone | Content | Exit criteria |
|---|---|---|
| **M0: UX spike** (1–2 wk) | Clickable prototype: tray icon, New task and Flyout with in-memory data. Validate the WinUI 3 vs WPF choice for flyout positioning, focus return and hotkey latency. | User runs it for 3 days on real work. The decision on UI tech is recorded. |
| **M1: Local MVP** | **OneDrive op-log back end** (§6.2) with in-memory state, **time tracking** (§6.3), **history and oops recovery** (§6.4), **retention and purge** (§6.5), states and stack operations (push, join, place, pop, done whole level, limit of 3), History, New task with parsing, **copy/paste capture with clipboard classification** (Jira, Teams, Outlook, URL, text), window-title context for new Outlook and Teams, "Open source", flyout actions and keyboard, triage mode, toasts for due dates and follow-ups, start with Windows, export | Used daily for 2 weeks without falling back to other lists |
| **M2: Jira** (integration priority 1) | J1 mirror of all assigned non-done issues (polling), J2 lifecycle, J3 In Progress on #1, J5 create ticket from a task, credentials in Credential Manager. **J4 two-way priority sync** once §7.5 is decided (M2b) | Every assigned ticket shows up without manual work. Priority changes in either system show up in the other within 2 min |
| **M3: Main window & review** | Full list and detail UI, search, review view, History view, settings UI | Weekly review done in the app |
| **M4a: Claude Code: add and next** (integration priority 2; can start right after M1) | `ds` CLI with named pipe and spool, plugin with `/ds-add` (including no-argument "capture this"), `/ds-later`, `/ds-next`, `/ds-now`, MCP tools `add_to_inbox` / `get_now` / `get_next` | Capturing a finding from Claude Code takes one command and under 5 s, and "what's next?" answers with enough context to start work |
| **M4b: Claude Code: full access** | All stack and state tools, the user-instructed vs autonomous access model, "Start in Claude Code", the proactive-offer skill | Daily queue management can be done from Claude Code without opening the flyout |
| **M5: Teams** (integration priority 3; **starts only after admin go-ahead**, §10.10) | Own Entra app registration, MSAL/WAM sign-in, Teams link resolution, the "Teams request → Jira ticket → reply with link" flow, meeting context from the calendar, direct appointment creation, **flagged-email import** (via the To Do API). Port the endpoint knowledge from the Python PoC | A Teams request becomes a self-assigned Jira ticket plus a mirrored task, with the reply posted, in under 30 s |
| **M5b: GitHub** (integration priority 4) | G1 monitoring of listed repos (review requests, assigned PRs), G3 lifecycle badges, G4 Jira cross-link, optional G2 own-PR events | Every review request in the monitored repos shows up in the Inbox within 5 min |
| **M6: Azure Function App** (only when needed) | REST API over the same op log, Entra auth, Jira and GitHub webhooks, migration from the OneDrive files | Same state as with OneDrive. Polling replaced by webhooks |
| **M7: Requests from others** | Request, accept and decline flow, requester status view, Teams message extension | A colleague can request a task, and both sides see consistent status |

## 9. Non-functional requirements

- **Latency:** New task visible in ≤ 150 ms. Flyout open in ≤ 200 ms. Any action reflected in ≤ 50 ms.
- **Footprint:** idle memory ≤ 120 MB, idle CPU ~0%. No busy polling. Reminders use event-driven timers. Integration refreshes (such as Jira status) are throttled and run on timers of at least 15 minutes.
- **Reliability:** no data loss on crash or power loss: each op is appended and flushed before the UI confirms it, and snapshots are written atomically. OneDrive keeps file version history (an extra safety net). Never more than one writer per op file; the shared snapshot and archive are written rarely, by the compacting device, and are written to a temporary file first (§6.2, §6.5).
- **Privacy:** Data is stored only on the machine and in the user's own **OneDrive for Business** (company tenant, company retention and compliance), except where the user configures an integration: Jira requests go to the user's own Atlassian site, and the MCP tools expose task fields to Claude Code. Window titles and clipboard content are read only when a capture is invoked. The clipboard watcher records only *that* the clipboard changed and the content type, not the content. Only what the user keeps is stored. Pasted text goes into notes visibly and can be edited.
- **Install:** per-user, no admin rights, and must coexist with corporate Intune policies (~~signed MSIX~~ an MSI, see §10.27; not signed yet; the Microsoft Store gets an MSIX that the Store signs, §10.31).
- **Robustness:** every integration and context source (window-title parsing, Jira, MCP, Graph) fails soft. Capture always works, even when context detection fails.

## 10. Open questions

1. ~~**Hotkeys**~~ **Resolved 2026-12-14:** New task uses `Win+Alt+Q` and the flyout uses `Win+Shift+Q`. The main window has no default hotkey. `Ctrl+Alt` combinations are avoided because of AltGr layouts. See the hotkey rules in §5.1.
2. ~~**Inbox default**~~ **Resolved 2026-12-15:** all new tasks land in the unprioritized Inbox, with no setting and no capture-time override. The to-do list is a **stack**. Urgent items are moved by hand with *Now: solo* (the task becomes #1 alone, and the previous #1 group moves to #2 intact, to be completed later) or *Now: in parallel* (the task joins #1). See §4.1, §4.2, §5.3 and §5.5.
3. ~~**WIP limit**~~ **Resolved 2026-12-15:** a **hard limit of 3** tasks per level, #1 included. All tasks in #1 are equally top priority, and there is no "focused" task. When #1 is full, the recommended (default) action is to make the new task #1 alone and let the current group become #2. See §4.3.
4. ~~**New Outlook**~~ **Resolved 2026-12-15:** all users are on new Outlook, so there is no COM. The MVP works on **copy/paste** (clipboard classification plus window titles). Integration priority: **1. Jira** (M2), **2. Claude Code** (M4), **3. Teams and Outlook through Microsoft Graph** (M5; needs an Entra app registration with admin consent). See §7.4.
5. ~~**Teams integration path**~~ **Resolved 2026-12-15:** the existing Python Teams app is a proof of concept that uses a **Graph Explorer token**, with no app registration of its own. Its *endpoint knowledge* is reused, but its *authentication* is not. DoableStack needs its **own Entra app registration** (public client, delegated scopes, MSAL with the WAM broker), which gates M5 (deferred as an action; see §10.10). The MVP stays copy/paste. New Teams window titles still need a short M0 spike for the copy/paste capture context.
6. ~~**Relation to Microsoft To Do / Planner**~~ **Resolved 2026-12-15:** no two-way sync with general task tools. The goal is the least possible friction, and DoableStack (hotkey or tray) is the *only* place where work is ordered. Other tools are **inbound sources** that feed the Inbox through adapters (the `IIntegration` model, §7.4). Two-way sync exists only where it carries meaning (Jira status and own-board rank, §7.5). Concretely: **Microsoft To Do's "Flagged email" list** becomes the Outlook capture path in M5 (flag an email, and it appears in the Inbox). **Microsoft Planner** (Microsoft 365's team task boards, also inside Teams) gets an inbound adapter only if a team I work with starts using it. New adapters follow the same pattern.
7. ~~**Requester visibility in Phase 2**~~ **Resolved 2026-12-15:** **status plus my comments, nothing else.** No ETA, no position in my queue, no queue size, and no manager or team view. Requests are accepted or declined, and the comment carries any nuance. See §7.3.
8. ~~**Cloud hosting**~~ **Resolved 2026-12-15:** the MVP back end is **files in the user's OneDrive for Business**: a personal tool with a very light back end, no server. Its features: per-device append-only op logs (so there are never sync conflicts), time tracking that excludes sleep, lock and idle time, full task history with "oops" text recovery and undo, and purging of done tasks after 30 days with an optional one-line archive. An **Azure Function App** with a REST API over the same op log comes only when needed (requests from others, webhooks), in the company subscription. See §6.2–§6.5 and §7.3.
9. ~~**Jira access**~~ **Resolved 2026-12-15:** site `m-files.atlassian.net`, with an assignment-based mirror across all projects. Start with a **personal API token** (in Credential Manager, with expiry warnings), and switch to **OAuth 3LO** only if IT requires it. The auth is behind `IJiraAuth`, so the switch is contained. See §7.4 Jira.
10. ~~**Entra app for Graph**~~ **Deferred 2026-12-15, recorded as an action:** *find the Entra admins and request an app registration* (public client, delegated: `User.Read`, `Chat.Read`, `ChatMessage.Send`, `ChannelMessage.Read.All`, `Calendars.ReadWrite`, `Mail.Read`, `Tasks.Read`, with admin consent). **Owner:** the user. **When:** later, not blocking. Until the go-ahead, DoableStack runs on the **copy/paste model** for Teams and Outlook. M5 (the Teams connector, Graph-based Outlook links, flagged-email import, calendar) starts when the admins approve. M1–M4 and M5b (GitHub) do not depend on it.
11. ~~**Claude Code agent rights**~~ **Resolved 2026-12-15:** the target is **(nearly) full access**, because all development happens in Claude Code. **First:** adding tasks (including the frictionless "capture what we just discussed" with `/ds-add` and no argument, and `/ds-later` for low-priority findings) and **"what's next?"**. **Rule:** anything the user explicitly asks Claude to do is a user action, so everything is allowed, including Now. On its own initiative, Claude may only read, add to the Inbox, append notes and suggest. Enforcement uses Claude Code's permission prompts and allowlist. See §7.4 Claude Code.
12. ~~**Jira → stack moves**~~ **Resolved 2026-12-15:** *(Priority-specific parts superseded by §10.16; the principles still apply.)* automatic, with Undo, and only for **planned work** (#2 and below), never into Now. More generally, **no external integration alters ongoing work (#1)**. Promoting into Now and demoting out of it are always the user's decision, and external events on #1 tasks show only as badges and suggestions. Undo pins the task without writing to Jira. See §7.4 rules and §7.5.
13. ~~**Writing priority to Jira**~~ **Resolved 2026-12-15:** *(Priority-specific parts superseded by §10.16; the principles still apply.)* automatic, with Undo. *Highest* is never set automatically. Jira priority is used **only for order**. **Status outranks priority:** `in_progress` tickets sort above `todo` tickets. **QA tickets are never prioritized automatically**, and **Done in Jira does not complete the task**, because follow-up work may remain. See §7.5 status roles and J2.
14. ~~**Jira workflow mapping**~~ **Resolved 2026-12-15:** work happens in **pods** across team projects (own team CTX, plus CPE and others), so the mirror is **assignment-based across all projects**. Statuses were verified on the site and mapped to roles (`todo`, `in_progress`, `waiting`, `qa`, `done`), including the new `waiting` role for *Waiting for support/Engineering*. New → In Progress is allowed, so J3 works. See §7.5. **Sub-points resolved:** Epics are **excluded** from the mirror, and J3 is **automatic with Undo**.
15. ~~**Writing priority to Jira, reopened**~~ **Resolved 2026-12-15: option (c).** *(Priority-specific parts superseded by §10.16; the principles still apply.)* Jira projects are classified as **own** (for example CTX) or **others** (for example CPE). Priority is written back **only in own projects**. Others' tickets and referenced tickets are never re-prioritized in Jira. The same own/others scope model applies to the later **GitHub** integration, which monitors an explicit list of a dozen or so repositories. See §7.6 and §7.4 priority 4.
16. ~~**Board rank as a hint**~~ **Resolved 2026-12-15:** board order (Jira Rank) is used, and it is the **only** Jira-side ordering signal, together with status. The **Jira priority field is ignored entirely**: priorities go stale instantly (incidents, new developments, a low-priority task that unblocks a critical fix), and people express real changes by reordering the board. Board-rank changes reposition planned tasks of the same project (automatic, with Undo, never into Now). This supersedes the priority parts of §10.12, §10.13 and §10.15. See §7.5.
17. ~~**Board-rank write-back for own projects**~~ **Resolved 2026-12-15:** yes. Reordering tasks of an own project in DoableStack re-ranks them on the team board, automatically with a 10 s Undo, one ticket per move, and only for explicit reordering within planned work. Others' projects are never re-ranked. See §7.5 step 3.
18. ~~**Which OneDrive folder, and a changeable storage folder**~~ **Resolved 2026-12-16:** a work profile can hold a personal and a company OneDrive folder, and only the company one syncs. The app **detects the company folder from the OneDrive client's own account records** (registry, then `%OneDriveCommercial%`), never from folder names, ~~and **never picks a personal account automatically**~~ *(superseded 2026-12-18 by §10.26: a signed-in personal account is used when there is no business one)*. The storage folder is a **machine-specific setting** that the user can change (Settings window, or `Ctrl+,` in the panel; tray menu "Settings…"). Changing it copies the data and restarts the app. Without OneDrive the app saves locally and says so. Also decided: the device folder is named after the **machine name** (not a random id), and `device.json` replaces the shared `manifest.json` from the first sketch, because a root file written by several devices would be exactly the conflict §6.2 exists to avoid. See §6.2.
19. ~~**One queue on every device**~~ **Resolved 2026-12-16:** the user works on several VMs and a laptop, all OneDrive-connected, so the queue must be the **same on every workstation** that can log in and reach OneDrive, not per machine. The per-device folders stay (a file is written by exactly one device), but the **state is the merge of all devices' logs**, updated live while the app runs. This required changing the op format: ops are **id-anchored intent** (not positions), undo is a **`Restore` op**, and ordering uses a **hybrid logical clock** (§6.2). Known consequence: pooled or non-persistent session hosts (a different host name each session) each create their own device folder; retiring silent devices is part of compaction (§6.5).
20. ~~**Links are https only; titles are editable**~~ **Resolved 2026-12-16:** *Links:* the only link type recognised, stored or opened is **https**. A link typed or pasted into a capture or edit is detected (`LinkDetector`) and kept as the task's source link, shown as 🔗 and opened with `O`. **`http://` (and `ftp:`, `file:`, `javascript:` …) is plain text:** never detected, never stored, never opened, whatever the source (capture, Jira, Teams, an integration). Links with embedded credentials (`https://example.com@other.site`), whitespace or control characters, no host, or over 2048 characters are rejected. Everything that opens a link must pass `LinkDetector.IsHttps` first. *Editing:* a task's title can be corrected in place (`E`/`F2`/double-click). The `Edit` op carries the **full new title**, so it syncs to other devices, is undoable, and feeds the text history (§6.4) later; an empty title is refused. A task without a link picks up an https link typed into its new title, and an existing link is never replaced silently. Notes editing comes with the detail pane (M3).
21. ~~**Short task numbers**~~ **Resolved 2026-12-17:** every task has a short human name, a number shown as **`T17`** (dim, right-aligned on its row; `ds` reports print `[T17]`; commands will accept `17` or `T17`). The id stays the identity. *Allocation:* a capture **claims the next number after the previous capture**, wrapping from 99 to 1 and **skipping numbers of live tasks** (Inbox, stack, Waiting); it is deliberately *not* the lowest free number, so not every task is "1" every day. If all 99 are live a longer number is used. Done and dropped tasks free their number, so it is reused after a wrap. *Several devices:* a device cannot know what others claimed, so numbers are provisional until merged. The claim travels in the capture op; merging is a pure function of the ordered ops, so on a clash **the earlier capture keeps its number and the later one takes the next free one**, identically on every device (a bump can push a later claim on by one). A number can therefore change only after a real simultaneous clash, within one sync. Undoing a done or drop whose number was reused gives the restored task a new number. Tasks in old logs have no claim and are numbered the same way on load. Because a number can be reused after a wrap, a command that acts on one prints the task's title back, and Claude is told to read numbers from a fresh `ds stack`, never from memory.
22. **The user-facing word is "New task", not "capture"** *(Resolved 2026-12-18)*: end-users found "capture" confusing. The tray menu, the panel button (**＋ New task**), the right-click menu, the hotkey label and the docs say **New task** (the Windows convention for creating something). "Add to Inbox" was the runner-up; "Quick add" was rejected because it only makes sense next to a slower "Add". "Capture" stays as an internal and architecture word (`CaptureWindow`, `Capture()`, the §7 integration text) and the Claude Code commands keep `/ds-add`.
23. **The app is renamed DoStack** *(Resolved 2026-12-18)*: the focus is the stack, not a queue. Formerly "Work Queue". The Claude Code tool is `ds.exe` (was `wq.exe`; `do` was rejected because it is a PowerShell keyword) and its commands are `/ds-*` (were `/wq-*`). Projects, namespaces and the app exe (`DoStack.exe`) follow. *(The name DoStack is itself superseded by DoableStack, §10.30; `ds` and `/ds-*` stay.)* ~~**Deliberately unchanged** so nothing has to be migrated and old and new builds interoperate: the data folders (`<OneDrive>\Apps\WorkQueue`, `%LOCALAPPDATA%\WorkQueue`), the named pipe `WorkQueue.Agent.<user>`, the single-instance mutex and quit event, and the op-log format.~~ *(Superseded the same day by §10.25: everything is renamed. The op-log format is unchanged.)*
24. **One shared snapshot, written by the compacting device** *(Resolved 2026-12-18)*: compaction writes a single `snapshot.json` in the data folder's root, and the device that compacts also deletes old op files of **every** device that the previous snapshot contained. The first plan (per-device snapshots, deleting only files that **all** devices' snapshots cover, retiring devices silent for 90 days after a confirmation, §6.2/§6.5 before this date) is **superseded**: it would let a single forgotten VM block compaction for 90 days. The reasoning: compaction is rare (monthly, or on demand), two devices will not normally compact at the same moment, and if they do, OneDrive keeps both versions as a conflict copy, so there is no data loss. Safety comes from per-device op sequence numbers in the snapshot, deleting one snapshot behind and only closed months, and applying late ops on top. The archive stays a shared `archive\done-<year>.jsonl` for the same reason. On-demand compaction is `/compact` in the New task box and a **Compact now** button in Settings for mouse-driven users. The purge period stays 30 days, as a constant for now. See §6.2 and §6.5.
25. **Every name on disk and in Windows is DoStack** *(Resolved 2026-12-18; supersedes the "deliberately unchanged" part of §10.23)*: the app still runs on one machine only, so this is the cheapest moment, and a new PC set up with the defaults should get proper DoStack folders. Renamed: the OneDrive folder `Apps\DoStack`, the local folder `%LOCALAPPDATA%\DoStack` (settings, window placement, spool, local data, next to the CLI's `bin`), the pipe `DoStack.Agent.<user>`, the single-instance mutex, the quit event and the drag format. The op-log format is unchanged. ~~**Migration** (`LegacyMigration`, at startup): local `settings.json` and `window.json` are copied if the new folder has none; the stack in the old *default* folder (`Apps\WorkQueue`, or `%LOCALAPPDATA%\WorkQueue\data`) is copied into the new default folder if that has no data yet, through a side folder that is put in place in one step, so a copy cut short is redone next time; a folder chosen in Settings is never touched. The old folders are **copied, never moved or deleted**: the user deletes them when every device runs the new build. The app also empties the old spool folder, in case an old `ds.exe` left a task there. **Consequences:** an old build and a new build no longer see each other (different folder, pipe and mutex), so every machine and `ds.exe` must be updated together, and the old app must be quit before the first start of the new one (`--replace` cannot reach it). Ops an old build writes to `Apps\WorkQueue` after the copy are not picked up.~~ *Superseded 2026-12-19:* the migration code and the draining of the old spool were removed. The only user had already migrated, and nobody else ever had the old names. A new install starts with the `DoStack` folders. *Superseded 2026-12-20 by §10.30:* every name is now DoableStack.
26. **Detect a working OneDrive, personal or company** *(Resolved 2026-12-18; supersedes the "never a personal account" part of §10.18)*: the intent is that the app finds a OneDrive that really syncs and uses it, with no setup. On a personal Windows machine that is the personal OneDrive; on a corporate machine both can exist. The rule is a deduction from the OneDrive client's account records: a **signed-in business account wins**, then `%OneDriveCommercial%`, then a **signed-in personal account**, then local storage. An account counts only when the client lists it and its folder exists, so a leftover `OneDrive` folder from a signed-out account is still ignored. The worry behind §10.18 (a work stack ending up in a personal folder that does not sync) is covered by the order: wherever a company account is signed in, it is chosen. A personal OneDrive is shown as "Personal OneDrive" in Settings. A user who wants something else still picks a folder in Settings. See §6.2.
27. **Installed with an MSI, built on a GitHub release** *(Resolved 2026-12-18; supersedes the MSIX packaging named earlier in this spec)*: the users work on machines where they have no admin rights. One **dual-purpose MSI** (WiX Toolset, `Scope="perUserOrMachine"`) installs for the current user with no elevation by default (`%LOCALAPPDATA%\Programs\DoableStack`), and offers "everyone" under Advanced (Program Files, elevation needed). It holds the self-contained `DoableStack.exe` and `ds.exe` and adds a Start menu shortcut, autostart (`Run` key) and `ds.exe` on PATH. Before an upgrade or uninstall it runs `DoableStack.exe --quit`. It never touches the data. The **version comes from the GitHub release tag** `vX.Y.Z`: publishing a release builds the MSI and attaches it to the release, and CI builds are `0.0.<run number>`. MSIX was dropped: it needs a signing certificate that is trusted on the machine, and the user's other project (M-Files Cloud CLI) already ships an MSI the same way. The MSI is not signed yet. See `spec/TODO.md`, "Installer and release".
28. **The MCP server mirrors the `ds` verbs** *(Resolved 2026-12-19)*: `ds mcp` is the C2 tool set built on the pipe requests that already exist, so a tool and its `/ds-*` command can never behave differently. One `place` tool with a destination (`now`, `parallel`, `next`, `bottom`) replaces the separate `now_solo`, `now_parallel` and `place` named in the C2 row, as `ds place` already does. Tasks are named by their short number (`T17`) with an `expect` word, as in the commands. The access model (§7.4) is carried in two places: the tool descriptions and server instructions tell Claude what it may do on its own (read, add, append notes), and Claude Code's permission prompt is the lock. The setup notes pre-allow only the read tools and `add_to_inbox`. In Claude Code's auto mode there is no prompt for a change that matches what the user asked (seen live: a requested `drop` ran without one); the prompt then guards only unrequested changes, and DoableStack's own checks (`expect`, Now only with `instructed_by_user`) still apply. `get_task` and `search` wait until the pipe can answer them. The slash commands stay; the tools are an addition.
29. **The user's data can be deleted, and no copy is left behind unasked** *(Resolved 2026-12-20; supersedes "leaves the old folder untouched" in §6.2's Settings)*: the privacy policy (`PRIVACY.md`) promises a way to remove everything. Settings → **Delete all my data** deletes the stack in the folder in use, the local data folder and this PC's settings, after a warning, and closes the app. Changing the data folder copies the stack and then asks: keep a copy in the old folder (the default) or delete it, with a warning; a synced folder's deletion reaches the other PCs. The app closes its storage, copies over anything it wrote after the copy, and only then deletes. Only DoableStack's own files are deleted, never a whole folder, because a chosen folder may hold other files. Uninstalling deletes nothing: an uninstall has no dialog to ask in, upgrades run it too, and the OneDrive stack is shared with the other PCs.
30. **The app is renamed DoableStack** *(Resolved 2026-12-20; supersedes the name in §10.23 and §10.25)*: the name DoStack is reserved in the Microsoft Store, where the MSI is to be published, and `doablestack.com` is the product's site. Every name follows: the projects and namespaces, `DoableStack.exe`, the installer (product name, install folder `Programs\DoableStack`, Start menu, `Run` value), the data folders `<OneDrive>\Apps\DoableStack` and `%LOCALAPPDATA%\DoableStack`, the pipe `DoableStack.Agent.<user>`, the mutex and quit event, the MCP server name `doablestack`, and the GitHub repository `HQJaTu/DoableStack`. **Kept:** the CLI `ds.exe` and the `/ds-*` commands (still the initials), the op-log format and the MSI `UpgradeCode`, so the new MSI replaces an installed DoStack. **No migration code** (the user's decision): the folders are renamed by hand while the app is closed on every PC, as with any rename the old and new builds do not see each other, and a DoStack install that is upgraded starts with an empty stack until its folders are renamed. An old running `DoStack.exe` does not hear the new quit event, so quit it before installing.
31. **The Microsoft Store gets an MSIX; the MSI stays for GitHub** *(Resolved 2026-12-21; adds to §10.27, which dropped MSIX)*: the Store accepts an MSI only if the installer and every exe and dll in it are signed with a certificate from a trusted certificate authority, while it signs an MSIX package itself, free. So the Store gets an MSIX built from the same self-contained `DoableStack.exe` and `ds.exe` (`src/DoableStack.Package/AppxManifest.xml`, `build/Build-Msix.ps1`), and GitHub releases keep the MSI. The package replaces the MSI's `Run` entry with a startup task, and `ds.exe` on PATH with an app execution alias (the desktop form, `uap3` + `desktop:ExecutionAlias`, declared on the tray app's application: a second application without a Start menu entry is a "headless app", which the Store refuses without a waiver). Under MSIX, Windows gives the app a private copy of `%LOCALAPPDATA%` (settings, spool, the local data folder); the user accepted this, and the OneDrive data is not affected. Test installs use the identity `DoableStackTest`; the Store build uses the identity Partner Center gives. How to build and test: `DEVELOPMENT.md`, "Developing the MSIX package".

## 11. Glossary

- **Stack:** the ordered list of prioritized work. Position in the stack is the only priority signal.
- **Level:** one position in the stack (#1, #2, …), holding 1–3 tasks of equal priority.
- **#1 / Now (In progress):** the top level, meaning the tasks being worked on in parallel.
- **#2 / Next:** the level that becomes Now when #1 is finished. Levels #3 and below have no label.
- **Tandem tasks:** intertwined tasks placed in the same level, so they are executed together and move together.
- **Push (Now: solo):** put a task on top alone, moving every existing level down one place.
- **Pop:** when #1 empties, the whole #2 level automatically becomes #1.
- **Parallel limit:** at most 3 tasks per level. The limit is hard and not configurable.
- **History:** the log of Done (and Dropped) tasks.
- **Board rank:** a Jira ticket's position on its team board (the Rank field). Together with status, it is the only Jira signal used for ordering, compared within one project only. The Jira priority field is ignored.
- **Own / others:** whether an integration scope (Jira project, GitHub repository) is my own team's, which allows limited write-back, or another team's (read-only).
- **Source:** the original artifact (email, Teams message, meeting) that the task came from.
- **Requester:** the person the task is owed to.
