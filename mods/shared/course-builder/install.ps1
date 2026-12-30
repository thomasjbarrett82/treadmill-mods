# For the mods' deploy.ps1. With -Check: stops if this mod's course builder is running. Otherwise installs it, with a shortcut that
# tells it where the game is, if it needs that. Build: the folder with course-builder.exe. Project: or the C# project that makes it.
param([Parameter(Mandatory)][string]$ModFolder, [string]$Build, [string]$Project, [string]$GameDir, [switch]$Check)
$ErrorActionPreference = "Stop"
$exe = "$ModFolder\course-builder.exe"
if ($Check) {
    if (Get-Process course-builder -ErrorAction Ignore | Where-Object { -not $_.Path -or $_.Path -eq $exe }) {
        throw "The course builder is running. Save your course and close its window, then run this again."
    }
    return
}
if ($Project) {
    $Build = "$Project\bin\publish"
    dotnet publish $Project -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o $Build -v q --nologo
    if ($LASTEXITCODE) { throw "Building the course builder failed." }
}
New-Item -ItemType Directory -Force $ModFolder | Out-Null
Copy-Item "$Build\course-builder.exe" $exe
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$ModFolder\Course builder.lnk")
$shortcut.TargetPath = $exe
$shortcut.Arguments = if ($GameDir) { "--game `"$($GameDir.TrimEnd('\'))`"" } else { "" }
$shortcut.WorkingDirectory = $ModFolder
$shortcut.Save()
Write-Host "Installed the course builder in $ModFolder"
