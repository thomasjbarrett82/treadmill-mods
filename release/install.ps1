# Installs or removes a released mod. It is the same for every mod: mod.psd1, beside it in the zip, says what is different.
# Install.cmd runs it in Windows PowerShell 5.1, so keep it to what that knows, and to ASCII. Developers use the mod's deploy.ps1.
# -Unattended asks nothing. -Documents and -BridgeDir are for the tests.
param(
    [string]$GameDir,
    [switch]$Uninstall,
    [switch]$Unattended,
    [string]$Documents = [Environment]::GetFolderPath("MyDocuments"),
    [string]$BridgeDir = (Join-Path ([Environment]::GetFolderPath("LocalApplicationData")) "Treadmill Bridge")
)
$ErrorActionPreference = "Stop"
$configName = "config.local.toml"

function Get-Answer([string]$question) {
    if ($Unattended) { return "" }
    (Read-Host $question).Trim().Trim('"')
}

function Get-SteamLibraries {
    $steam = @("${env:ProgramFiles(x86)}\Steam")
    $key = Get-ItemProperty "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue
    if ($key -and $key.SteamPath) { $steam += $key.SteamPath.Replace('/', '\') }
    foreach ($folder in $steam | Select-Object -Unique) {
        $folder
        $list = "$folder\steamapps\libraryfolders.vdf"
        if (Test-Path -LiteralPath $list) {
            [regex]::Matches([IO.File]::ReadAllText($list), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value.Replace('\\', '\') }
        }
    }
}

function Find-Game {
    if ($GameDir) {
        if (Test-Path -LiteralPath (Join-Path $GameDir $mod.Exe)) { return (Resolve-Path -LiteralPath $GameDir).ProviderPath.TrimEnd('\') }
        throw "$($mod.Game) is not in $GameDir. It should have $($mod.Exe)."
    }
    foreach ($library in Get-SteamLibraries) {
        $folder = "$library\steamapps\common\$($mod.SteamFolder)"
        if (Test-Path -LiteralPath "$folder\$($mod.Exe)") { return $folder }
    }
    while ($answer = Get-Answer "$($mod.Game) was not found. Paste the path of the folder that has $($mod.Exe), or press Enter to stop") {
        if (Test-Path -LiteralPath (Join-Path $answer $mod.Exe)) { return $answer.TrimEnd('\') }
    }
    throw "$($mod.Game) was not found."
}

function Assert-Closed {
    if (Get-Process $mod.Process -ErrorAction SilentlyContinue) { throw "$($mod.Game) is running. Close it, then run this again." }
    $builders = Get-Process course-builder -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq "$modFolder\course-builder.exe" }
    if ($builders) { throw "The course builder is running. Save your course and close its window, then run this again." }
}

# It quits by itself soon after the game. Never kill it, because it may be putting the incline back.
function Wait-Bridge {
    if (-not (Get-Process treadmill-bridge -ErrorAction SilentlyContinue)) { return }
    Write-Host "Waiting for the treadmill bridge to stop. If no game is using it, press End."
    Get-Process treadmill-bridge -ErrorAction SilentlyContinue | Wait-Process -Timeout 45 -ErrorAction SilentlyContinue
    if (Get-Process treadmill-bridge -ErrorAction SilentlyContinue) { throw "The treadmill bridge is still running. Press End to stop it, then run this again." }
}

function Assert-Requirements {
    foreach ($file in $mod.Required) {
        if (-not (Test-Path -LiteralPath "$game\$($file.File)")) { throw "$($file.Name) is missing: there is no $($file.File) in $game. Get it from $($file.Url), then run this again." }
    }
    if ($mod.Cpp) {
        $runtime = Get-Item "$env:SystemRoot\System32\msvcp140.dll" -ErrorAction SilentlyContinue
        # An older one than the mod was built for can crash the game.
        if (-not $runtime -or -not (Test-Path "$env:SystemRoot\System32\vcruntime140_1.dll") -or $runtime.VersionInfo.FileMajorPart -ne 14 -or $runtime.VersionInfo.FileMinorPart -lt 40) {
            throw "Install Microsoft's Visual C++ runtime first: https://aka.ms/vc14/vc_redist.x64.exe. Then run this again."
        }
    }
    $version = (Get-Item -LiteralPath "$game\$($mod.Exe)").VersionInfo
    if ($mod.Id -eq "skyrim") {
        $parts = $version.FileMajorPart, $version.FileMinorPart, $version.FileBuildPart, $version.FilePrivatePart
        if ($parts[0] -ne 1 -or $parts[1] -lt 6) { throw "This is Skyrim $($parts -join '.'). The mod needs 1.6 or later." }
        # Without it the mod cannot find anything in the game, and stops it from starting.
        $library = "versionlib-$($parts -join '-').bin"
        if (-not (Test-Path -LiteralPath "$game\Data\SKSE\Plugins\$library")) {
            throw "Address Library for SKSE Plugins is missing: there is no $library in $game\Data\SKSE\Plugins. Get the file for Skyrim $($parts -join '.') from https://www.nexusmods.com/skyrimspecialedition/mods/32444, then run this again."
        }
    }
    if ($mod.Id -eq "cyberpunk" -and $version.ProductVersion -notlike "2.51*") {
        Write-Warning "This is Cyberpunk 2077 $($version.ProductVersion). The mod is made for 2.51, and RED4ext may refuse to load it."
    }
}

function Get-FileVersion([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return [version]"0.0.0.0" }
    $v = (Get-Item -LiteralPath $path).VersionInfo
    New-Object version $v.FileMajorPart, $v.FileMinorPart, $v.FileBuildPart, $v.FilePrivatePart
}

function Read-Settings { if (Test-Path -LiteralPath $settings) { [IO.File]::ReadAllText($settings) } else { "" } }

# The config of the bridge that the mod uses now, such as one built from the source: in its folder or the nearest one above.
function Find-OldConfig {
    if ((Read-Settings) -notmatch '(?m)^BridgeFile=([^\r\n]+)') { return }
    $folder = Split-Path $Matches[1].Trim()
    while ($folder) {
        if (Test-Path -LiteralPath "$folder\$configName") { return "$folder\$configName" }
        $folder = Split-Path $folder
    }
}

function Install-Bridge {
    New-Item -ItemType Directory -Force $BridgeDir | Out-Null
    # Every mod uses the same one, so never put an older one over it.
    if ((Get-FileVersion "$files\bridge\treadmill-bridge.exe") -ge (Get-FileVersion $bridgeExe)) { Copy-Item -LiteralPath "$files\bridge\treadmill-bridge.exe" $bridgeExe -Force }
    else { Write-Host "Kept the newer treadmill bridge that is already installed." }
    if (Test-Path -LiteralPath $config) { return }
    if ($old = Find-OldConfig) {
        Copy-Item -LiteralPath $old $config
        Write-Host "Copied the bridge's settings from $old"
    }
    else { [IO.File]::WriteAllText($config, [IO.File]::ReadAllText("$files\bridge\config.example.toml").Replace("AA:BB:CC:DD:EE:FF", "")) }
}

function Install-Mod {
    foreach ($file in Get-ChildItem -LiteralPath "$files\game" -Recurse -File) {
        $relative = $file.FullName.Substring("$files\game\".Length)
        $target = "$game\$relative"
        if ($mod.Shared -contains $relative -and (Get-FileVersion $file.FullName) -lt (Get-FileVersion $target)) { continue }
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName $target -Force
    }
    New-Item -ItemType Directory -Force $modFolder, $courses | Out-Null
    if (Test-Path -LiteralPath "$files\courses") { Get-ChildItem -LiteralPath "$files\courses" -Filter *.json | ForEach-Object { Copy-Item -LiteralPath $_.FullName $courses -Force } }
    # Not as roads.txt, which is the map that the user saved in the game, if any: the course builder prefers that.
    if (Test-Path -LiteralPath "$files\roads.default.txt") { Copy-Item -LiteralPath "$files\roads.default.txt" $modFolder -Force }
    Copy-Item -LiteralPath "$files\course-builder.exe" $modFolder -Force
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$modFolder\Course builder.lnk")
    $shortcut.TargetPath = "$modFolder\course-builder.exe"
    $shortcut.Arguments = if ($mod.BuilderNeedsGame) { "--game `"$game`"" } else { "" }
    $shortcut.WorkingDirectory = $modFolder
    $shortcut.Save()
}

# Tells the mod where the bridge is, and leaves its other settings alone.
function Save-BridgeFile {
    $text = (Read-Settings) -replace '(?m)^BridgeFile=[^\r\n]*(\r?\n|\z)', ''
    if ($text -notmatch '(?m)^\[DEVICES\]') { $text += "`r`n[DEVICES]`r`n" }
    $text = $text -replace '(?m)^\[DEVICES\][^\r\n]*(\r?\n|\z)', "[DEVICES]`r`nBridgeFile=$($bridgeExe.Replace('$', '$$'))`r`n"
    New-Item -ItemType Directory -Force (Split-Path $settings) | Out-Null
    [IO.File]::WriteAllText($settings, $text)
}

function Set-Address {
    $text = [IO.File]::ReadAllText($config)
    if ($text -match '(?m)^\s*address\s*=\s*["''][0-9A-Fa-f:]{17}["'']') { return }
    $later = "You can set the treadmill's address later: run this again, or type it in the mod's menu ($($mod.MenuKey)) under Bridge. `"Simulated treadmill`" there works without one."
    if ($Unattended) { Write-Host $later; return }
    Write-Host ""
    Write-Host "Now the treadmill. Turn it on, and close the iFit app. The belt does not have to move, and this will not move it."
    while ((Get-Answer "Press Enter to look for it, or type S to skip this") -ne "s") {
        Write-Host "Looking for 10 seconds..."
        $found = @(& $bridgeExe --scan | Where-Object { $_ -match '^([0-9A-F]{2}:){5}[0-9A-F]{2}\t' })
        if (-not $found) { continue } # the bridge has said why
        for ($i = 0; $i -lt $found.Count; $i++) {
            $address, $code, $name = $found[$i] -split "`t"
            Write-Host "  $($i + 1). $address  $name  (code $code)"
        }
        $choice = Get-Answer "Which one is yours? Type its number, or press Enter for none of these"
        if ($choice -notmatch '^\d{1,3}$' -or [int]$choice -lt 1 -or [int]$choice -gt $found.Count) { continue }
        $address = ($found[[int]$choice - 1] -split "`t")[0]
        $line = [regex]'(?m)^(\s*address\s*=\s*)("[^"\r\n]*"|''[^''\r\n]*'')'
        $text = if ($line.IsMatch($text)) { $line.Replace($text, "`${1}`"$address`"", 1) } else { "address = `"$address`"`r`n$text" }
        [IO.File]::WriteAllText($config, $text)
        Write-Host "Saved."
        return
    }
    Write-Host $later
}

function Uninstall-Mod {
    foreach ($file in Get-ChildItem -LiteralPath "$files\game" -Recurse -File) {
        $relative = $file.FullName.Substring("$files\game\".Length)
        if ($mod.Shared -contains $relative) { continue }
        Remove-Item -LiteralPath "$game\$relative" -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath "$game\$relative") { throw "Could not remove $game\$relative." }
        # The folders that are only this mod's.
        $folder = Split-Path $relative
        while ($folder -like "*$($mod.File)*" -and (Test-Path -LiteralPath "$game\$folder") -and -not (Get-ChildItem -LiteralPath "$game\$folder" -Force)) {
            Remove-Item -LiteralPath "$game\$folder"
            $folder = Split-Path $folder
        }
    }
    foreach ($name in "course-builder.exe", "Course builder.lnk", "roads.default.txt") {
        if (Test-Path -LiteralPath "$modFolder\$name") { Remove-Item -LiteralPath "$modFolder\$name" -Force }
    }
    Write-Host "Removed $($mod.Name) from $game"
    foreach ($name in $mod.Shared) { Write-Host "Kept $game\$name, which other mods may use." }
    Write-Host "Kept your settings, courses and activities in $modFolder"
    Write-Host "Kept the treadmill bridge in $BridgeDir, for other mods. If you have none, you can delete that folder."
}

try {
    $files = $PSScriptRoot
    $mod = Import-PowerShellDataFile -LiteralPath "$files\mod.psd1"
    $modFolder = Join-Path $Documents $mod.ModFolder
    $courses = Join-Path $Documents $mod.Courses
    $settings = Join-Path $Documents $mod.Settings
    $bridgeExe = "$BridgeDir\treadmill-bridge.exe"
    $config = "$BridgeDir\$configName"
    Write-Host "$($mod.Name) $($mod.Version), for $($mod.Game)"
    Assert-Closed
    $game = Find-Game
    Write-Host "The game is in $game"
    if ($Uninstall) { Uninstall-Mod; exit 0 }
    Assert-Requirements
    Wait-Bridge
    # Windows marks downloaded files, and .NET Framework can refuse a marked DLL.
    Get-ChildItem -LiteralPath $files -Recurse -File | ForEach-Object { Unblock-File -LiteralPath $_.FullName }
    Install-Bridge
    Install-Mod
    Save-BridgeFile
    Set-Address
    Write-Host ""
    Write-Host "Installed $($mod.Name). $($mod.Note)"
    Write-Host "In the game, $($mod.MenuKey) opens the mod's menu, and Home starts following the treadmill."
    Write-Host "To make your own courses, open `"Course builder`" in $modFolder"
}
catch [UnauthorizedAccessException] {
    Write-Host "Windows does not allow this: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "If the game is in a protected folder, right-click the .cmd file and choose `"Run as administrator`"." -ForegroundColor Red
    exit 1
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
