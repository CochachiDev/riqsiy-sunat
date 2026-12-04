<#
.SYNOPSIS
    Audita un servidor Windows + IIS antes del primer despliegue de RIQSIY SUNAT (sunat.riqsiy.com).
    No realiza cambios en el servidor (100% solo lectura).
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\check-server.ps1
#>
param(
    [string]$Domain = "sunat.riqsiy.com",
    [int]$ApiPort = 5100,
    [int]$WebPort = 3002,
    [int]$PostgresPort = 5434,
    [int]$RedisPort = 6380
)

$ErrorActionPreference = "SilentlyContinue"
$results = [System.Collections.Generic.List[object]]::new()

function Add-Check {
    param([string]$Area, [string]$Item, [string]$Status, [string]$Detail)
    $results.Add([PSCustomObject]@{
        Area   = $Area
        Item   = $Item
        Estado = $Status
        Detalle = $Detail
    })
}

Write-Host "=====================================================================" -ForegroundColor Cyan
Write-Host " RIQSIY SUNAT - Auditoria de Prerrequisitos y Puertos (Windows + IIS)" -ForegroundColor Cyan
Write-Host " Dominio objetivo: $Domain" -ForegroundColor Cyan
Write-Host "=====================================================================" -ForegroundColor Cyan

# 1. Sistema Operativo, RAM y Disco
$os = Get-CimInstance Win32_OperatingSystem
$ramGb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
$freeRamGb = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
$diskC = Get-PSDrive -Name C
$freeDiskGb = [math]::Round($diskC.Free / 1GB, 1)
Add-Check "Sistema" "OS / RAM" ($(if ($ramGb -ge 4) { "OK" } else { "WARN" })) "$($os.Caption) | RAM: $freeRamGb GB libres de $ramGb GB"
Add-Check "Sistema" "Disco C:" ($(if ($freeDiskGb -ge 10) { "OK" } else { "WARN" })) "$freeDiskGb GB disponibles"

# 2. DNS de sunat.riqsiy.com
try {
    $dns = Resolve-DnsName -Name $Domain -Type A -ErrorAction Stop | Where-Object { $_.Type -eq "A" }
    $ips = ($dns | Select-Object -ExpandProperty IPAddress) -join ", "
    Add-Check "Red / DNS" "DNS $Domain" "OK" "Resuelve a: $ips"
} catch {
    Add-Check "Red / DNS" "DNS $Domain" "FAIL" "No resuelve registro A todavia"
}

# 3. Verificacion de Puertos (80/443 deben ser IIS; 5100/3002/5434/6380 deben estar LIBRES o ser el servicio esperado)
function Test-LocalPort {
    param([int]$Port)
    $conn = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $conn) { return $null }
    $proc = Get-Process -Id $conn.OwningProcess -ErrorAction SilentlyContinue
    return [PSCustomObject]@{
        Pid = $conn.OwningProcess
        Process = if ($proc) { $proc.ProcessName } else { "PID $($conn.OwningProcess)" }
        Address = $conn.LocalAddress
    }
}

foreach ($p in @(
    @{ Port = 80;   Name = "IIS HTTP (80)";     ExpectBusy = $true },
    @{ Port = 443;  Name = "IIS HTTPS (443)";   ExpectBusy = $true },
    @{ Port = $ApiPort;      Name = "API ($ApiPort)";           ExpectBusy = $false },
    @{ Port = $WebPort;      Name = "Web Next.js ($WebPort)";   ExpectBusy = $false },
    @{ Port = $PostgresPort; Name = "PostgreSQL ($PostgresPort)"; ExpectBusy = $false },
    @{ Port = $RedisPort;    Name = "Redis ($RedisPort)";       ExpectBusy = $false }
)) {
    $inUse = Test-LocalPort -Port $p.Port
    if ($p.ExpectBusy) {
        if ($inUse) {
            Add-Check "Puertos" $p.Name "OK" "Escuchando en $($inUse.Address) ($($inUse.Process), PID $($inUse.Pid))"
        } else {
            Add-Check "Puertos" $p.Name "WARN" "Puerto libre (verifica que IIS este iniciado / binding 443)"
        }
    } else {
        if ($null -eq $inUse) {
            Add-Check "Puertos" $p.Name "OK" "Disponible (libre)"
        } else {
            Add-Check "Puertos" $p.Name "OCUPADO" "En uso por $($inUse.Process) (PID $($inUse.Pid)) en $($inUse.Address)"
        }
    }
}

