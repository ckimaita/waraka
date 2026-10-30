using NodaTime;

namespace App.Core.Time;

public interface IAppClock
{
    Instant GetCurrentInstant();
}

public sealed class SystemAppClock : IAppClock
{
    public Instant GetCurrentInstant() => SystemClock.Instance.GetCurrentInstant();
}
