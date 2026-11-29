# TBJ.Observabilidad

Plataforma de observabilidad de movilidad con .NET 10, Kafka, OpenTelemetry y PostgreSQL/PostGIS.

## Base de datos y recuperación

La base de desarrollo definida para este repositorio es `tbj_observabilidad`, expuesta en `localhost:5435` por `docker/docker-compose.postgres.yml` (`tbj` / `tbj_local_dev`). Los scripts de `database/scripts/` crean los esquemas, tablas, índices, vistas, roles y reglas iniciales. El seed agrega datos exclusivamente demostrativos.

La base se reconstruye con:

```powershell
docker compose -f docker/docker-compose.postgres.yml up -d
```

El contenedor ejecuta automáticamente los scripts ordenados cuando inicializa un volumen nuevo. En pgAdmin usa host `localhost`, puerto `5435`, base `tbj_observabilidad`, usuario `tbj` y contraseña `tbj_local_dev`. Los scripts son idempotentes para volver a aplicar cambios de esquema sobre una base existente:

```powershell
Get-ChildItem .\database\scripts\*.sql | Sort-Object Name | ForEach-Object { psql -h localhost -p 5435 -U tbj -d tbj_observabilidad -f $_.FullName }
```

Estos scripts recuperan el esquema y crean filas demo; no pueden recuperar registros eliminados sin un respaldo. No elimines el volumen para volver a inicializarlo.

## Servicios y herramientas

| Servicio | URL local | Función |
|---|---|---|
| CoreUI | <http://localhost:7105> | Menú: estado general, generación y visualización |
| Auth | <http://localhost:7100/swagger> | JWT demo |
| Generador | <http://localhost:7101/swagger> | Simulaciones configurables |
| MensajesGateway | <http://localhost:7102/swagger> | Validación, anonimización y publicación Kafka |
| Monitoreo | <http://localhost:7103/swagger> | Persistencia PostGIS y alertas |
| Graficador | <http://localhost:7104/swagger> | Consultas geoespaciales y proxy de observabilidad |
| PostgreSQL/PostGIS | `localhost:5435` | Datos espaciales y reglas |
| Prometheus / Grafana / Loki / Tempo | `7400 / 7401 / 7402 / 7403` | Métricas, dashboards, logs y trazas |
| Kafka / listener de host / Kafka UI | `7410 / 7411 / 7412` | Mensajería y diagnóstico |
| OTLP gRPC / HTTP | `4317 / 4318` | Entrada de telemetría |

Grafana provisiona PostGIS, Prometheus, Loki y Tempo. El dashboard de movilidad combina el mapa y las alertas de PostGIS con métricas; usa Explore para consultar logs y trazas. Kafka UI permite revisar `mobility.events.v1`. El menú Estado general consulta `/health` en las cinco APIs y enlaza Grafana, Prometheus y Kafka UI.

### Credenciales de desarrollo

| Componente | Usuario | Contraseña / acceso |
|---|---|---|
| Inicio de sesión de CoreUI / Auth | `Superadmin` | `Passw0rd` |
| Grafana | `Superadmin` | `Passw0rd` |
| PostgreSQL/PostGIS (`tbj_observabilidad`) | `tbj` | `tbj_local_dev` |
| Auth, Generador, MensajesGateway, Monitoreo y Graficador | — | JWT Bearer emitido por Auth; no tienen contraseñas individuales |
| Prometheus, Loki, Tempo, Kafka UI y Kafka | — | Sin autenticación configurada en el Compose local |

Estas son credenciales locales de demostración. El usuario persistido de Grafana fue actualizado en la instancia activa; su Compose declara el mismo usuario y contraseña para futuras inicializaciones. Las credenciales de Auth/Grafana no se sincronizan con Postgres. Los contenedores de aplicaciones no estaban levantados al hacer este cambio y no se iniciaron ni reiniciaron; la configuración de Auth se aplicará cuando se arranque manualmente.

## Arranque en un equipo nuevo

Requisitos: Git, Docker Desktop iniciado (motor Linux/WSL2) y PowerShell. El Compose de aplicaciones construye las imágenes con .NET 10 incluido en sus Dockerfiles; no hace falta instalar el SDK si se ejecuta todo dentro de Docker.

Desde la raíz del repositorio, el arranque completo es:

```powershell
.\scripts\iniciar-entorno.ps1 -WithApps
```

El script verifica Docker, inicia PostGIS, espera su estado saludable, aplica en orden los SQL idempotentes, inicia Kafka y la pila de observabilidad, espera que respondan y, con `-WithApps`, construye y arranca las cinco APIs y CoreUI y comprueba sus endpoints. Sin `-WithApps` deja arriba solo base de datos e infraestructura para que las aplicaciones se ejecuten desde Visual Studio. No borra volúmenes ni elimina datos. `-SkipDatabaseScripts` omite la aplicación SQL cuando se restaura un respaldo existente.

### Mover también los datos de la base

Los volúmenes de Docker son locales al equipo y no se copian junto al repositorio. En el equipo anterior exporta un dump y copia el archivo de respaldo de forma segura:

```powershell
.\scripts\exportar-bdd.ps1
```

En el equipo nuevo, clona el repositorio e inicializa infraestructura/base sin arrancar aplicaciones:

```powershell
.\scripts\iniciar-entorno.ps1
```

Después importa el archivo, confirmando que reemplazarás los objetos de `tbj_observabilidad`, y finalmente inicia las aplicaciones:

```powershell
.\scripts\importar-bdd.ps1 -InputPath .\backups\tbj_observabilidad_YYYYMMDD_HHMMSS.dump -ConfirmOverwrite
.\scripts\iniciar-entorno.ps1 -WithApps -SkipDatabaseScripts
```

