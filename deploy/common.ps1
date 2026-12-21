# Shared helpers for the deploy scripts (decisions 043, 045). Dot-sourced, not run on its own.

$ErrorActionPreference = 'Stop'
$script:RepoRoot = Split-Path -Parent $PSScriptRoot

# Reads .env.smarter from the project root: KEY=value per line, # for comments, optional quotes around the value.
# Only the first "=" splits, so connection strings (full of "=") stay whole.
function Read-SmarterEnv {
    $path = Join-Path $RepoRoot '.env.smarter'
    if (-not (Test-Path $path)) {
        throw "Missing .env.smarter in the project root. Copy deploy\env.smarter.example to .env.smarter and fill it in (docs/SWITCHOVER.md)."
    }
    $values = [ordered]@{}
    $n = 0
    foreach ($raw in [IO.File]::ReadAllLines($path, [Text.Encoding]::UTF8)) {
        $n++
        $line = $raw.Trim()
        if (-not $line -or $line.StartsWith('#')) { continue }
        $at = $line.IndexOf('=')
        if ($at -lt 1) { throw ".env.smarter line ${n} is not KEY=value." }
        $value = $line.Substring($at + 1).Trim()
        if ($value.Length -ge 2 -and ($value[0] -eq '"' -or $value[0] -eq "'") -and $value[-1] -eq $value[0]) {
            $value = $value.Substring(1, $value.Length - 2)
        }
        $values[$line.Substring(0, $at).Trim()] = $value
    }
    return $values
}

# A value that must be filled in (not empty, not still the example).
function Get-Required($values, [string]$name) {
    $v = $values[$name]
    if (-not $v -or $v -match 'example\.com|CHANGE_ME|YOURDB|PGSQL_HOST|\\YOU\\') { throw ".env.smarter: set $name (it is empty or still the example value)." }
    return $v
}

# The API's own settings: names with "__" (ConnectionStrings__Default, Cors__AllowedOrigins__0...). DEPLOY_* and CLOUDFLARE_*
# are for the scripts only and never reach the server.
function Get-ApiSettings($values) {
    $api = [ordered]@{}
    foreach ($k in $values.Keys) {
        if ($k.Contains('__') -and $k -notmatch '^(DEPLOY|CLOUDFLARE)_') { $api[$k] = $values[$k] }
    }
    return $api
}

# The public https address of the API, like https://api.example.com or https://xxx.itempurl.com (no port, no path).
function Get-ApiUrl($values) {
    $url = (Get-Required $values 'DEPLOY_API_URL').TrimEnd('/')
    if ($url -notmatch '^https://[^/:?]+$' -or $url -match 'msdeploy|:8172') {
        throw "DEPLOY_API_URL must be the API's public address, like https://api.example.com (no port, no path). It is: $url"
    }
    return $url
}

function Test-True($value) { return "$value".Trim().ToLowerInvariant() -in @('true', '1', 'yes') }

function Write-Step([string]$text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "OK  $text" -ForegroundColor Green }

# Runs a program and stops the script when it fails (PowerShell does not do that by itself for .exe files).
# Only the exit code decides: many tools (wrangler, npm) print harmless warnings on stderr, and in Windows PowerShell 5.1
# that would count as an error under $ErrorActionPreference = 'Stop' and stop the script right there. So stderr lines are
# turned into plain text and the preference is relaxed while the program runs.
function Invoke-Checked([string]$what, [scriptblock]$command) {
    $global:LASTEXITCODE = 0
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $command 2>&1 | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.ToString() } else { $_ } } | Out-Host
    } finally {
        $ErrorActionPreference = $previous
    }
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE). Nothing after this step was done." }
}

# GET url until it answers 200 with the expected text, for up to $seconds (a freshly uploaded app needs a moment to start).
function Wait-ForOk([string]$url, [string]$expected, [int]$seconds = 90) {
    $deadline = (Get-Date).AddSeconds($seconds)
    $last = ''
    while ((Get-Date) -lt $deadline) {
        try {
            $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 30 -UserAgent 'cityguide-deploy-check'
            if ($r.StatusCode -eq 200 -and $r.Content.Trim() -eq $expected) { return $true }
            $last = "$($r.StatusCode) $($r.Content.Trim())"
        } catch {
            $last = $_.Exception.Message
        }
        Write-Host '.' -NoNewline
        Start-Sleep -Seconds 10
    }
    Write-Host "`nLast answer from ${url}: $last" -ForegroundColor Yellow
    return $false
}
