# TBJ.Observabilidad

Plataforma de observabilidad de movilidad basada en .NET 10, Kafka, OpenTelemetry y PostgreSQL/PostGIS.

## Servicios y puertos

| Componente | Puerto local |
|---|---:|
| Auth.Api | 7100 |
| Generador.Api | 7101 |
| MensajesGateway.Api | 7102 |
| Monitoreo.Api | 7103 |
| Graficador.Api | 7104 |
| CoreUI (Blazor) | 7105 |
| PostgreSQL/PostGIS | 5435 |
| Prometheus / Grafana / Loki / Tempo | 7400 / 7401 / 7402 / 7403 |
| Kafka / Kafka externo / Kafka UI | 7410 / 7411 / 7412 |
| OTLP gRPC / HTTP | 4317 / 4318 |

Los puertos son parte de la topología local aprobada. La configuración no comprueba qué procesos están escuchando actualmente en Windows; si un puerto estuviera ocupado, cámbialo en el `ports` correspondiente y en el perfil local.

## Requisitos

- .NET SDK 10.0.
- Docker Desktop con Compose v2.
- Opcional: pgAdmin instalado en el host.

## Arranque local

Desde esta carpeta:

```powershell
docker compose -f docker/docker-compose.postgres.yml up -d
docker compose -f docker/docker-compose.observability.yml up -d
dotnet restore .\TBJ.Observabilidad.sln
dotnet build .\TBJ.Observabilidad.sln
```

Luego ejecutar APIs con sus perfiles de Visual Studio o `dotnet run --project src\Auth\Auth.Api --urls http://localhost:7100` (puertos 7101–7104 para las demás APIs; CoreUI usa 7105).

Para levantar las seis apps en contenedores, una vez iniciadas las redes/dependencias:

```powershell
docker compose -f docker/docker-compose.apps.yml up --build -d
```

## pgAdmin existente: registrar PostGIS sin tocar PostgreSQL 5432

1. Arranca únicamente `docker-compose.postgres.yml`; publica el contenedor en `localhost:5435` y no altera el servidor local de `5432`.
2. En pgAdmin, clic derecho en **Servers → Register → Server**.
3. En **General**, usa un nombre identificable, por ejemplo `TBJ PostGIS (5435)`.
4. En **Connection**, configura Host `localhost`, Port `5435`, Maintenance database `tbj_observabilidad`, Username `tbj`, Password `tbj_local_dev`; activa **Save password** si lo deseas.
5. Guarda. El servidor previo de `5432` queda como una conexión distinta e intacta.

Las credenciales incluidas son solo para desarrollo local. Antes de desplegar, reemplázalas por secretos gestionados fuera del repositorio.

## Base de datos

Ejecuta en orden `database/scripts/01_init_extensions.sql`, `02_schema.sql` y `03_seed.sql` contra `tbj_observabilidad`. No se usan migraciones de Entity Framework.

## Observabilidad

- Grafana: <http://localhost:7401> (`admin` / `tbj_local_dev`).
- Prometheus: <http://localhost:7400>.
- Kafka UI: <http://localhost:7412>.
- OpenTelemetry Collector recibe OTLP gRPC/HTTP en `4317`/`4318`.
- Los servicios Docker resuelven dependencias usando nombres de servicio Docker; las aplicaciones locales usan `localhost` según `appsettings.Development.json`.
- Graficador consulta Prometheus, Tempo y Loki únicamente por sus endpoints HTTP configurados; no lee sus bases internas.

## Rutas API principales

| Servicio | Rutas |
|---|---|
| Auth | `POST /api/auth/token` (demo), `GET /api/auth/validate` |
| Generador | `POST /api/simulations` (`X-Event-Count`, `X-Concurrency`, `X-Interval-Ms` opcionales) |
| MensajesGateway | `POST /api/events`, `GET /api/messages/next` (inspección diagnóstica) |
| Monitoreo | `GET /api/alerts`, `POST /api/alerts/{id}/acknowledge` |
| Graficador | `GET /api/geo/events`, `GET /api/observability/{prometheus,tempo,loki}` |

La cuenta demo es `demo` / `tbj-local-demo`. Las rutas de operación requieren JWT Bearer; `GET /health` permanece abierto para comprobaciones básicas. El mapa de CoreUI muestra un plano esquemático; Grafana tiene un panel Geomap conectado a PostGIS para cartografía.

## Comando para continuar con Codex

El plan ejecutable está en `PLAN_IMPLEMENTACION.md`. Desde PowerShell, en la raíz de este proyecto:

```powershell
./scripts/codex-implementar.ps1
```

El script invoca `codex exec` con ese plan y el directorio del repositorio. Requiere que Codex CLI esté instalado e iniciado; también puede abrirse esta carpeta directamente en Codex y pedirle que siga `PLAN_IMPLEMENTACION.md`.

La bitácora de decisiones, componentes, puertos y límites actuales está en `IMPLEMENTACION_TBJ.md`.

## Límites y componentes demostrativos

La solución deja configurados los seis hosts, endpoints base, persistencia SQL, topología Docker y pipeline OTLP. El usuario `demo`, la clave JWT local, las credenciales de PostgreSQL/Grafana, los datos semilla, las reglas de velocidad, el mapa esquemático de CoreUI y los paneles de Grafana son demostrativos y no son secretos ni configuración productiva. Antes de usarla como despliegue productivo se deben completar y endurecer las reglas de negocio específicas, la autenticación de usuarios/roles, la retención y control de acceso de Grafana, las credenciales de infraestructura y la estrategia de resiliencia de Kafka.
