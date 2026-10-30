param([string]$GitleaksPath = 'gitleaks', [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    function Invoke-Check([scriptblock]$Command) {
        & $Command
        if ($LASTEXITCODE -ne 0) { throw "Quality check failed with exit code $LASTEXITCODE" }
    }
    Invoke-Check { dotnet restore Mailtree.slnx }
    Invoke-Check { dotnet build Mailtree.slnx --no-restore -c Release }
    Invoke-Check { dotnet format whitespace Mailtree.slnx --no-restore --verify-no-changes }
    if (-not $SkipTests) { Invoke-Check { dotnet test Mailtree.slnx --no-build --no-restore -c Release } }
    $scannerVersion = & $GitleaksPath version
    if ($LASTEXITCODE -ne 0 -or $scannerVersion.Trim() -ne '8.30.1') { throw 'Gitleaks 8.30.1 is required.' }
    Invoke-Check { & $GitleaksPath git --redact --no-banner --config .gitleaks.toml }
    Invoke-Check { & $GitleaksPath dir . --redact --no-banner --config .gitleaks.toml }
} finally { Pop-Location }
