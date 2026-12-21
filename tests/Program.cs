using ClaudeUsageWidget;
int failed = 0;
void Eq<T>(string name, T got, T want) { var ok = Equals(got, want); if (!ok) failed++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok ? "" : $": got {got}, want {want}")}"); }

var now = DateTimeOffset.Parse("2026-12-16T06:00:00Z");
var u = Usage.Parse("""{"updatedAt":1797400800000,"limits":[{"kind":"five_hour","percentUsed":23.5,"resetsAt":"2026-12-16T10:30:00.967Z"},{"kind":"seven_day","percentUsed":7,"resetsAt":"2026-12-23T00:00:00Z"}]}""")!;
Eq("two limits", u.Limits.Count, 2);
Eq("percent rounds", u.Limits[0].PercentAt(now), 24);
Eq("hours countdown", u.Limits[0].Countdown(now), "4h 31m");
Eq("days countdown", u.Limits[1].Countdown(now), "6d 18h");
Eq("expired window is empty", u.Limits[0].PercentAt(now.AddHours(5)), 0);
Eq("expired window says reset", u.Limits[0].Countdown(now.AddHours(5)), "reset");
Eq("under a minute", Usage.Span(TimeSpan.FromSeconds(20)), "1m");
Eq("exactly an hour", Usage.Span(TimeSpan.FromHours(1)), "1h 0m");
Eq("no reset time", new Limit("five_hour", 5, null).Countdown(now), "");
Eq("half-written file", Usage.Parse("{\"updatedAt\":17"), null);
Eq("empty file", Usage.Parse(""), null);
Eq("wrong shape", Usage.Parse("[]"), null);
Eq("missing field", Usage.Parse("{\"limits\":[]}"), null);
Eq("age", new Usage(now, []).Age(now.AddMinutes(12)), "Updated 12 min ago");

// ---- alerts ----
var resets = now.AddHours(2);
Usage At(double pct, DateTimeOffset? r = null, string kind = "five_hour") => new(now, [new Limit(kind, pct, r ?? resets)]);
var a = new Alerts();
string Fire(Usage usage, DateTimeOffset when) => string.Join(",", a.Check(usage, when).Select(x => x.Title));

Eq("quiet below 80", Fire(At(79), now), "");
Eq("alerts at 80", Fire(At(80), now), "Claude 5-hour limit at 80%");
Eq("only once", Fire(At(84), now), "");
Eq("reset time jitter is the same window", Fire(At(85, resets.AddSeconds(1)), now), "");
Eq("a lower reading does not re-arm", Fire(At(70), now) + Fire(At(82), now), "");
a = new Alerts(a.Save());
Eq("not repeated after a restart", Fire(At(85), now), "");
Eq("alerts at 95", Fire(At(96), now), "Claude 5-hour limit at 96%");
Eq("says when it resets", Fire(At(96), resets.AddMinutes(1)), "Claude 5-hour limit has reset");
Eq("reset said once", Fire(At(96), resets.AddMinutes(2)), "");
Eq("next window alerts again", Fire(At(81, resets.AddHours(5)), resets.AddHours(1)), "Claude 5-hour limit at 81%");
Eq("old window's late reading is ignored", Fire(At(96), resets.AddHours(1)) + Fire(At(82, resets.AddHours(5)), resets.AddHours(1)), "");
a = new Alerts();
Eq("a jump gives one alert", Fire(At(97), now), "Claude 5-hour limit at 97%");
Eq("reset seen through a new window", Fire(At(2, resets.AddHours(5)), resets.AddMinutes(5)), "Claude 5-hour limit has reset");
a = new Alerts(); Fire(At(90), now);
Eq("an old reset is not news", Fire(At(90), resets.AddHours(9)), "");
a = new Alerts();
Eq("no reset notice after light use", Fire(At(30), now) + Fire(At(30), resets.AddMinutes(1)), "");
Eq("used up", Fire(At(100, now.AddDays(3), "seven_day"), now), "Claude weekly limit used up");
Eq("damaged saved state starts fresh", new Alerts("{oops").Check(At(80), now).Count, 1);

