---
description: Add a task to the DoableStack Inbox (no text = capture what we were just discussing)
argument-hint: [task text]
allowed-tools: Bash(ds add:*)
---

Add one task to the user's DoableStack Inbox with the `ds` command. It only ever lands in the Inbox: never try to
prioritise it, and never use any other `ds` command.

Task text given by the user: $ARGUMENTS

1. **If text was given**, use it as the title exactly as typed. Do not rewrite it.
2. **If no text was given**, capture what we were just talking about: write a short title (under 80 characters,
   imperative, no trailing full stop) and notes with the context needed to pick it up cold: file and line, the error
   message, what was tried, the current hypothesis. Keep the notes factual and short.
3. Work out the source for `--source`: `claude_code: <repository folder name> @ <git branch>` (run
   `git rev-parse --show-toplevel` and `git branch --show-current` if you do not already know them; if this is not a git
   repository, use the folder name). If there is an https link that clearly belongs to the task (a Jira ticket, a pull
   request), pass it with `--link`. Never pass an `http://` link.
4. Pass multi-line text through standard input so quoting cannot break it: the first line is the title, the rest is notes.

```
ds add --stdin --source "claude_code: <repo> @ <branch>" [--link https://…] <<'DS'
<title>
<notes, if any>
DS
```

With text from the user and no notes, this is enough: `ds add --source "claude_code: <repo> @ <branch>" <the text>`.

Then confirm in one short line using the command's output. If `ds` is not found, say it is not on the PATH and point to
`claude-code/README.md` in the DoableStack repository. Do not retry, and do not do anything else.
