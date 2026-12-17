<#
.SYNOPSIS
    Herramienta CLI de administracion local para GlupyPS.

.EXAMPLE
    .\tools\glupyps-admin.ps1 -Action status
    .\tools\glupyps-admin.ps1 -Action backup
    .\tools\glupyps-admin.ps1 -Action set-admin-pass -Password "NuevaClaveSegura"
#>
param(
    [Parameter(Mandatory = $false)]
    [ValidateSet('status', 'backup', 'set-admin-pass')]
    [string]$Action = 'status',

    [string]$Username = 'admin',
    [string]$Password = ''
)

$ErrorActionPreference = 'Stop'
$RootDir = Split-Path -Parent $PSScriptRoot
$ServerDir = Join-Path $RootDir 'server'
$DbPath = Join-Path $ServerDir 'game.db'
$BackupDir = Join-Path $ServerDir 'backups'
$AppSettingsPath = Join-Path $ServerDir 'appsettings.json'

function Show-Status {
    Write-Host "=== Estado de GlupyPS ===" -ForegroundColor Cyan

    # Procesos
    $srvProc = Get-Process -Name 'GlupyPS.Server' -ErrorAction SilentlyContinue
    $gmProc = Get-Process -Name 'glupy-gm-tools' -ErrorAction SilentlyContinue
    Write-Host ("Proceso GlupyPS.Server : " + $(if ($srvProc) { "ACTIVO (PID: $($srvProc.Id -join ', '))" } else { "DETENIDO" }))
    Write-Host ("Proceso glupy-gm-tools : " + $(if ($gmProc) { "ACTIVO (PID: $($gmProc.Id -join ', '))" } else { "DETENIDO" }))

    # Puertos
    foreach ($port in @(443, 5000)) {
        $conn = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($conn) {
            $p = Get-Process -Id $conn.OwningProcess -ErrorAction SilentlyContinue
            $label = if ($p) { "$($p.ProcessName) (PID $($conn.OwningProcess))" } else { "PID $($conn.OwningProcess)" }
            Write-Host ("Puerto $port          : ESCUCHANDO -> $label") -ForegroundColor Green
        }
        else {
            Write-Host ("Puerto $port          : LIBRE") -ForegroundColor Yellow
        }
    }

    # Configuracion
    if (Test-Path $AppSettingsPath) {
        $cfg = Get-Content $AppSettingsPath -Raw | ConvertFrom-Json
        Write-Host ("GameServer          : " + $cfg.GameServer)
        Write-Host ("ClientVersion       : " + $cfg.ClientVersion)
        Write-Host ("AssetVersion        : " + $cfg.AssetVersion)
    }

    # Base de datos
    if (Test-Path $DbPath) {
        $dbSizeKB = [math]::Round((Get-Item $DbPath).Length / 1KB, 1)
        Write-Host ("Base de datos       : $DbPath ($dbSizeKB KB)")
        $py = Get-Command python -ErrorAction SilentlyContinue
        if ($py) {
            $script = @"
import sqlite3, sys
conn = sqlite3.connect(sys.argv[1])
cur = conn.cursor()
admins = cur.execute("SELECT Uid, UserName, Role FROM Account").fetchall()
users = cur.execute("SELECT OwnerIndex, UserId, Gold, Jewelry FROM UserInfo").fetchall()
print(f"Cuentas Admin ({len(admins)}): " + ", ".join([f"{u} (role={r})" for _, u, r in admins]))
print(f"Jugadores ({len(users)}): " + ", ".join([f"UID={i} {n}" for i, n, _, _ in users]))
conn.close()
"@
            $script | python - $DbPath
        }
    }
    else {
        Write-Host "Base de datos       : NO ENCONTRADA ($DbPath)" -ForegroundColor Red
    }

}

function Invoke-Backup {
    if (-not (Test-Path $DbPath)) {
        throw "No se encontro game.db en $DbPath"
    }
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $dest = Join-Path $BackupDir "game_glupyps_$stamp.db"

    $py = Get-Command python -ErrorAction SilentlyContinue
    if ($py) {
        $script = @"
import sqlite3, sys
src = sqlite3.connect(sys.argv[1])
dst = sqlite3.connect(sys.argv[2])
src.backup(dst)
dst.close()
src.close()
"@
        $script | python - $DbPath $dest
    }
    else {
        Copy-Item -Path $DbPath -Destination $dest -Force
    }
    Write-Host "[OK] Respaldo creado en: $dest" -ForegroundColor Green
}

function Set-AdminPass {
    if (-not $Password) {
        throw "Debes indicar -Password 'tu_clave'."
    }
    if (-not (Test-Path $DbPath)) {
        throw "No se encontro game.db en $DbPath"
    }
    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        throw "Se requiere Python para actualizar SQLite (game.db)."
    }
    $script = @"
import sqlite3, sys
db, user, pwd = sys.argv[1], sys.argv[2], sys.argv[3]
conn = sqlite3.connect(db)
cur = conn.cursor()
cur.execute("UPDATE Account SET Password = ? WHERE UserName = ?", (pwd, user))
if cur.rowcount == 0:
    print(f"ERROR: No existe el usuario admin '{user}' en Account.")
    sys.exit(1)
conn.commit()
conn.close()
print(f"OK: Contrasena actualizada para '{user}'.")
"@
    $script | python - $DbPath $Username $Password
    if ($LASTEXITCODE -ne 0) {
        throw "No se pudo actualizar la contrasena."
    }
}

switch ($Action) {
    'status'         { Show-Status }
    'backup'         { Invoke-Backup }
    'set-admin-pass' { Set-AdminPass }
}
