# Builds the widget, installs or updates it in ~\.claude\usage-widget, and starts it.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:USERPROFILE '.claude\usage-widget'
$exe = Join-Path $dir 'ClaudeUsageWidget.exe'
$build = Join-Path $PSScriptRoot 'build'

# Version 9 itself: it brings the runtime the widget needs, which a newer SDK does not.
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or -not (dotnet --list-sdks | Where-Object { $_ -match '^9\.' })) {
    throw 'The .NET 9 SDK is missing. Get it with: winget install Microsoft.DotNet.SDK.9'
}

# Built before the running widget is stopped, so a failed build changes nothing.
dotnet publish (Join-Path $PSScriptRoot 'widget') -c Release -o $build
if ($LASTEXITCODE -ne 0) { throw 'The build failed. Nothing was installed.' }

# Windows can't replace the exe while it runs. Only the installed copy is stopped.
$running = @(Get-Process ClaudeUsageWidget -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
if ($running) { $running | Stop-Process -Force; $running | Wait-Process -Timeout 10 }

New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item (Join-Path $build 'ClaudeUsageWidget.exe') $exe -Force
Copy-Item (Join-Path $PSScriptRoot 'mod') $dir -Recurse -Force

# Windows PowerShell turns a program's error output into exceptions under 'Stop'.
$ErrorActionPreference = 'Continue'
$modInstalled = $false
if (Get-Command claude -ErrorAction SilentlyContinue) {
    claude plugin marketplace add (Join-Path $dir 'mod\taskbar-usage-feed')
    claude plugin marketplace update taskbar-usage
    claude plugin install taskbar-usage-feed@taskbar-usage
    $modInstalled = $LASTEXITCODE -eq 0
    claude plugin update taskbar-usage-feed@taskbar-usage
}
$ErrorActionPreference = 'Stop'

# Through Explorer, so the widget outlives this window.
explorer.exe $exe
$started = $false
foreach ($i in 1..10) {
    Start-Sleep -Seconds 1
    $started = [bool](Get-Process ClaudeUsageWidget -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
    if ($started -and $i -ge 3) { break } # still there after a few seconds, not just a flash
}
if (-not $started) {
    # 1 is on. Smart App Control blocks programs that are not signed, and this one is not.
    $sac = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
    if ($sac -eq 1) { throw "The widget is in $dir, but Smart App Control in Windows is on and blocks it, because it is not signed." }
    throw "The widget is in $dir, but it did not stay running. Look for error.log in that folder."
}
Write-Host "Widget installed in $dir and running."
if ($modInstalled) { Write-Host "Claude's limits appear after the next reply in a new Claude Code session." }
else { Write-Warning 'The Claude Code mod could not be installed from here. Step 2 of the README does it by hand.' }
