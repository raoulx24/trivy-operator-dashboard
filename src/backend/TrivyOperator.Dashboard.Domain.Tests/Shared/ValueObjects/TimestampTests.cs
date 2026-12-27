using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.Shared.ValueObjects;

public sealed class TimestampTests
{
    private static readonly DateTime Noon = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    // on a machine set to UTC the local case proves little: the time is the same
    [Fact]
    public void Value_is_always_utc()
    {
        Assert.Equal((Noon, DateTimeKind.Utc), Read(Noon));
        Assert.Equal((Noon, DateTimeKind.Utc), Read(Noon.ToLocalTime()));
        // Kubernetes and Trivy write UTC: a time that does not say what it is, is one
        Assert.Equal((Noon, DateTimeKind.Utc), Read(DateTime.SpecifyKind(Noon, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void Later_is_greater()
    {
        Timestamp early = new(Noon);
        Timestamp same = new(Noon);
        Timestamp late = new(Noon.AddTicks(1));

        Assert.True(early < late && late > early && early <= late && late >= early);
        Assert.False(early > late || late < early || early >= late || late <= early);
        Assert.True(early <= same && early >= same && early == same);
        Assert.False(early < same || early > same);
        Assert.Equal([early, late,], new[] { late, early, }.Order());
    }

    // stored as text in Redis: nothing may be lost
    [Fact]
    public void Text_keeps_every_tick()
    {
        Assert.Equal("2026-01-15T12:00:00.0000001Z", new Timestamp(Noon.AddTicks(1)).ToString());
    }

    private static (DateTime, DateTimeKind) Read(DateTime value)
    {
        DateTime read = new Timestamp(value).Value;

        return (read, read.Kind);
    }
}