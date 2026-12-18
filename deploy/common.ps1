# Shared helpers for deploy-api.ps1 and deploy-frontend.ps1 (decision 043). Dot-sourced, not run on its own.

$ErrorActionPreference = 'Stop'
$script:RepoRoot = Split-Path -Parent $PSScriptRoot

function Read-DeploySettings {
    $path = Join-Path $PSScriptRoot 'deploy.settings.json'
    if (-not (Test-Path $path)) {
        throw "Missing $path. Copy deploy\deploy.settings.example.json to deploy\deploy.settings.json and fill it in."
    }
    $s = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($key in 'Domain', 'ApiUrl') {
        if (-not $s.$key -or $s.$key -match 'example\.com') { throw "Set '$key' in deploy\deploy.settings.json (it still has the example value)." }
    }
    $s.ApiUrl = $s.ApiUrl.TrimEnd('/')
    if ($s.ApiUrl -notmatch '^https://') { throw "ApiUrl must start with https://" }
    return $s
}

function Write-Step([string]$text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "OK  $text" -ForegroundColor Green }

# Runs a program and stops the script when it fails (PowerShell does not do that by itself for .exe files).
function Invoke-Checked([string]$what, [scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE). Nothing after this step was done." }
}

# GET url until it answers 200 with the expected text, for up to $seconds (a freshly uploaded app needs a moment to start).
function Wait-ForOk([string]$url, [string]$expected, [int]$seconds = 90) {
    $deadline = (Get-Date).AddSeconds($seconds)
    $last = ''
    while ((Get-Date) -lt $deadline) {
        try {
            $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 15 -UserAgent 'cityguide-deploy-check'
            if ($r.StatusCode -eq 200 -and $r.Content.Trim() -eq $expected) { return $true }
            $last = "$($r.StatusCode) $($r.Content.Trim())"
        } catch {
            $last = $_.Exception.Message
        }
        Start-Sleep -Seconds 5
    }
    Write-Host "Last answer from ${url}: $last" -ForegroundColor Yellow
    return $false
}