// ---- Codex ----
Usage? Codex(string result) => Usage.ParseCodex($$"""{"id":2,"result":{{result}}}""", now);
var free = Codex("""{"rateLimits":{"limitId":"codex","primary":{"usedPercent":12,"windowDurationMins":43200,"resetsAt":1799993203},"secondary":null}}""")!;
Eq("free plan has one limit", free.Limits.Count, 1);
Eq("30 days is monthly", (free.Limits[0].ShortName, free.Limits[0].LongName, free.Limits[0].App), ("Month", "Monthly limit", "Codex"));
Eq("codex reset time", free.Limits[0].ResetsAt, DateTimeOffset.FromUnixTimeSeconds(1799993203));
var plus = Codex("""{"rateLimits":{"primary":{"usedPercent":40,"windowDurationMins":300,"resetsAt":1797410000},"secondary":{"usedPercent":8.5,"windowDurationMins":10080,"resetsAt":1797900000}}}""")!;
Eq("paid plan has two", string.Join(",", plus.Limits.Select(l => l.ShortName)), "5h,Week");
Eq("odd window lengths", (new Limit("codex_1440", 0, null).ShortName, new Limit("codex_120", 0, null).LongName, new Limit("codex_0", 0, null).LongName), ("1d", "2-hour limit", "Limit"));
Eq("window length missing", Codex("""{"rateLimits":{"primary":{"usedPercent":3,"windowDurationMins":null,"resetsAt":null}}}""")!.Limits[0].PercentAt(now), 3);
Eq("codex error reply", Usage.ParseCodex("""{"id":2,"error":{"code":-32600,"message":"not signed in"}}""", now), null);
Eq("codex garbage", Usage.ParseCodex("oops", now), null);
a = new Alerts(); a.Check(At(85), now);
Eq("codex alerts are separate", string.Join(",", a.Check(new Usage(now, [new Limit("codex_43200", 81, now.AddDays(9))]), now).Select(x => x.Title)), "Codex monthly limit at 81%");
Eq("claude names unchanged", At(1).Limits[0].App, "Claude");

// ---- which apps are open ----
const string ClaudeApp = @"C:\Program Files\WindowsApps\Claude_19.9903.1.0_x64__pzs8sxrjxfjjc\app\Claude.exe", CodexApp = @"C:\Program Files\WindowsApps\OpenAI.Codex_26.1212.4238.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe";
const string CodexInner = @"C:\Program Files\WindowsApps\OpenAI.Codex_26.1212.4238.0_x64__2p2nqsd0c76g0\app\resources\codex.exe", ClaudeInner = @"C:\Users\x\AppData\Local\Claude-Data\c\claude-code\2.1.345\a\claude.exe";
string Open(string[] windows, string[] running) { var o = OpenApps.From(windows, running); return (o.Claude ? "claude " : "") + (o.Codex ? "codex" : ""); }
Eq("both windows open", Open([ClaudeApp, CodexApp], [CodexInner, ClaudeInner]), "claude codex");
Eq("codex closed but still in the background", Open([ClaudeApp], [CodexInner, ClaudeInner]), "claude ");
Eq("only codex open", Open([CodexApp], [CodexInner, ClaudeInner]), "codex");
Eq("codex in a terminal", Open([], [@"C:\Users\x\AppData\Roaming\npm\node_modules\@openai\codex\vendor\codex.exe"]), "codex");
Eq("claude in a terminal", Open([], [@"C:\Users\x\.local\bin\claude.exe"]), "claude ");
Eq("codex's helper copy is not a terminal", Open([], [@"C:\Users\x\AppData\Local\OpenAI\Codex\bin\9e1d\codex.exe"]), "");
Eq("another app named ChatGPT", Open([@"C:\Program Files\WindowsApps\OpenAI.ChatGPT-Desktop_1\app\ChatGPT.exe"], []), "");
Eq("far reset shows a date", new Limit("codex_43200", 1, now.AddDays(30)).When(now).Contains("Jan"), true);
Eq("near reset shows a weekday", new Limit("five_hour", 1, now.AddHours(2)).When(now).StartsWith("Resets Wed"), true);
Eq("no reset time, no text", new Limit("five_hour", 1, null).When(now), "");
// ---- pace ----
// A 5-hour window from 06:00 to 11:00.
var ends = now.AddHours(5);
Limit Five(double pct) => new("five_hour", pct, ends);
Eq("fast use runs out before the reset", Five(50).RunsOutAt(now.AddHours(1), now.AddHours(1)), now.AddHours(2));
Eq("steady use lasts", Five(20).RunsOutAt(now.AddHours(1), now.AddHours(1)), null);
Eq("pace is measured when the reading was taken", Five(50).RunsOutAt(now.AddHours(1), now.AddMinutes(90)), now.AddHours(2));
Eq("pace says when it runs out", Five(50).Pace(now.AddHours(1), now.AddHours(1)), $"At this pace, runs out {now.AddHours(2).ToLocalTime():ddd h:mm tt}");
Eq("pace says it lasts", Five(20).Pace(now.AddHours(1), now.AddHours(1)), "At this pace, lasts until the reset");
Eq("too early to tell", Five(10).Pace(now.AddMinutes(5), now.AddMinutes(5)), "");
Eq("nothing used, nothing to say", Five(0).Pace(now.AddHours(1), now.AddHours(1)), "");
Eq("used up has no pace", Five(100).Pace(now.AddHours(1), now.AddHours(1)), "");
Eq("a reset window has no pace", Five(50).Pace(now.AddHours(1), ends), "");
Eq("an old reading whose forecast has passed says nothing", Five(50).Pace(now.AddHours(1), now.AddHours(3)), "");
Eq("no reset time, no pace", new Limit("five_hour", 50, null).Pace(now, now), "");
Eq("spend limit has no pace", new Limit("spend", 50, ends).Pace(now.AddHours(1), now.AddHours(1)), "");
Eq("codex weekly pace", new Limit("codex_10080", 60, now.AddDays(4)).RunsOutAt(now, now), now.AddDays(2));
return failed;
