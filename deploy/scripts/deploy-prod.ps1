<#
.SYNOPSIS
    Despliegue en 1 comando de RIQSIY SUNAT en Windows Server (Opción A: Servicios Windows + IIS Reverse Proxy).
    Realiza git pull, compila en staging, aplica migraciones EF Core, respalda versión previa, reinicia servicios
    y ejecuta rollback automático si falla el health check.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File C:\Apps\riqsiy-sunat\repo\deploy\scripts\deploy-prod.ps1
#>
param(
    [string]$BaseDir = "C:\Apps\riqsiy-sunat",
    [string]$Branch = "main",
    [string]$PublicUrl = "https://sunat.riqsiy.com",
    [string]$ApiService = "RiqsiySunatApi",
    [string]$WorkerService = "RiqsiySunatWorker",
    [string]$WebService = "RiqsiySunatWeb",
    [switch]$SkipMigrations,
    [switch]$SkipWebBuild
)

$ErrorActionPreference = "Stop"

$repoDir    = Join-Path $BaseDir "repo"
$publishApi = Join-Path $BaseDir "publish\api"
$publishWrk = Join-Path $BaseDir "publish\worker"
$stageApi   = Join-Path $BaseDir "staging\api"
$stageWrk   = Join-Path $BaseDir "staging\worker"
$backupApi  = Join-Path $BaseDir "rollback\api"
$backupWrk  = Join-Path $BaseDir "rollback\worker"
$envFile    = Join-Path $BaseDir "config\prod.env"

function Load-DotEnv([string]$Path) {
    if (-not (Test-Path $Path)) {
        throw "No existe el archivo de configuracion de produccion: $Path"
    }
    Get-Content $Path | ForEach-Object {
        $line = $_.Trim()
        if ($line -and -not $line.StartsWith("#") -and $line.Contains("=")) {
            $idx = $line.IndexOf("=")
            $k = $line.Substring(0, $idx).Trim()
            $v = $line.Substring($idx + 1).Trim()
            [Environment]::SetEnvironmentVariable($k, $v, "Process")
        }
    }
}

Write-Host "`n[1/7] Cargando configuracion de produccion desde $envFile..." -ForegroundColor Cyan
Load-DotEnv $envFile

Write-Host "[2/7] Actualizando repositorio ($Branch)..." -ForegroundColor Cyan
Push-Location $repoDir
try {
    git fetch origin $Branch
    git checkout $Branch
    git pull --ff-only origin $Branch
    $commit = git rev-parse --short HEAD
    Write-Host "      Commit desplegado: $commit" -ForegroundColor Gray

    Write-Host "[3/7] Compilando API y Worker en staging (sin afectar produccion)..." -ForegroundColor Cyan
    if (Test-Path $stageApi) { Remove-Item $stageApi -Recurse -Force }
    if (Test-Path $stageWrk) { Remove-Item $stageWrk -Recurse -Force }

    dotnet publish src/Backend/RiqsiySunat.Api/RiqsiySunat.Api.csproj -c Release -o $stageApi
    dotnet publish src/Backend/RiqsiySunat.Worker/RiqsiySunat.Worker.csproj -c Release -o $stageWrk

    if (-not $SkipWebBuild) {
        Write-Host "[4/7] Compilando Frontend Next.js (NEXT_PUBLIC_API_URL=$PublicUrl)..." -ForegroundColor Cyan
        Push-Location (Join-Path $repoDir "src\Web")
        try {
            $env:NEXT_PUBLIC_API_URL = $PublicUrl
            pnpm install --frozen-lockfile
            pnpm build
        } finally {
            Pop-Location
        }
    }

    if (-not $SkipMigrations) {
        Write-Host "[5/7] Aplicando migraciones EF Core a PostgreSQL..." -ForegroundColor Cyan
        dotnet ef database update `
            --project src/Backend/RiqsiySunat.Infrastructure `
            --startup-project src/Backend/RiqsiySunat.Api `
            --configuration Release
    }
} finally {
    Pop-Location
}

Write-Host "[6/7] Deteniendo servicios e intercambiando binarios..." -ForegroundColor Cyan
foreach ($svc in @($WorkerService, $ApiService, $WebService)) {
    $s = Get-Service -Name $svc -ErrorAction SilentlyContinue
    if ($s -and $s.Status -ne "Stopped") {
        Stop-Service -Name $svc -Force
    }
}
Start-Sleep -Seconds 2

# Guardar rollback previo
if (Test-Path $publishApi) {
    if (Test-Path $backupApi) { Remove-Item $backupApi -Recurse -Force }
    New-Item -ItemType Directory -Path (Split-Path $backupApi) -Force | Out-Null
    Copy-Item $publishApi $backupApi -Recurse -Force
}
if (Test-Path $publishWrk) {
    if (Test-Path $backupWrk) { Remove-Item $backupWrk -Recurse -Force }
    New-Item -ItemType Directory -Path (Split-Path $backupWrk) -Force | Out-Null
    Copy-Item $publishWrk $backupWrk -Recurse -Force
}

New-Item -ItemType Directory -Path $publishApi -Force | Out-Null
New-Item -ItemType Directory -Path $publishWrk -Force | Out-Null
robocopy $stageApi $publishApi /MIR /XF appsettings.Production.json /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Error copiando binarios API (robocopy exit $LASTEXITCODE)." }
robocopy $stageWrk $publishWrk /MIR /XF appsettings.Production.json /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Error copiando binarios Worker (robocopy exit $LASTEXITCODE)." }

foreach ($svc in @($ApiService, $WorkerService, $WebService)) {
    if (Get-Service -Name $svc -ErrorAction SilentlyContinue) {
        Start-Service -Name $svc
    }
}

Write-Host "[7/7] Verificando salud en http://127.0.0.1:5100/api/v1/health..." -ForegroundColor Cyan
$healthy = $false
for ($i = 1; $i -le 12; $i++) {
    Start-Sleep -Seconds 2
    try {
        $resp = Invoke-RestMethod -Uri "http://127.0.0.1:5100/api/v1/health" -TimeoutSec 5
        if ($resp.status -eq "ok") {
            $healthy = $true
            Write-Host "      HEALTH OK: $($resp | ConvertTo-Json -Compress)" -ForegroundColor Green
            break
        }
    } catch { }
}

if (-not $healthy) {
    Write-Host "ERROR: Health check fallo. Ejecutando rollback automatico..." -ForegroundColor Red
    Stop-Service -Name $ApiService, $WorkerService -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    if (Test-Path $backupApi) { robocopy $backupApi $publishApi /MIR /XF appsettings.Production.json /NFL /NDL /NJH /NJS | Out-Null }
    if (Test-Path $backupWrk) { robocopy $backupWrk $publishWrk /MIR /XF appsettings.Production.json /NFL /NDL /NJH /NJS | Out-Null }
    Start-Service -Name $ApiService, $WorkerService -ErrorAction SilentlyContinue
    throw "Despliegue revertido por fallo en health check."
}

Write-Host "`nDespliegue completado con exito en $PublicUrl !" -ForegroundColor Green
