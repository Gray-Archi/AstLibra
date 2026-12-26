$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$ErrorActionPreference = "Stop"
try {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $here "CoinTest.cs")))
    [AstCoins.Program]::Run($here, "$env:LOCALAPPDATA\ASTLIBRA\SAVE", "ASTLIBRA", 13041152)
} catch { Write-Host "Something went wrong:" -ForegroundColor Red; Write-Host $_.Exception.ToString() }
