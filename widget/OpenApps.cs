namespace ClaudeUsageWidget;

/// Which of the two is open: its app has a window (minimised counts), or it runs in a terminal.
/// Both apps keep running hidden after their window is closed, so a running process alone is not "open".
public readonly record struct OpenApps(bool Claude, bool Codex)
{
    public static OpenApps From(IEnumerable<string> windowOwners, IEnumerable<string> running)
    {
        bool claude = false, codex = false;
        foreach (var path in windowOwners)
        {
            claude |= Is(path, "claude.exe") && !Has(path, @"\claude-code\");
            codex |= Is(path, "codex.exe") || Is(path, "ChatGPT.exe") && Has(path, "OpenAI.Codex");
        }
        // The apps run their own copies of the command-line tools; those are not a terminal.
        foreach (var path in running.Where(p => !Has(p, @"\WindowsApps\")))
        {
            claude |= Is(path, "claude.exe") && !Has(path, @"\Claude-Data\") && !Has(path, @"\claude-code\");
            codex |= Is(path, "codex.exe") && !Has(path, @"\OpenAI\Codex\");
        }
        return new OpenApps(claude, codex);
    }

    private static bool Is(string path, string file) => path[(path.LastIndexOf('\\') + 1)..].Equals(file, StringComparison.OrdinalIgnoreCase);
    private static bool Has(string path, string part) => path.Contains(part, StringComparison.OrdinalIgnoreCase);
}
