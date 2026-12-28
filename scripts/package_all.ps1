$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Dist = Join-Path $Root "dist"
$UiProj = Join-Path $Root "src\NotePadPSD.UI\NotePadPSD.UI.csproj"
$SharedDir = Join-Path $Root "shared"

New-Item -ItemType Directory -Force -Path $Dist, "$Dist\apk", "$Dist\installer", "$Dist\portable-x64", "$Dist\portable-arm64" | Out-Null

Write-Host "[1/5] Publishing Windows win-x64 single-file..."
dotnet publish $UiProj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false -p:PublishReadyToRun=true -o "$Dist\single-x64"
if ($LASTEXITCODE -ne 0) { throw "win-x64 single-file publish failed" }
Copy-Item "$Dist\single-x64\NotePadPSD.exe" "$Dist\NotePadPSD.exe" -Force

Write-Host "[2/5] Packaging Windows Portable win-x64..."
dotnet publish $UiProj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:PublishReadyToRun=true -o "$Dist\portable-x64"
if ($LASTEXITCODE -ne 0) { throw "win-x64 portable publish failed" }
"<NotePadPSD><Portable>true</Portable></NotePadPSD>" | Out-File -FilePath "$Dist\portable-x64\doLocalConf.xml" -Encoding UTF8
$PortableX64Shared = "$Dist\portable-x64\shared"
if (Test-Path $PortableX64Shared) { Remove-Item $PortableX64Shared -Recurse -Force }
Copy-Item $SharedDir $PortableX64Shared -Recurse -Force
New-Item -ItemType Directory -Force -Path "$Dist\portable-x64\config" | Out-Null
$ZipX64 = "$Dist\NotePadPSD-Pro-Portable-win-x64.zip"
if (Test-Path $ZipX64) { Remove-Item $ZipX64 -Force }
Compress-Archive -Path "$Dist\portable-x64\*" -DestinationPath $ZipX64 -CompressionLevel Optimal

Write-Host "[3/5] Packaging Windows Portable win-arm64..."
dotnet publish $UiProj -c Release -r win-arm64 --self-contained true `
    -p:PublishSingleFile=false -p:PublishReadyToRun=true -o "$Dist\portable-arm64"
if ($LASTEXITCODE -ne 0) { throw "win-arm64 portable publish failed" }
"<NotePadPSD><Portable>true</Portable></NotePadPSD>" | Out-File -FilePath "$Dist\portable-arm64\doLocalConf.xml" -Encoding UTF8
$PortableArm64Shared = "$Dist\portable-arm64\shared"
if (Test-Path $PortableArm64Shared) { Remove-Item $PortableArm64Shared -Recurse -Force }
Copy-Item $SharedDir $PortableArm64Shared -Recurse -Force
New-Item -ItemType Directory -Force -Path "$Dist\portable-arm64\config" | Out-Null
$ZipArm64 = "$Dist\NotePadPSD-Pro-Portable-win-arm64.zip"
if (Test-Path $ZipArm64) { Remove-Item $ZipArm64 -Force }
Compress-Archive -Path "$Dist\portable-arm64\*" -DestinationPath $ZipArm64 -CompressionLevel Optimal

Write-Host "[4/5] Creating scripted Windows installer..."
$InstallScript = @'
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
'@
$InstallScript | Out-File -FilePath "$Dist\installer\Install-NotePadPSD.ps1" -Encoding UTF8
Copy-Item "$Dist\NotePadPSD.exe" "$Dist\installer\NotePadPSD.exe" -Force
$InstallerShared = "$Dist\installer\shared"
if (Test-Path $InstallerShared) { Remove-Item $InstallerShared -Recurse -Force }
Copy-Item $SharedDir $InstallerShared -Recurse -Force

Write-Host "[5/5] Building Android Release APK..."
$GradleBat = "C:\Users\prabh\.gradle\wrapper\dists\gradle-8.7-bin\bhs2wmbdwecv87pi65oeuq5iu\gradle-8.7\bin\gradle.bat"
Push-Location (Join-Path $Root "mobile\NotePadPSD.Android")
& $GradleBat assembleRelease --no-daemon
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "Android assembleRelease failed" }
Pop-Location

$ApkSrc = Join-Path $Root "mobile\NotePadPSD.Android\app\build\outputs\apk\release\app-release.apk"
if (-not (Test-Path $ApkSrc)) {
    $ApkSrc = Join-Path $Root "mobile\NotePadPSD.Android\app\build\outputs\apk\release\app-release-unsigned.apk"
}
Copy-Item $ApkSrc "$Dist\apk\NotePadPSD-Pro-RedmiNote4.apk" -Force
Write-Host "Packaging complete!"
