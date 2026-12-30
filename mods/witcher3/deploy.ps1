# Builds the bridge and the mod, and installs the mod. Close The Witcher 3 first: it locks the file.
param([string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\The Witcher 3")
$ErrorActionPreference = "Stop"
if (Get-Process witcher3 -ErrorAction Ignore) { throw "The Witcher 3 is running. Close it, then run this again." }
$modFolder = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "WitcherRun"
$builder = "$PSScriptRoot\..\shared\course-builder\install.ps1"
& $builder -Check -ModFolder $modFolder
$bin = "$GameDir\bin\x64_dx12"
if (-not (Test-Path "$bin\witcher3.exe")) { throw "The Witcher 3 is not in $GameDir. Add -GameDir with the folder that has bin\x64_dx12\witcher3.exe." }
if (-not (Test-Path "$bin\tw3se\tw3se.dll") -or -not (Test-Path "$bin\dinput8.dll")) { throw "TW3SE is not in $bin. Install it first: see Setup in README.md." }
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
$plugin = "$bin\tw3se\plugins"
$script = "$GameDir\Mods\modWitcherRun\tw3se"
New-Item -ItemType Directory -Force $plugin, $script, "$modFolder\Courses" | Out-Null
Copy-Item "$PSScriptRoot\build\WitcherRun.dll" $plugin
Copy-Item "$PSScriptRoot\src\WitcherRun\lua\*.lua" $script
& $builder -ModFolder $modFolder -Build "$PSScriptRoot\build" -GameDir $GameDir
# Tell the mod where the bridge is.
$ini = "$modFolder\WitcherRunConfig.ini"
$text = if (Test-Path $ini) { [IO.File]::ReadAllText($ini) } else { "" }
$text = $text -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
$text = $text -replace '(?m)^\[DEVICES\][^\r\n]*\r?\n', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
[IO.File]::WriteAllText($ini, $text)
Write-Host "Installed the plugin in $plugin"
Write-Host "Installed the script in $script"
