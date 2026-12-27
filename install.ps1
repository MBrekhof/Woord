# Installs Woord for the current user, or upgrades it: builds it from this folder and makes a Start menu shortcut.
#   powershell -ExecutionPolicy Bypass -File C:\Projects\woord\install.ps1
# The version before it stays in Woord.old. To go back: close Woord, delete Woord and rename Woord.old to Woord.
# Settings and macros are in %APPDATA%\Woord; this script does not touch them.
param(
    [string]$Target = "$env:LOCALAPPDATA\Programs\Woord",
    [string]$Shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Woord.lnk"
)
$ErrorActionPreference = 'Stop'
$Target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Target).TrimEnd('\')
$new = "$Target.new"
$old = "$Target.old"

function Assert-Closed {
    if (Get-Process Woord -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Target\*" -or $_.Path -like "$old\*" }) {
        throw 'Woord is open. Close all its windows and run this again.'
    }
}

# Only a folder that this script made may be replaced.
foreach ($folder in $Target, $new, $old) {
    if ((Test-Path $folder) -and -not (Test-Path "$folder\Woord.dll") -and (Get-ChildItem $folder -Force)) {
        throw "$folder is not a complete Woord. Look what is in it, and delete it if you do not need it."
    }
}
Assert-Closed

# Beside the installed version, so that a build that fails changes nothing.
if (Test-Path $new) { Remove-Item $new -Recurse -Force }
Push-Location $PSScriptRoot
try { dotnet publish Woord -c Release -r win-x64 --self-contained false -o $new -v quiet -nologo }
finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { throw 'The build failed. The installed version has not changed.' }

Assert-Closed
$upgrade = Test-Path $Target
if ($upgrade) {
    if (Test-Path $old) { Remove-Item $old -Recurse -Force }
    Move-Item $Target $old
}
try { Move-Item $new $Target }
catch {
    if ($upgrade) { Move-Item $old $Target }
    throw
}

$link = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut)
$link.TargetPath = "$Target\Woord.exe"
$link.WorkingDirectory = [Environment]::GetFolderPath('MyDocuments')
$link.Save()

$version = (Get-Item "$Target\Woord.dll").VersionInfo.ProductVersion
if ($upgrade) { "Upgraded: Woord $version in $Target" } else { "Installed: Woord $version in $Target" }
