using System;

namespace IMS.Services.Interfaces
{
    /// <summary>
    /// Injectable clock abstraction allowing deterministic time-boundary tests
    /// and timezone-normalized business checks.
    /// </summary>
    public interface IAppTimeProvider
    {
        DateTime UtcNow { get; }
        DateTime ConvertUtcToTimeZone(DateTime utcDateTime, string? timeZoneId = null);
        TimeZoneInfo ResolveTimeZone(string? timeZoneId = null);
    }
}
