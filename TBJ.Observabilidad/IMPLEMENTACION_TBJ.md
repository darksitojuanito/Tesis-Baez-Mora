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

- Actividad muestra la última prueba. El recorrido interactivo usa tasas globales de Prometheus de 30 segundos. Los enlaces discontinuos indican relaciones sin medición directa. Los puntos animados representan tráfico agregado.
- La campana muestra hasta 30 avisos de inicio y fin y agrupa por minuto las capturas sin protección explícita de las últimas 24 h. No muestra los datos personales. La lectura se recuerda por pestaña.
- Zonas admite selección múltiple. Cada polígono calcula estadísticas independientes, incluido el borde. El total elimina duplicados por intersección. Se dibujan como máximo los 500 puntos más alejados por zona. Se requieren ocho capturas para identificar atípicos.
- Datos → Limpiar BDD afecta a todos los eventos y alertas de la base compartida, incluidos los móviles. Requiere Superadmin (configurable con TBJ_CLEANUP_USER), confirmar LIMPIAR y ausencia de pruebas en curso y pendientes del grupo Kafka. Detener las fuentes externas antes de limpiar. Los mensajes futuros pueden volver a poblar la base. Conserva reglas, zonas, configuraciones, ejecuciones y muestras históricas. No purga el registro Kafka.
- Comparar permite elegir dos ejecuciones cerradas del generador automático entre las 100 más recientes. La variación relativa es 100 × (B − A) / A, omitida si A es cero o falta un valor. El PDF resume los resultados y gráficos. Excel contiene siete hojas con resumen, muestras, recursos por instancia y configuración. Las medias de recursos son promedios de los totales muestreados. Una ejecución manual convencional no guarda este historial.

Para comprobar las regresiones desde lab, ejecutar python -m unittest test_dashboard con el entorno virtual del laboratorio y PostGIS disponible. Las pruebas SQL trabajan en tablas temporales de la conexión y revierten la transacción.

## Pantallas independientes y reglas de recursos

Inicia desde Visual Studio con Docker Desktop disponible. En Windows y Development, CoreUI prepara la infraestructura, supervisa el controlador local en 7110 y reintenta su inicio con espera creciente ante rechazo de conexión. Un bloqueo de Windows impide dos arranques automáticos simultáneos. No cierra procesos ajenos ni inicia las aplicaciones Docker. Una prueba interrumpida queda identificada en el historial.

La ruta /visualizacion muestra el resumen. Las rutas hijas actividad, datos, recursos, zonas, privacidad, comparar, recorrido y grafana tienen su propia página y lectura. El botón Actualizar vuelve a leer la página actual. La siguiente lectura se programa 15 segundos después de finalizar la anterior. Al salir se cancela la lectura y se descartan respuestas tardías. La campana es global. Se solicitan confirmaciones para acciones que cambian datos. Las zonas usan un identificador de operación y una revisión para distinguir guardados repetidos o concurrentes de errores al recargar estadísticas.

### Configuración de alertas

En /configuracion/alertas selecciona Visual Studio o Docker. Cada servicio admite reglas independientes para CPU y RAM, incluso una en porcentaje y otra en valor absoluto. Los valores iniciales son referencias de 1 núcleo y 512 MiB, 75 % de advertencia, 90 % crítico y margen de 5 puntos. Son parámetros de laboratorio ajustables, no recomendaciones de producción.

- Porcentaje = consumo × 100 / referencia. En Docker prevalece el límite efectivo de cada réplica cuando existe. La referencia en desarrollo no limita al proceso.
- Valores absolutos usan núcleos y MiB. Al cambiar de unidad la pantalla convierte los valores usando la referencia del formulario. Comprueba los límites efectivos de Docker antes de guardar.
- Una advertencia exige dos muestras consecutivas. Un valor igual al crítico cuenta como crítico. Para bajar de nivel debe pasar el margen de recuperación durante dos lecturas. La peor severidad entre réplicas determina el color del servicio. Una medición ausente se muestra en gris.
- El controlador muestrea independientemente de la navegación. Las transiciones quedan registradas y aparecen en la campana con nivel, servicio, consumo, umbral y fecha de Ecuador. Los indicadores de flujo siguen siendo promedios de 30 segundos. La configuración queda bloqueada durante una ejecución y se registra su revisión.
- Limpiar BDD también elimina avisos y estados de recursos. Conserva las versiones de reglas y las mediciones históricas. Si la condición continúa puede producir un nuevo aviso.

Las donas muestran composición por origen, dispositivo, severidad, estado, privacidad y distribución espacial. Las series temporales se conservan para evolución. Los gráficos de Datos se calculan sobre los registros cargados y Zonas sobre todas las capturas del período.

