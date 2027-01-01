# Tests install.ps1 with the zips in dist, in Windows PowerShell 5.1 as players have it, on made-up game, Documents and bridge folders.
#   release\test-install.ps1 [-Mod gta4]
# It changes nothing outside a temporary folder, and never looks for a treadmill.
#Requires -Version 7
param([string[]]$Mod = @("gta5", "gta4", "rdr2", "skyrim", "cyberpunk", "witcher3"))
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot
$script:failed = 0
function Assert-That([string]$what, [bool]$true_) {
    Write-Host "  $($true_ ? 'ok    ' : 'FAILED') $what" -ForegroundColor ($true_ ? "Gray" : "Red")
    if (-not $true_) { $script:failed++ }
}
# A program that only prints some lines, with a version.
function New-Exe([string]$path, [string]$version, [string]$prints = "") {
    New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
    $code = "[assembly: System.Reflection.AssemblyFileVersion(""$version"")] [assembly: System.Reflection.AssemblyInformationalVersion(""$version"")] class P { static void Main() { System.Console.Write(""$prints""); } }"
    $source = "$root\source.cs"
    Set-Content -LiteralPath $source $code
    & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$path" $source
    if ($LASTEXITCODE) { throw "Could not make $path." }
}
# Through the .cmd, with no keyboard. PowerShell 7's module path is there, as when a player starts it from there.
function Invoke-Installer([string]$cmd, [string[]]$more) {
    $script:said = $null | & "$unzipped\$cmd" -GameDir $game -Documents $documents -BridgeDir $bridge -Unattended @more 2>&1 | Out-String
    $LASTEXITCODE
}

