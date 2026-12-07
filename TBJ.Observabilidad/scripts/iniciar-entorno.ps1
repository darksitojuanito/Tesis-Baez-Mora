[CmdletBinding()]
param(
    [switch]$WithApps,
    [switch]$SkipDatabaseScripts,
    [ValidateRange(10, 600)]
    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$postgresCompose = Join-Path $repoRoot 'docker/docker-compose.postgres.yml'
$observabilityCompose = Join-Path $repoRoot 'docker/docker-compose.observability.yml'
$appsCompose = Join-Path $repoRoot 'docker/docker-compose.apps.yml'

function Invoke-Compose {
    param(
        [Parameter(Mandatory)][string]$File,
        [Parameter(Mandatory)][string[]]$ComposeArguments
    )

    Write-Host "`n> docker compose -f $File $($ComposeArguments -join ' ')" -ForegroundColor DarkGray
    & docker compose -f $File @ComposeArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Falló docker compose con código $LASTEXITCODE ($File)."
    }
}

function Wait-ForHttp {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$Uri,
        [Parameter(Mandatory)][int]$Timeout
    )

    Write-Host "Esperando $Name en $Uri ..."
    $deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
    while ([DateTime]::UtcNow -lt $deadline) {
        try {
            $response = Invoke-WebRequest -Uri $Uri -TimeoutSec 4 -UseBasicParsing
            if ([int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 400) {
                Write-Host "  $Name responde (HTTP $([int]$response.StatusCode))." -ForegroundColor Green
                return
            }
        }
        catch { Start-Sleep -Seconds 2 }
    }

    throw "Se agotó el tiempo esperando $Name ($Uri). Revisa docker compose logs."
}

function Wait-ForPostgres {
    param([int]$Timeout)

    Write-Host 'Esperando a que PostGIS esté saludable ...'
    $deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
    while ([DateTime]::UtcNow -lt $deadline) {
        $status = & docker inspect --format '{{.State.Health.Status}}' tbj-postgis 2>$null
        if ($LASTEXITCODE -eq 0 -and "$status".Trim() -eq 'healthy') {
            Write-Host '  PostGIS está saludable.' -ForegroundColor Green
            return
        }
        Start-Sleep -Seconds 2
    }

    throw 'PostGIS no alcanzó estado healthy. Revisa: docker compose -f docker/docker-compose.postgres.yml logs postgres'
}

function Wait-ForKafka {
    param([int]$Timeout)

    Write-Host 'Esperando a que Kafka acepte consultas ...'
    $deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
    while ([DateTime]::UtcNow -lt $deadline) {
        # Windows PowerShell treats temporary Kafka warnings as terminating errors.
        $previous = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            & docker compose -f $observabilityCompose exec -T kafka kafka-topics --bootstrap-server kafka:9092 --list *> $null
        } finally { $ErrorActionPreference = $previous }
        if ($LASTEXITCODE -eq 0) {
            Write-Host '  Kafka está listo.' -ForegroundColor Green
            return
        }
        Start-Sleep -Seconds 3
    }

    throw 'Kafka no quedó listo. Revisa: docker compose -f docker/docker-compose.observability.yml logs kafka'
}

function Invoke-DatabaseScripts {
    $scriptDirectory = Join-Path $repoRoot 'database/scripts'
    $scripts = Get-ChildItem -LiteralPath $scriptDirectory -Filter '*.sql' -File | Sort-Object Name
    if ($scripts.Count -eq 0) { throw "No se encontraron scripts SQL en $scriptDirectory." }

    foreach ($sqlScript in $scripts) {
        Write-Host "Aplicando $($sqlScript.Name) ..."
        $containerPath = "/docker-entrypoint-initdb.d/$($sqlScript.Name)"
        & docker compose -f $postgresCompose exec -T postgres psql -X -v ON_ERROR_STOP=1 -U tbj -d tbj_observabilidad -f $containerPath
        if ($LASTEXITCODE -ne 0) { throw "Falló el script SQL $($sqlScript.Name)." }
    }
}

