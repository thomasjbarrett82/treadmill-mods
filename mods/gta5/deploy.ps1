# Builds the bridge and the mod, and copies the mod into the game's scripts folder. Close GTA first: it locks the file.
param([string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V Enhanced")
$ErrorActionPreference = "Stop"
if (Get-Process GTA5_Enhanced -ErrorAction Ignore) { throw "GTA V is running. Close it, then run this again." }
$modFolder = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Rockstar Games\GTAV Enhanced\GTRunV"
$builder = "$PSScriptRoot\..\shared\course-builder\install.ps1"
& $builder -Check -ModFolder $modFolder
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
dotnet build "$PSScriptRoot\src\GTRunV" -c Release -v q "-p:GtaDir=$GtaDir"
if ($LASTEXITCODE) { throw "Build failed." }
$out = "$PSScriptRoot\src\GTRunV\bin\Release\net48"
New-Item -ItemType Directory -Force "$GtaDir\scripts" | Out-Null
Copy-Item "$out\GTRunV.dll", "$out\LemonUI.SHVDN3.dll" "$GtaDir\scripts\"
# The speed test mod uses the same keys.
Remove-Item "$GtaDir\scripts\GTRunV.LocomotionSpike.dll" -ErrorAction Ignore
$modSettings = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Rockstar Games\GTAV Enhanced\ModSettings"
$courses = "$modSettings\GTRunV\Courses"
New-Item -ItemType Directory -Force $courses | Out-Null
Copy-Item "$PSScriptRoot\courses\*.json" $courses
& $builder -ModFolder $modFolder -Project "$PSScriptRoot\src\CourseBuilder"
# Not as roads.txt, which is the map that the user saved in the game, if any: the course builder prefers that.
Copy-Item "$PSScriptRoot\map\roads.txt" "$modFolder\roads.default.txt"
# Tell the mod where the bridge is.
$ini = "$modSettings\GTRunVConfig.ini"
$text = if (Test-Path $ini) { [IO.File]::ReadAllText($ini) } else { "" }
$text = $text -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
$text = $text -replace '(?m)^\[DEVICES\][^\r\n]*\r?\n', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
[IO.File]::WriteAllText($ini, $text)
Write-Host "Installed the courses in $courses"
Write-Host "Installed GTRunV.dll in $GtaDir\scripts"
