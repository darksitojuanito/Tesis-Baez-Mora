# TBJ.Mobile — prueba Android → PC

App .NET MAUI para Android que captura ubicación e IP y envía un evento de movilidad al backend TBJ. El nombre/apellido y la IP se anonimizarán con HMAC-SHA-256 antes de publicarse en Kafka, por defecto.

## Flujo de datos

```text
TBJ.Mobile (Android)
  ├─ POST /api/auth/token ───────────────► Auth :7100
  └─ POST /api/events + JWT Bearer ──────► MensajesGateway :7102
                                               │ HMAC según checks
                                               ▼
                                      Kafka mobility.events.v1
                                               │ consumo asíncrono
                                               ▼
                                      Monitoreo :7103
                                               │
                                               ▼
                                      PostGIS :5435
                                               │
                          Graficador :7104 ────┴──► CoreUI :7105
```

El `EventId`, topic, partición y offset confirman que Kafka aceptó el evento. La escritura en PostGIS es asíncrona; espera a Monitoreo y actualiza Visualización en CoreUI para comprobarla.

## Requisitos

- Windows con Docker Desktop/WSL2 para el backend.
- Visual Studio con la carga **Desarrollo de la interfaz de usuario de aplicaciones multiplataforma .NET (MAUI)**, SDK .NET 10 y Android SDK Platform 36.1.
- Android 7.0/API 24 o superior. Para instalar por USB: habilitar Opciones de desarrollador y Depuración USB, conectar el teléfono y aceptar la huella de depuración.
- NuGet.org. `NuGet.Config` local a TBJ.Mobile evita depender de feeds privados configurados en el equipo.

El proyecto no fija una ubicación del Android SDK; usa la configuración de Visual Studio o `ANDROID_HOME`/`ANDROID_SDK_ROOT`. `scripts/build-android.ps1` detecta las ubicaciones habituales de Windows y las configura para esa ejecución.

## 1. Iniciar backend y base de datos en la PC

Desde la raíz del repositorio:

```powershell
.\TBJ.Observabilidad\scripts\iniciar-entorno.ps1 -WithApps
```

Espera que el script informe que CoreUI está disponible. Los puertos usados por esta prueba son Auth `7100`, Gateway `7102`, CoreUI `7105` y PostGIS `5435`. No borres los volúmenes para iniciar el entorno: contienen la base local.

### Preparar el acceso desde el teléfono

1. Conecta teléfono y PC a la misma Wi-Fi privada; evita redes de invitados y VPNs que aíslen dispositivos.
2. En la PC, ejecuta `ipconfig` y toma la IPv4 del adaptador Wi-Fi activo, por ejemplo `192.168.1.20`.
3. Si Windows Firewall bloquea la conexión, abre PowerShell como Administrador y crea una regla limitada a la subred local y al perfil privado:

```powershell
New-NetFirewallRule -DisplayName "TBJ Mobile Test" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 7100,7102 -Profile Private -RemoteAddress LocalSubnet
```

La app usa HTTP local para este prototipo. Las credenciales y el tráfico no tienen TLS: prueba únicamente en una red privada de confianza y con datos ficticios.

## 2. Compilar e instalar en Android físico

Desde la raíz del repositorio, compilar:

```powershell
.\TBJ.Mobile\scripts\build-android.ps1
```

Para compilar e instalar en el único dispositivo autorizado que aparezca por ADB:

```powershell
.\TBJ.Mobile\scripts\build-android.ps1 -Install
```

Si hay varios dispositivos conectados, indica su serial con `-DeviceSerial <serial>`. El APK firmado queda en:

```text
TBJ.Mobile/TBJ.Mobile/bin/Debug/net10.0-android36.1/com.tbj.observabilidad.mobile-Signed.apk
```

También puedes copiar ese APK al teléfono e instalarlo manualmente; Android pedirá permitir la instalación desde esa fuente.

## 3. Probar envío desde el teléfono

1. Abre **TBJ Móvil** y escribe la IPv4 Wi-Fi de la PC en el campo Servidor, sin `http://`.
2. Pulsa **Probar**. Debe responder Auth en `7100` y MensajesGateway en `7102`.
3. Inicia sesión con la cuenta local de Auth: `Superadmin` / `Passw0rd`. La app no guarda la contraseña; el JWT queda solo en memoria y se borra al cerrar sesión o cerrar la app.
4. Usa datos ficticios, por ejemplo `Persona Prueba`. Deja activos los switches de anonimización.
5. Activa Ubicación en Android y concede permiso mientras se usa la app. Pulsa **Actualizar** para confirmar coordenadas e IP.
6. Pulsa **Enviar evento**. El mensaje muestra `EventId` y confirmación/offset Kafka, pero no vuelve a exponer nombre, apellido o IP sin anonimizar.

La app consulta primero la IP pública mediante `api.ipify.org`. Si no puede acceder a Internet, muestra y envía la IPv4 local disponible como respaldo. Las coordenadas requieren GPS/servicio de ubicación activo.

## 4. Verificar persistencia en la PC

En PowerShell, consulta los últimos eventos móviles:

```powershell
docker exec tbj-postgis psql -U tbj -d tbj_observabilidad -c "SELECT event_id, device_id, first_name, last_name, ip_address, latitude, longitude, speed_kph, zone, source, inserted_at FROM telemetry.mobility_events WHERE source = 'mobile' ORDER BY inserted_at DESC LIMIT 10;"
```

Con los switches activos, `first_name`, `last_name` e `ip_address` son valores HMAC (64 caracteres hexadecimales), no el texto original. También inicia sesión en [CoreUI](http://localhost:7105/login), abre **Visualización** y pulsa **Actualizar**. El evento reciente aparece con su dispositivo `mobile-...`; la vista enseña los hashes abreviados.

## Diagnóstico rápido

- **No conecta a Auth/Gateway:** confirma la IPv4 actual de la PC, misma Wi-Fi sin aislamiento, backend levantado y regla Firewall en puertos `7100,7102`.
- **401 al iniciar sesión:** revisa usuario/contraseña y que Auth esté arriba.
- **No hay coordenadas:** activa Ubicación precisa, concede permiso “mientras se usa” y prueba en exterior o junto a una ventana. Sin permiso la app no envía coordenadas viejas.
- **Kafka confirma, pero aún no aparece en SQL/CoreUI:** la persistencia es asíncrona; espera unos segundos, revisa logs de Monitoreo y actualiza Visualización.
- **Build falla restaurando paquetes:** confirma conectividad con NuGet.org y que se esté usando `TBJ.Mobile/NuGet.Config`.

> Para cualquier despliegue fuera del laboratorio, configura HTTPS, credenciales no demo, gestión segura de claves y revisión de consentimiento/retención de ubicación e IP.
