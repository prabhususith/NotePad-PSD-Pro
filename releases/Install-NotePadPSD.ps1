# NotePad PSD Pro - Windows x64 Installer
# Author: Prabhu Kannan (PSD Technologies) <prabhukannanmail@gmail.com>
param([string]$InstallDir = "$env:LOCALAPPDATA\Programs\NotePadPSDPro")
$ErrorActionPreference = "Stop"
$SourceDir = Split-Path -Parent $MyInvocation.MyCommand.Path
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item (Join-Path $SourceDir "NotePadPSD.exe") (Join-Path $InstallDir "NotePadPSD.exe") -Force
if (Test-Path (Join-Path $SourceDir "shared")) {
    Copy-Item (Join-Path $SourceDir "shared") (Join-Path $InstallDir "shared") -Recurse -Force
}
$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\NotePad PSD Pro.lnk")
$Shortcut.TargetPath = Join-Path $InstallDir "NotePadPSD.exe"
$Shortcut.WorkingDirectory = $InstallDir
$Shortcut.Description = "NotePad PSD Pro by Prabhu Kannan (PSD Technologies)"
$Shortcut.Save()
Write-Host "Installed NotePad PSD Pro to $InstallDir"
