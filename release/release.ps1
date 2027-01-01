# Makes the zip of one or more mods for people without the source, in dist. Needs PowerShell 7, the game and what deploy.ps1 needs.
#   release\release.ps1 gta4            tests and builds the pushed commit
#   release\release.ps1 gta4 -Trial     the same with the changes that are not committed yet; cannot be published
#   release\release.ps1 gta4 -Publish   then also tags it and makes a draft release on GitHub, for you to check and publish
# It builds in a folder of its own, so that nothing of yours gets in, such as your name in a path or config.local.toml.
#Requires -Version 7
param(
    [Parameter(Mandatory, Position = 0)][ValidateSet("gta5", "gta4", "rdr2", "skyrim", "cyberpunk", "witcher3")][string[]]$Mod,
    [switch]$Trial, [switch]$Publish, [switch]$SkipTests,
    [string]$GameDir,
    [string]$WorkDir = "$env:SystemDrive\treadmill-release"
)
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot
$dist = "$repo\dist"
if ($Publish -and ($Trial -or $SkipTests)) { throw "A trial or untested build cannot be published." }
if ($GameDir -and $Mod.Count -gt 1) { throw "-GameDir is for one mod at a time." }

function Invoke-Checked([string]$what, [scriptblock]$command) {
    Write-Host "$what..."
    & $command | Out-Host
    if ($LASTEXITCODE) { throw "$what failed." }
}

function Get-Commit {
    if (-not $Trial) {
        if (git -C $repo status --porcelain --untracked-files=no) { throw "Commit your changes first, or use -Trial." }
        $commit = git -C $repo rev-parse HEAD
        git -C $repo fetch -q origin
        if (-not (git -C $repo branch -r --contains $commit)) { throw "Push the commit first, or use -Trial." }
        return $commit
    }
    # A commit of the files as they are now, that no branch has. It uses an index of its own, so yours does not change.
    $env:GIT_INDEX_FILE = Join-Path ([IO.Path]::GetTempPath()) "treadmill-release-$PID.index"
    try {
        git -C $repo read-tree HEAD
        git -C $repo -c core.safecrlf=false add -A
        $tree = git -C $repo write-tree
        $commit = git -C $repo commit-tree $tree -p HEAD -m "Trial build"
        if ($LASTEXITCODE -or -not $commit) { throw "Could not collect the files." }
        return $commit
    }
    finally {
        Remove-Item $env:GIT_INDEX_FILE -ErrorAction Ignore
        Remove-Item env:GIT_INDEX_FILE
    }
}

function Update-WorkDir([string]$commit) {
    if (Test-Path $WorkDir) {
        $ours = (Resolve-Path (git -C $repo rev-parse --path-format=absolute --git-common-dir)).Path
        $its = git -C $WorkDir rev-parse --path-format=absolute --git-common-dir 2>$null
        $top = git -C $WorkDir rev-parse --show-toplevel 2>$null
        if (-not $its -or (Resolve-Path $its).Path -ne $ours -or (Resolve-Path $top).Path -ne (Resolve-Path $WorkDir).Path -or $top -eq (git -C $repo rev-parse --show-toplevel)) {
            throw "$WorkDir is not a folder that this script made. Choose another with -WorkDir."
        }
        git -C $WorkDir checkout -q --detach --force $commit
        if (-not $LASTEXITCODE) { git -C $WorkDir clean -qfd } # keeps what is ignored: the earlier build
    }
    else { git -C $repo worktree add -q --detach $WorkDir $commit }
    if ($LASTEXITCODE) { throw "Could not prepare $WorkDir." }
}

# One exe with .NET in it. The other files beside it are for debugging, IIS and WPF, which these programs do not use.
function Publish-Program([string]$project, [string]$exe, [string]$to) {
    $out = "$project\bin\release-publish"
    Remove-Item $out -Recurse -Force -ErrorAction Ignore
    Invoke-Checked "Publishing $exe" {
        dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $out -v q --nologo
    }
    Copy-Item "$out\$exe" $to
}

