# Claude and Codex usage widget

Shows your Claude and Codex limits in the Windows taskbar.

- Only Claude open, or neither: Claude. Only Codex open: Codex. Both open: both.
- "Open" means the app has a window (minimised counts) or runs in a terminal.
- While Codex is open, the widget asks Codex's own program (`codex app-server`) for its limits every two minutes.

- `ClaudeUsageWidget.exe` draws the strip. It reads `usage.json` in this folder.
- It also sends a Windows notification when a limit reaches 80% and 95%, and when a limit that got that far resets. Right-click the widget to turn **Limit alerts** off.
- `mod/taskbar-usage-feed` is the Claude mod that writes `usage.json` after each Claude Code reply.
- `source` holds the code. Rebuild with `dotnet publish source/widget -c Release -o out`.

## Remove it

1. Right-click the widget, untick **Start with Windows**, then choose **Exit**.
2. In Claude Code, run `/plugin uninstall taskbar-usage-feed@taskbar-usage`.
3. Delete this folder.
4. Optional: delete the registry key `HKCU\Software\Classes\AppUserModelId\ClaudeUsageWidget`, which gives the notifications their name.
