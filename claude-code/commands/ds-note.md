---
description: Add a note to a DoableStack task (T17 plus text; no text = what we just found out)
argument-hint: [T17] [note text]
allowed-tools: Bash(ds stack:*)
---

Append a note to one task in the user's DoableStack, so the task carries the context you would need to pick it up later.
Notes are only ever added to the end; nothing already there is changed. Claude Code asks for permission to run `ds note`
the first time; the user can allow it permanently. Never use any other `ds` command that changes the queue.

Given by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Work out **which task** and **what to write**:
   - A leading task number (`T17` or `17`) names the task; the rest is the note, used as typed.
   - With no number, pick the one task the note is about. If **not exactly one** task fits, list the candidates and ask.
   - With no text, write the note yourself from what we were just doing: short and factual (file and line, error message,
     what was tried, the current hypothesis, a link if there is an https one).
3. Pass the note through standard input so quoting cannot break it:

```
ds note T<number> --stdin --expect "<one distinctive word from that task's title line>" --by-user <<'DS'
<the note, one or more lines>
DS
```

   The `--expect` word makes `ds` refuse if the number now belongs to a different task. Take the word from the title line itself (the text after `- [T17]`): never from the `source:`, `link:` or `notes:` lines under it, which the check does not look at. `--by-user` is correct: the user
   typed this command. Never put an `http://` link in a note.
4. Confirm in one short line using the command's output. Mention that `Ctrl+Z` in the panel undoes it.

If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
