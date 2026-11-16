# Bitácora de implementación — TBJ.Observabilidad

**Fecha:** 16 de noviembre de 2026  
**Decisiones aprobadas:** nombre `TBJ.Observabilidad`; .NET 10 para todos; puertos 7100–7105 y los puertos de infraestructura propuestos; Kafka en el Compose de observabilidad.

## Entregables incorporados

- `TBJ.Observabilidad.sln`, con carpetas de solución para Servicios, cada microservicio y UI; los proyectos usan `net10.0` mediante `Directory.Build.props`.
- Seis ejecutables: Auth, Generador, MensajesGateway, Monitoreo, Graficador y CoreUI Blazor.
- JWT demo: Auth emite tokens; las rutas de operación de los otros cuatro APIs requieren Bearer. CoreUI ofrece inicio de sesión de demostración. La firma se configura localmente en `appsettings.json` y se debe reemplazar antes de cualquier despliegue.
- Generador: endpoint `POST /api/simulations`, parámetros por payload y cabeceras `X-Event-Count`, `X-Concurrency`, `X-Interval-Ms`; envía eventos concurrentes al Gateway. OpenTelemetry para trazas, métricas y logs.
- MensajesGateway: publica eventos en `mobility.events.v1` y expone una lectura diagnóstica de Kafka.
- Monitoreo: consume Kafka, valida coordenadas/velocidad, guarda eventos en PostGIS y crea alertas sobre el umbral parametrizado; permite consultar y reconocer alertas.
- Graficador: expone posiciones GPS y proxy de consultas para Prometheus, Tempo y Loki.
- CoreUI: login, simulación, alertas, tabla de eventos y mapa esquemático; enlace a Grafana.
- SQL puro en `database/scripts/`; sin migraciones EF. Compose separados para PostGIS, observabilidad y las aplicaciones; Collector y provisioning de Grafana con Prometheus, Loki, Tempo y PostGIS.
- Comando de Codex disponible en `scripts/codex-implementar.ps1`, guiado por `PLAN_IMPLEMENTACION.md`.

## Puertos registrados

| Componente | Host |
|---|---:|
| APIs Auth / Generador / Gateway / Monitoreo / Graficador | 7100–7104 |
| CoreUI | 7105 |
| PostgreSQL/PostGIS | 5435 |
| Prometheus / Grafana / Loki / Tempo | 7400 / 7401 / 7402 / 7403 |
| Kafka / listener de host / Kafka UI | 7410 / 7411 / 7412 |
| OTLP gRPC / HTTP | 4317 / 4318 |

## Puesta en marcha local

Ejecutar en este orden desde `TBJ.Observabilidad`:

```powershell
docker compose -f docker/docker-compose.postgres.yml up -d
docker compose -f docker/docker-compose.observability.yml up -d
dotnet restore .\TBJ.Observabilidad.sln
dotnet build .\TBJ.Observabilidad.sln
docker compose -f docker/docker-compose.apps.yml up --build -d
```

En las opciones de desarrollo, correr APIs en el rango 7100–7105. Las migraciones no se usan; en bases ya creadas, aplicar los scripts manualmente en orden. La inicialización automática de Postgres solo procesa scripts cuando el volumen está vacío.

## Límites pendientes antes de producción

- Credenciales, contraseña JWT y Grafana son exclusivamente valores demo locales; migrarlos a un almacén de secretos y rotarlos.
- Auth contiene una sola cuenta demo en memoria lógica; conectar un proveedor de identidad/usuarios, roles y políticas reales.
- El endpoint `/api/messages/next` es para inspección y usa un grupo Kafka de diagnóstico; no es una API de consumo de negocio.
- El mapa de CoreUI es un plano esquemático; Grafana usa el panel Geomap para cartografía con conexión al PostGIS.
- Las tolerancias de umbral, retención de telemetría y reglas de anomalías necesitan validación con datos del proyecto de titulación.
- Los Compose permiten inicio separado, pero `docker-compose.apps.yml` requiere que las redes externas PostGIS y observabilidad ya existan. Por ello se inicia después de los otros dos.
- No se ejecutaron restore/build ni Docker Compose en esta entrega; la disponibilidad de paquetes e imágenes y compatibilidad en el host debe confirmarse al levantar localmente.
