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
- Base separada por dominios: `telemetry`, `monitoring`, `simulation`, `reporting` e `infra`; eventos idempotentes, alertas deduplicadas y ejecuciones de simulación trazables.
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
- En la entrega inicial no se ejecutaron restore/build ni Docker Compose; la validación de integración se registra en la actualización siguiente.

## Actualización de recuperación e integración — 28 de noviembre de 2026

- Se reconstruyó una instancia local de `tbj_observabilidad` en PostGIS por el puerto `5435`; contiene el esquema y filas demo. No había evidencia de un respaldo de los datos borrados.
- CoreUI ahora ofrece las pestañas Estado general, Generación de datos y Visualización. El estado consulta `/health` en las cinco APIs. En generación, nombre, apellido, IP y tipo de dispositivo se seleccionan por separado; visualización permite elegir mapa, tabla, ambos o abrir Grafana.
- Los eventos incluyen nombre, apellido, IP y tipo de dispositivo. El Gateway aplica HMAC-SHA-256 antes de publicar a Kafka por defecto; `POST /api/events` también sirve para los envíos de apps móviles autenticadas.
- Se probó el flujo de generación y el ingreso móvil a través de Kafka hasta PostGIS; los tres valores personales probados quedaron almacenados como hashes de 64 caracteres.
- Se corrigieron las cadenas de conexión para utilizar PostGIS en local y Docker, y se verificaron los cuatro datasources de Grafana.
- `dotnet build` finalizó con cero advertencias y cero errores; los tres archivos Compose pasaron validación y las rutas principales respondieron durante la comprobación de integración.

## Actualización de acceso y experiencia de usuario — 28 de noviembre de 2026

- Se separó el acceso en `/login`; la portada muestra el estado de los microservicios y el menú lateral conserva Estado general, Generación de datos y Visualización.
- Se aplicó a CoreUI una adaptación de la hoja `CoreFinanciero/src/UI/CoreUI.Shared/wwwroot/css/site.css`: paleta, fondos, tipografía, superficies, controles y estilo de tabla. Se mantuvieron las clases/componentes propios de TBJ.
- Generación ahora explica cantidad (total), concurrencia (solicitudes al mismo tiempo) e intervalo (pausa por tarea). Conserva los checks de campos y anonimización, y muestra un toast animado con la cantidad aceptada y el identificador de simulación. La interfaz indica que la escritura en PostGIS es asíncrona.
- Visualización pagina los eventos en grupos de 25; el desplazamiento horizontal queda dentro de la tabla y los valores hash se abrevian en pantalla.
- Auth en configuración local y Docker usa la cuenta `Superadmin` / `Passw0rd`; se eliminó la antigua referencia a `demo` / `tbj-local-demo` del README.
- Grafana provisiona esa misma cuenta en Compose. La instancia actualmente activa se verificó y se actualizó mediante su API Admin sin reinicio; se comprobó el nuevo inicio de sesión. PostgreSQL conserva `tbj` / `tbj_local_dev` y los componentes que no implementan autenticación no recibieron credenciales inventadas.
- En esta actualización no se levantó, reconstruyó ni reinició ningún contenedor. Los contenedores de aplicaciones no estaban en ejecución, así que los ajustes de Auth en Compose/appsettings se aplicarán cuando se inicien manualmente.
- CoreUI compiló aisladamente con cero advertencias y cero errores; los cuatro appsettings revisados son JSON válido y `git diff --check` no encontró errores de espacios.
- La compilación de toda la solución chocó con archivos DLL bloqueados por procesos locales ya activos (Auth, Generador, Gateway, Monitoreo, Graficador y CoreUI). Se interrumpió la compilación sin cerrar esos procesos. No se ejecutaron pruebas ni comandos Compose.
- Si quedan procesos .NET locales ejecutando una versión anterior, Auth mantendrá en memoria la configuración con la que arrancó; será necesario reiniciar manualmente ese proceso para usar la nueva credencial. Los contenedores de aplicaciones siguen detenidos.

## Ajuste de ruta de entrada — 28 de noviembre de 2026