El dump puede contener información personal: mantenlo fuera de Git y transpórtalo por un medio privado. La carpeta `backups/` está excluida en `.gitignore`. Los scripts SQL/seed sirven para recrear esquema y datos demo; no recuperan registros reales que no estén en un respaldo.

Para ejecución local desde el IDE, las configuraciones `appsettings.Development.json` conectan las aplicaciones a `localhost:5435` y Kafka a `localhost:7411`. Dentro de Docker, usan los DNS `postgres:5432` y `kafka:9092`.

## Flujo de generación y contrato móvil

CoreUI abre en `/login`: la ruta inicial `/` redirige allí si no existe una sesión. Después de autenticarse, muestra el estado de servicios. El router comparte un circuito interactivo para mantener `SessionState` al navegar entre login y el panel. En login, CoreUI conserva una bitácora visible por sesión con hora, URL Auth, resultado HTTP y errores de conectividad; también escribe en el logger del servidor. Auth registra solicitudes, rechazos y emisión/expiración de tokens. Por seguridad, ni CoreUI ni Auth registran el valor de contraseñas o JWT. CoreUI ofrece controles de cantidad, concurrencia e intervalo. **Cantidad** es el total solicitado (1–10 000); **concurrencia** limita las solicitudes simultáneas al Gateway (1–100), sin cambiar el total; **intervalo** es la pausa en milisegundos por tarea concurrente (0 envía a la máxima velocidad disponible). Los checks permiten incluir nombre, apellido, IP y tipo de dispositivo de forma independiente. Otros checks controlan por separado el HMAC para nombre/apellido e IP, ambos activos por defecto. Coordenadas, fecha, ruta, zona y velocidad sostienen el evento; latitud y longitud siempre se guardan para PostGIS aunque la interfaz las presente como no desactivables. En Visualización se puede elegir mapa, tabla, mapa y tabla o abrir Grafana; la tabla pagina 25 filas, limita el ancho al panel y abrevia hashes largos.

Al terminar, el aviso de éxito indica cuántos eventos aceptó el Generador/Gateway para procesamiento y muestra el identificador de simulación. La respuesta no confirma que ya estén insertados: el consumidor Monitoreo escribe cada evento en PostGIS de forma asíncrona. Comprueba la persistencia actualizando Visualización después de que Kafka y Monitoreo procesen la cola.

La app móvil puede publicar el mismo contrato en `POST http://localhost:7102/api/events` con JWT Bearer. Establece `source` en `mobile`, `deviceType` en `mobile` o `ipad`, y envía como mínimo `eventId`, `deviceId`, `routeId`, `occurredAt`, `latitude`, `longitude`, `speedKph` y `zone`. `firstName`, `lastName` e `ipAddress` son opcionales. `anonymizeName` y `anonymizeIp` tienen valor predeterminado `true`; el Gateway aplica HMAC-SHA-256 antes de publicar el evento en Kafka. La clave local está en `Privacy:HmacKey` y debe sustituirse por un secreto gestionado fuera de `appsettings` antes de cualquier despliegue real.

Ejemplo de payload móvil:

```json
{
  "eventId": "e2f9e314-50c8-4cf8-8e98-b38999f63b56",
  "deviceId": "mobile-01",
  "routeId": "ruta-centro",
  "occurredAt": "2026-11-28T14:30:00Z",
  "latitude": -0.215,
  "longitude": -78.50,
  "speedKph": 24.5,
  "zone": "Centro",
  "source": "mobile",
  "firstName": "Elena",
  "lastName": "Paredes",
  "ipAddress": "203.0.113.7",
  "deviceType": "ipad",
  "anonymizeName": true,
  "anonymizeIp": true
}
```

La generación usa `POST /api/simulations`; el consumidor Monitoreo procesa `mobility.events.v1`, persiste eventos y genera alertas sobre umbrales configurados. Todas las APIs protegidas aceptan el JWT obtenido de Auth con `Superadmin` / `Passw0rd`.

## Componentes y límites

- CoreUI incluye un mapa esquemático para revisión rápida; Grafana ofrece el panel Geomap con PostGIS.
- Kafka UI es una herramienta de diagnóstico, no una API de consumo de negocio.
- Los nombres, apellidos e IP aparecen anonimizados en Kafka y almacenamiento cuando se mantienen los checks activados. Desactivarlos conserva el valor enviado por el generador/cliente.
- Credenciales y claves incluidas son solo para desarrollo local; no las reutilices en producción.

## Cambios de interfaz y acceso — 28 de noviembre de 2026

- La hoja global de CoreUI adopta la paleta, tipografía, superficies, bordes y tablas del proyecto CoreFinanciero (`src/site.css`), adaptadas a las clases y navegación de TBJ.
- Se separó el formulario de acceso a `/login`; la portada queda como estado general y el menú lateral conserva las tres secciones solicitadas.
- Se explicaron cantidad, concurrencia e intervalo en la pantalla de generación. Al completarse la aceptación se presenta una notificación animada con el conteo y el ID; aclara que la persistencia de PostGIS ocurre después.
- La visualización limita la tabla a 25 filas por página, mantiene el scroll dentro de la tabla y abrevia hashes para evitar desbordes.
- Auth y Grafana quedaron configurados con `Superadmin` / `Passw0rd`. La instancia activa de Grafana se actualizó sin reiniciar servicios. No se levantaron contenedores de aplicaciones.
- La ruta de entrada `/` redirige directamente a `/login` cuando no hay JWT en la sesión; la página de login se conserva como vista independiente.
