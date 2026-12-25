# AstLibra check watcher (read-only)
# Opens ASTLIBRA.exe with "query" and "read" rights only. It has no code that
# can write to the game's memory, its files or your saves.
param([string]$SaveFolder = "$env:LOCALAPPDATA\ASTLIBRA\SAVE", [string]$ProcessName = "ASTLIBRA")
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$ErrorActionPreference = "Stop"
try {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $here "Watcher.cs")))
    [AstWatch.Program]::Run($here, $SaveFolder, $ProcessName)
} catch {
    Write-Host ""
    Write-Host "Something went wrong:" -ForegroundColor Red
    Write-Host $_.Exception.ToString()
}
