<#
.SYNOPSIS
  Tests, publishes and uploads the .NET API to SmarterASP.NET with Web Deploy, then checks /healthz (decisions 043, 045).

.EXAMPLE
  .\deploy\deploy-api.ps1                 # full deploy
  .\deploy\deploy-api.ps1 -WhatIf         # connect and list what WOULD change, upload nothing
  .\deploy\deploy-api.ps1 -PublishOnly    # tests + build only, no server and no .env.smarter needed
  .\deploy\deploy-api.ps1 -Diagnose       # the app won't start: turn on its startup log, then download and show it

.NOTES
  Everything comes from .env.smarter in the project root (copy deploy\env.smarter.example):
  - the API's settings (names with "__"), written into the uploaded web.config on every deploy, so nothing is
    uploaded by hand and a deploy can never lose them;
  - DEPLOY_PUBLISH_SETTINGS (the .PublishSettings file from the panel) and DEPLOY_WEBDEPLOY_PASSWORD.
  Never deleted on the server: App_Data (photos and keys) and logs. The publish folder, whose web.config holds the
  secrets, is removed from this PC at the end.
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$PublishOnly,
    [switch]$WhatIf,
    [switch]$Diagnose
)

. (Join-Path $PSScriptRoot 'common.ps1')

$publishDir = Join-Path $RepoRoot 'publish'
$project = Join-Path $RepoRoot 'src\CityGuide.Web'

# Reads the Web Deploy profile from the .PublishSettings file SmarterASP.NET gives. It leaves the password out
# (userPWD=""), so that comes from DEPLOY_WEBDEPLOY_PASSWORD.
function Read-PublishSettings([string]$file, [string]$password) {
    if (-not (Test-Path $file)) { throw "DEPLOY_PUBLISH_SETTINGS points to a file that does not exist: $file" }
    [xml]$xml = Get-Content $file -Raw
    $p = $xml.publishData.publishProfile | Where-Object { $_.publishMethod -eq 'MSDeploy' } | Select-Object -First 1
    if (-not $p) { throw 'The .PublishSettings file has no Web Deploy (MSDeploy) profile. Download it again from the panel.' }
    $pw = if ($p.userPWD) { $p.userPWD } else { $password }
    if (-not $pw) { throw 'No Web Deploy password: the .PublishSettings file has none, so set DEPLOY_WEBDEPLOY_PASSWORD in .env.smarter.' }
    $server = ($p.publishUrl -replace '^https?://', '') -replace '/.*$', ''
    if ($server -notmatch ':') { $server = "${server}:8172" }
    $settings = @{
        Site     = $p.msdeploySite
        User     = $p.userName
        Password = $pw
        Address  = "https://$server/msdeploy.axd?site=$([uri]::EscapeDataString($p.msdeploySite))"
    }
    foreach ($k in 'Site', 'User', 'Password') {
        if ($settings[$k] -match '"') { throw "The Web Deploy $k contains a double quote (""), which msdeploy cannot take. Change it in the panel." }
    }
    return $settings
}

# Writes the settings into web.config as environment variables of the app (IIS hands them to the API at start).
function Set-WebConfigEnvironment([string]$path, $variables) {
    $doc = New-Object System.Xml.XmlDocument
    $doc.PreserveWhitespace = $true
    $doc.Load($path)
    $core = $doc.SelectSingleNode('//aspNetCore')
    if (-not $core) { throw 'publish\web.config has no <aspNetCore> element.' }
    $list = $core.SelectSingleNode('environmentVariables')
    if (-not $list) { $list = $core.AppendChild($doc.CreateElement('environmentVariables')) }
    foreach ($name in $variables.Keys) {
        $old = $list.SelectSingleNode("environmentVariable[@name='$name']")
        if ($old) { [void]$list.RemoveChild($old) }
        $e = $doc.CreateElement('environmentVariable')
        $e.SetAttribute('name', $name)
        $e.SetAttribute('value', [string]$variables[$name])   # the XML writer escapes & < > " itself
        [void]$list.AppendChild($e)
    }
    $doc.Save($path)
}

