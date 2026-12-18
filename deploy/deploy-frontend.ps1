<#
.SYNOPSIS
  Tests, builds and deploys the Cloudflare Worker (the pages), then runs the smoke test against it (decision 043).

.EXAMPLE
  .\deploy\deploy-frontend.ps1             # deploy, then smoke-test
  .\deploy\deploy-frontend.ps1 -SetKey     # deploy, then store the frontend key as the Worker secret (first time / key change)
  .\deploy\deploy-frontend.ps1 -DryRun     # tests + build + Cloudflare's checks, upload nothing, no login needed

.NOTES
  Needs deploy\deploy.settings.json and, once, `npx wrangler login` (run inside the frontend folder).
  "Live": false in the settings = the Worker answers only on its workers.dev address. "Live": true = it also takes over
  Domain through a Worker route (the switch, docs/SWITCHOVER.md step 6). Rollback: delete the route in the Cloudflare
  dashboard (Workers -> cityguide-frontend -> Settings -> Domains & Routes) and set "Live" back to false.
#>
[CmdletBinding()]
param(
    [switch]$SetKey,
    [switch]$SkipTests,
    [switch]$SkipSmoke,
    [switch]$DryRun
)

. (Join-Path $PSScriptRoot 'common.ps1')

$settings = Read-DeploySettings
$frontend = Join-Path $RepoRoot 'frontend'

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

    $wranglerArgs = @('wrangler', 'deploy', '--var', "API_URL:$($settings.ApiUrl)")
    if ($settings.Live) {
        $wranglerArgs += @('--routes', "$($settings.Domain)/*")
        Write-Host "LIVE: the Worker will answer $($settings.Domain)" -ForegroundColor Yellow
    }
    if ($DryRun) { $wranglerArgs += '--dry-run' }

    Write-Step "Deploying the Worker$(if ($DryRun) { ' (dry run: nothing is uploaded)' })"
    Invoke-Checked 'wrangler deploy' { npx @wranglerArgs }
    if ($DryRun) { Write-Host "`nDry run finished: nothing was uploaded."; return }
    Write-Ok 'Worker deployed'

    if ($SetKey) {
        Write-Step 'Storing the frontend key as the Worker secret FRONTEND_KEY'
        Write-Host 'Paste the SAME key as Frontend:Secret in the server''s appsettings.Production.json, then press Enter.'
        Invoke-Checked 'wrangler secret put' { npx wrangler secret put FRONTEND_KEY }
        Write-Ok 'key stored (takes effect within a few seconds)'
        Start-Sleep -Seconds 5
    }

    if (-not $SkipSmoke) {
        $site = if ($settings.Live) { "https://$($settings.Domain)" } else { $settings.WorkersDevUrl }
        if (-not $site -or $site -match 'YOURNAME') {
            Write-Host "`nSet WorkersDevUrl in deploy\deploy.settings.json (wrangler printed it above) to run the smoke test." -ForegroundColor Yellow
            return
        }
        Write-Step "Smoke test: $site"
        Invoke-Checked 'smoke test' { node scripts/smoke.mjs $site $settings.ApiUrl }
    }
} finally {
    Pop-Location
}