### Verificación

Desde lab, ejecutar python -m unittest con el entorno del laboratorio y PostGIS. Para el ensayo aislado del frontend usar python check_views.py con Playwright y Chromium instalados. El ensayo utiliza respuestas simuladas, comprueba la navegación rápida, cambios de unidades, cancelación de limpieza y tres ciclos de refresco conservando el foco y el borrador.

### Precisión y alertas · prueba del 7 de diciembre de 2026

Gateway y Monitoreo inicializan a cero sus contadores de flujo y los exportan cada 2 segundos por defecto (OpenTelemetry:MetricsIntervalMs). Prometheus consulta el colector cada 3 segundos y calcula tasas sobre 30 segundos. CoreUI refresca la vista cada 15 segundos. Las tasas son promedios, no conteos de una ejecución. En la prueba local con servicios previamente iniciados hubo muestras positivas de publicación y persistencia a los 3 segundos de confirmar el inicio. Este tiempo depende del momento del muestreo y del arranque.

El generador automático usa turnos de un segundo anclados al inicio, también para incrementos escalonados. Guarda planned y unsent, manteniendo el límite de cuatro solicitudes en vuelo. El experimento 70cc3a0e-ca3f-4520-b75f-83811a5435f7 produjo 120 de 120 eventos únicos con protección de nombres e IP, sin pendientes y p95 de 25 ms. La ejecución anterior produjo 118 de 120.

Con un umbral de CPU temporal de 0,025 núcleos en Graficador, las consultas de lectura produjeron un aviso crítico a las 19:01:01 y una recuperación a las 19:01:46 tras retirar la carga. La regla permaneció fija hasta la recuperación. La simulación manual d08b3c28-d685-41d3-8959-69ad7b19d0a1 generó un evento ficticio sin HMAC con IP de documentación. Se verificaron los tres contadores y el aviso en la campana. Las reglas originales y ambos controles de protección quedaron restaurados.

### Total del generador automático

La vista calcula el objetivo antes de confirmar. Constante admite 1 a 100 eventos por segundo. Con 5 minutos y 100 eventos/s el objetivo es 30.000. Para una cantidad fija como 1.000, usar Cantidad en el generador manual. Escalonado suma los eventos de cada etapa y respeta el máximo y la duración parcial de la última etapa. Hasta detener solo estima el primer minuto. Las alertas de entrega no afectan al volumen. El panel separa el objetivo de los intentos, confirmaciones y escrituras reales.

## Actualización del 7 de diciembre de 2026 · Historial y diagnóstico

En **Datos → Limpiar BDD**, el administrador confirma los totales antes de borrar eventos y alertas. Si hay simulaciones activas, Kafka pendiente o cambios en los totales, se cancela. La misma transacción marca las pruebas terminadas con `lab.experiments.archived_at` y conserva sus resultados y `lab.samples`. El historial mantiene agregados y muestras. No recupera ubicaciones borradas. Una limpieza SQL manual fuera del controlador no activa este flujo.

**Comparar → Mostrar → Historial** consulta `GET /history` y carga las muestras de la prueba elegida. Para comparar o exportar se necesitan dos ejecuciones finalizadas sin archivar. Los gráficos circulares se centran sobre sus leyendas y pasan de 124 a 186 px, ajustándose al ancho disponible.

**Desarrollo** usa Auth (7100, JWT), Generador (7101), MensajesGateway (7102, HMAC configurable antes de Kafka), Monitoreo (7103, consumo y persistencia), Graficador (7104, consulta), CoreUI (7105, refresco cada 15 s) y laboratorio (7110, recursos, reglas e historial). Kafka (7411) transporta mobility.events.v1 con ZooKeeper y Kafka UI (7412). PostGIS (5435) guarda los eventos en tbj_observabilidad. Tras actualizar Python, reiniciar una vez el controlador visual y recompilar CoreUI. El arranque habitual de CoreUI reutiliza el controlador si ya está vivo.

[Grafana local](http://localhost:7401/d/tbj-mobility-overview) muestra diez paneles. PostGIS alimenta mapa, alertas y cuatro series de laboratorio (CPU, RAM, p95 y alertas por muestra), incluidas pruebas archivadas dentro del período. Sin experimentos en ese intervalo pueden quedar vacías. Prometheus (7400) consulta el Collector cada 3 s. Muestra disponibilidad de objetivos y tasas de publicación, bytes y persistencia en ventanas de 30 s. El Collector recibe OTLP por 4317/4318, envía logs a Loki (7402) y trazas a Tempo (7403). En Grafana, Explorar permite consultar estas dos fuentes. La salud de Grafana por sí sola no confirma recepción de telemetría.
