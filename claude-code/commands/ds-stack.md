---
description: Show the whole DoableStack: stack, waiting and inbox
allowed-tools: Bash(ds stack:*)
---

Run `ds stack`. It prints every level of the stack in order (#1 Now, #2 Next, then #3 and below), the tasks that are
waiting on someone, and the Inbox titles (tasks not yet prioritised; ones marked low priority were captured with
`/ds-later`). It is read-only.

Show it as a compact list that keeps the order and the levels (tasks in one level have equal priority). Keep the notes
out unless the user asks for a task's details. Do not use any other `ds` command.

If the output says DoableStack is not running, tell the user to start it. If `ds` is not found, say it is not on the PATH
and point to `claude-code/README.md` in the DoableStack repository. Do not retry.
