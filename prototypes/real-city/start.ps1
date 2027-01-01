# Opens the city in the browser, and makes it first if need be. Start the bridge separately: ..\..\bridge\start.ps1 --sim
param([int]$Port = 47820, [int]$BridgePort = 47800, [switch]$NoBrowser, [switch]$Rebuild)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\stale.ps1"
if ($Rebuild -or (Test-Stale "$PSScriptRoot\web\city\city.json" "$PSScriptRoot\generator") -or (Test-Stale "$PSScriptRoot\web\city\kit.glb" "$PSScriptRoot\kit")) { & "$PSScriptRoot\build.ps1" }
dotnet build "$PSScriptRoot\server.cs" -v q --nologo
if ($LASTEXITCODE) { throw "Build failed." }
if (-not $NoBrowser) { Start-Process "http://localhost:$Port/" }
dotnet run --no-build "$PSScriptRoot\server.cs" -- --web "$PSScriptRoot\web" --port $Port --bridge-port $BridgePort
exit $LASTEXITCODE
