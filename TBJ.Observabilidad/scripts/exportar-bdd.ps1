[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) ("backups/tbj_observabilidad_{0}.dump" -f (Get-Date -Format 'yyyyMMdd_HHmmss')))
)

$ErrorActionPreference = 'Stop'
$fullOutputPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = Split-Path -Parent $fullOutputPath
if (-not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$health = & docker inspect --format '{{.State.Health.Status}}' tbj-postgis 2>$null
if ($LASTEXITCODE -ne 0 -or "$health".Trim() -ne 'healthy') { throw 'PostGIS no está saludable. Inicia primero scripts/iniciar-entorno.ps1.' }

$containerDump = "/tmp/tbj-export-$([Guid]::NewGuid().ToString('N')).dump"
try {
    & docker exec tbj-postgis pg_dump -Fc --no-owner --no-acl -U tbj -d tbj_observabilidad -f $containerDump
    if ($LASTEXITCODE -ne 0) { throw 'pg_dump no pudo exportar tbj_observabilidad.' }

    & docker cp "tbj-postgis:$containerDump" $fullOutputPath
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo copiar el dump al equipo.' }

    Write-Host "Respaldo creado: $fullOutputPath" -ForegroundColor Green
    Write-Host 'Copia este archivo de forma segura al otro equipo. El dump puede contener datos personales.' -ForegroundColor Yellow
}
finally {
    & docker exec tbj-postgis rm -f $containerDump *> $null
}
