<#
.SYNOPSIS
    Respaldo diario automatizado de PostgreSQL (riqsiy_sunat) con retencion de 14 dias.
    Programar en Windows Task Scheduler cada dia a las 02:00 AM.
#>
param(
    [string]$BackupDir = "C:\Apps\riqsiy-sunat\backups",
    [string]$PgDumpPath = "pg_dump",
    [string]$PgHost = "127.0.0.1",
    [int]$PgPort = 5434,
    [string]$PgUser = "riqsiy_sunat_user",
    [string]$PgDatabase = "riqsiy_sunat",
    [int]$RetentionDays = 14
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Path $BackupDir -Force | Out-Null

$stamp = Get-Date -Format "yyyyMMdd_HHmmss"
$outFile = Join-Path $BackupDir "riqsiy_sunat_$stamp.dump"

& $PgDumpPath -h $PgHost -p $PgPort -U $PgUser -d $PgDatabase -Fc -f $outFile
if ($LASTEXITCODE -ne 0) {
    throw "pg_dump fallo con codigo $LASTEXITCODE"
}

Get-ChildItem -Path $BackupDir -Filter "riqsiy_sunat_*.dump" |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$RetentionDays) } |
    Remove-Item -Force

Write-Host "Backup completado: $outFile" -ForegroundColor Green
