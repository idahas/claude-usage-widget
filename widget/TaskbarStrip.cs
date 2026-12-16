using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Microsoft.Win32;

namespace ClaudeUsageWidget;

/// The strip itself: a child window of one taskbar, so it hides, moves and layers with it.
internal sealed class TaskbarStrip : NativeWindow, IDisposable
{
    private const int BlockDip = 216, LabelDip = 48, CountdownDip = 52;
    private const string Explorer = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private readonly bool primary;
    private bool hover;
    private string drawn = "";
    private Rectangle bounds;

    public IntPtr Taskbar { get; }
    public event Action<TaskbarStrip>? Clicked, MenuRequested;
    public bool IsAlive => Handle != IntPtr.Zero && Native.IsWindow(Handle) && Native.IsWindow(Taskbar);
    public Rectangle ScreenBounds { get { Native.GetWindowRect(Handle, out var r); return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom); } }

    public TaskbarStrip(IntPtr taskbar, bool isPrimary)
    {
        Taskbar = taskbar;
        primary = isPrimary;
        CreateHandle(new CreateParams
        {
            Caption = "Claude usage",
            Parent = taskbar,
            Style = Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_CLIPSIBLINGS,
            ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE,
            Width = 1, Height = 1,
        });
    }

    private bool labelled;
    private float WidthOf(int apps, bool compact) => apps * (BlockDip + (labelled ? LabelDip : 0) - (compact ? CountdownDip : 0));

    /// Far left on a centred taskbar; beside the clock when the left end is taken.
    private Rectangle Place(Native.RECT bar, float scale, int apps, out bool compact)
    {
        // Claude alone needs no name; with Codex in view each block carries one.
        var full = (int)(WidthOf(apps, false) * scale);
        compact = false;
        var w = full;
        var leftIsFree = Registry.GetValue(Explorer, "TaskbarAl", 1) is not 0 && Registry.GetValue(Explorer, "TaskbarDa", 1) is 0;
        if (leftIsFree)
        {
            // Many open programs push the Start button left: drop the countdowns rather than cover it.
            var start = Native.FindWindowEx(Taskbar, IntPtr.Zero, "Start", null);
            compact = start != IntPtr.Zero && Native.GetWindowRect(start, out var s) && s.Left - bar.Left < full + (int)(12 * scale);
            return new Rectangle((int)(6 * scale), 0, (int)(WidthOf(apps, compact) * scale), bar.Height);
        }

        var right = bar.Width - (int)(120 * scale);
        var tray = primary ? Native.FindWindowEx(Taskbar, IntPtr.Zero, "TrayNotifyWnd", null) : IntPtr.Zero;
        if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out var t)) right = t.Left - bar.Left;
        return new Rectangle(right - w - (int)(4 * scale), 0, w, bar.Height);
    }

    public void Refresh(IReadOnlyList<AppUsage> apps, Theme theme, DateTimeOffset now)
    {
        if (!Native.GetWindowRect(Taskbar, out var bar) || bar.Height < 8) return;
        var scale = Native.GetDpiForWindow(Taskbar) / 96f;
        labelled = apps.Any(a => a.Name != "Claude");
        var place = Place(bar, scale, apps.Count, out var compact);
        // GW_HWNDFIRST: Explorer sometimes raises its own content above us.
        if (place != bounds || Native.GetWindow(Handle, 0) != Handle)
        {
            Native.SetWindowPos(Handle, IntPtr.Zero, place.X, place.Y, place.Width, place.Height, Native.SWP_NOACTIVATE);
            bounds = place;
        }

        var blocks = apps.Select(a => (a.Name, Rows: (a.Usage?.Limits ?? []).Take(2).Select(l => (l.ShortName, Percent: l.PercentAt(now), Left: l.Countdown(now))).ToList())).ToList();
        var key = $"{string.Join("|", blocks.Select(b => b.Name + string.Join(",", b.Rows)))}/{theme.Light}/{scale}/{place.Size}/{hover}";
        if (key == drawn) return;
        drawn = key;

        using var bmp = new Bitmap(place.Width, place.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.FromArgb(1, 128, 128, 128)); // nearly invisible, so the whole strip takes clicks
            g.ScaleTransform(scale, scale);
            float w = place.Width / scale, h = place.Height / scale;
            if (hover) using (var b = new SolidBrush(theme.Hover)) Theme.Pill(g, b, new RectangleF(0, 4, w, h - 8), 4);
            foreach (var (name, rows) in blocks)
            {
                Draw(g, name, rows, theme, w / blocks.Count, h, compact);
                g.TranslateTransform(w / blocks.Count, 0);
            }
        }
        Native.Paint(Handle, bmp);
    }

    private void Draw(Graphics g, string app, List<(string Name, int Percent, string Left)> rows, Theme theme, float w, float h, bool compact)
    {
        using var name = new Font("Segoe UI", 12, GraphicsUnit.Pixel);
        using var strong = new Font("Segoe UI Semibold", 12, GraphicsUnit.Pixel);
        using var text = new SolidBrush(theme.Text);
        using var muted = new SolidBrush(theme.Muted);
        using var left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var right = new StringFormat(left) { Alignment = StringAlignment.Far };

        var x = 10f;
        if (labelled)
        {
            g.DrawString(app, strong, text, new RectangleF(x, 0, LabelDip, h), left);
            x += LabelDip;
        }
        if (rows.Count == 0)
        {
            if (!labelled) g.DrawString("Claude usage", strong, text, new RectangleF(x, h / 2 - 17, w - 16, 16), left);
            var y0 = labelled ? h / 2 - 8 : h / 2 + 1;
            g.DrawString(labelled ? "No reading yet" : "Shows after Claude's next reply", name, muted, new RectangleF(x, y0, w - x, 16), left);
            return;
        }

        var rowH = 17f;
        var y = h / 2 - rowH * rows.Count / 2;
        foreach (var r in rows)
        {
            g.DrawString(r.Name, name, muted, new RectangleF(x, y, 40, rowH), left);
            theme.Bar(g, new RectangleF(x + 41, y + rowH / 2 - 2, 61, 5), app, r.Percent);
            using var pct = new SolidBrush(r.Percent >= 80 ? theme.Fill(app, r.Percent) : theme.Text);
            g.DrawString($"{r.Percent}%", strong, pct, new RectangleF(x + 102, y, 38, rowH), right);
            if (!compact) g.DrawString(r.Left, name, muted, new RectangleF(x + 140, y, w - x - 148, rowH), right);
            y += rowH;
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_MOUSEACTIVATE: m.Result = 3; return; // MA_NOACTIVATE
            case Native.WM_MOUSEMOVE when !hover:
                hover = true;
                var t = new Native.TRACK { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.TRACK>(), Flags = 2, Hwnd = Handle };
                Native.TrackMouseEvent(ref t);
                HoverChanged?.Invoke();
                break;
            case Native.WM_MOUSELEAVE: hover = false; HoverChanged?.Invoke(); break;
            case Native.WM_LBUTTONUP: Clicked?.Invoke(this); return;
            case Native.WM_RBUTTONUP: MenuRequested?.Invoke(this); return;
        }
        base.WndProc(ref m);
    }

    public event Action? HoverChanged;
    public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
}
