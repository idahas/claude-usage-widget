using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ClaudeUsageWidget;

/// What is running right now, and asking Codex for its limits.
internal static class Processes
{
    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder path, ref int size);

    private static volatile int ownCodex; // our own short-lived question to Codex is not "Codex is open"

    private static string PathOf(int pid)
    {
        var h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return "";
        var s = new StringBuilder(1024);
        var n = s.Capacity;
        var ok = QueryFullProcessImageName(h, 0, s, ref n);
        CloseHandle(h);
        return ok ? s.ToString() : "";
    }

    private static List<string> Running(params string[] names)
    {
        var paths = new List<string>();
        foreach (var name in names)
            foreach (var p in Process.GetProcessesByName(name))
                using (p) if (p.Id != ownCodex && PathOf(p.Id) is { Length: > 0 } path) paths.Add(path);
        return paths;
    }

    public static OpenApps Open()
    {
        var owners = new HashSet<int>();
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && GetWindowTextLength(h) > 0) { GetWindowThreadProcessId(h, out var pid); owners.Add(pid); }
            return true;
        }, IntPtr.Zero);
        return OpenApps.From(owners.Select(PathOf).Where(p => p.Length > 0), Running("codex", "claude"));
    }

    /// The running app's own copy first, then the helper copy the app unpacks, then whatever a terminal runs.
    private static IEnumerable<string> CodexPrograms()
    {
        var running = Running("codex");
        var unpacked = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
        return running.Where(p => p.Contains(@"\WindowsApps\"))
            .Concat(Directory.Exists(unpacked) ? Directory.GetFiles(unpacked, "codex.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc) : [])
            .Concat(running).Distinct().ToList();
    }

    /// Codex answers with its own sign-in; the widget never sees it. Null when no copy gives an answer.
    public static async Task<Usage?> AskCodex()
    {
        foreach (var exe in CodexPrograms())
        {
            try { if (await Ask(exe) is { } usage) return usage; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or OperationCanceledException or InvalidOperationException) { }
        }
        return null;
    }

    private static async Task<Usage?> Ask(string exe)
    {
        using var p = new Process { StartInfo = new ProcessStartInfo(exe, "app-server")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(),
        } };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        p.Start();
        ownCodex = p.Id;
        try
        {
            p.ErrorDataReceived += (_, _) => { }; // drained, so a chatty log can't block it
            p.BeginErrorReadLine();
            await p.StandardInput.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"usage_widget","title":"Usage widget","version":"1.0"}}}""");
            await p.StandardInput.FlushAsync(limit.Token);
            while (await p.StandardOutput.ReadLineAsync(limit.Token) is { } line)
            {
                if (line.StartsWith("""{"id":1,"""))
                {
                    await p.StandardInput.WriteLineAsync("""{"method":"initialized"}""");
                    await p.StandardInput.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read"}""");
                    await p.StandardInput.FlushAsync(limit.Token);
                }
                else if (line.StartsWith("""{"id":2,""")) return Usage.ParseCodex(line, DateTimeOffset.Now);
            }
            return null;
        }
        finally
        {
            try
            {
                p.StandardInput.Close();
                if (!p.WaitForExit(3000)) p.Kill(true);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            ownCodex = 0;
        }
    }
}
