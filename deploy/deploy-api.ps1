<#
.SYNOPSIS
  Tests, publishes and uploads the .NET API to SmarterASP.NET with Web Deploy, then checks /healthz (decision 043).

.EXAMPLE
  .\deploy\deploy-api.ps1                 # full deploy
  .\deploy\deploy-api.ps1 -WhatIf         # connect and list what WOULD change, upload nothing
  .\deploy\deploy-api.ps1 -PublishOnly    # tests + build the publish folder only, no server needed

.NOTES
  Needs deploy\deploy.settings.json (copy the .example file). The Web Deploy password is asked for each time, or read
  from the environment variable CITYGUIDE_DEPLOY_PASSWORD; it is never written to disk.
  Never uploaded or deleted on the server: appsettings.Production.json (your secrets), App_Data (photos and keys), logs.
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$PublishOnly,
    [switch]$WhatIf
)

. (Join-Path $PSScriptRoot 'common.ps1')

$publishDir = Join-Path $RepoRoot 'publish'
$project = Join-Path $RepoRoot 'src\CityGuide.Web'

if (-not $PublishOnly) {
    $settings = Read-DeploySettings
    $sa = $settings.SmarterAsp
    foreach ($key in 'ServiceUrl', 'SiteName', 'UserName') {
        if (-not $sa.$key -or $sa.$key -match 'YOURUSER|XXXX') { throw "Set SmarterAsp.$key in deploy\deploy.settings.json." }
    }
    $msdeploy = Join-Path ${env:ProgramFiles} 'IIS\Microsoft Web Deploy V3\msdeploy.exe'
    if (-not (Test-Path $msdeploy)) { throw "Web Deploy is not installed ($msdeploy). Install 'Web Deploy 3.6' from Microsoft, then run again." }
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
    $selfContained = (-not $PublishOnly) -and $sa.SelfContained
    if ($selfContained) {
        Invoke-Checked 'dotnet publish' { dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir --nologo -v quiet }
    } else {
        Invoke-Checked 'dotnet publish' { dotnet publish $project -c Release -o $publishDir --nologo -v quiet }
    }
    # Secrets live only on the server. If a copy ever lands in the build, it must not overwrite the server's.
    Get-ChildItem $publishDir -Filter 'appsettings.*.json' | Where-Object { $_.Name -ne 'appsettings.json' } | Remove-Item -Force
    # The image library ships native files for every system; the server is Windows, so the Linux/Mac ones only slow the upload.
    $runtimes = Join-Path $publishDir 'runtimes'
    if (Test-Path $runtimes) {
        Get-ChildItem $runtimes -Directory | Where-Object { $_.Name -notlike 'win*' } | Remove-Item -Recurse -Force
    }
    if (-not (Test-Path (Join-Path $publishDir 'web.config'))) { throw 'publish\web.config is missing; IIS cannot start the app without it.' }
    $files = (Get-ChildItem $publishDir -Recurse -File).Count
    Write-Ok "publish folder ready ($files files$(if ($selfContained) { ', self-contained' }))"

    if ($PublishOnly) { Write-Host "`nPublish only: nothing was uploaded." ; return }

    Write-Step "Uploading to SmarterASP.NET site '$($sa.SiteName)'$(if ($WhatIf) { ' (WhatIf: nothing changes)' })"
    $password = $env:CITYGUIDE_DEPLOY_PASSWORD
    if (-not $password) {
        $secure = Read-Host "Web Deploy password for $($sa.UserName)" -AsSecureString
        $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    }
    if ($password -match '"') { throw 'The password contains a double quote ("), which Web Deploy cannot take on its command line. Change it in the control panel.' }

    $destination = "contentPath=""$($sa.SiteName)"",computerName=""$($sa.ServiceUrl)"",userName=""$($sa.UserName)"",password=""$password"",authType=""Basic"""
    $arguments = @(
        '-verb:sync'
        "-source:contentPath=""$publishDir"""
        "-dest:$destination"
        '-enableRule:AppOffline'                                   # app_offline.htm during the copy: no locked files
        '-enableRule:DoNotDeleteRule'                              # never delete server files missing from the build
        '-skip:objectName=filePath,absolutePath="appsettings\.Production\.json$"'
        '-skip:objectName=dirPath,absolutePath="\\App_Data($|\\)"'
        '-skip:objectName=dirPath,absolutePath="\\logs($|\\)"'
        '-retryAttempts:3'
    )
    if ($WhatIf) { $arguments += '-whatif' }

    # Start-Process passes the line as it is (no PowerShell or cmd quoting rules in between).
    $p = Start-Process -FilePath $msdeploy -ArgumentList ($arguments -join ' ') -NoNewWindow -Wait -PassThru
    $password = $null
    if ($p.ExitCode -ne 0) { throw "Web Deploy failed (exit code $($p.ExitCode)). Check ServiceUrl, SiteName, user name and password in the control panel." }
    Write-Ok 'upload finished'

    if ($WhatIf) { Write-Host "`nWhatIf: the list above is what a real run would change." ; return }

    Write-Step "Checking $($settings.ApiUrl)/healthz"
    if (Wait-ForOk "$($settings.ApiUrl)/healthz" 'ok' 120) {
        Write-Ok 'the API is up and reaches the database'
    } else {
        throw "/healthz did not say 'ok'. 'unavailable' = the database cannot be reached (check the connection string in the server's appsettings.Production.json). No answer = the app did not start: turn on stdoutLogEnabled in the server's web.config and read logs\stdout_*.log (docs/SWITCHOVER.md, step 3)."
    }
} finally {
    Pop-Location
}
