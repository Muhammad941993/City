<#
.SYNOPSIS
  Tests, builds and deploys the Cloudflare Worker (the pages), then runs the smoke test against it (decisions 043, 045).

.EXAMPLE
  .\deploy\deploy-frontend.ps1             # deploy, then smoke-test
  .\deploy\deploy-frontend.ps1 -SetKey     # deploy, then store Frontend__Secret as the Worker secret (first time / key change)
  .\deploy\deploy-frontend.ps1 -DryRun     # tests + build + Cloudflare's checks, upload nothing, no login needed

.NOTES
  Reads .env.smarter (project root): DEPLOY_API_URL, DEPLOY_DOMAIN, DEPLOY_WORKERS_DEV_URL, DEPLOY_LIVE, and
  Frontend__Secret for -SetKey. Cloudflare sign-in: CLOUDFLARE_API_TOKEN + CLOUDFLARE_ACCOUNT_ID in that file, or
  `npx wrangler login` once inside the frontend folder.
  DEPLOY_LIVE=false: the Worker answers only on its workers.dev address. true: it also takes over DEPLOY_DOMAIN
  through a Worker route (the switch, docs/SWITCHOVER.md step 6). Rollback: delete the route in the Cloudflare
  dashboard (Workers -> cityguide-frontend -> Settings -> Domains & Routes) and set DEPLOY_LIVE=false.
#>
[CmdletBinding()]
param(
    [switch]$SetKey,
    [switch]$SkipTests,
    [switch]$SkipSmoke,
    [switch]$DryRun
)

. (Join-Path $PSScriptRoot 'common.ps1')

$values = Read-SmarterEnv
$apiUrl = Get-ApiUrl $values
$live = Test-True $values['DEPLOY_LIVE']
# Only needed for the switch to your own domain; empty while there is none.
$domain = if ($live) { Get-Required $values 'DEPLOY_DOMAIN' } else { $values['DEPLOY_DOMAIN'] }
$frontend = Join-Path $RepoRoot 'frontend'

# The Cloudflare token, if given, is passed to wrangler for this run only.
$saved = @{}
foreach ($name in 'CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ACCOUNT_ID') {
    if ($values[$name]) { $saved[$name] = [Environment]::GetEnvironmentVariable($name); [Environment]::SetEnvironmentVariable($name, $values[$name]) }
}

Push-Location $frontend
try {
    if (-not (Test-Path 'node_modules')) {
        Write-Step 'Installing packages (npm ci)'
        Invoke-Checked 'npm ci' { npm ci --no-fund --no-audit }
    }

    if (-not $SkipTests) {
        Write-Step 'Type check and frontend tests'
        Invoke-Checked 'type check' { npm run typecheck --silent }
        Invoke-Checked 'npm test' { npm test --silent }
        Write-Ok 'all checks passed'
    }

    Write-Step 'Building'
    Invoke-Checked 'build' { npm run build --silent }
    Write-Ok 'build ready'

    $wranglerArgs = @('wrangler', 'deploy', '--var', "API_URL:$apiUrl")
    if ($live) {
        $wranglerArgs += @('--routes', "$domain/*")
        Write-Host "LIVE: the Worker will answer $domain" -ForegroundColor Yellow
    }
    if ($DryRun) { $wranglerArgs += '--dry-run' }

    Write-Step "Deploying the Worker$(if ($DryRun) { ' (dry run: nothing is uploaded)' })"
    Invoke-Checked 'wrangler deploy' { npx @wranglerArgs }
    if ($DryRun) { Write-Host "`nDry run finished: nothing was uploaded."; return }
    Write-Ok 'Worker deployed'

    if ($SetKey) {
        Write-Step 'Storing Frontend__Secret as the Worker secret FRONTEND_KEY'
        $key = Get-Required $values 'Frontend__Secret'
        if ($key -notmatch '^[0-9a-f]{64}$') { throw 'Frontend__Secret should be 64 hex characters (see the line above it in .env.smarter).' }
        # Windows PowerShell may put an invisible byte-order mark in front of piped text, which corrupts the key (it
        # happened on the first deploy): send it as plain UTF-8 without one.
        $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
        Invoke-Checked 'wrangler secret put' { $key | npx wrangler secret put FRONTEND_KEY }   # piped in: never shown
        Write-Ok 'key stored (takes effect within a few seconds)'
        Start-Sleep -Seconds 5
    }

    if (-not $SkipSmoke) {
        $site = if ($live) { "https://$domain" } else { $values['DEPLOY_WORKERS_DEV_URL'] }
        if (-not $site) {
            Write-Host "`nPut the workers.dev address wrangler printed above into DEPLOY_WORKERS_DEV_URL in .env.smarter to run the smoke test." -ForegroundColor Yellow
            return
        }
        Write-Step "Smoke test: $site"
        $smokeArgs = @('scripts/smoke.mjs', $site, $apiUrl)
        if ($live -and (Test-True $values['Frontend__ApiOnly'])) { $smokeArgs += '--api-only' }
        Invoke-Checked 'smoke test' { node @smokeArgs }
    }
} finally {
    Pop-Location
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
