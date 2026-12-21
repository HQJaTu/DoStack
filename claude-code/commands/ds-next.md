---
description: What should I work on? Shows Now (#1) and Next (#2) from the DoableStack
allowed-tools: Bash(ds next:*)
---

Run `ds next`. It prints the user's #1 Now and #2 Next levels, each task with its source, link and notes. It is
read-only.

Answer "what's next?" in a few lines: what is in Now, what is in Next, and for each task the context you would need to
start (the link, the Jira key or file mentioned in the notes). Then offer to start the first Now task, and wait for the
user to say yes. Do not start working on a task on your own and do not use any other `ds` command.

If the output says DoableStack is not running, tell the user to start it. If `ds` is not found, say it is not on the PATH
and point to `claude-code/README.md` in the DoableStack repository. Do not retry.
