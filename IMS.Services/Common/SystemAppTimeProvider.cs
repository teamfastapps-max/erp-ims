using System;
using System.Collections.Generic;
using IMS.Services.Interfaces;

namespace IMS.Services.Common
{
    public class SystemAppTimeProvider : IAppTimeProvider
    {
        public const string DefaultTimeZoneId = "Asia/Kolkata";

        private static readonly Dictionary<string, string> IanaToWindowsAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Asia/Kolkata"] = "India Standard Time",
            ["Asia/Calcutta"] = "India Standard Time",
            ["UTC"] = "UTC",
            ["Etc/UTC"] = "UTC"
        };

        public virtual DateTime UtcNow => DateTime.UtcNow;

        public DateTime ConvertUtcToTimeZone(DateTime utcDateTime, string? timeZoneId = null)
        {
            var utc = utcDateTime.Kind == DateTimeKind.Utc
                ? utcDateTime
                : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
            var tz = ResolveTimeZone(timeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }

        public TimeZoneInfo ResolveTimeZone(string? timeZoneId = null)
        {
            var target = string.IsNullOrWhiteSpace(timeZoneId) ? DefaultTimeZoneId : timeZoneId.Trim();
            if (TimeZoneInfo.TryFindSystemTimeZoneById(target, out var direct))
                return direct;

            if (IanaToWindowsAliases.TryGetValue(target, out var winId) &&
                TimeZoneInfo.TryFindSystemTimeZoneById(winId, out var aliased))
                return aliased;

            // Final fallback: explicit +05:30 fixed offset for Asia/Kolkata
            if (string.Equals(target, "Asia/Kolkata", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(target, "India Standard Time", StringComparison.OrdinalIgnoreCase))
            {
                return TimeZoneInfo.CreateCustomTimeZone("Asia/Kolkata", TimeSpan.FromHours(5.5), "India Standard Time", "IST");
            }

            return TimeZoneInfo.Utc;
        }
    }
}
