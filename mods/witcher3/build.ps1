# Builds the mod and its tests. Needs Visual Studio with "Desktop development with C++". The first time takes several
# minutes, because it downloads and compiles the libraries.
param([switch]$Test, [switch]$NoPlugin)
$ErrorActionPreference = "Stop"
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
if (-not $vs) { throw "No C++ compiler. Add `"Desktop development with C++`" in the Visual Studio Installer." }
$vcpkg = if (Test-Path "$vs\VC\vcpkg\vcpkg.exe") { "$vs\VC\vcpkg" } elseif ($env:VCPKG_ROOT) { $env:VCPKG_ROOT } else { throw "No vcpkg. Add it in the Visual Studio Installer." }
$before = @{}; Get-ChildItem env: | ForEach-Object { $before[$_.Name] = $_.Value }
Push-Location $PSScriptRoot
try {
    cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && set" | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') { Set-Item -LiteralPath "env:$($Matches[1])" -Value $Matches[2] }
    }
    $env:VCPKG_ROOT = $vcpkg
    if (-not (Get-Command cmake -ErrorAction Ignore)) { throw "No CMake. Add `"C++ CMake tools for Windows`" in the Visual Studio Installer." }
    cmake -S . -B build $(if ($NoPlugin) { "-DWITCHERRUN_PLUGIN=OFF" } else { "-DWITCHERRUN_PLUGIN=ON" }) -G Ninja -DCMAKE_BUILD_TYPE=Release "-DCMAKE_TOOLCHAIN_FILE=$vcpkg\scripts\buildsystems\vcpkg.cmake" `
        -DVCPKG_TARGET_TRIPLET=x64-windows-static-md -DVCPKG_HOST_TRIPLET=x64-windows-static-md
    if ($LASTEXITCODE) { throw "Preparing the build failed." }
    cmake --build build
    if ($LASTEXITCODE) { throw "Build failed." }
    if ($Test) {
        & build\WitcherRunTests.exe
        if ($LASTEXITCODE) { throw "Tests failed." }
    }
}
finally {
    Pop-Location
    Get-ChildItem env: | Where-Object { -not $before.ContainsKey($_.Name) } | ForEach-Object { Remove-Item -LiteralPath "env:$($_.Name)" }
    foreach ($name in $before.Keys) { Set-Item -LiteralPath "env:$name" -Value $before[$name] }
}
