# Guía de la Aplicación Móvil (TBJ.Mobile)

Este documento detalla la arquitectura, configuración, levantamiento y funcionamiento de la aplicación móvil **TBJ.Mobile** desarrollada en **.NET MAUI (Android)**, conectada con el ecosistema de microservicios de movilidad, Kafka y PostgreSQL/PostGIS.

---

## 1. Arquitectura y Flujo de Datos

El objetivo de la app es capturar datos personales (**Nombre, Apellido**) junto con telemetría del dispositivo (**Coordenadas GPS, Dirección IP real**) y persistirlos en la base de datos central en texto plano a través de los microservicios existentes.

```
┌─────────────────────────────────┐
│     Dispositivo / Emulador      │
│          (TBJ.Mobile)           │
└────────────────┬────────────────┘
                 │
                 │ 1. POST /api/auth/token (:7100)
                 ▼
       ┌──────────────────┐
       │     Auth API     │ ──► Retorna Bearer JWT
       └──────────────────┘
                 │
                 │ 2. POST /api/events (:7102) [con Header Authorization]
                 ▼
       ┌──────────────────┐
       │ MensajesGateway  │ ──► Valida contrato (source: "mobile",
       └─────────┬────────┘     anonymizeName: false, anonymizeIp: false)
                 │
                 │ 3. Publica evento en topic 'mobility.events.v1'
                 ▼
       ┌──────────────────┐
       │   Apache Kafka   │
       └─────────┬────────┘
                 │
                 │ 4. KafkaTelemetryWorker consume el mensaje
                 ▼
       ┌──────────────────┐
       │  Monitoreo API   │
       └─────────┬────────┘
                 │
                 │ 5. INSERT en tabla telemetry.mobility_events
                 ▼
       ┌──────────────────┐
       │ PostgreSQL /     │ ──► Disponible en CoreUI (:7105) y
       │ PostGIS (:5435)  │     dashboards de Grafana (:7401)
       └──────────────────┘
```

---

## 2. Requisitos Previos

1. **Docker Desktop** iniciado y funcionando con el motor de contenedores Linux (WSL2).
2. **Visual Studio 2026 / .NET SDK 10/11** con la carga de trabajo:
   * *Desarrollo de la interfaz de usuario de aplicaciones multiplataforma .NET* (.NET MAUI).
3. **Android SDK** con emulador o dispositivo físico Android conectado a la misma red.

---

## 3. Paso a Paso: Cómo Levantar el Entorno y Servicios

### 3.1. Levantar el Backend y la Base de Datos
Desde la raíz del repositorio, ejecuta en PowerShell:

```powershell
.\TBJ.Observabilidad\scripts\iniciar-entorno.ps1 -WithApps
```

Esto iniciará:
* **PostgreSQL / PostGIS** en el puerto `localhost:5435`.
* **Kafka & Observabilidad** (Prometheus `:7400`, Grafana `:7401`, Kafka UI `:7412`).
* **Microservicios**: Auth (`:7100`), MensajesGateway (`:7102`), Monitoreo (`:7103`), Generador (`:7101`), Graficador (`:7104`) y CoreUI (`:7105`).

### 3.2. Regla de Firewall (si se prueba desde un teléfono físico en Wi-Fi)
En PowerShell como Administrador:
```powershell
New-NetFirewallRule -DisplayName "TBJ APIs (7100,7102)" -Direction Inbound -Protocol TCP -LocalPort 7100,7102 -Action Allow
```

---

## 4. Cómo Ejecutar la App Móvil

### 4.1. Desde el Emulador de Android
1. Abre el emulador desde la terminal:
   ```powershell
   & "C:\Program Files (x86)\Android\android-sdk\emulator\emulator.exe" -avd "pixel_7_-_api_36_0"
   ```
2. Compila e instala el APK autónomo firmado:
   ```powershell
   cd .\TBJ.Mobile\TBJ.Mobile
   dotnet build -f net10.0-android36.1 -c Debug -p:EmbedAssembliesIntoApk=true -p:AndroidUseSharedRuntime=false
   & "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" install -r ".\bin\Debug\net10.0-android36.1\com.tbj.observabilidad.mobile-Signed.apk"
   ```
3. En el campo **Servidor** de la app, mantén `10.0.2.2` (es la dirección especial con la que el emulador accede al `localhost` de tu PC).

### 4.2. Desde un Teléfono Físico (vía Wi-Fi)
1. Instala el APK en el teléfono.
2. En el campo **Servidor**, ingresa la IP local de tu PC en la red Wi-Fi (ej. `192.168.18.75`).
3. Presiona **Probar** para confirmar conectividad con los puertos `7100` y `7102`.

---

## 5. Uso de la Aplicación

1. **Nombre y Apellido:** Ingresa los datos de la persona.
2. **Telemetría:** La aplicación resuelve de manera autónoma:
   * **IP Pública / Local:** Mediante consulta HTTP y fallback a interfaz de red.
   * **Coordenadas GPS:** Mediante el proveedor de geolocalización de alta precisión del dispositivo (`Latitude`, `Longitude`).
3. **Enviar datos a la base:**
   * La app solicita el token a `Auth API`.
   * Envía el payload a `MensajesGateway`.
   * Muestra un mensaje verde con el `EventId` y el offset del mensaje en Kafka.

---

## 6. Verificación en la Base de Datos

Para comprobar los registros guardados en PostgreSQL:

```powershell
docker exec -it tbj-postgis psql -U tbj -d tbj_observabilidad -c "SELECT event_id, first_name, last_name, ip_address, latitude, longitude, speed_kph, zone, source, inserted_at FROM telemetry.mobility_events WHERE source = 'mobile' ORDER BY inserted_at DESC LIMIT 5;"
```

También se pueden visualizar en tiempo real entrando a **CoreUI** en [http://localhost:7105/login](http://localhost:7105/login) (Usuario: `Superadmin` / Contraseña: `Passw0rd`) en el menú **Visualización**.
