---
description: Show what is in Now (#1) in the DoableStack
allowed-tools: Bash(ds now:*)
---

Run `ds now`. It prints the user's #1 Now task or tasks (a level can hold up to three tasks of equal priority that are
worked on in parallel), each with its source, link and notes. It is read-only.

Show the result briefly: one line per task, plus anything from the notes or link that matters for starting. Do not start
working on a task unless the user asks. Do not use any other `ds` command.

If the output says DoableStack is not running, tell the user to start it. If `ds` is not found, say it is not on the PATH
and point to `claude-code/README.md` in the DoableStack repository. Do not retry.
