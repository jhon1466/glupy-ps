<#
.SYNOPSIS
    Inicia el servidor local GlupyPS (BrownDust II v2.40.16).

.DESCRIPTION
    Arranca GlupyPS.Server.exe desde la carpeta server/ en modo consola.
    Para gestion grafica (activador hosts, certificado, logs y panel GM), usa glupy-gm-tools.exe.

.EXAMPLE
    .\tools\start-glupyps.ps1
#>
$ErrorActionPreference = 'Stop'
$RootDir = Split-Path -Parent $PSScriptRoot
$ServerDir = Join-Path $RootDir 'server'
$ServerExe = Join-Path $ServerDir 'GlupyPS.Server.exe'

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "          GlupyPS (Local 2.40.16)       " -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan

foreach ($port in @(443, 5000)) {
    $conn = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($conn) {
        $proc = Get-Process -Id $conn.OwningProcess -ErrorAction SilentlyContinue
        $pname = if ($proc) { "$($proc.ProcessName) (PID $($conn.OwningProcess))" } else { "PID $($conn.OwningProcess)" }
        Write-Host "[!] Aviso: El puerto $port ya esta en uso por $pname." -ForegroundColor Yellow
    }
}

if (-not (Test-Path $ServerExe)) {
    throw "No se encontro GlupyPS.Server.exe en: $ServerExe"
}

Write-Host "[*] Iniciando GlupyPS.Server.exe..." -ForegroundColor Green
Write-Host "    HTTP : http://127.0.0.1:5000"
Write-Host "    HTTPS: https://127.0.0.1:443"
Write-Host ""
Push-Location $ServerDir
try {
    & $ServerExe
}
finally {
    Pop-Location
}
