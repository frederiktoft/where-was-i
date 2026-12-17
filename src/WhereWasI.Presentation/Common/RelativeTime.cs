using System.Globalization;

namespace WhereWasI.Presentation.Common;

public static class RelativeTime
{
    /// <summary>Formats <paramref name="value"/> relative to <paramref name="now"/>, e.g. "5m ago", "3h ago", "2d ago".</summary>
    public static string Format(DateTimeOffset value, DateTimeOffset now)
    {
        var elapsed = now - value;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalMinutes}m ago");
        }

        if (elapsed < TimeSpan.FromDays(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours}h ago");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalDays}d ago");
    }
}
