using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace ClaudeUsageWidget;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var once = new Mutex(true, "ClaudeUsageWidget.SingleInstance", out var isFirst);
        if (!isFirst) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new Widget());
    }
}

internal sealed class Widget : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "ClaudeUsageWidget";
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "usage-widget");
    private static readonly string DataFile = Path.Combine(Folder, "usage.json"), SettingsFile = Path.Combine(Folder, "settings.json"),
        AlertsFile = Path.Combine(Folder, "alerts.json"), ErrorFile = Path.Combine(Folder, "error.log");

    private readonly List<TaskbarStrip> strips = [];
    private readonly Flyout flyout = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private Usage? usage, codex;
    private OpenApps open = new(true, false);
    private DateTime lookedAt, askedCodexAt;
    private bool askingCodex;
    private DateTime readStamp;
    private Settings settings = new();
    private readonly Alerts alerts;
    private string savedAlerts;

    private sealed record Settings(bool AllScreens = true, bool Alerts = true);

    public Widget()
    {
        Directory.CreateDirectory(Folder);
        try { settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile), JsonSerializerOptions.Web) ?? settings; }
        catch (Exception e) when (e is IOException or JsonException) { }
        savedAlerts = File.Exists(AlertsFile) ? File.ReadAllText(AlertsFile) : "{}";
        alerts = new Alerts(savedAlerts);
        Try(() => Toast.Register(Folder));
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Tick();
    }

    private void Tick()
    {
        ReadUsage();
        if (DateTime.UtcNow - lookedAt > TimeSpan.FromSeconds(3)) { lookedAt = DateTime.UtcNow; open = Processes.Open(); }
        if (open.Codex) _ = AskCodex();
        CheckAlerts();

        // Explorer restarts and screen changes replace taskbars: drop dead strips, add missing ones.
        var bars = Native.Taskbars().Where(b => settings.AllScreens || b.Primary).ToList();
        foreach (var s in strips.Where(s => !s.IsAlive || bars.All(b => b.Handle != s.Taskbar)).ToList()) { s.Dispose(); strips.Remove(s); }
        foreach (var b in bars.Where(b => strips.All(s => s.Taskbar != b.Handle)))
        {
            var s = new TaskbarStrip(b.Handle, b.Primary);
            s.Clicked += Toggle;
            s.MenuRequested += ShowMenu;
            s.HoverChanged += Redraw;
            strips.Add(s);
        }
        Redraw();
    }

    private void Redraw()
    {
        var theme = Theme.Current();
        var apps = new List<AppUsage>();
        if (open.Claude || !open.Codex) apps.Add(new AppUsage("Claude", usage)); // Claude stays when neither is open
        if (open.Codex) apps.Add(new AppUsage("Codex", codex));
        foreach (var s in strips) s.Refresh(apps, theme, DateTimeOffset.Now);
        flyout.SetData(apps, theme);
    }

    private void ReadUsage()
    {
        try
        {
            var stamp = File.GetLastWriteTimeUtc(DataFile);
            if (stamp == readStamp || !File.Exists(DataFile)) return;
            if (Usage.Parse(File.ReadAllText(DataFile)) is not { } fresh) return; // mid-write: try again next second
            usage = fresh;
            readStamp = stamp;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Codex saves no file to read, so it is asked every two minutes, and only while it is open.
    private async Task AskCodex()
    {
        if (askingCodex || DateTime.UtcNow - askedCodexAt < TimeSpan.FromMinutes(2)) return;
        askingCodex = true;
        try { if (await Task.Run(Processes.AskCodex) is { } fresh) codex = fresh; }
        catch (Exception e) { Try(() => throw new InvalidOperationException("Asking Codex failed", e)); }
        finally { askingCodex = false; askedCodexAt = DateTime.UtcNow; }
    }

    private void CheckAlerts()
    {
        // Checked even while alerts are off, so turning them on doesn't announce old news.
        var due = new[] { usage, codex }.OfType<Usage>().SelectMany(u => alerts.Check(u, DateTimeOffset.Now)).ToList();
        var state = alerts.Save();
        if (state != savedAlerts)
        {
            savedAlerts = state;
            Try(() => File.WriteAllText(AlertsFile, state));
        }
        if (settings.Alerts) foreach (var a in due) Try(() => Toast.Show(a));
    }

    private void Change(Settings changed)
    {
        settings = changed;
        Try(() => File.WriteAllText(SettingsFile, JsonSerializer.Serialize(settings, JsonSerializerOptions.Web)));
        Tick();
    }

    /// A failed notification or save must never take the widget down; it leaves a note instead.
    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            try { File.WriteAllText(ErrorFile, $"{DateTime.Now}: {e}"); } catch (IOException) { }
        }
    }

    private void Toggle(TaskbarStrip strip)
    {
        // The click that closes the panel also lands here; don't reopen it.
        if (DateTime.UtcNow - flyout.ClosedAt > TimeSpan.FromMilliseconds(300)) flyout.Open(strip.ScreenBounds);
    }

    private void ShowMenu(TaskbarStrip strip)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Claude usage page", null, (_, _) => Try(() => Process.Start(new ProcessStartInfo("https://claude.ai/settings/usage") { UseShellExecute = true })?.Dispose()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Show on all screens", null, (_, _) => Change(settings with { AllScreens = !settings.AllScreens })) { Checked = settings.AllScreens });
        menu.Items.Add(new ToolStripMenuItem("Limit alerts", null, (_, _) => Change(settings with { Alerts = !settings.Alerts })) { Checked = settings.Alerts });
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
        {
            var starts = run?.GetValue(RunName) is not null;
            menu.Items.Add(new ToolStripMenuItem("Start with Windows", null, (_, _) =>
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (starts) key.DeleteValue(RunName, false); else key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            }) { Checked = starts });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Quit());
        menu.Closed += (_, _) => flyout.BeginInvoke(menu.Dispose);
        _ = flyout.Handle;
        Native.SetForegroundWindow(flyout.Handle);
        menu.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);
        Native.SetForegroundWindow(menu.Handle); // so a click elsewhere closes it
    }

    private void Quit()
    {
        timer.Stop();
        foreach (var s in strips) s.Dispose();
        flyout.Dispose();
        ExitThread();
    }
}
