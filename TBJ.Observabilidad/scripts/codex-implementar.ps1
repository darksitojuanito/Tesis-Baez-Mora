param(
    [switch]$Continuar
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$PlanPath = Join-Path $ProjectRoot 'PLAN_IMPLEMENTACION.md'

if (-not (Get-Command codex -ErrorAction SilentlyContinue)) {
    throw 'No se encontró Codex CLI. Instálalo e inicia sesión y vuelve a ejecutar este script.'
}

Push-Location $ProjectRoot
try {
    $PlanText = Get-Content -LiteralPath $PlanPath -Raw
    if ($Continuar) {
        $PlanText += "`nContinúa desde el estado actual del repositorio. Revisa git diff y termina el trabajo pendiente."
    }
    $PlanText | codex exec --full-auto -
    if ($LASTEXITCODE -ne 0) {
        throw "Codex CLI terminó con código $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
