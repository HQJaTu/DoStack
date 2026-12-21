---
description: Add a low-priority finding to the DoableStack Inbox (look at it later)
argument-hint: [finding text]
allowed-tools: Bash(ds add:*)
---

Add one **low-priority finding** to the user's DoableStack Inbox with `ds add --later`. Use it for something noticed on
the side that must be checked or fixed later, such as a flaky test, a suspicious query or a missing log line. It lands in
the Inbox marked as low priority; never try to prioritise it, and never use any other `ds` command.

Finding text given by the user: $ARGUMENTS

1. **If text was given**, use it as the title exactly as typed. Do not rewrite it.
2. **If no text was given**, capture the side issue we were just talking about: a short title (under 80 characters,
   imperative, no trailing full stop) and notes with what is needed to pick it up cold: file and line, the error message,
   what was seen, the suspicion. Keep the notes factual and short.
3. Work out the source for `--source`: `claude_code: <repository folder name> @ <git branch>` (run
   `git rev-parse --show-toplevel` and `git branch --show-current` if you do not already know them; if this is not a git
   repository, use the folder name). If an https link clearly belongs to it (a Jira ticket, a pull request), pass it with
   `--link`. Never pass an `http://` link.
4. Pass multi-line text through standard input so quoting cannot break it: the first line is the title, the rest is notes.

```
ds add --later --stdin --source "claude_code: <repo> @ <branch>" [--link https://…] <<'DS'
<title>
<notes, if any>
DS
```

With text from the user and no notes, this is enough: `ds add --later --source "claude_code: <repo> @ <branch>" <the text>`.

Then confirm in one short line using the command's output. Do not carry on with the finding. If `ds` is not found, say
it is not on the PATH and point to `claude-code/README.md` in the DoableStack repository. Do not retry.
