# Makes the city from open data, in web\city. Needs uv (https://docs.astral.sh/uv/), and Blender the first time, for the kit of parts.
# -Refresh downloads the data again, -Kit makes the kit again even if its scripts have not changed. -Blender says where blender.exe is, if it is not in a usual place.
param([switch]$Refresh, [switch]$Kit, [string]$Blender)
$ErrorActionPreference = "Stop"
$out = "$PSScriptRoot\web\city"

. "$PSScriptRoot\stale.ps1"
if ($Kit -or (Test-Stale "$out\kit.glb" "$PSScriptRoot\kit")) {
    if (-not $Blender) {
        $onPath = Get-Command blender.exe -ErrorAction SilentlyContinue
        $places = "$env:ProgramFiles\Blender Foundation\*\blender.exe", "$env:LOCALAPPDATA\Programs\Blender\*\blender.exe"
        $Blender = if ($onPath) { $onPath.Source } else {
            Get-ChildItem $places -ErrorAction SilentlyContinue | Sort-Object { $_.VersionInfo.FileVersionRaw } | Select-Object -Last 1 -ExpandProperty FullName
        }
    }
    if (-not $Blender -or -not (Test-Path $Blender)) { throw "Blender was not found. Get it from https://www.blender.org/download/, or pass -Blender PATH." }
    Write-Host "Making the kit of parts with $Blender. This takes a minute or two..."
    New-Item -ItemType Directory -Force $out | Out-Null
    $log = "$out\kit.log"
    # Blender writes warnings to its error stream, which Windows PowerShell would take for failures.
    $run = Start-Process $Blender -ArgumentList "-b", "--factory-startup", "--python-exit-code", "1", "--python", "`"$PSScriptRoot\kit\make.py`"", "--", "`"$out`"" `
        -NoNewWindow -Wait -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    if ($run.ExitCode) { Get-Content $log -Tail 20; throw "The kit could not be made. The whole log is in $log." }
    Remove-Item $log, "$log.err"
}

$more = if ($Refresh) { @("--refresh") } else { @() }
uv run --project "$PSScriptRoot\generator" "$PSScriptRoot\generator\build.py" @more
if ($LASTEXITCODE) { throw "The city could not be made." }
