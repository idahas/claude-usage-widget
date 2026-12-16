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

    public void SetData(IReadOnlyList<AppUsage> a, Theme t) { apps = a; theme = t; BackColor = t.Panel; if (Visible) Invalidate(); }

    private static int HeightOf(AppUsage a) => 74 + Math.Max(1, a.Usage?.Limits.Count ?? 0) * 66;

    public void Open(Rectangle strip)
    {
        Location = new Point(strip.Left, strip.Top - 10); // lands on the right screen, so DeviceDpi is right
        var s = DeviceDpi / 96f;
        var h = apps.Sum(HeightOf);
        Size = new Size((int)(300 * s), (int)(h * s));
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
            h = HeightOf(new AppUsage(app, usage));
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
                y += 66;
            }
            if (usage is not null) g.DrawString(usage.Age(now), body, muted, 13, top + h - 25);
            top += h;
        }
    }
}
