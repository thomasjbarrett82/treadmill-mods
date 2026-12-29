# Builds the bridge and runs it. Options are passed on: .\start.ps1 --sim
$ErrorActionPreference = "Stop"
$out = "$PSScriptRoot\src\Treadmill.Bridge\bin\Release\net10.0-windows10.0.19041.0"
dotnet build "$PSScriptRoot\src\Treadmill.Bridge" -c Release -v q --nologo
if ($LASTEXITCODE) { throw "Build failed." }
& "$out\treadmill-bridge.exe" @args
exit $LASTEXITCODE
