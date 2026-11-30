# Kick Multiview - installer.
# Usage (PowerShell):  irm https://raw.githubusercontent.com/solanpro311/kick-multiview/main/install.ps1 | iex
# Puts 2 files into %LOCALAPPDATA%\KickMultiview, creates a desktop + Start menu shortcut, launches it.
# Uninstall: delete that folder and the "Kick Multiview" shortcuts.

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$base = 'https://raw.githubusercontent.com/solanpro311/kick-multiview/main'
$dir  = Join-Path $env:LOCALAPPDATA 'KickMultiview'

Write-Host ''
Write-Host '  Installing Kick Multiview...' -ForegroundColor Green
New-Item -ItemType Directory -Force -Path $dir | Out-Null
foreach ($f in 'index.html', 'server.ps1') {
    Invoke-WebRequest "$base/$f" -OutFile (Join-Path $dir $f) -UseBasicParsing
}

$ps   = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$argLine = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Minimized -File `"$dir\server.ps1`""
$icon = @("$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
$ws = New-Object -ComObject WScript.Shell
foreach ($folder in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
    $lnk = $ws.CreateShortcut((Join-Path $folder 'Kick Multiview.lnk'))
    $lnk.TargetPath = $ps
    $lnk.Arguments = $argLine
    $lnk.WorkingDirectory = $dir
    $lnk.WindowStyle = 7
    if ($icon) { $lnk.IconLocation = "$icon,0" }
    $lnk.Save()
}

Write-Host '  Done! Shortcut "Kick Multiview" is on your desktop.' -ForegroundColor Green
Write-Host '  Starting...' -ForegroundColor Gray
Start-Process $ps -ArgumentList $argLine -WindowStyle Minimized