- Se protegió la ruta `/`: sin una sesión JWT navega inmediatamente a `/login`, que sigue siendo una página independiente. Tras iniciar sesión vuelve a `/` y muestra el panel general.
- Se agregó en login una bitácora visible de CoreUI por sesión (intento, URL de Auth, resultado HTTP y excepciones de red), más registro estructurado con `ILogger`. No incluye contraseña ni JWT.
- Al diagnosticar, `localhost:7100` (Auth) y `localhost:7105` (CoreUI) rechazaban la conexión; no había servicios escuchando en esos puertos. La UI ahora identifica la URL de Auth y muestra un error/registro explícito si no puede conectar o si las credenciales son rechazadas. No se iniciaron servicios ni contenedores.

## Corrección de sesión y trazas de autenticación — 28 de noviembre de 2026

- La respuesta HTTP 200 y la emisión del token llegaban correctamente, pero la navegación perdía la sesión porque cada página montaba su propio límite `InteractiveServer`. Se movió el modo interactivo a `Routes` y se retiró de las páginas individuales para compartir el `SessionState` durante navegación interna.
- Auth registra en su logger las solicitudes, credenciales rechazadas y JWT emitidos con hora de expiración. Por seguridad no escribe el valor bearer en el log; CoreUI recibe el token en la respuesta HTTP y lo mantiene en la sesión.
- CoreUI y Auth.Api compilaron aisladamente con cero advertencias y cero errores. No se iniciaron ni reiniciaron procesos ni contenedores.

## Preparación reproducible para cambio de equipo — 28 de noviembre de 2026

- Se añadió `scripts/iniciar-entorno.ps1`: verifica Docker Desktop/Compose, inicia PostgreSQL/PostGIS, espera healthcheck, reaplica SQL en orden, levanta Kafka/observabilidad y comprueba endpoints. `-WithApps` construye e inicia las APIs/CoreUI; por defecto solo inicia infraestructura. Nunca elimina volúmenes.
- Se añadieron `scripts/exportar-bdd.ps1` y `scripts/importar-bdd.ps1` para mover la base real entre equipos. Restaurar exige `-ConfirmOverwrite` porque reemplaza objetos existentes; los dumps y la carpeta `backups/` quedan fuera de Git.
- README documenta requisitos, comandos y orden de migración. Los tres Compose pasaron `docker compose config --quiet`; los scripts PowerShell pasaron análisis sintáctico. No se ejecutaron scripts SQL ni se inició/reinició contenedor alguno.

## Integración de TBJ.Mobile con backend local — 30 de noviembre de 2026

- Se revisó el commit `c71a78b6e3525dd14ad47d9f7f7fc5e1581c7f14`. La app Android autentica contra Auth, publica `source=mobile` en MensajesGateway y recibe confirmación Kafka; Monitoreo inserta luego en `telemetry.mobility_events` y CoreUI puede consultarlo.
- Se añadió acceso interactivo en MAUI: contraseña no embebida ni persistida, bearer solo en memoria. Los checks HMAC de nombre/apellido e IP parten activos y el éxito ya no muestra PII original. La interfaz diferencia IP pública e IP local de respaldo.
- Se eliminó el Android SDK absoluto del proyecto, se añadió `TBJ.Mobile/NuGet.Config` para NuGet.org y el script `TBJ.Mobile/scripts/build-android.ps1` compila e instala de forma opcional por ADB.
- Se actualizó la guía móvil con el flujo físico, firewall limitado a la subred privada, instalación, SQL y comprobación en CoreUI. Se sustituyeron los controles MAUI `Frame` obsoletos por `Border`.
- `build-android.ps1` generó APK firmado para `net10.0-android36.1`, sin advertencias ni errores. No había teléfono autorizado conectado; por eso no se instaló ni se realizó envío real. No se iniciaron ni reiniciaron servicios o contenedores.

## Hora local y trazabilidad del flujo — 30 de noviembre de 2026

- CoreUI muestra fechas de eventos y alertas en hora de Ecuador (UTC−5); PostGIS conserva `timestamptz` y el orden cronológico en UTC. La tabla identifica además la fuente (`Móvil` o `Generador`).
- Visualización explica el recorrido Generador/app móvil → Auth (autenticación móvil) → MensajesGateway → Kafka → Monitoreo → PostGIS → Graficador → CoreUI, y diferencia la confirmación de Kafka del guardado asíncrono.
- `GET /api/operations/ingestion` (JWT) informa las publicaciones Kafka confirmadas desde el inicio de MensajesGateway, el instante UTC más reciente y el resumen por fuente; no devuelve datos personales.
- `GET /api/operations/persistence` (JWT) informa estado del worker/consumidor, disponibilidad de PostGIS, total histórico persistido y último guardado por fuente. El endpoint consulta agregados de `inserted_at`; no devuelve payloads ni PII.
- Visualización actualiza cada diez segundos la salud de APIs y la actividad de recepción/persistencia por separado. La ausencia de tráfico se muestra como inactividad y no como caída del servicio. Grafana, Prometheus, Loki, Tempo y Kafka UI quedan descritos y enlazados como herramientas técnicas.

