---
description: Drop a DoableStack task (discard it without doing it)
argument-hint: [T17]
allowed-tools: Bash(ds stack:*)
---

Drop one task in the user's DoableStack: remove it without doing it. (A finished task is `/ds-done`, not this.) It changes
the user's queue, so Claude Code asks for permission to run `ds drop` the first time; the user can allow it permanently.
Never use any other `ds` command that changes the queue.

Task named by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Pick the task:
   - If the user gave a task number (`T17` or `17`), use it.
   - Otherwise pick the one task that matches what the user said or what we were just talking about. If **not exactly
     one** task fits, do not guess: list the candidates and ask which one.
3. Run `ds drop T<number> --expect "<one distinctive word from that task's title line>"`. Take the word from the title
   line itself (the text after `- [T17]`): never from the `source:`, `link:` or `notes:` lines under it. The `--expect`
   word makes `ds` refuse if the number now belongs to a different task.
4. Confirm in one short line using the command's output (it names the task). Mention that `Ctrl+Z` in the panel brings it
   back.

If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