# 4. Herramientas base: .NET 10, Node.js 20/22, pnpm, Git
$dotnetPath = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if ($dotnetPath) {
    $sdks = (& dotnet --list-sdks 2>$null) -join "; "
    $runtimes = (& dotnet --list-runtimes 2>$null | Where-Object { $_ -match "AspNetCore\.App 10\." }) -join "; "
    $hasNet10Sdk = $sdks -match "10\."
    $hasNet10Rt = -not [string]::IsNullOrWhiteSpace($runtimes)
    $st = if ($hasNet10Sdk) { "OK" } elseif ($hasNet10Rt) { "WARN" } else { "FAIL" }
    Add-Check "Runtimes" ".NET 10" $st "SDKs: $(if ($sdks) { $sdks } else { 'ninguno' }) | ASP.NET 10 Runtime: $(if ($hasNet10Rt) { 'Si' } else { 'No' })"
} else {
    Add-Check "Runtimes" ".NET 10" "FAIL" "dotnet no esta instalado en PATH"
}

$nodeVer = & node -v 2>$null
if ($nodeVer) {
    $major = [int]($nodeVer.TrimStart('v').Split('.')[0])
    Add-Check "Runtimes" "Node.js" ($(if ($major -ge 20) { "OK" } else { "WARN" })) "Version $nodeVer (recomendado v22 LTS)"
} else {
    Add-Check "Runtimes" "Node.js" "FAIL" "Node.js no instalado"
}

$pnpmVer = & pnpm -v 2>$null
Add-Check "Runtimes" "pnpm" ($(if ($pnpmVer) { "OK" } else { "FAIL" })) ($(if ($pnpmVer) { "v$pnpmVer" } else { "No instalado (ejecutar: corepack enable)" }))

$gitVer = & git --version 2>$null
Add-Check "Runtimes" "Git" ($(if ($gitVer) { "OK" } else { "FAIL" })) ($(if ($gitVer) { $gitVer } else { "No instalado" }))

# 5. IIS, URL Rewrite, ARR 3.0 (Enable Proxy) y WebSockets
$w3svc = Get-Service -Name W3SVC -ErrorAction SilentlyContinue
Add-Check "IIS" "Servicio IIS (W3SVC)" ($(if ($w3svc -and $w3svc.Status -eq "Running") { "OK" } else { "FAIL" })) ($(if ($w3svc) { $w3svc.Status } else { "No instalado" }))

$rewriteDll = Test-Path "$env:SystemRoot\System32\inetsrv\rewrite.dll"
Add-Check "IIS" "URL Rewrite 2.1" ($(if ($rewriteDll) { "OK" } else { "FAIL" })) ($(if ($rewriteDll) { "Instalado" } else { "Falta instalar URL Rewrite 2.1" }))

$arrDll = Test-Path "$env:ProgramFiles\IIS\Application Request Routing\requestRouter.dll"
$arrProxyEnabled = $false
if ($arrDll) {
    $appHost = "$env:SystemRoot\System32\inetsrv\config\applicationHost.config"
    if (Test-Path $appHost) {
        $cfgText = Get-Content $appHost -Raw -ErrorAction SilentlyContinue
        if ($cfgText -match '<proxy[^>]*enabled="true"') { $arrProxyEnabled = $true }
    }
    Add-Check "IIS" "ARR 3.0 + Proxy" ($(if ($arrProxyEnabled) { "OK" } else { "WARN" })) ($(if ($arrProxyEnabled) { "Instalado y Enable Proxy = true" } else { "Instalado, falta marcar 'Enable proxy' en ARR Cache" }))
} else {
    Add-Check "IIS" "ARR 3.0 + Proxy" "FAIL" "Falta instalar Application Request Routing 3.0"
}

