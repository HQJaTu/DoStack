using DoableStack.Core;

namespace DoableStack.Infrastructure.Agent;

/// <summary>Carries out a validated pipe request against the queue. Must run on the thread that owns the stack (the UI
/// thread). Everything Claude does goes through the same <see cref="WorkStack"/> calls as the panel, so it is journaled,
/// synced and undoable (Ctrl+Z) like any user action (SPEC §7.4).</summary>
public static class AgentActions
{
    public const string Via = "claude_code";

    public static AgentReply Handle(WorkStack stack, AgentRequest r)
    {
        stack.Actor = new OpActor(Via, r.Op is AgentRequest.OpAdd or AgentRequest.OpView ? null : r.ByUser);
        try
        {
            return r.Op switch
            {
                AgentRequest.OpAdd => Add(stack, r.Add!),
                AgentRequest.OpView => new AgentReply(true, Text: QueueReport.Render(stack, Enum.Parse<QueueScope>(r.Scope!))),
                _ => Change(stack, r),
            };
        }
        finally { stack.Actor = null; }
    }

    // Everything new lands in the Inbox, unprioritized (SPEC §4.1). A Claude Code capture always has a source.
    private static AgentReply Add(WorkStack stack, AddRequest a)
    {
        var item = stack.Capture(a.Title, a.Source ?? Via, a.Link, a.Notes ?? "", a.Later);
        return new AgentReply(true, Text: $"T{item.Number}");
    }

    // SPEC §7.4: Now is the user's call. Claude may put a task into Now only when the user asked, which the caller states
    // with --by-user (its own word, but a deliberate step: the command files pass it, a stray call does not).
    private static AgentReply Place(WorkStack stack, WorkItem item, string what, AgentRequest r)
    {
        var dest = r.Text!;
        if (dest is "now" or "parallel" && !r.ByUser)
            return new AgentReply(false, "Moving a task into Now is the user's decision: it is only done when the user asked for it (--by-user). Nothing was changed.");

        var (result, where) = dest switch
        {
            "now" => (stack.NowSolo(item.Id), "Now, alone (#1; the previous Now moved down one level)"),
            "parallel" => (stack.NowParallel(item.Id), "Now, alongside the other #1 tasks"),
            "next" => (stack.NextUp(item.Id), "Next (#2)"),
            _ => (stack.Bottom(item.Id), "the bottom of the stack"),
        };
        return result switch
        {
            PlaceResult.Ok => new AgentReply(true, Text: $"Moved {what} to {where}. Ctrl+Z in the panel undoes it."),
            PlaceResult.LevelFull => new AgentReply(false, "#1 already has 3 tasks, so nothing was changed. Use \"now\" to put it alone in Now (the three move down together), or ask the user."),
            _ => new AgentReply(false, $"{what} could not be moved."),
        };
    }

    private static AgentReply Change(WorkStack stack, AgentRequest r)
    {
        var item = stack.FindLive(r.Task!.Value);
        if (item is null) return new AgentReply(false, $"There is no live task T{r.Task}. Read the queue again (ds stack).");
        if (r.Expect is not null && !item.Title.Contains(r.Expect, StringComparison.OrdinalIgnoreCase))
            return new AgentReply(false, $"T{item.Number} is now \"{item.Title}\", not a task about \"{r.Expect}\". Nothing was changed. Read the queue again (ds stack).");

        var what = $"T{item.Number} \"{item.Title}\"";
        switch (r.Op)
        {
            case AgentRequest.OpPlace: return Place(stack, item, what, r);
            case AgentRequest.OpMove: return Move(stack, item, what, r);
            case AgentRequest.OpEdit:
                var old = item.Title;
                if (!stack.Edit(item.Id, r.Text!)) return new AgentReply(false, $"{what} could not be renamed.");
                if (old == item.Title) return new AgentReply(true, Text: $"{what} already has that title.");
                return new AgentReply(true, Text: $"Renamed T{item.Number}: \"{old}\" -> \"{item.Title}\". Ctrl+Z in the panel undoes it.");
        }

        bool ok; string done;
        switch (r.Op)
        {
            case AgentRequest.OpDone: ok = stack.Done(item.Id); done = $"Marked done: {what}"; break;
            case AgentRequest.OpDrop: ok = stack.Drop(item.Id); done = $"Dropped: {what}"; break;
            case AgentRequest.OpWait: ok = stack.Wait(item.Id, r.Text!); done = $"Now waiting on {r.Text}: {what}"; break;
            default: ok = stack.AppendNote(item.Id, r.Text!); done = $"Note added to {what}"; break;
        }
        return ok ? new AgentReply(true, Text: done + ". Ctrl+Z in the panel undoes it.")
                  : new AgentReply(false, $"{what} could not be changed (for example the notes are full).");
    }

    // One step up or down the stack, like Alt+Up/Down in the panel. Anything that changes who is in #1 is the user's call.
    private static AgentReply Move(WorkStack stack, WorkItem item, string what, AgentRequest r)
    {
        int dir = r.Text == "up" ? -1 : 1;
        int level = stack.Levels.ToList().FindIndex(l => l.Contains(item));
        if (level < 0) return new AgentReply(false, $"{what} is not in the stack, so it cannot be moved up or down. Use place to put it in the stack.");

        bool touchesNow = level == 0 || (level == 1 && dir < 0 && stack.Levels[1].Count == 1);
        if (touchesNow && !r.ByUser)
            return new AgentReply(false, "That would change what is in Now, which is the user's decision: it is only done when the user asked for it (--by-user). Nothing was changed.");

        string Shape() => string.Join("/", stack.Levels.Select(l => string.Join("+", l.Select(x => x.Id))));
        var before = Shape();
        var result = stack.Move(item.Id, dir);
        if (result != PlaceResult.Ok) return new AgentReply(false, $"{what} could not be moved.");
        if (Shape() == before) return new AgentReply(true, Text: $"{what} is already at the {(dir < 0 ? "top" : "bottom")} of the stack. Nothing changed.");
        var now = stack.Levels.ToList().FindIndex(l => l.Contains(item)) + 1;
        return new AgentReply(true, Text: $"Moved {what} {r.Text}; it is now in level #{now}. Ctrl+Z in the panel undoes it.");
    }
}
