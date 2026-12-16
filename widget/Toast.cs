using System.Drawing.Imaging;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace ClaudeUsageWidget;

/// Shows a normal Windows notification, which stays in the notification centre.
internal static class Toast
{
    private const string AppId = "ClaudeUsageWidget";

    /// Windows shows notifications only for an app it knows by name.
    public static void Register(string folder)
    {
        var icon = Path.Combine(folder, "icon2.png");
        if (!File.Exists(icon))
        {
            using var bmp = new Bitmap(96, 96);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var theme = new Theme(true);
                theme.Bar(g, new RectangleF(8, 26, 80, 16), "Claude", 75);
                theme.Bar(g, new RectangleF(8, 54, 80, 16), "Codex", 40);
            }
            bmp.Save(icon, ImageFormat.Png);
        }
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
        key.SetValue("DisplayName", "Claude and Codex usage");
        key.SetValue("IconUri", icon);
    }

    public static void Show(Alert alert)
    {
        var xml = ToastNotificationManager.GetTemplateContent(ToastTemplateType.ToastText02);
        var text = xml.GetElementsByTagName("text");
        text[0].AppendChild(xml.CreateTextNode(alert.Title));
        text[1].AppendChild(xml.CreateTextNode(alert.Body));
        // The same tag replaces the older notice for that limit instead of piling up.
        ToastNotificationManager.CreateToastNotifier(AppId).Show(new ToastNotification(xml) { Tag = alert.Kind });
    }
}
