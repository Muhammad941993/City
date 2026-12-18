<#
.SYNOPSIS
  Copies the whole database from SmarterASP.NET to a file on this PC (decision 044).

.EXAMPLE
  .\deploy\backup-database.ps1            # writes backups\cityguide-YYYYMMDD-HHmm.dump

.NOTES
  Needs the PostgreSQL command-line tools on this PC (pg_dump), version equal to or newer than the server's, and
  the "Database" block in deploy\deploy.settings.json. The database password is asked for each time, or read from
  the environment variable CITYGUIDE_DB_PASSWORD; it is never written to disk.
  Run it at least once a week, and always before a deploy that changes the database. Keep copies somewhere other than
  this PC too (cloud drive, USB disk).

  Restore (into an EMPTY database, for example a new one made in the control panel):
    pg_restore --no-owner --no-privileges -h HOST -p 5432 -U USER -d DATABASE backups\cityguide-....dump
#>
[CmdletBinding()]
param()

. (Join-Path $PSScriptRoot 'common.ps1')

$settings = Read-DeploySettings
$db = $settings.Database
foreach ($key in 'Host', 'Name', 'User') {
    if (-not $db.$key -or $db.$key -match '^YOUR|FROM_PANEL') { throw "Set Database.$key in deploy\deploy.settings.json." }
}
$port = if ($db.Port) { $db.Port } else { 5432 }

# pg_dump from PATH, or from a standard PostgreSQL install (newest version first).
$pgDump = (Get-Command pg_dump -ErrorAction SilentlyContinue).Source
if (-not $pgDump) {
    $pgDump = Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\pg_dump.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Directory.Parent.Name -replace '\D', '') } -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $pgDump) { throw 'pg_dump was not found. Install the PostgreSQL command-line tools (docs/SWITCHOVER.md, "Backups"), then run again.' }

$folder = Join-Path $RepoRoot 'backups'
New-Item -ItemType Directory -Force $folder | Out-Null
$file = Join-Path $folder ("cityguide-{0}.dump" -f (Get-Date -Format 'yyyyMMdd-HHmm'))

$password = $env:CITYGUIDE_DB_PASSWORD
if (-not $password) {
    $secure = Read-Host "Database password for $($db.User)" -AsSecureString
    $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}

Write-Step "Backing up '$($db.Name)' from $($db.Host)"
$env:PGPASSWORD = $password   # for pg_dump only; removed again below
try {
    # -Fc: compressed custom format (pg_restore can restore all or part of it). No owner/permissions: restores anywhere.
    Invoke-Checked 'pg_dump' { & $pgDump -h $db.Host -p $port -U $db.User -d $db.Name -Fc --no-owner --no-privileges -f $file }
} finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    $password = $null
}

$size = [math]::Round((Get-Item $file).Length / 1KB)
if ($size -lt 1) { throw "The backup file is empty: $file" }
Write-Ok "saved $file ($size KB)"
Write-Host 'Copy it somewhere other than this PC too (cloud drive, USB disk).'