function Copy-Licences($info, [string]$to) {
    New-Item -ItemType Directory -Force $to | Out-Null
    Copy-Item "$WorkDir\LICENSE" "$to\LICENSE.txt"
    Copy-Item "$WorkDir\bridge\LICENSE-ifit.txt", "$WorkDir\release\licences\Tomlyn.txt" $to
    $packs = @("microsoft.netcore.app.runtime.win-x64")
    if (-not $info.Cpp) { $packs += "microsoft.aspnetcore.app.runtime.win-x64", "microsoft.windowsdesktop.app.runtime.win-x64" }
    $packages = ((dotnet nuget locals global-packages --list) -replace '^[^:]+:\s*', '').Trim()
    foreach ($pack in $packs) {
        $folder = Get-ChildItem (Join-Path $packages $pack) -Directory -Filter "10.*" | Sort-Object { [version]$_.Name } | Select-Object -Last 1
        $found = Get-ChildItem $folder -File | Where-Object Name -match '^(LICENSE|THIRD-PARTY)'
        if (-not $found) { throw "No licence in $folder." }
        $found | ForEach-Object { Copy-Item $_ "$to\$($pack -replace '\.runtime\.win-x64$', '')-$($_.BaseName).txt" }
    }
    $build = "$WorkDir\mods\$($info.Id)\build"
    if ($info.Cpp) {
        foreach ($folder in Get-ChildItem "$build\vcpkg_installed\x64-windows-static-md\share" -Directory | Where-Object Name -notmatch '^(vcpkg-|lua$|luajit$)') {
            if (Test-Path "$folder\copyright") { Copy-Item "$folder\copyright" "$to\$($folder.Name).txt" }
        }
    }
    switch ($info.Id) {
        "gta5" { Copy-Item "$WorkDir\release\licences\LemonUI.txt" $to; Copy-Item "$WorkDir\mods\gta5\map\README.md" "$to\road-map.txt"; Copy-Item "$WorkDir\mods\gta5\courses\README.md" "$to\courses.txt" }
        "rdr2" { Copy-Item "$WorkDir\mods\rdr2\map\README.md" "$to\road-map.txt" }
        "skyrim" {
            $library = "$build\_deps\commonlibsse-src"
            Copy-Item "$library\COPYING.txt" "$to\SkyRun-GPL-3.txt"
            Copy-Item "$library\EXCEPTIONS.md" "$to\SkyRun-GPL-3-exceptions.txt"
            Get-ChildItem "$library\licenses" -Filter "LICENSE*" | ForEach-Object { Copy-Item $_ "$to\CommonLibSSE-NG-$($_.Name)" }
            Set-Content "$to\SkyRun.txt" @"
SkyRun.dll contains CommonLibSSE-NG (https://github.com/alandtse/CommonLibSSE-NG), so the DLL is released under the GNU General
Public License, version 3 or later, with the exceptions beside this file. Its source, with the scripts that build it, is at
$source
The rest of this download is under the licences in the other files.
"@
        }
        "cyberpunk" { Copy-Item "$build\_deps\red4extsdk-src\LICENSE.md" "$to\RED4ext.SDK.txt"; Copy-Item "$build\_deps\red4extsdk-src\THIRD_PARTY_LICENSES.md" "$to\RED4ext.SDK-third-party.txt" }
        "witcher3" {
            Copy-Item "$build\_deps\tw3se-src\LICENSE" "$to\TW3SE.txt"
            Set-Content "$to\WitcherRun.txt" "WitcherRun.dll is built with the headers of TW3SE, whose licence (TW3SE.txt) does not allow commercial use.`r`nRequired Notice: Copyright MaximdeWinter (https://github.com/MaximdeWinter)"
        }
    }
}

# Nothing of this PC may be in a release.
function Assert-Clean([string]$folder) {
    $bad = Get-ChildItem $folder -Recurse -File | Where-Object Name -match '^(config\.local\.toml.*|ScriptHook.*|.*\.(pdb|log|ini))$'
    if ($bad) { throw "These do not belong in a release: $($bad.Name -join ', ')" }
    # The programs with .NET in them are compressed, so look at what went in as well.
    $ours = Get-ChildItem "$WorkDir\bridge\src", "$WorkDir\mods\$($info.Id)\src" -Recurse -File -Include "treadmill-bridge.dll", "IFit.Core.dll", "course-builder.dll"
    foreach ($file in @(Get-ChildItem $folder -Recurse -File) + @($ours)) {
        $bytes = [IO.File]::ReadAllBytes($file)
        foreach ($text in [Text.Encoding]::Latin1.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes, [Math]::Min(1, $bytes.Length), [Math]::Max(0, $bytes.Length - 1))) {
            foreach ($mark in "Users\$env:USERNAME", "Users/$env:USERNAME", "Users\\$env:USERNAME") {
                $at = $text.IndexOf($mark, [StringComparison]::OrdinalIgnoreCase)
                if ($at -ge 0) { throw "$file contains a path of this PC: $($text.Substring([Math]::Max(0, $at - 3), [Math]::Min(120, $text.Length - [Math]::Max(0, $at - 3))) -replace '[^\x20-\x7E].*', '')" }
            }
        }
    }
}

