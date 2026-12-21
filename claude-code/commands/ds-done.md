---
description: Mark a DoableStack task done (by its number, e.g. T17, or by what we were working on)
argument-hint: [T17 | task text]
allowed-tools: Bash(ds stack:*)
---

Mark one task in the user's DoableStack as done. It changes the user's queue, so Claude Code asks for permission to run
`ds done` the first time; the user can allow it permanently. Never use any other `ds` command that changes the queue.

Task named by the user: $ARGUMENTS

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Pick the task:
   - If the user gave a task number (`T17` or `17`), use it.
   - If the user gave text, or nothing, pick the one task that matches that text or what we were just working on (its
     title, a Jira key, a pull request).
   - If **not exactly one** task fits, do not guess: list the candidates and ask which one.
3. Run `ds done T<number> --expect "<one distinctive word from that task's title line>" --by-user`. The
   `--expect` word makes `ds` refuse if the number now belongs to a different task. Take the word from the title line itself (the text after `- [T17]`): never from the `source:`, `link:` or `notes:` lines under it, which the check does not look at, so use a word you really saw in the
   title. `--by-user` is correct here: the user typed this command.
4. Confirm in one short line using the command's output (it names the task). Mention that `Ctrl+Z` in the panel undoes it.

If the output says there is no such task or that the title does not match, say so and read the queue again instead of
retrying blindly. If DoableStack is not running, tell the user to start it; nothing was changed. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository.
