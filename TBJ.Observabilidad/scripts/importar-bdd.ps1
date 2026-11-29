[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InputPath,
    [switch]$ConfirmOverwrite
)

$ErrorActionPreference = 'Stop'
if (-not $ConfirmOverwrite) {
    throw 'Restaurar reemplaza los objetos de la base tbj_observabilidad. Repite con -ConfirmOverwrite después de validar el respaldo.'
}

$fullInputPath = [IO.Path]::GetFullPath($InputPath)
if (-not (Test-Path -LiteralPath $fullInputPath -PathType Leaf)) { throw "No existe el respaldo: $fullInputPath" }

$health = & docker inspect --format '{{.State.Health.Status}}' tbj-postgis 2>$null
if ($LASTEXITCODE -ne 0 -or "$health".Trim() -ne 'healthy') { throw 'PostGIS no está saludable. Inicia primero scripts/iniciar-entorno.ps1.' }

$containerDump = "/tmp/tbj-import-$([Guid]::NewGuid().ToString('N')).dump"
try {
    & docker cp $fullInputPath "tbj-postgis:$containerDump"
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo copiar el respaldo al contenedor.' }

    Write-Host 'Restaurando sobre tbj_observabilidad; los objetos existentes de la copia serán reemplazados ...' -ForegroundColor Yellow
    & docker exec tbj-postgis pg_restore --clean --if-exists --no-owner --no-acl --exit-on-error -U tbj -d tbj_observabilidad $containerDump
    if ($LASTEXITCODE -ne 0) { throw 'pg_restore terminó con error. Revisa los mensajes anteriores antes de volver a intentarlo.' }

    Write-Host 'Base restaurada correctamente.' -ForegroundColor Green
}
finally {
    & docker exec tbj-postgis rm -f $containerDump *> $null
}
