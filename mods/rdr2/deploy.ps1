# Builds the bridge and the mod, and copies the mod into the game's scripts folder. Close the game first: it locks the file.
param([string]$RdrDir = "C:\Program Files (x86)\Steam\steamapps\common\Red Dead Redemption 2")
$ErrorActionPreference = "Stop"
if (Get-Process RDR2 -ErrorAction Ignore) { throw "Red Dead Redemption 2 is running. Close it, then run this again." }
$modFolder = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Rockstar Games\Red Dead Redemption 2\RedDeadRun2"
$builder = "$PSScriptRoot\..\shared\course-builder\install.ps1"
& $builder -Check -ModFolder $modFolder
if (-not (Test-Path "$RdrDir\RDR2.exe")) { throw "Red Dead Redemption 2 is not in $RdrDir. Add -RdrDir with the folder that has RDR2.exe." }
foreach ($file in "ScriptHookRDR2.dll", "ScriptHookRDRDotNet.asi", "ScriptHookRDRNetAPI.dll") {
    if (-not (Test-Path "$RdrDir\$file")) { throw "$file is not in $RdrDir. Install the script hooks first: see Setup in README.md." }
}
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
dotnet build "$PSScriptRoot\src\RedDeadRun2" -c Release -v q "-p:RdrDir=$RdrDir"
if ($LASTEXITCODE) { throw "Build failed." }
$out = "$PSScriptRoot\src\RedDeadRun2\bin\Release\net48"
New-Item -ItemType Directory -Force "$RdrDir\scripts" | Out-Null
Copy-Item "$out\RedDeadRun2.dll" "$RdrDir\scripts\"
$courses = "$modFolder\Courses"
New-Item -ItemType Directory -Force $courses | Out-Null
Copy-Item "$PSScriptRoot\courses\*.json" $courses
& $builder -ModFolder $modFolder -Project "$PSScriptRoot\src\CourseBuilder"
# Not as roads.txt, which is the map that the user saved in the game, if any: the course builder prefers that.
Copy-Item "$PSScriptRoot\map\roads.txt" "$modFolder\roads.default.txt"
# Tell the mod where the bridge is.
$ini = "$modFolder\RedDeadRun2Config.ini"
$text = if (Test-Path $ini) { [IO.File]::ReadAllText($ini) } else { "" }
$text = $text -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
$text = $text -replace '(?m)^\[DEVICES\][^\r\n]*\r?\n', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
[IO.File]::WriteAllText($ini, $text)
Write-Host "Installed the courses in $courses"
Write-Host "Installed RedDeadRun2.dll in $RdrDir\scripts"
