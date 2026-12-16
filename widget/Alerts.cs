using System.Text.Json;

namespace ClaudeUsageWidget;

public sealed record Alert(string Kind, string Title, string Body);

/// Decides when a limit is worth a notification: once at 80%, once at 95%, and
/// once when a limit that got that far resets. Its state is saved, so a restart repeats nothing.
public sealed class Alerts
{
    private sealed record Seen(DateTimeOffset? ResetsAt, int Level);

    // Claude reports the same reset time with slightly different fractions of a second.
    private static readonly TimeSpan SameWindow = TimeSpan.FromMinutes(10), StillNews = TimeSpan.FromHours(1);
    private readonly Dictionary<string, Seen> seen;

    public Alerts(string? saved = null)
    {
        try { seen = JsonSerializer.Deserialize<Dictionary<string, Seen>>(saved ?? "{}") ?? []; }
        catch (JsonException) { seen = []; }
    }

    public string Save() => JsonSerializer.Serialize(seen);

    public List<Alert> Check(Usage usage, DateTimeOffset now)
    {
        var alerts = new List<Alert>();
        foreach (var limit in usage.Limits)
        {
            var name = $"{limit.App} {char.ToLowerInvariant(limit.LongName[0])}{limit.LongName[1..]}";
            var last = seen.GetValueOrDefault(limit.Kind) ?? new Seen(null, 0);
            if (last.ResetsAt - limit.ResetsAt > SameWindow) continue; // a late reading of an older window

            var isNewWindow = limit.ResetsAt - last.ResetsAt > SameWindow;
            if (isNewWindow || limit.HasReset(now))
            {
                if (last.Level > 0 && now - last.ResetsAt < StillNews)
                    alerts.Add(new Alert(limit.Kind, $"{name} has reset", "Your usage starts again from zero."));
                last = new Seen(limit.ResetsAt, 0);
            }

            var percent = limit.PercentAt(now);
            var level = percent >= 95 ? 95 : percent >= 80 ? 80 : 0;
            if (level > last.Level)
                alerts.Add(new Alert(limit.Kind, percent >= 100 ? $"{name} used up" : $"{name} at {percent}%", limit.When(now)));
            seen[limit.Kind] = new Seen(limit.ResetsAt, Math.Max(level, last.Level));
        }
        return alerts;
    }
}