function New-Release($info) {
    $id = $info.Id
    $folder = "$WorkDir\mods\$id"
    $tag = "$id-v$($info.Version)"
    $source = "https://github.com/thomasjbarrett82/treadmill-mods/tree/$($Trial ? $commit : $tag)"
    if ($Publish -and (git -C $repo ls-remote --tags origin "refs/tags/$tag")) { throw "$tag has been released already. Raise the version in mod.psd1 and the mod." }
    $versions = if ($info.Cpp) { (Get-Content "$folder\CMakeLists.txt" -Raw) -match 'project\(\w+ VERSION ([\d.]+)' ? $Matches[1] : "" }
        else { ([xml](Get-Content (Get-ChildItem "$folder\src\$($info.File)\*.csproj"))).Project.PropertyGroup.Version }
    if ($id -eq "cyberpunk") { $versions = @($versions) + ((Get-Content "$folder\src\CyberRun\Plugin.cpp" -Raw) -match 'info->version = RED4EXT_V1_SEMVER\((\d+), (\d+), (\d+)\)' ? "$($Matches[1]).$($Matches[2]).$($Matches[3])" : "") }
    if ($versions | Where-Object { $_ -ne $info.Version }) { throw "mod.psd1 says $($info.Version), but the mod itself says $($versions -join ' and ')." }

    $stage = "$WorkDir\dist\$($info.File)-$($info.Version)"
    Remove-Item $stage -Recurse -Force -ErrorAction Ignore
    $files = "$stage\files"
    New-Item -ItemType Directory -Force "$files\bridge", "$files\game" | Out-Null
    $add = { param([string[]]$from, [string]$to) New-Item -ItemType Directory -Force "$files\game\$to" | Out-Null; Copy-Item $from "$files\game\$to" }

    if ($info.Cpp) {
        Invoke-Checked "Building $($info.Name)" { $global:LASTEXITCODE = 0; & "$folder\build.ps1" -Test:(-not $SkipTests) }
        Copy-Item "$folder\build\course-builder.exe" $files
    }
    else {
        if (-not $SkipTests) { foreach ($test in Get-ChildItem "$folder\tests" -Directory) { Invoke-Checked "Testing $($test.Name)" { dotnet test $test -v q --nologo } } }
        $where = if ($GameDir) { "-p:$($id -eq 'rdr2' ? 'RdrDir' : 'GtaDir')=$GameDir" }
        Invoke-Checked "Building $($info.Name)" { dotnet build "$folder\src\$($info.File)" -c Release -v q --nologo -p:DebugType=none $where }
        Publish-Program "$folder\src\CourseBuilder" "course-builder.exe" $files
    }
    switch ($id) {
        "gta5" { & $add "$folder\src\GTRunV\bin\Release\net48\GTRunV.dll", "$folder\src\GTRunV\bin\Release\net48\LemonUI.SHVDN3.dll" "scripts" }
        "gta4" { & $add "$folder\src\GTRunIV\bin\Release\net48\GTRunIV.net.dll" "scripts" }
        "rdr2" { & $add "$folder\src\RedDeadRun2\bin\Release\net48\RedDeadRun2.dll" "scripts" }
        "skyrim" { & $add "$folder\build\SkyRun.dll" "Data\SKSE\Plugins" }
        "cyberpunk" {
            & $add "$folder\build\CyberRun.dll" "red4ext\plugins\CyberRun"
            & $add "$folder\src\CyberRun\lua\*.lua" "bin\x64\plugins\cyber_engine_tweaks\mods\CyberRun"
        }
        "witcher3" {
            & $add "$folder\build\WitcherRun.dll" "bin\x64_dx12\tw3se\plugins"
            & $add "$folder\src\WitcherRun\lua\*.lua" "Mods\modWitcherRun\tw3se"
        }
    }
    if (Test-Path "$folder\courses") { New-Item -ItemType Directory "$files\courses" | Out-Null; Copy-Item "$folder\courses\*.json" "$files\courses" }
    if (Test-Path "$folder\map\roads.txt") { Copy-Item "$folder\map\roads.txt" "$files\roads.default.txt" }
    Copy-Item $bridgeExe, "$WorkDir\bridge\config.example.toml" "$files\bridge"
    Copy-Item "$folder\mod.psd1", "$WorkDir\release\install.ps1" $files
    Copy-Item "$WorkDir\release\Install.cmd", "$WorkDir\release\Uninstall.cmd" $stage
    Copy-Licences $info "$files\licences"
    $required = ($info.Required | ForEach-Object { "   - $($_.Name.TrimEnd(',')): $($_.Url)" } | Select-Object -Unique)
    if ($id -eq "skyrim") { $required = @($required) + "   - Address Library for SKSE Plugins: https://www.nexusmods.com/skyrimspecialedition/mods/32444" }
    if ($info.Cpp) { $required = @($required) + "   - Microsoft's Visual C++ runtime: https://aka.ms/vc14/vc_redist.x64.exe" }
    $guide = "https://github.com/thomasjbarrett82/treadmill-mods/blob/$($Trial ? 'main' : $tag)/mods/$id/README.md"
    $text = Get-Content "$WorkDir\release\README.txt" -Raw
    foreach ($pair in @{ name = $info.Name; version = $info.Version; game = $info.Game; required = $required -join "`n"; note = $info.Note; menu = $info.MenuKey; guide = $guide; source = $source }.GetEnumerator()) {
        $text = $text.Replace("{$($pair.Key)}", $pair.Value)
    }
    Set-Content "$stage\README.txt" ($text -replace '\r?\n', "`r`n") -NoNewline -Encoding ascii
    Assert-Clean $stage

    New-Item -ItemType Directory -Force $dist | Out-Null
    $zip = "$dist\$($info.File)-$($info.Version)$($Trial ? '-trial' : '').zip"
    Remove-Item $zip -ErrorAction Ignore
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, "Optimal", $true)
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content "$zip.sha256" "$hash  $(Split-Path $zip -Leaf)"
    Write-Host "Made $zip ($([Math]::Round((Get-Item $zip).Length / 1MB)) MB), SHA-256 $hash" -ForegroundColor Green
    if (-not $Publish) { return }

    $notes = "$WorkDir\dist\$tag.md"
    Set-Content $notes @"