# Downloads the server's logs folder with Web Deploy (read-only on the server) and shows the newest file's end.
function Show-ServerLogs($publish, [string]$msdeploy) {
    $local = Join-Path $env:TEMP 'cityguide-server-logs'
    if (Test-Path $local) { Remove-Item $local -Recurse -Force }
    $source = "-source:contentPath=""$($publish.Site)/logs"",computerName=""$($publish.Address)"",userName=""$($publish.User)"",password=""$($publish.Password)"",authType=""Basic"""
    $q = Start-Process -FilePath $msdeploy -ArgumentList "-verb:sync $source -dest:contentPath=""$local""" -NoNewWindow -Wait -PassThru
    $newest = Get-ChildItem $local -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($q.ExitCode -ne 0 -or -not $newest) {
        Write-Host 'No log on the server. Either the app could not even write its log (give the site WRITE permission in the panel: File Manager -> permissions), or IIS stopped it before .NET started (check the site''s .NET version in the panel).' -ForegroundColor Yellow
        return
    }
    Write-Host "`n----- $($newest.Name) (last 60 lines) -----" -ForegroundColor Yellow
    Get-Content $newest.FullName -Tail 60
    Write-Host '----- end of log -----' -ForegroundColor Yellow
}

if (-not $PublishOnly) {
    $envValues = Read-SmarterEnv
    $apiUrl = Get-ApiUrl $envValues
    $api = Get-ApiSettings $envValues
    [void](Get-Required $envValues 'ConnectionStrings__Default')
    # Empty until there is a public address (no domain yet: the Worker's workers.dev address after its first deploy).
    if (-not $api['Site__BaseUrl']) { Write-Host 'Note: Site__BaseUrl is empty. Set it to the pages'' address (workers.dev now, your domain later) and deploy the API again, so links in the sitemap and search results are right.' -ForegroundColor Yellow }
    elseif ($api['Site__BaseUrl'] -match 'example\.com') { throw '.env.smarter: Site__BaseUrl still has the example value. Empty it or set the real address.' }
    if (-not $api['Frontend__Secret']) { Write-Host 'Warning: Frontend__Secret is empty, so the API answers 404 to the Worker.' -ForegroundColor Yellow }
    if ($api['Admin__Password']) { Write-Host 'Note: Admin__Password is set. After your first login, empty it and deploy again.' -ForegroundColor Yellow }
    $publish = Read-PublishSettings (Get-Required $envValues 'DEPLOY_PUBLISH_SETTINGS') $envValues['DEPLOY_WEBDEPLOY_PASSWORD']
    $selfContained = Test-True $envValues['DEPLOY_SELF_CONTAINED']
    $msdeploy = Join-Path ${env:ProgramFiles} 'IIS\Microsoft Web Deploy V3\msdeploy.exe'
    if (-not (Test-Path $msdeploy)) { throw "Web Deploy is not installed ($msdeploy). Install 'Web Deploy' from Microsoft, then run again." }
}

