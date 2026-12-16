using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace ClaudeUsageWidget;

/// One app's numbers, as shown in the strip and the panel.
internal sealed record AppUsage(string Name, Usage? Usage);

internal sealed record Theme(bool Light)
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public static Theme Current() => new(Registry.GetValue(Personalize, "SystemUsesLightTheme", 1) is not 0);

    public Color Text => Light ? Color.FromArgb(27, 27, 27) : Color.White;
    public Color Muted => Light ? Color.FromArgb(92, 92, 92) : Color.FromArgb(200, 200, 200);
    public Color Track => Light ? Color.FromArgb(38, 0, 0, 0) : Color.FromArgb(56, 255, 255, 255);
    public Color Hover => Light ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(24, 255, 255, 255);
    public Color Panel => Light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44);
    public Color Fill(string app, int percent) => percent >= 80
        ? (Light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 120, 108))
        : app == "Codex" ? (Light ? Color.FromArgb(16, 138, 108) : Color.FromArgb(60, 190, 155))
        : Color.FromArgb(217, 119, 87);

    public void Bar(Graphics g, RectangleF r, string app, int percent)
    {
        using (var track = new SolidBrush(Track)) Pill(g, track, r);
        if (percent <= 0) return;
        using var fill = new SolidBrush(Fill(app, percent));
        Pill(g, fill, r with { Width = Math.Max(r.Height, r.Width * Math.Min(percent, 100) / 100f) });
    }

    public static void Pill(Graphics g, Brush b, RectangleF r, float? radius = null)
    {
        var d = Math.Min(r.Height, (radius ?? r.Height / 2) * 2);
        using var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        g.FillPath(b, p);
    }
}
