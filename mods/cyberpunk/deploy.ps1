# Builds the bridge and the mod, and installs the mod. Close Cyberpunk 2077 first: it locks the file.
param([string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Cyberpunk 2077")
$ErrorActionPreference = "Stop"
if (Get-Process Cyberpunk2077 -ErrorAction Ignore) { throw "Cyberpunk 2077 is running. Close it, then run this again." }
$modFolder = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "CyberRun"
$builder = "$PSScriptRoot\..\shared\course-builder\install.ps1"
& $builder -Check -ModFolder $modFolder
$exe = "$GameDir\bin\x64\Cyberpunk2077.exe"
if (-not (Test-Path $exe)) { throw "Cyberpunk 2077 is not in $GameDir. Add -GameDir with the folder that has bin\x64\Cyberpunk2077.exe." }
if (-not (Test-Path "$GameDir\red4ext\RED4ext.dll")) { throw "RED4ext is not in $GameDir. Install it first: see Setup in README.md." }
if (-not (Test-Path "$GameDir\bin\x64\plugins\cyber_engine_tweaks.asi")) { throw "Cyber Engine Tweaks is not in $GameDir. Install it first: see Setup in README.md." }
$version = (Get-Item $exe).VersionInfo.ProductVersion
if ($version -notlike "2.51*") { Write-Warning "This is Cyberpunk 2077 $version. The mod is made for 2.51, and RED4ext may refuse to load it." }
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
$plugin = "$GameDir\red4ext\plugins\CyberRun"
$script = "$GameDir\bin\x64\plugins\cyber_engine_tweaks\mods\CyberRun"
$courses = "$modFolder\Courses"
New-Item -ItemType Directory -Force $plugin, $script, $courses | Out-Null
Copy-Item "$PSScriptRoot\build\CyberRun.dll" $plugin
Copy-Item "$PSScriptRoot\src\CyberRun\lua\*.lua" $script
Copy-Item "$PSScriptRoot\courses\*.json" $courses
& $builder -ModFolder $modFolder -Build "$PSScriptRoot\build" -GameDir $GameDir
# Tell the mod where the bridge is.
$ini = "$modFolder\CyberRunConfig.ini"
$text = if (Test-Path $ini) { [IO.File]::ReadAllText($ini) } else { "" }
$text = $text -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
$text = $text -replace '(?m)^\[DEVICES\][^\r\n]*\r?\n', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
[IO.File]::WriteAllText($ini, $text)
Write-Host "Installed the courses in $courses"
Write-Host "Installed the plugin in $plugin"
Write-Host "Installed the script in $script"