Push-Location $repoRoot
try {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        throw 'Docker CLI no está instalado. Instala Docker Desktop y vuelve a ejecutar este script.'
    }

    & docker compose version *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Se requiere Docker Compose v2 (`docker compose`).' }

    & docker info *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Docker Desktop está instalado, pero el motor no está iniciado.' }

    foreach ($composeFile in @($postgresCompose, $observabilityCompose, $appsCompose)) {
        if (-not (Test-Path -LiteralPath $composeFile)) { throw "No se encontró el Compose: $composeFile" }
    }

    Write-Host '1/5 Iniciando PostgreSQL/PostGIS ...' -ForegroundColor Cyan
    Invoke-Compose -File $postgresCompose -ComposeArguments @('up', '-d', 'postgres')
    Wait-ForPostgres -Timeout $TimeoutSeconds

    if (-not $SkipDatabaseScripts) {
        Write-Host '2/5 Aplicando esquema y datos demo de forma idempotente ...' -ForegroundColor Cyan
        Invoke-DatabaseScripts
    }
    else { Write-Host '2/5 Aplicación de scripts SQL omitida por -SkipDatabaseScripts.' -ForegroundColor Yellow }

    Write-Host '3/5 Iniciando Kafka y herramientas de observabilidad ...' -ForegroundColor Cyan
    Invoke-Compose -File $observabilityCompose -ComposeArguments @('up', '-d')
    Wait-ForKafka -Timeout $TimeoutSeconds
    Wait-ForHttp -Name 'Prometheus' -Uri 'http://localhost:7400/-/ready' -Timeout $TimeoutSeconds
    Wait-ForHttp -Name 'Grafana' -Uri 'http://localhost:7401/api/health' -Timeout $TimeoutSeconds
    Wait-ForHttp -Name 'Loki' -Uri 'http://localhost:7402/ready' -Timeout $TimeoutSeconds
    Wait-ForHttp -Name 'Tempo' -Uri 'http://localhost:7403/ready' -Timeout $TimeoutSeconds
    Wait-ForHttp -Name 'Kafka UI' -Uri 'http://localhost:7412' -Timeout $TimeoutSeconds

    if ($WithApps) {
        Write-Host '4/5 Construyendo e iniciando las cinco APIs y CoreUI ...' -ForegroundColor Cyan
        Invoke-Compose -File $appsCompose -ComposeArguments @('up', '-d', '--build')
        foreach ($api in @(
            @{ Name = 'Auth'; Uri = 'http://localhost:7100/health' },
            @{ Name = 'Generador'; Uri = 'http://localhost:7101/health' },
            @{ Name = 'MensajesGateway'; Uri = 'http://localhost:7102/health' },
            @{ Name = 'Monitoreo'; Uri = 'http://localhost:7103/health' },
            @{ Name = 'Graficador'; Uri = 'http://localhost:7104/health' }
        )) { Wait-ForHttp -Name $api.Name -Uri $api.Uri -Timeout $TimeoutSeconds }
        Wait-ForHttp -Name 'CoreUI' -Uri 'http://localhost:7105/login' -Timeout $TimeoutSeconds
    }
    else {
        Write-Host '4/5 Aplicaciones no iniciadas. Usa -WithApps cuando quieras construir e iniciar Auth, APIs y CoreUI.' -ForegroundColor Yellow
    }

    Write-Host "`nEntorno listo." -ForegroundColor Green
    Write-Host 'PostGIS:    localhost:5435  (tbj_observabilidad / tbj)'
    Write-Host 'Grafana:    http://localhost:7401'
    Write-Host 'Prometheus: http://localhost:7400'
    Write-Host 'Kafka UI:   http://localhost:7412'
    if ($WithApps) {
        Write-Host 'CoreUI:     http://localhost:7105/login'
        Write-Host 'Login:      Superadmin / Passw0rd'
    }
}
finally {
    Pop-Location
}
