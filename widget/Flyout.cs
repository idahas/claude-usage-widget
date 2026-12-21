using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ClaudeUsageWidget;

/// The panel that opens above the strip on click.
internal sealed class Flyout : Form
{
    private IReadOnlyList<AppUsage> apps = [];
    private Theme theme = Theme.Current();
    public DateTime ClosedAt { get; private set; }

    public Flyout()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "Claude usage";
        Deactivate += (_, _) => Dismiss();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Dismiss(); };
    }

    private void Dismiss() { if (Visible) { ClosedAt = DateTime.UtcNow; Hide(); } }

    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= Native.WS_EX_TOOLWINDOW; return p; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    public void SetData(IReadOnlyList<AppUsage> a, Theme t)
    {
        apps = a;
        theme = t;
        BackColor = t.Panel;
        if (!Visible) return;
        // An app opening or a new reading changes how much there is to show; keep the bottom edge where it is.
        var h = HeightNow();
        if (h != Height) SetBounds(Left, Bottom - h, Width, h);
        Invalidate();
    }

    private static int HeightOf(Usage u, Limit l, DateTimeOffset now) => l.Pace(u.UpdatedAt, now) == "" ? 66 : 83;
    private static int HeightOf(AppUsage a, DateTimeOffset now) => 74 + (a.Usage is { Limits.Count: > 0 } u ? u.Limits.Sum(l => HeightOf(u, l, now)) : 66);
    private int HeightNow() { var now = DateTimeOffset.Now; return (int)(apps.Sum(a => HeightOf(a, now)) * DeviceDpi / 96f); }

    public void Open(Rectangle strip)
    {
        Location = new Point(strip.Left, strip.Top - 10); // lands on the right screen, so DeviceDpi is right
        var s = DeviceDpi / 96f;
        Size = new Size((int)(300 * s), HeightNow());
        var area = Screen.FromRectangle(strip).WorkingArea;
        var gap = (int)(10 * s);
        Location = new Point(Math.Clamp(strip.Left, area.Left + gap, area.Right - Width - gap), strip.Top - Height - gap);
        Show();
        Native.SetForegroundWindow(Handle);
        Activate();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var s = DeviceDpi / 96f;
        g.ScaleTransform(s, s);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float w = Width / s, h;
        var now = DateTimeOffset.Now;

        using var title = new Font("Segoe UI Semibold", 15, GraphicsUnit.Pixel);
        using var strong = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel);
        using var body = new Font("Segoe UI", 12, GraphicsUnit.Pixel);
        using var text = new SolidBrush(theme.Text);
        using var muted = new SolidBrush(theme.Muted);
        using var right = new StringFormat { Alignment = StringAlignment.Far };

        var top = 0f;
        foreach (var (app, usage) in apps)
        {
            h = HeightOf(new AppUsage(app, usage), now);
            if (top > 0) using (var line = new Pen(theme.Track)) g.DrawLine(line, 16, top, w - 16, top);
            g.DrawString($"{app} usage", title, text, 13, top + 12);
            var y = top + 46f;
            if (usage is null || usage.Limits.Count == 0)
                g.DrawString(app == "Codex" ? "No reading yet. Check that you are signed in\nto Codex." : "No reading yet. Your limits show up here after\nClaude's next reply in Claude Code.", body, muted, 13, y);
            else foreach (var l in usage.Limits)
            {
                var p = l.PercentAt(now);
                using var pct = new SolidBrush(p >= 80 ? theme.Fill(app, p) : theme.Text);
                g.DrawString(l.LongName, strong, text, 13, y);
                g.DrawString($"{p}% used", strong, pct, new RectangleF(0, y, w - 13, 20), right);
                theme.Bar(g, new RectangleF(16, y + 23, w - 32, 6), app, p);
                g.DrawString(l.When(now), body, muted, 13, y + 33);
                using var warn = new SolidBrush(theme.Fill(app, 100));
                g.DrawString(l.Pace(usage.UpdatedAt, now), body, l.RunsOutAt(usage.UpdatedAt, now) is null ? muted : warn, 13, y + 50);
                y += HeightOf(usage, l, now);
            }
            if (usage is not null) g.DrawString(usage.Age(now), body, muted, 13, top + h - 25);
            top += h;
        }
    }
}
