# Builds the bridge and the mod, and installs the mod. Close Skyrim first: it locks the file.
param([string]$SkyrimDir = "C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition")
$ErrorActionPreference = "Stop"
if (Get-Process SkyrimSE -ErrorAction Ignore) { throw "Skyrim is running. Close it, then run this again." }
$modFolder = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "My Games\Skyrim Special Edition\SkyRun"
$builder = "$PSScriptRoot\..\shared\course-builder\install.ps1"
& $builder -Check -ModFolder $modFolder
if (-not (Test-Path "$SkyrimDir\SkyrimSE.exe")) { throw "Skyrim is not in $SkyrimDir. Add -SkyrimDir with the folder that has SkyrimSE.exe." }
$version = (Get-Item "$SkyrimDir\SkyrimSE.exe").VersionInfo
$version = $version.FileMajorPart, $version.FileMinorPart, $version.FileBuildPart, $version.FilePrivatePart
if ($version[0] -ne 1 -or $version[1] -lt 6) { throw "This is Skyrim $($version -join '.'). The mod needs 1.6 or later." }
if (-not (Test-Path "$SkyrimDir\skse64_loader.exe")) { throw "SKSE is not in $SkyrimDir. Install it first: see Setup in README.md." }
# Without it the mod cannot find anything in the game, and stops it from starting.
$plugins = "$SkyrimDir\Data\SKSE\Plugins"
$library = "versionlib-$($version -join '-').bin"
if (-not (Test-Path "$plugins\$library")) { throw "Address Library for SKSE Plugins is missing: there is no $library in $plugins. Install the version for Skyrim $($version -join '.'): see Setup in README.md." }
$bridge = Resolve-Path "$PSScriptRoot\..\..\bridge"
$bridgeExe = "$bridge\src\Treadmill.Bridge\bin\Release\net10.0-windows10.0.19041.0\treadmill-bridge.exe"
# It quits by itself soon after the game. It is not killed, because it may be putting the incline back.
Get-Process treadmill-bridge -ErrorAction Ignore | Wait-Process -Timeout 45 -ErrorAction Ignore
if (Get-Process treadmill-bridge -ErrorAction Ignore) { throw "The bridge is running. Press End to stop it, then run this again." }
dotnet build "$bridge\src\Treadmill.Bridge" -c Release -v q --nologo
if ($LASTEXITCODE) { throw "Building the bridge failed." }
if (-not (Test-Path "$bridge\config.local.toml")) {
    (Get-Content "$bridge\config.example.toml" -Raw).Replace("AA:BB:CC:DD:EE:FF", "") | Set-Content "$bridge\config.local.toml" -NoNewline -Encoding ascii
    Write-Host "Set the treadmill's address in $bridge\config.local.toml, or in the mod's Bridge menu"
}
& "$PSScriptRoot\build.ps1"
Copy-Item "$PSScriptRoot\build\SkyRun.dll" $plugins
$courses = "$modFolder\Courses"
New-Item -ItemType Directory -Force $courses | Out-Null
Copy-Item "$PSScriptRoot\courses\*.json" $courses
& $builder -ModFolder $modFolder -Build "$PSScriptRoot\build" -GameDir $SkyrimDir
# Tell the mod where the bridge is.
$ini = "$modFolder\SkyRunConfig.ini"
$text = if (Test-Path $ini) { [IO.File]::ReadAllText($ini) } else { "" }
$text = $text -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
$text = $text -replace '(?m)^\[DEVICES\][^\r\n]*\r?\n', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
[IO.File]::WriteAllText($ini, $text)
Write-Host "Installed the courses in $courses"
Write-Host "Installed SkyRun.dll in $plugins"
