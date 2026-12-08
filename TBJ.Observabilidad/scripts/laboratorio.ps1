[CmdletBinding()]
param([switch]$DockerLab, [switch]$Auto)
if ($Auto -and $DockerLab) { throw 'Modos incompatibles.' }
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$venv = Join-Path $env:LOCALAPPDATA 'TBJ-Laboratorio/venv'
$python = Join-Path $venv 'Scripts/python.exe'
if ($Auto) {
    $guard = [System.Threading.Mutex]::new($false, 'Local\TBJLabStartup')
    try { $acquired = $guard.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $acquired = $true }
    if (!$acquired) { $guard.Dispose(); return }
}
try {
if ($Auto) {
    & "$PSScriptRoot/iniciar-entorno.ps1" -SkipDatabaseScripts
}
if (Get-NetTCPConnection -LocalPort 7110 -State Listen -ErrorAction SilentlyContinue) {
    $health = Invoke-RestMethod 'http://127.0.0.1:7110/health' -TimeoutSec 3
    if (!$DockerLab -and $health.service -eq 'tbj-lab' -and $health.mode -eq 'visual') {
        Write-Host 'Controlador visual disponible en 7110.'
        return
    }
    throw 'Puerto 7110 ocupado. Comprueba el modo del laboratorio.'
}
$stamp = Join-Path $venv 'requirements.sha256'
$hash = (Get-FileHash lab/requirements.txt).Hash
$install = !(Test-Path $python) -or !(Test-Path $stamp) -or (Get-Content $stamp -Raw).Trim() -ne $hash
if (!(Test-Path $python)) { python -m venv $venv; if ($LASTEXITCODE) { throw 'Falló la creación del entorno Python.' } }
if ($install) {
    & $python -m pip install -q -r lab/requirements.txt
    if ($LASTEXITCODE) { throw 'No se instalaron las dependencias.' }
    Set-Content $stamp $hash
}
if ($DockerLab) {
    $env:TBJ_LAB_KEY = [guid]::NewGuid().ToString('N')
    $env:TBJ_MODE = 'docker'
    docker exec tbj-observability-kafka-1 kafka-topics --bootstrap-server kafka:9092 --create --if-not-exists --topic mobility.lab.v1 --partitions 4 --replication-factor 1
    if ($LASTEXITCODE) { throw 'Kafka debe estar listo antes de iniciar el laboratorio.' }
    docker compose -p tbj-laboratorio -f docker/docker-compose.apps.yml -f lab/compose.lab.yml up -d --build
    if ($LASTEXITCODE) { throw 'No se pudo iniciar el laboratorio.' }
} else { $env:TBJ_MODE = 'visual' }
if ($Auto) {
    $dir = Split-Path $venv -Parent
    $child = Start-Process -FilePath $python -ArgumentList 'lab/server.py' -WorkingDirectory $root -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/server.log" -RedirectStandardError "$dir/error.log"
    foreach ($attempt in 1..30) {
        Start-Sleep -Milliseconds 500
        if ($child.HasExited) { throw "Consulta $dir/error.log" }
        try { $health = Invoke-RestMethod 'http://127.0.0.1:7110/health' -TimeoutSec 2 } catch { continue }
        if ($health.service -eq 'tbj-lab' -and $health.mode -eq 'visual') {
            Write-Host 'Controlador visual listo en 7110.'
            return
        }
    }
    throw "Tiempo agotado. Consulta $dir/error.log"
}
& $python lab/server.py
} finally {
    if ($Auto) { $guard.ReleaseMutex(); $guard.Dispose() }
}
