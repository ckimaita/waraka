using App.Core.Time;
using NodaTime;

namespace App.Core.Tests;

public class ClockTests
{
    [Fact]
    public void SystemClockReturnsAnInstant()
    {
        var before = SystemClock.Instance.GetCurrentInstant();
        var actual = new SystemAppClock().GetCurrentInstant();
        var after = SystemClock.Instance.GetCurrentInstant();

        Assert.InRange(actual, before, after);
    }
}