Push-Location $RepoRoot
try {
    if (-not $SkipTests) {
        Write-Step 'Running the .NET tests'
        Invoke-Checked 'dotnet test' { dotnet test --nologo -v quiet }
        Write-Ok 'all tests passed'
    }

    Write-Step 'Publishing (Release)'
    if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }   # no stale files from an older build
    if ($selfContained) {
        Invoke-Checked 'dotnet publish' { dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir --nologo -v quiet }
    } else {
        Invoke-Checked 'dotnet publish' { dotnet publish $project -c Release -o $publishDir --nologo -v quiet }
    }
    # Settings come only from .env.smarter (via web.config); no other settings file may ride along.
    Get-ChildItem $publishDir -Filter 'appsettings.*.json' | Where-Object { $_.Name -ne 'appsettings.json' } | Remove-Item -Force
    # The image library ships native files for every system; the server is Windows, so the Linux/Mac ones only slow the upload.
    $runtimes = Join-Path $publishDir 'runtimes'
    if (Test-Path $runtimes) {
        Get-ChildItem $runtimes -Directory | Where-Object { $_.Name -notlike 'win*' } | Remove-Item -Recurse -Force
    }
    $webConfig = Join-Path $publishDir 'web.config'
    if (-not (Test-Path $webConfig)) { throw 'publish\web.config is missing; IIS cannot start the app without it.' }
    $files = (Get-ChildItem $publishDir -Recurse -File).Count
    Write-Ok "publish folder ready ($files files$(if ($selfContained) { ', self-contained' }))"

    if ($PublishOnly) { Write-Host "`nPublish only: nothing was uploaded."; return }

    Set-WebConfigEnvironment $webConfig $api
    Write-Ok "web.config: $($api.Count) settings from .env.smarter (values not shown)"
    if ($Diagnose) {
        # IIS then writes everything the app prints at startup (including the crash) to logs\stdout_*.log.
        [xml]$wc = Get-Content $webConfig -Raw
        $wc.SelectSingleNode('//aspNetCore').SetAttribute('stdoutLogEnabled', 'true')
        $wc.Save($webConfig)
        Write-Host 'Diagnose: startup log turned on for this deploy (the next normal deploy turns it off again).' -ForegroundColor Yellow
    }

    Write-Step "Uploading to SmarterASP.NET site '$($publish.Site)'$(if ($WhatIf) { ' (WhatIf: nothing changes)' })"
    $arguments = @(
        '-verb:sync'
        "-source:contentPath=""$publishDir"""
        "-dest:contentPath=""$($publish.Site)"",computerName=""$($publish.Address)"",userName=""$($publish.User)"",password=""$($publish.Password)"",authType=""Basic"""
        '-enableRule:AppOffline'                                   # app_offline.htm during the copy: no locked files
        '-enableRule:DoNotDeleteRule'                              # never delete server files missing from the build
        '-skip:objectName=dirPath,absolutePath="\\App_Data($|\\)"' # photos and login keys
        '-skip:objectName=dirPath,absolutePath="\\logs($|\\)"'
        '-retryAttempts:5'
        '-retryInterval:5000'                                      # a stopping site can hold its files for a few seconds
    )
    if ($WhatIf) { $arguments += '-whatif' }

    # Start-Process passes the line as it is (no PowerShell or cmd quoting rules in between); the password is not echoed.
    $p = Start-Process -FilePath $msdeploy -ArgumentList ($arguments -join ' ') -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Web Deploy failed (exit code $($p.ExitCode)). Download the .PublishSettings file again and check DEPLOY_WEBDEPLOY_PASSWORD." }
    Write-Ok 'upload finished'

    if ($WhatIf) { Write-Host "`nWhatIf: the list above is what a real run would change."; return }

    Write-Step "Waiting for $apiUrl/healthz"
    if (Wait-ForOk "$apiUrl/healthz" 'ok' $(if ($Diagnose) { 90 } else { 180 })) {
        Write-Ok 'the API is up and reaches the database'
        if ($Diagnose) { Show-ServerLogs $publish $msdeploy }
    } else {
        if ($Diagnose) { Show-ServerLogs $publish $msdeploy } else { Write-Host 'Run again with -Diagnose to see the app''s startup error.' -ForegroundColor Yellow }
        throw "/healthz did not say 'ok'. 'unavailable' = the database cannot be reached (check ConnectionStrings__Default). No answer = the app did not start: look in logs\ in the SmarterASP.NET File Manager, or turn on stdoutLogEnabled in the server's web.config (docs/SWITCHOVER.md, step 3)."
    }
} finally {
    Pop-Location
    # web.config in the publish folder now holds the secrets: it never stays on this PC.
    if (-not $PublishOnly -and (Test-Path $publishDir)) { Remove-Item $publishDir -Recurse -Force }
}
