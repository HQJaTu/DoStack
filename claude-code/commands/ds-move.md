---
description: Move a DoableStack task one step up or down the stack
argument-hint: [T17] up | down
allowed-tools: Bash(ds stack:*)
---

Move one task in the user's DoableStack one step up or down, like `Alt+↑` / `Alt+↓` in the panel. (To put a task in Now,
Next or at the bottom, use `/ds-place`.) It changes the user's queue, so Claude Code asks for permission to run `ds move`
the first time; the user can allow it permanently. Never use any other `ds` command that changes the queue.

Given by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Work out **which task** and **which direction**:
   - A leading task number (`T17` or `17`) names the task. "Up", "higher" or "earlier" means `up`; "down", "lower" or
     "later" means `down`.
   - With no number, pick the one task we were just talking about. If **not exactly one** task fits, or the direction is
     unclear, ask; do not choose.
3. Run `ds move T<number> <up|down> --expect "<one distinctive word from that task's title line>" --by-user`. Take the word
   from the title line itself (the text after `- [T17]`), never from the `source:`, `link:` or `notes:` lines. The
   `--expect` word makes `ds` refuse if the number now belongs to a different task. `--by-user` is correct here and
   **required for any move that changes what is in Now** (a task leaving or entering #1): that is the user's decision, and
   the user typed this command.
4. Confirm in one short line using the command's output (it says which level the task is in now, or that it was already at
   the top or bottom). Mention that `Ctrl+Z` in the panel undoes it.

Only a task in the stack can be moved; for an Inbox or Waiting task the output says so, and `/ds-place` is the command to
use. If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