## Laboratorio de carga, privacidad y recursos — diciembre de 2026

En **Generación** se pueden iniciar y detener perfiles constantes o escalonados que continúan al navegar. En **Visualización**, la vista se renueva cada 15 segundos y el dashboard incluye actividad por tramo, límites efectivos, polígonos, protección por campo y comparación de dos ejecuciones cerradas. El controlador guarda perfiles, configuración y muestras en PostGIS; bloquea los ajustes durante la generación y su cierre.

El perfil Docker es de activación explícita. Usa puertos 7210–7215 y un tópico propio con cuatro particiones para experimentar con réplicas. El modo F5 usa los puertos habituales. La [guía del laboratorio](lab/README.md) detalla comandos, métricas, umbrales iniciales, controles del teléfono y procedimiento de comparación.

### Inicio del laboratorio desde Visual Studio
Con Docker Desktop activo y la base ya inicializada, F5 en CoreUI (Windows, Development) prepara PostGIS, Kafka y observabilidad y reutiliza el controlador visual en 7110. Python instala dependencias al crear el entorno o cambiar requirements.txt. Las aplicaciones siguen en Visual Studio. El inicio es asíncrono y puede tardar si los contenedores estaban apagados. Consulta los registros de CoreUI y %LOCALAPPDATA%\TBJ-Laboratorio\error.log. Para omitirlo configura Lab__AutoStart=false. El modo DockerLab sigue siendo manual.

### Visualización y comparación de pruebas en CoreUI

En desarrollo, abrir Docker Desktop y usar F5 con las cinco APIs y CoreUI. El controlador Python en 7110 toma muestras de los procesos del proyecto en los puertos 7100–7105. CPU se expresa en núcleos usados durante una ventana de 450 ms y RAM en MiB residentes. Los gráficos refrescan cada 15 s. La vista Docker consulta solo el proyecto tbj-laboratorio y no inicia contenedores. Solo el controlador en modo Docker permite modificar los límites y las réplicas entre pruebas.

- Actividad muestra la última prueba. El recorrido interactivo usa tasas globales de Prometheus de dos minutos. Los enlaces discontinuos indican relaciones sin medición directa. Los puntos animados representan tráfico agregado.
- La campana muestra hasta 30 avisos de inicio y fin y agrupa por minuto las capturas sin protección explícita de las últimas 24 h. No muestra los datos personales. La lectura se recuerda por pestaña.
- Zonas admite selección múltiple. Cada polígono calcula estadísticas independientes, incluido el borde. El total elimina duplicados por intersección. Se dibujan como máximo los 500 puntos más alejados por zona. Se requieren ocho capturas para identificar atípicos.
- Datos → Limpiar BDD afecta a todos los eventos y alertas de la base compartida, incluidos los móviles. Requiere Superadmin (configurable con TBJ_CLEANUP_USER), confirmar LIMPIAR y ausencia de pruebas en curso y pendientes del grupo Kafka. Detener las fuentes externas antes de limpiar. Los mensajes futuros pueden volver a poblar la base. Conserva reglas, zonas, configuraciones, ejecuciones y muestras históricas. No purga el registro Kafka.
- Comparar permite elegir dos ejecuciones cerradas del generador automático entre las 100 más recientes. La variación relativa es 100 × (B − A) / A, omitida si A es cero o falta un valor. El PDF resume los resultados y gráficos. Excel contiene siete hojas con resumen, muestras, recursos por instancia y configuración. Las medias de recursos son promedios de los totales muestreados. Una ejecución manual convencional no guarda este historial.

Para comprobar las regresiones desde lab, ejecutar python -m unittest test_dashboard con el entorno virtual del laboratorio y PostGIS disponible. Las pruebas SQL trabajan en tablas temporales de la conexión y revierten la transacción.
