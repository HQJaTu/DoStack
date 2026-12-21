---
description: Change the title of a DoableStack task (fix a typo)
argument-hint: T17 <new title>
allowed-tools: Bash(ds stack:*)
---

Change the title of one task in the user's DoableStack. It changes the user's queue, so Claude Code asks for permission to
run `ds edit` the first time; the user can allow it permanently. Never use any other `ds` command that changes the queue.

Given by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers and titles. Never use a number from memory: numbers are reused after a wrap.
2. Work out **which task** and **the complete new title**:
   - A leading task number (`T17` or `17`) names the task. The rest is the new title, used exactly as typed. If the user
     described a correction instead ("fix the typo in T7"), apply only that correction to the current title and keep
     everything else, including any link, exactly as it is.
   - With no number, pick the one task the user means. If **not exactly one** task fits, or the new title is unclear,
     ask. Do not invent a title.
3. Run `ds edit T<number> <new title> --expect "<one distinctive word from the CURRENT title line>"`. The word is checked
   against the title as it is now, not the new one, and must come from the title line itself (the text after `- [T17]`),
   never from the `source:`, `link:` or `notes:` lines. It makes `ds` refuse if the number now belongs to a different task.
4. Confirm in one short line using the command's output (it shows the old and the new title). Mention that `Ctrl+Z` in the
   panel restores the old title.

If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
