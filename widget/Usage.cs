using System.Globalization;
using System.Text.Json;

namespace ClaudeUsageWidget;

public sealed record Limit(string Kind, double Percent, DateTimeOffset? ResetsAt)
{
    public string App => Kind.StartsWith("codex_") ? "Codex" : "Claude";
    private int Minutes => Kind switch { "five_hour" => 300, "seven_day" => 10080, _ => Kind.StartsWith("codex_") && int.TryParse(Kind.AsSpan(6), out var m) ? m : -1 };

    public string ShortName => Minutes switch { -1 => "Spend", 0 => "Limit", 10080 => "Week", >= 40320 and <= 44640 => "Month", < 1440 => $"{Minutes / 60}h", _ => $"{Minutes / 1440}d" };
    public string LongName => Minutes switch { -1 => "Spend limit", 0 => "Limit", 10080 => "Weekly limit", >= 40320 and <= 44640 => "Monthly limit", < 1440 => $"{Minutes / 60}-hour limit", _ => $"{Minutes / 1440}-day limit" };

    /// A window whose reset time has passed is empty again, even before Claude's next reply says so.
    public bool HasReset(DateTimeOffset now) => ResetsAt is { } r && r <= now;
    public int PercentAt(DateTimeOffset now) => HasReset(now) ? 0 : (int)Math.Round(Math.Max(0, Percent), MidpointRounding.AwayFromZero);

    /// "Resets Wed 12:30 pm, in 4h 20m"; a date instead of the weekday once a weekday would be ambiguous.
    public string When(DateTimeOffset now)
    {
        if (ResetsAt is not { } r) return "";
        var at = r.ToLocalTime().ToString(r - now < TimeSpan.FromDays(7) ? "ddd h:mm tt" : "d MMM h:mm tt");
        return HasReset(now) ? $"Reset {at}" : $"Resets {at}, in {Countdown(now)}";
    }

    public string Countdown(DateTimeOffset now) =>
        ResetsAt is not { } r ? "" : r <= now ? "reset" : Usage.Span(r - now);
}

public sealed record Usage(DateTimeOffset UpdatedAt, IReadOnlyList<Limit> Limits)
{
    /// Null when the file is missing, half-written or not ours; callers keep the last good reading.
    public static Usage? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var limits = new List<Limit>();
            foreach (var l in doc.RootElement.GetProperty("limits").EnumerateArray())
            {
                DateTimeOffset? resets = l.TryGetProperty("resetsAt", out var r) && r.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
                limits.Add(new Limit(l.GetProperty("kind").GetString() ?? "", l.GetProperty("percentUsed").GetDouble(), resets));
            }
            var at = DateTimeOffset.FromUnixTimeMilliseconds((long)doc.RootElement.GetProperty("updatedAt").GetDouble());
            return new Usage(at, limits);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// Codex's answer to account/rateLimits/read. How many limits there are, and how long, depends on the plan.
    public static Usage? ParseCodex(string json, DateTimeOffset now)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var rates = doc.RootElement.GetProperty("result").GetProperty("rateLimits");
            var limits = new List<Limit>();
            foreach (var name in (string[])["primary", "secondary"])
            {
                if (!rates.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) continue;
                var minutes = w.TryGetProperty("windowDurationMins", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt64() : 0;
                DateTimeOffset? resets = w.TryGetProperty("resetsAt", out var r) && r.ValueKind == JsonValueKind.Number ? DateTimeOffset.FromUnixTimeSeconds(r.GetInt64()) : null;
                limits.Add(new Limit($"codex_{minutes}", w.GetProperty("usedPercent").GetDouble(), resets));
            }
            return new Usage(now, limits);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    public static string Span(TimeSpan s)
    {
        var m = (long)Math.Ceiling(s.TotalMinutes);
        return m >= 1440 ? $"{m / 1440}d {m % 1440 / 60}h" : m >= 60 ? $"{m / 60}h {m % 60}m" : $"{m}m";
    }

    public string Age(DateTimeOffset now)
    {
        var s = now - UpdatedAt;
        return s.TotalMinutes < 1 ? "Updated just now"
            : s.TotalHours < 1 ? $"Updated {(int)s.TotalMinutes} min ago"
            : s.TotalDays < 1 ? $"Updated {(int)s.TotalHours} h ago"
            : $"Updated {(int)s.TotalDays} d ago";
    }
}
