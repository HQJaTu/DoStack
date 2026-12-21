using DoableStack.Core;

namespace DoableStack.Core.Tests;

public class LowPriorityTests
{
    private static (WorkStack Stack, List<Op> Ops) Recording()
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new WorkStack { Clock = () => t = t.AddMinutes(1) };
        var ops = new List<Op>();
        s.Journal += ops.Add;
        return (s, ops);
    }

    [Fact]
    public void Captures_are_not_low_priority_unless_asked()
    {
        var (s, ops) = Recording();
        Assert.False(s.Capture("normal").LowPriority);
        Assert.Null(ops[0].Low); // keeps old logs and old readers unchanged
    }

    [Fact]
    public void A_later_capture_stays_in_the_inbox_and_is_flagged()
    {
        var (s, _) = Recording();
        var x = s.Capture("flaky test", lowPriority: true);
        Assert.True(x.LowPriority);
        Assert.Contains(x, s.Inbox);
        Assert.Empty(s.Levels);
    }

    [Fact]
    public void The_flag_survives_replay_on_another_device()
    {
        var (a, ops) = Recording();
        var x = a.Capture("flaky test", lowPriority: true);
        var b = new WorkStack(); b.Replay(ops);
        Assert.True(b.Inbox.Single(i => i.Id == x.Id).LowPriority);
    }

    [Fact]
    public void The_flag_survives_a_json_round_trip_of_the_op()
    {
        var (a, ops) = Recording();
        a.Capture("flaky test", lowPriority: true);
        var json = System.Text.Json.JsonSerializer.Serialize(ops[0]);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<Op>(json)!.Low);
    }
}
