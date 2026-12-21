namespace DoableStack.Core;

public enum WorkState { Inbox, Stack, Waiting, Done, Dropped }

public sealed class WorkItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    /// <summary>The short human name (T17): unique among live tasks once all devices have merged. The id stays the identity.</summary>
    public int Number { get; set; }
    public string Notes { get; set; } = "";
    public WorkState State { get; set; } = WorkState.Inbox;
    public string? SourceText { get; set; }
    public string? SourceLink { get; set; }
    /// <summary>A finding captured to look at later (Claude Code /ds-later, SPEC §7.4). Triage suggests Bottom for these.</summary>
    public bool LowPriority { get; set; }
    public string? WaitingOn { get; set; }
    /// <summary>When it was put into Waiting; gives the Waiting list a deterministic order on every device.</summary>
    public DateTime? WaitingSinceUtc { get; set; }
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }

    public WorkItem Clone() => (WorkItem)MemberwiseClone();
}
