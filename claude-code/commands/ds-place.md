---
description: Move a DoableStack task to Now (alone or parallel), Next or the bottom
argument-hint: [T17] now | parallel | next | bottom
allowed-tools: Bash(ds stack:*)
---

Move one task in the user's DoableStack. It changes the user's queue, so Claude Code asks for permission to run `ds place`
the first time; the user can allow it permanently. Never use any other `ds` command that changes the queue.

Given by the user: $ARGUMENTS

The four destinations mirror the panel's keys:

| Destination | Meaning | Panel key |
|---|---|---|
| `now` | #1 Now, **alone**; the previous Now moves down to #2 | `1` |
| `parallel` | #1 Now, **alongside** the tasks already there (a level holds at most 3) | `2` |
| `next` | its own level at #2 | `3` |
| `bottom` | the bottom of the stack | `4` |

1. Run `ds stack` and read the current numbers. Never use a number from memory: numbers are reused after a wrap.
2. Work out **which task** and **where**:
   - A leading task number (`T17` or `17`) names the task. "Now", "now solo" or "alone" means `now`; "now parallel",
     "alongside" or "with the others" means `parallel`.
   - With no number, pick the one task we were just talking about. If **not exactly one** task fits, list the
     candidates and ask. If the destination is missing or unclear, ask; do not choose one.
3. Run `ds place T<number> <destination> --expect "<one distinctive word from that task's title line>" --by-user`.
   Take the word from the title line itself (the text after `- [T17]`): never from the `source:`, `link:` or `notes:`
   lines under it. The `--expect` word makes `ds` refuse if the number now belongs to a different task. `--by-user` is
   correct here and **required for Now**: moving a task into Now is the user's decision, and the user typed this command.
4. Confirm in one short line using the command's output. Mention that `Ctrl+Z` in the panel undoes it.

If #1 already has three tasks, `parallel` is refused and nothing changes: say so and ask whether to put it alone in Now
(`now`, the three move down together). Do not do that on your own. If the output says there is no such task or that the
title does not match, say so and read the queue again instead of retrying blindly. If DoableStack is not running, tell the
user to start it; nothing was changed. If `ds` is not found, say it is not on the PATH and point to
`claude-code/README.md` in the DoableStack repository.
