<#
.SYNOPSIS
  Tests, builds and deploys the pages (static files) to Cloudflare Pages, then runs the smoke test against them.

.EXAMPLE
  .\deploy\deploy-frontend.ps1             # test, build, upload, then smoke-test
  .\deploy\deploy-frontend.ps1 -DryRun     # tests + build only; uploads nothing, no Cloudflare login needed

.NOTES
  The pages are plain files: the visitor's browser calls the API itself (decision: browser-only frontend).
  Reads .env.smarter (project root): DEPLOY_API_URL (baked into the build), DEPLOY_PAGES_PROJECT, and for a custom
  domain DEPLOY_DOMAIN + DEPLOY_LIVE. Cloudflare sign-in: CLOUDFLARE_API_TOKEN + CLOUDFLARE_ACCOUNT_ID in that file,
  or `npx wrangler login` once inside the frontend folder.
  First time only, create the Pages project (a "classic" Pages project, production branch main):
    cd frontend; npx wrangler pages project create cityguide-web --production-branch main
  The API must list the pages address in Cors__AllowedOrigins__0 (deploy-api.ps1 sends it), or the browser blocks every call.
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipSmoke,
    [switch]$DryRun
)

. (Join-Path $PSScriptRoot 'common.ps1')

$values = Read-SmarterEnv
$apiUrl = Get-ApiUrl $values
$project = Get-Required $values 'DEPLOY_PAGES_PROJECT'
$live = Test-True $values['DEPLOY_LIVE']
$domain = if ($live) { Get-Required $values 'DEPLOY_DOMAIN' } else { $values['DEPLOY_DOMAIN'] }
$frontend = Join-Path $RepoRoot 'frontend'

# The Cloudflare token, if given, is passed to wrangler for this run only.
$saved = @{}
foreach ($name in 'CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ACCOUNT_ID') {
    if ($values[$name]) { $saved[$name] = [Environment]::GetEnvironmentVariable($name); [Environment]::SetEnvironmentVariable($name, $values[$name]) }
}
$savedApi = [Environment]::GetEnvironmentVariable('VITE_API_BASE_URL')
$savedPhotos = [Environment]::GetEnvironmentVariable('PHOTOS_URL')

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

    Write-Step "Building (the API address $apiUrl is baked into the files)"
    [Environment]::SetEnvironmentVariable('VITE_API_BASE_URL', $apiUrl)
    # Photos in R2 load from the bucket's public address: the page's CSP must allow it (scripts/build-static.mjs).
    if ((($values['Images__Storage'] -as [string]).Trim().ToLowerInvariant() -eq 'r2') -and $values['R2__PublicBaseUrl']) {
        [Environment]::SetEnvironmentVariable('PHOTOS_URL', $values['R2__PublicBaseUrl'].TrimEnd('/'))
    }
    Invoke-Checked 'build' { npm run build --silent }
    Write-Ok 'build ready: frontend\build\client'

    if ($DryRun) { Write-Host "`nDry run finished: nothing was uploaded."; return }

    Write-Step "Uploading to Cloudflare Pages (project $project)"
    Invoke-Checked 'wrangler pages deploy' { npx wrangler pages deploy build/client --project-name $project --branch main --commit-dirty=true }
    Write-Ok 'pages deployed'

    if (-not $SkipSmoke) {
        $site = if ($live) { "https://$domain" } else { "https://$project.pages.dev" }
        Write-Step "Smoke test: $site"
        $smokeArgs = @('scripts/smoke.mjs', $site, $apiUrl)
        if ($live -and (Test-True $values['Frontend__ApiOnly'])) { $smokeArgs += '--api-only' }
        Invoke-Checked 'smoke test' { node @smokeArgs }
    }
} finally {
    Pop-Location
    [Environment]::SetEnvironmentVariable('VITE_API_BASE_URL', $savedApi)
    [Environment]::SetEnvironmentVariable('PHOTOS_URL', $savedPhotos)
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
