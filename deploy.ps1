# Builds the mod and copies it into the game's scripts folder. Close GTA first: it locks the file.
param([string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V Enhanced")
$ErrorActionPreference = "Stop"
if (Get-Process GTA5_Enhanced -ErrorAction Ignore) { throw "GTA V is running. Close it, then run this again." }
dotnet build "$PSScriptRoot\src\GTRunV" -c Release -v q "-p:GtaDir=$GtaDir"
if ($LASTEXITCODE) { throw "Build failed." }
$out = "$PSScriptRoot\src\GTRunV\bin\Release\net48"
New-Item -ItemType Directory -Force "$GtaDir\scripts" | Out-Null
Copy-Item "$out\GTRunV.dll", "$out\LemonUI.SHVDN3.dll" "$GtaDir\scripts\"
# The speed test mod uses the same keys.
Remove-Item "$GtaDir\scripts\GTRunV.LocomotionSpike.dll" -ErrorAction Ignore
$courses = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Rockstar Games\GTAV Enhanced\ModSettings\GTRunV\Courses"
New-Item -ItemType Directory -Force $courses | Out-Null
Copy-Item "$PSScriptRoot\courses\*.json" $courses
Write-Host "Installed the courses in $courses"
Write-Host "Installed GTRunV.dll in $GtaDir\scripts"