foreach ($id in $Mod) {
    $info = Import-PowerShellDataFile "$repo\mods\$id\mod.psd1"
    $zip = Get-ChildItem "$repo\dist" -Filter "$($info.File)-$($info.Version)*.zip" | Sort-Object LastWriteTime | Select-Object -Last 1
    if (-not $zip) { throw "No zip of $id in dist. Make one with release.ps1 $id -Trial." }
    Write-Host "$($info.Name): $($zip.Name)"
    # With spaces, brackets and an accent, which folders of players have.
    $root = Join-Path ([IO.Path]::GetTempPath()) "treadmill install [test] é $PID"
    try {
        $game, $documents, $bridge = "$root\My Game", "$root\My Documents", "$root\Local\Treadmill Bridge"
        New-Item -ItemType Directory -Force $root | Out-Null
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $root)
        $unzipped = "$root\$($info.File)-$($info.Version)"
        $settings, $modFolder, $courses = "$documents\$($info.Settings)", "$documents\$($info.ModFolder)", "$documents\$($info.Courses)"

        New-Item -ItemType Directory -Force $game | Out-Null
        Assert-That "refuses a folder without the game" ((Invoke-Installer "Install.cmd") -eq 1 -and $said -match "is not in")
        New-Exe "$game\$($info.Exe)" ($id -eq "cyberpunk" ? "2.51.0.0" : "1.6.1170.0")
        foreach ($file in $info.Required.File) {
            Assert-That "asks for $file" ((Invoke-Installer "Install.cmd") -eq 1 -and $said -match [regex]::Escape($file) -and $said -match "https?://")
            New-Item -ItemType Directory -Force (Split-Path "$game\$file") | Out-Null
            Set-Content -LiteralPath "$game\$file" ""
        }
        if ($id -eq "skyrim") {
            Assert-That "asks for the Address Library" ((Invoke-Installer "Install.cmd") -eq 1 -and $said -match "versionlib-1-6-1170-0.bin")
            New-Item -ItemType Directory -Force "$game\Data\SKSE\Plugins" | Out-Null
            Set-Content -LiteralPath "$game\Data\SKSE\Plugins\versionlib-1-6-1170-0.bin" ""
        }
        Assert-That "changed nothing until then" (-not (Test-Path -LiteralPath $documents) -and -not (Test-Path -LiteralPath $bridge))

        Get-ChildItem -LiteralPath $unzipped -Recurse -File | ForEach-Object { Set-Content -LiteralPath $_.FullName -Stream Zone.Identifier "[ZoneTransfer]`r`nZoneId=3" }
        $code = Invoke-Installer "Install.cmd"
        Assert-That "installs" ($code -eq 0)
        if ($code) { Write-Host $said }
        $expected = Get-ChildItem -LiteralPath "$unzipped\files\game" -Recurse -File | ForEach-Object { $_.FullName.Substring("$unzipped\files\game\".Length) }
        Assert-That "copies all $(@($expected).Count) files of the mod" (-not ($expected | Where-Object { -not (Test-Path -LiteralPath "$game\$_") }))
        Assert-That "clears the mark of a download" (-not ($expected | Where-Object { Get-Content -LiteralPath "$game\$_" -Stream Zone.Identifier -ErrorAction Ignore }))
        Assert-That "tells the mod where the bridge is" ([IO.File]::ReadAllText($settings) -match "(?m)^\[DEVICES\]\r\nBridgeFile=$([regex]::Escape("$bridge\treadmill-bridge.exe"))\r$")
        Assert-That "installs the course builder" ((Test-Path -LiteralPath "$modFolder\course-builder.exe") -and (Test-Path -LiteralPath "$modFolder\Course builder.lnk"))
        $shipped = @(Get-ChildItem "$repo\mods\$id\courses\*.json" -ErrorAction Ignore).Count
        Assert-That "installs $shipped course files" (@(Get-ChildItem -LiteralPath $courses -Filter *.json).Count -eq $shipped)
        $config = [IO.File]::ReadAllText("$bridge\config.local.toml")
        Assert-That "makes a config without an address, and incline control off" ($config -match '(?m)^address = ""' -and $config -match '(?m)^enabled = false')
        & "$bridge\treadmill-bridge.exe" --help | Out-Null
        Assert-That "the bridge runs" ($LASTEXITCODE -eq 0)

        # Again, over things that the user changed.
        [IO.File]::WriteAllText("$bridge\config.local.toml", $config.Replace('address = ""', 'address = "11:22:33:44:55:66"'))
        [IO.File]::WriteAllText($settings, "[OTHER]`r`nKeep=1`r`n[DEVICES]`r`nBridgeFile=C:\elsewhere\treadmill-bridge.exe`r`nPort=47801`r`n")
        Set-Content -LiteralPath "$courses\mine.json" "{}"
        Set-Content -LiteralPath "$modFolder\roads.txt" "mine"
        New-Exe "$bridge\treadmill-bridge.exe" "0.9.0.0"
        $code = Invoke-Installer "Install.cmd"
        $text = [IO.File]::ReadAllText($settings)
        Assert-That "updates, and keeps the settings" ($code -eq 0 -and $text -match "Keep=1" -and $text -match "Port=47801" -and $text -notmatch "elsewhere" -and @([regex]::Matches($text, "BridgeFile=")).Count -eq 1)
        Assert-That "keeps the address" ([IO.File]::ReadAllText("$bridge\config.local.toml") -match "11:22:33:44:55:66")
        Assert-That "keeps the user's own course and map" ((Test-Path -LiteralPath "$courses\mine.json") -and (Get-Content -LiteralPath "$modFolder\roads.txt") -eq "mine")
        Assert-That "replaces an older bridge" ((Get-Item -LiteralPath "$bridge\treadmill-bridge.exe").VersionInfo.FileMajorPart -ge 1)
        New-Exe "$bridge\treadmill-bridge.exe" "99.0.0.0"
        Assert-That "keeps a newer bridge" ((Invoke-Installer "Install.cmd") -eq 0 -and (Get-Item -LiteralPath "$bridge\treadmill-bridge.exe").VersionInfo.FileMajorPart -eq 99)

        # Someone who built it from the source before: their config is two folders above the bridge.
        Remove-Item -LiteralPath $bridge -Recurse -Force
        New-Item -ItemType Directory -Force "$root\source\bin\Release" | Out-Null
        Set-Content -LiteralPath "$root\source\config.local.toml" "address = ""66:55:44:33:22:11""`n[incline]`nactivation_code = ""c0de"""
        [IO.File]::WriteAllText($settings, "[DEVICES]`r`nBridgeFile=$root\source\bin\Release\treadmill-bridge.exe`r`n")
        $code = Invoke-Installer "Install.cmd"
        Assert-That "takes over the config of a bridge built from the source" ($code -eq 0 -and [IO.File]::ReadAllText("$bridge\config.local.toml") -match "66:55:44:33:22:11")
        Assert-That "does not show the activation code" ($said -notmatch "c0de")

        # With a made-up bridge that finds two treadmills, and the keys that a player would press: look, the second one.
        [IO.File]::WriteAllText("$bridge\config.local.toml", $config)
        New-Exe "$unzipped\files\bridge\treadmill-bridge.exe" "100.0.0.0" "AA:AA:AA:AA:AA:AA\t1111\tOne\r\nBB:BB:BB:BB:BB:BB\t2222\tTwo\r\n"
        $script:said = "", "2", "", "" | & "$unzipped\Install.cmd" -GameDir $game -Documents $documents -BridgeDir $bridge 2>&1 | Out-String
        $now = [IO.File]::ReadAllText("$bridge\config.local.toml")
        Assert-That "looks for the treadmill, and saves the chosen one" ($said -match "1\. AA:AA" -and $now -match '(?m)^address = "BB:BB:BB:BB:BB:BB"  # from' -and $now.Length -eq $config.Length + 17)

        $code = Invoke-Installer "Uninstall.cmd"
        $left = $expected | Where-Object { $_ -notin $info.Shared -and (Test-Path -LiteralPath "$game\$_") }
        Assert-That "uninstalls" ($code -eq 0 -and -not $left -and -not (Test-Path -LiteralPath "$modFolder\course-builder.exe"))
        Assert-That "leaves no folder of its own in the game" (-not (Get-ChildItem -LiteralPath $game -Recurse -Directory | Where-Object Name -match $info.File))
        Assert-That "keeps settings, courses, the bridge and the script hooks" ((Test-Path -LiteralPath $settings) -and (Test-Path -LiteralPath "$courses\mine.json") -and (Test-Path -LiteralPath "$bridge\config.local.toml") -and
            -not ($info.Required.File | Where-Object { -not (Test-Path -LiteralPath "$game\$_") }))
    }
    finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore }
}
if ($failed) { Write-Host "$failed failed" -ForegroundColor Red; exit 1 }
Write-Host "All passed" -ForegroundColor Green
