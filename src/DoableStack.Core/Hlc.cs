namespace DoableStack.Core;

/// <summary>
/// Hybrid logical clock timestamp (SPEC §6.2): wall-clock milliseconds plus a counter. Unlike the raw wall clock it never
/// goes backwards and, once a machine has seen another machine's op, its own next op sorts after it, even when the two
/// machines' clocks disagree. The text form is fixed-width hex, so ordinary string comparison gives the right order.
/// </summary>
public readonly record struct Hlc(long Ms, int Counter) : IComparable<Hlc>
{
    public int CompareTo(Hlc other) => Ms != other.Ms ? Ms.CompareTo(other.Ms) : Counter.CompareTo(other.Counter);

    public static bool operator <(Hlc a, Hlc b) => a.CompareTo(b) < 0;
    public static bool operator >(Hlc a, Hlc b) => a.CompareTo(b) > 0;
    public static bool operator <=(Hlc a, Hlc b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Hlc a, Hlc b) => a.CompareTo(b) >= 0;

    public override string ToString() => $"{Ms:x12}-{Counter:x4}";

    public static bool TryParse(string? text, out Hlc value)
    {
        value = default;
        if (text is null) return false;
        var parts = text.Split('-');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var ms) ||
            !int.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out var c)) return false;
        value = new Hlc(ms, c);
        return true;
    }

    /// <summary>The stamp for an op written before clocks existed (format 1): its wall-clock time, counter 0.</summary>
    public static Hlc FromTime(DateTime utc) => new(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds(), 0);
}

/// <summary>Issues strictly increasing <see cref="Hlc"/> stamps for local ops and absorbs the stamps of remote ops.</summary>
public sealed class HybridClock
{
    private readonly Func<DateTime> _utcNow;
    private Hlc _last;

    public HybridClock(Func<DateTime>? utcNow = null) => _utcNow = utcNow ?? (() => DateTime.UtcNow);

    /// <summary>The stamp for a new local op: later than everything issued or observed so far.</summary>
    public Hlc Next()
    {
        var wall = Hlc.FromTime(_utcNow()).Ms;
        _last = wall > _last.Ms ? new Hlc(wall, 0) : new Hlc(_last.Ms, _last.Counter + 1);
        return _last;
    }

    /// <summary>Called for every remote stamp seen, so the next local stamp sorts after it.</summary>
    public void Observe(Hlc remote)
    {
        if (remote > _last) _last = remote;
    }
}
