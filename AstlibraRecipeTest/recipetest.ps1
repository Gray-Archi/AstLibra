$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$ErrorActionPreference = "Stop"
try {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $here "RecipeTest.cs")))
    [AstRecipe.Program]::Run($here, "ASTLIBRA", 0x1BD2944, 13041152)
} catch { Write-Host "Something went wrong:" -ForegroundColor Red; Write-Host $_.Exception.ToString() }