$wsDll = Test-Path "$env:SystemRoot\System32\inetsrv\iiswsock.dll"
Add-Check "IIS" "WebSocket Protocol" ($(if ($wsDll) { "OK" } else { "FAIL" })) ($(if ($wsDll) { "Habilitado (SignalR OK)" } else { "Falta habilitar WebSocket Protocol en Server Manager" }))

# 6. Utilidades de despliegue (NSSM, PM2, Win-ACME, Docker, PostgreSQL, Redis)
$nssm = (Get-Command nssm -ErrorAction SilentlyContinue).Source
$pm2 = (Get-Command pm2 -ErrorAction SilentlyContinue).Source
Add-Check "Servicios" "NSSM / PM2" ($(if ($nssm -or $pm2) { "OK" } else { "WARN" })) "NSSM: $(if ($nssm) { $nssm } else { 'No' }) | PM2: $(if ($pm2) { $pm2 } else { 'No' })"

$wacs = (Get-Command wacs -ErrorAction SilentlyContinue).Source
Add-Check "SSL" "Win-ACME (Let's Encrypt)" ($(if ($wacs) { "OK" } else { "INFO" })) ($(if ($wacs) { $wacs } else { "No en PATH (si ya usas otro SSL/Win-ACME en otra carpeta, todo OK)" }))

$pgSvc = Get-Service -Name "*postgres*" -ErrorAction SilentlyContinue | Select-Object -First 1
$redisSvc = Get-Service -Name "*redis*","*memurai*" -ErrorAction SilentlyContinue | Select-Object -First 1
$pg5432 = Test-LocalPort -Port 5432
$redis6379 = Test-LocalPort -Port 6379
$dockerVer = & docker --version 2>$null
Add-Check "Datos" "PostgreSQL" ($(if ($pgSvc -or $pg5432) { "OK" } else { "INFO" })) "Servicio: $(if ($pgSvc) { "$($pgSvc.Name) ($($pgSvc.Status))" } else { 'No' }) | Puerto 5432: $(if ($pg5432) { "En uso ($($pg5432.Process))" } else { 'Libre' })"
Add-Check "Datos" "Redis / Memurai" ($(if ($redisSvc -or $redis6379) { "OK" } else { "INFO" })) "Servicio: $(if ($redisSvc) { "$($redisSvc.Name) ($($redisSvc.Status))" } else { 'No' }) | Puerto 6379: $(if ($redis6379) { "En uso ($($redis6379.Process))" } else { 'Libre' })"
Add-Check "Datos" "Docker" "INFO" ($(if ($dockerVer) { $dockerVer } else { "No instalado" }))

# 7. Listar sitios IIS existentes para referencia (sin modificar nada)
Write-Host ""
$results | Format-Table -AutoSize

if (Get-Module -ListAvailable -Name WebAdministration) {
    Import-Module WebAdministration -ErrorAction SilentlyContinue
    Write-Host "Sitios IIS actuales:" -ForegroundColor Yellow
    Get-Website | Select-Object Name, State, @{N="Bindings";E={ ($_.Bindings.Collection | ForEach-Object { $_.bindingInformation }) -join ", " }} | Format-Table -AutoSize
}

$fails = ($results | Where-Object { $_.Estado -eq "FAIL" -or $_.Estado -eq "OCUPADO" }).Count
if ($fails -gt 0) {
    Write-Host "Resumen: Hay $fails elemento(s) por resolver antes del primer despliegue." -ForegroundColor Red
} else {
    Write-Host "Resumen: El servidor cumple todos los requisitos criticos para desplegar!" -ForegroundColor Green
}
