---
description: Mark a DoableStack task as waiting on someone (T17 on Matti)
argument-hint: [T17] <on whom>
allowed-tools: Bash(ds stack:*)
---

Move one task in the user's DoableStack to Waiting, with the name of who or what it waits on. It changes the user's queue,
so Claude Code asks for permission to run `ds wait` the first time; the user can allow it permanently. Never use any other
`ds` command that changes the queue.

Given by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Work out **which task** and **on whom**:
   - A leading task number (`T17` or `17`) names the task; the rest is who it waits on ("Matti", "review from Abhishek",
     "customer reply").
   - With no number, pick the one task we were just talking about. If **not exactly one** task fits, list the
     candidates and ask. If it is not clear on whom, ask; do not invent a name.
3. Run `ds wait T<number> <on whom> --expect "<one distinctive word from that task's title line>" --by-user`.
   The `--expect` word makes `ds` refuse if the number now belongs to a different task. Take the word from the title line itself (the text after `- [T17]`): never from the `source:`, `link:` or `notes:` lines under it, which the check does not look at. `--by-user` is correct: the user
   typed this command.
4. Confirm in one short line using the command's output. Mention that `Ctrl+Z` in the panel undoes it.

If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
