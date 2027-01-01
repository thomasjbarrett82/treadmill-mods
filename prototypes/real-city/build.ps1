# Makes the city from open data, in web\city. Needs uv (https://docs.astral.sh/uv/). -Refresh downloads the data again.
param([switch]$Refresh)
$ErrorActionPreference = "Stop"
$more = if ($Refresh) { @("--refresh") } else { @() }
uv run --project "$PSScriptRoot\generator" "$PSScriptRoot\generator\build.py" @more
if ($LASTEXITCODE) { throw "The city could not be made." }
