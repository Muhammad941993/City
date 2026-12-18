<#
.SYNOPSIS
  Copies the whole database from SmarterASP.NET to a file on this PC (decisions 044, 045).

.EXAMPLE
  .\deploy\backup-database.ps1            # writes backups\cityguide-YYYYMMDD-HHmm.dump

.NOTES
  Reads the database login from ConnectionStrings__Default in .env.smarter. Needs the PostgreSQL command-line tools on
  this PC (pg_dump), with a version equal to or newer than the server's, and remote access on for the database.
  Run it at least once a week, and always before a deploy that changes the database. Keep copies somewhere other than
  this PC too (cloud drive, USB disk).

  Restore (into an EMPTY database, for example a new one made in the control panel):
    pg_restore --no-owner --no-privileges -h HOST -p 5432 -U USER -d DATABASE backups\cityguide-....dump
#>
[CmdletBinding()]
param()

. (Join-Path $PSScriptRoot 'common.ps1')

$values = Read-SmarterEnv
$cs = New-Object System.Data.Common.DbConnectionStringBuilder
# PowerShell treats this object as a dictionary, so `.ConnectionString = ` would only add a key: call the setter.
$cs.set_ConnectionString((Get-Required $values 'ConnectionStrings__Default'))
function Get-Part([string[]]$names) {
    foreach ($n in $names) { if ($cs.ContainsKey($n) -and $cs[$n]) { return [string]$cs[$n] } }
    return $null
}
$db = @{
    Host     = Get-Part 'Host', 'Server'
    Port     = Get-Part 'Port'
    Name     = Get-Part 'Database'
    User     = Get-Part 'Username', 'User Id', 'User'
    Password = Get-Part 'Password'
}
if (-not $db.Port) { $db.Port = '5432' }
foreach ($k in 'Host', 'Name', 'User', 'Password') {
    if (-not $db[$k]) { throw "ConnectionStrings__Default in .env.smarter has no $k." }
}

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

Write-Step "Backing up '$($db.Name)' from $($db.Host)"
$env:PGPASSWORD = $db.Password   # for pg_dump only; removed again below
try {
    # -Fc: compressed custom format (pg_restore can restore all or part of it). No owner/permissions: restores anywhere.
    Invoke-Checked 'pg_dump' { & $pgDump -h $db.Host -p $db.Port -U $db.User -d $db.Name -Fc --no-owner --no-privileges -f $file }
} finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

$size = [math]::Round((Get-Item $file).Length / 1KB)
if ($size -lt 1) { throw "The backup file is empty: $file" }
Write-Ok "saved $file ($size KB)"
Write-Host 'Copy it somewhere other than this PC too (cloud drive, USB disk).'
