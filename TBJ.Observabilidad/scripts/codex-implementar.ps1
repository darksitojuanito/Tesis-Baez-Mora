param(
    [switch]$Continuar
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$PlanPath = Join-Path $ProjectRoot 'PLAN_IMPLEMENTACION.md'

if (-not (Get-Command codex -ErrorAction SilentlyContinue)) {
    throw 'Codex CLI was not found. Install it, sign in, and run this script again.'
}

$PreviousOutputEncoding = $OutputEncoding
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Push-Location $ProjectRoot
try {
    $PlanText = Get-Content -LiteralPath $PlanPath -Raw -Encoding UTF8
    if ($Continuar) {
        $PlanText += "`nContinue from the repository's current state. Review git diff and finish any remaining work."
    }
    $PlanText | codex exec --sandbox workspace-write --cd $ProjectRoot -
    if ($LASTEXITCODE -ne 0) {
        throw "Codex CLI exited with code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
    $OutputEncoding = $PreviousOutputEncoding
}
