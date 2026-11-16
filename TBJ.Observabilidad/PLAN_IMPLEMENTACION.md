# Plan de implementación para Codex

Implementa y conserva la arquitectura aprobada de `TBJ.Observabilidad` en .NET 10. Lee primero este archivo, `README.md` y los proyectos existentes. No accedas a otros repositorios ni controles del equipo: trabaja solamente en este directorio.

## Decisiones aprobadas

- Nombre: `TBJ.Observabilidad`; cinco servicios API (`Auth`, `Generador`, `MensajesGateway`, `Monitoreo`, `Graficador`) y CoreUI en Blazor.
- Puertos: APIs/UI 7100–7105; PostGIS 5435; Prometheus/Grafana/Loki/Tempo 7400–7403; Kafka 7410 y host listener 7411; Kafka UI 7412; OTLP 4317/4318.
- Todos los proyectos usan `net10.0`. PostgreSQL/PostGIS se inicializa con SQL puro, sin migraciones EF.
- Kafka está aislado junto al stack de observabilidad. La base PostGIS conserva Compose y red separados.

## Trabajo requerido

1. Termina una solución Visual Studio con carpetas lógicas y los seis ejecutables .NET 10.
2. Implementa contratos de evento de movilidad; el Generador acepta parámetros de concurrencia, cantidad, intervalo, zona y límites geográficos y emite datos válidos con telemetría OpenTelemetry.
3. Implementa el Gateway para producir y consumir Kafka con confirmación, cancelación y manejo de errores. El servicio Monitoreo debe validar eventos, guardar eventos/alertas en PostGIS y exponer consulta y reconocimiento de alertas.
4. Implementa Graficador para consultar datos geográficos, métricas Prometheus, trazas Tempo y logs Loki usando endpoints HTTP configurables. No accedas directamente a las bases internas de esos productos.
5. Añade emisión y validación JWT en Auth con credenciales de demostración documentadas como locales.
6. Completa CoreUI con control del simulador, tabla de alertas, mapa/listado geo y enlaces a Grafana; registra HttpClient para los endpoints desde appsettings.
7. Asegura que los seis Dockerfiles y Compose puedan construir/levantar con la topología documentada. Mantén todos los appsettings coherentes entre ejecución local y Docker.
8. Actualiza README con arranque, configuración de pgAdmin, endpoints, puertos, credenciales locales y limitaciones. No incluyas secretos reales.

## Criterios de cierre

- Todos los proyectos se agregan a la solución.
- La configuración JSON es válida y todos los puertos coinciden.
- No hay datos financieros ni referencias a la lógica de CoreFinanciero.
- No se agregan migraciones EF.
- La documentación identifica explícitamente los componentes que aún son demostrativos.