Walk or run on an iFit treadmill to move your character in **$($info.Game)**.

1. Install what the mod needs: see [Setup]($guide#setup).
2. Download ``$(Split-Path $zip -Leaf)``, extract it and double-click ``Install.cmd``. You do not need the source or any developer tools.

$($info.Note)

The mod never starts, stops or changes the speed of the belt. Incline control moves the treadmill, and is off until you turn it on.

SHA-256: ``$hash``
"@
    Invoke-Checked "Tagging $tag" { git -C $repo tag -a $tag $commit -m "$($info.Name) $($info.Version)" }
    Invoke-Checked "Pushing $tag" { git -C $repo push -q origin "refs/tags/$tag" }
    Invoke-Checked "Making the draft release" {
        gh release create $tag $zip "$zip.sha256" --repo thomasjbarrett82/treadmill-mods --draft --latest=false --verify-tag --title "$($info.Name) $($info.Version), for $($info.Game)" --notes-file $notes
    }
    Write-Host "Check the draft on GitHub, and press Publish there."
}

$commit = Get-Commit
Update-WorkDir $commit
if (-not $SkipTests) { Invoke-Checked "Testing the bridge" { dotnet test "$WorkDir\bridge\Bridge.slnx" -v q --nologo } }
$bridgeExe = "$WorkDir\dist\treadmill-bridge.exe"
New-Item -ItemType Directory -Force "$WorkDir\dist" | Out-Null
Publish-Program "$WorkDir\bridge\src\Treadmill.Bridge" "treadmill-bridge.exe" $bridgeExe
foreach ($id in $Mod) {
    $info = Import-PowerShellDataFile "$WorkDir\mods\$id\mod.psd1"
    New-Release $info
}
