# Runs the prototype and opens it in the browser. Start the bridge separately: ..\..\bridge\start.ps1 --sim
param([int]$Port = 47810, [int]$BridgePort = 47800, [switch]$NoBrowser)
$ErrorActionPreference = "Stop"
dotnet build "$PSScriptRoot\server.cs" -v q --nologo
if ($LASTEXITCODE) { throw "Build failed." }
if (-not $NoBrowser) { Start-Process "http://localhost:$Port/" }
dotnet run --no-build "$PSScriptRoot\server.cs" -- --web "$PSScriptRoot\web" --port $Port --bridge-port $BridgePort
exit $LASTEXITCODE
