param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fixture = Join-Path $root ('artifacts/dav/' + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force $fixture | Out-Null
$fixturePassword = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$users = Join-Path $fixture 'users'
Set-Content -LiteralPath $users -Value ('spike-user:' + $fixturePassword)
$config = Join-Path $fixture 'config'
@"
[server]
hosts = 127.0.0.1:5232
[auth]
type = htpasswd
htpasswd_filename = $($users.Replace('\','/'))
htpasswd_encryption = plain
[rights]
type = owner_only
[storage]
filesystem_folder = $($fixture.Replace('\','/'))/storage
[logging]
level = warning
"@ | Set-Content -LiteralPath $config
$start = @{ FilePath = $Python; ArgumentList = @('-m', 'radicale', '--config', ('"' + $config + '"')); PassThru = $true; RedirectStandardError = (Join-Path $fixture 'server.log') }
if ($IsWindows -or $PSVersionTable.PSEdition -eq 'Desktop') { $start.WindowStyle = 'Hidden' }
$server = Start-Process @start
$previousPassword = $env:WARAKA_DAV_PASSWORD
Push-Location $root
try {
    $env:WARAKA_DAV_USER = 'spike-user'; $env:WARAKA_DAV_PASSWORD = $fixturePassword
    $env:WARAKA_DAV_CALENDAR_HOME = 'http://127.0.0.1:5232/spike-user/'
    $env:WARAKA_DAV_CONTACT_HOME = $env:WARAKA_DAV_CALENDAR_HOME
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    dotnet run --project spikes/App.DavSpike -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Radicale interoperability spike failed.' }
} catch {
    Get-Content -LiteralPath (Join-Path $fixture 'server.log') -Tail 60 -ErrorAction SilentlyContinue | Write-Host
    throw
} finally {
    Stop-Process -Id $server.Id -ErrorAction SilentlyContinue
    $env:WARAKA_DAV_PASSWORD = $previousPassword; $fixturePassword = $null
    Remove-Item -LiteralPath $users -ErrorAction SilentlyContinue
    Pop-Location
}
