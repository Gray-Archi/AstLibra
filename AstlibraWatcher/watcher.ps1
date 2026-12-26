# AstLibra check watcher
# Normally it opens ASTLIBRA.exe with "query" and "read" rights only. With -Multiplier above 1 it also asks for
# write rights, and uses them only to add to what you just earned: gear mastery, materials, coins and Force.
# It never touches files or saves.
param([string]$SaveFolder = "$env:LOCALAPPDATA\ASTLIBRA\SAVE", [string]$ProcessName = "ASTLIBRA", [int]$Multiplier = 1)
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$ErrorActionPreference = "Stop"
try {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $here "Watcher.cs")))
    [AstWatch.Program]::Run($here, $SaveFolder, $ProcessName, $Multiplier)
} catch {
    Write-Host ""
    Write-Host "Something went wrong:" -ForegroundColor Red
    Write-Host $_.Exception.ToString()
}
