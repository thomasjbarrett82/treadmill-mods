# Whether a file is missing, or older than one of the Python files that it is made with.
function Test-Stale([string]$File, [string]$Folder) {
    if (-not (Test-Path $File)) { return $true }
    $newest = Get-ChildItem $Folder -Filter *.py -Recurse | Where-Object { $_.FullName -notmatch "\\(\.venv|tests|__pycache__)\\" } |
        Sort-Object LastWriteTime | Select-Object -Last 1
    return $newest.LastWriteTime -gt (Get-Item $File).LastWriteTime
}
