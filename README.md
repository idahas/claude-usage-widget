# Claude and Codex usage widget

Shows how much of your Claude and Codex limits you have used, and when they reset, in the Windows taskbar.

- Click the widget for a panel with every limit and its reset time.
- Right-click it for settings: **Show on all screens**, **Limit alerts**, **Start with Windows** and **Exit**.
- A Windows notification appears when a limit reaches 80% and 95%, and when a limit that got that far resets.

The widget shows the apps you have open:

| Open | Shown |
| --- | --- |
| Claude, or neither | Claude |
| Codex | Codex |
| Both | Both |

"Open" means the app has a window (minimised counts) or runs in a terminal.

The widget sits at the far left of a centred taskbar when the Windows Widgets button is off. Otherwise it sits beside the clock.

## Install

You need Windows 10 (version 2004) or later on a 64-bit PC, the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) and Claude Code. Codex is optional.

1. In PowerShell, from this repo's folder, build the widget and copy it into place:

   ```powershell
   dotnet publish widget -c Release -o build
   $dir = "$env:USERPROFILE\.claude\usage-widget"
   New-Item -ItemType Directory -Force $dir
   Copy-Item build\ClaudeUsageWidget.exe $dir
   Copy-Item mod $dir -Recurse -Force
   ```

2. In Claude Code, install the mod that passes your limits to the widget:

   ```text
   /plugin marketplace add ~/.claude/usage-widget/mod/taskbar-usage-feed
   /plugin install taskbar-usage-feed@taskbar-usage
   ```

3. Start the widget:

   ```powershell
   explorer.exe "$env:USERPROFILE\.claude\usage-widget\ClaudeUsageWidget.exe"
   ```

4. Right-click the widget and tick **Start with Windows** if you want it at every sign-in.

Claude's limits appear after the next reply in a new Claude Code session. Codex's appear shortly after you open Codex, as long as you are signed in to it.

## How it works

- **Claude:** the mod in `mod/taskbar-usage-feed` saves your limits to `usage.json` after Claude Code replies. The widget reads that file.
- **Codex:** while Codex is open, the widget asks Codex's own program (`codex app-server`) for its limits every two minutes. Codex uses its own sign-in, which the widget never sees.

The widget keeps its files in `%USERPROFILE%\.claude\usage-widget`:

| File | Contents |
| --- | --- |
| `usage.json` | Claude's latest limits, written by the mod |
| `settings.json` | Your right-click menu choices |
| `alerts.json` | Which alerts you have already had |
| `icon2.png` | The icon for notifications |
| `error.log` | The last error, if there was one |

## Development

| Folder | Contents |
| --- | --- |
| `widget` | The taskbar widget (C#, Windows Forms) |
| `mod/taskbar-usage-feed` | The Claude Code mod (TypeScript) |
| `tests` | Tests for reading limits, alerts and spotting open apps |

Run the tests from this repo's folder. The second command needs the `claude` command-line tool on your PATH:

```powershell
dotnet run --project tests
claude plugin test mod/taskbar-usage-feed
```

To try a change to the widget, choose **Exit** from its menu, then repeat steps 1 and 3 of the install. Windows can't replace the exe while it is running.

After a change to the mod, raise `version` in its `.claude-plugin/plugin.json` and repeat step 1. Then run these in Claude Code and start a new session:

```text
/plugin marketplace update taskbar-usage
/plugin update taskbar-usage-feed@taskbar-usage
```

## Remove it

1. Right-click the widget, untick **Start with Windows**, then choose **Exit**.
2. In Claude Code, run:

   ```text
   /plugin uninstall taskbar-usage-feed@taskbar-usage
   /plugin marketplace remove taskbar-usage
   ```

3. Delete the folder `%USERPROFILE%\.claude\usage-widget`.
4. Optional: delete the registry key `HKCU\Software\Classes\AppUserModelId\ClaudeUsageWidget`, which gives the notifications their name.
