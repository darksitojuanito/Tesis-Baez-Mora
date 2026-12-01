[CmdletBinding()]
param(
    [switch]$Install,
    [string]$DeviceSerial
)

$ErrorActionPreference = 'Stop'
$mobileRoot = Split-Path -Parent $PSScriptRoot
$projectRoot = Join-Path $mobileRoot 'TBJ.Mobile'
$projectFile = Join-Path $projectRoot 'TBJ.Mobile.csproj'
$apkPath = Join-Path $projectRoot 'bin/Debug/net10.0-android36.1/com.tbj.observabilidad.mobile-Signed.apk'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No se encontró dotnet. Instala el SDK .NET 10 y la carga MAUI Android desde Visual Studio.'
}

$androidSdkCandidates = @(
    $env:ANDROID_SDK_ROOT,
    $env:ANDROID_HOME,
    (Join-Path $env:LOCALAPPDATA 'Android/Sdk'),
    (Join-Path ${env:ProgramFiles(x86)} 'Android/android-sdk'),
    (Join-Path $env:ProgramFiles 'Android/android-sdk')
) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
$androidSdk = $androidSdkCandidates | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'platform-tools/adb.exe') } | Select-Object -First 1
if ($androidSdk) {
    $env:ANDROID_HOME = $androidSdk
    $env:ANDROID_SDK_ROOT = $androidSdk
}

Push-Location $projectRoot
try {
    Write-Host 'Compilando TBJ.Mobile para Android ...' -ForegroundColor Cyan
    & dotnet build $projectFile -f net10.0-android36.1 -c Debug
    if ($LASTEXITCODE -ne 0) { throw "dotnet build terminó con código $LASTEXITCODE." }
    if (-not (Test-Path -LiteralPath $apkPath)) { throw "No se encontró el APK firmado esperado: $apkPath" }
    Write-Host "APK firmado: $apkPath" -ForegroundColor Green

    if (-not $Install) { return }

    $adbCommand = Get-Command adb -ErrorAction SilentlyContinue
    $adbPath = if ($adbCommand) { $adbCommand.Source } elseif ($androidSdk) { Join-Path $androidSdk 'platform-tools/adb.exe' } else { $null }
    if (-not $adbPath -or -not (Test-Path -LiteralPath $adbPath)) {
        throw 'No se encontró adb. Configura ANDROID_HOME/ANDROID_SDK_ROOT o instala Android SDK Platform-Tools.'
    }

    $deviceOutput = & $adbPath devices
    if ($LASTEXITCODE -ne 0) { throw 'adb no pudo consultar los dispositivos. Autoriza USB debugging en el teléfono.' }
    $onlineDevices = @($deviceOutput | Select-String '^([^\s]+)\s+device(?:\s|$)' | ForEach-Object { $_.Matches[0].Groups[1].Value })

    if ($DeviceSerial) {
        if ($onlineDevices -notcontains $DeviceSerial) { throw "El dispositivo '$DeviceSerial' no aparece autorizado en adb devices." }
    }
    elseif ($onlineDevices.Count -eq 1) {
        $DeviceSerial = $onlineDevices[0]
    }
    elseif ($onlineDevices.Count -eq 0) {
        throw 'No hay teléfonos autorizados. Activa Opciones de desarrollador y Depuración USB, conecta el teléfono y acepta la huella RSA.'
    }
    else {
        throw "Hay varios dispositivos. Vuelve a ejecutar con -DeviceSerial <serial>. Detectados: $($onlineDevices -join ', ')"
    }

    & $adbPath -s $DeviceSerial install -r $apkPath
    if ($LASTEXITCODE -ne 0) { throw 'adb install falló. Comprueba espacio libre, autorización USB y compatibilidad Android API 24+.' }
    Write-Host "TBJ Móvil quedó instalado en $DeviceSerial." -ForegroundColor Green
}
finally {
    Pop-Location
}
