# Laboratorio de observabilidad TBJ

## Arranque en Windows

Se requiere Python 3.10 o posterior, Docker Desktop con Compose v2.24.4 o posterior y la base TBJ con PostGIS. Desde TBJ.Observabilidad, prepara la infraestructura existente con `./scripts/iniciar-entorno.ps1 -SkipDatabaseScripts`. Para una instalación nueva usa el script sin ese modificador para crear el esquema. El controlador añade el esquema `lab` de forma idempotente.

**Desarrollo con F5.** Inicia las cinco APIs y CoreUI con Visual Studio. Con Docker Desktop activo y la base inicializada, CoreUI en Development (Windows) ejecuta automáticamente `laboratorio.ps1 -Auto` en segundo plano. Compilar sin ejecutar no inicia servicios. Comprueba http://127.0.0.1:7110/health. Para omitir el arranque usa `Lab__AutoStart=false`. Abre http://localhost:7105. El controlador usa el generador y las credenciales de sesión de CoreUI. Las operaciones por contenedor se habilitan al seleccionar el laboratorio Docker.

**Experimentos Docker.** Después de finalizar la ejecución, detén CoreUI y cierra el controlador manual con Ctrl+C. Si arrancó oculto, identifica el proceso Python que escucha en 7110 con `Get-NetTCPConnection -LocalPort 7110 -State Listen` y verifica que corresponde a lab/server.py antes de cerrarlo. Ejecuta `./scripts/laboratorio.ps1 -DockerLab` y abre http://localhost:7215. El perfil reserva 7210–7215 en loopback, usa un tópico de cuatro particiones y el grupo tbj-lab-monitoring. La entrada HTTP se conserva al escalar. Para Android sobre USB usa `adb reverse tcp:7100 tcp:7210` y `adb reverse tcp:7102 tcp:7212`; el servidor móvil sigue siendo 127.0.0.1. Al regresar a F5 reenvía a los puertos 7100 y 7102 de la PC.

El controlador corre en la PC y escucha en 127.0.0.1:7110. CoreUI llama desde el servidor; Docker Desktop usa host.docker.internal. En modo Docker además del JWT se exige una clave aleatoria por arranque que el script entrega a CoreUI. Los permisos Docker permanecen en la PC. El ejemplo requiere el motor Linux y las redes externas del proyecto. Para otra conexión PostGIS configura TBJ_LAB_DSN. Para sesiones largas configura TBJ_WORKER_USER y TBJ_WORKER_PASSWORD si cambiaste la cuenta demo.

## Una demostración reproducible

1. En **Visualización → Recursos**, selecciona Monitoreo y aplica 1 CPU, 512 MiB y una réplica. El laboratorio contrasta los límites con Docker. Antes de generar, verifica que el número de consumidores asignados coincida con el de réplicas. Gateway y Monitoreo admiten de una a cuatro copias. Las demás aplicaciones usan una instancia.
2. En **Generación → Generador automático**, selecciona campos y controles HMAC, una duración y un perfil. Como ejemplo escalonado, comienza en 5 eventos/s, aumenta en 5 cada 15 s y fija el máximo en 20. El controlador envía lotes por segundo al generador existente con hasta cuatro lotes en vuelo. Los lotes se programan desde el instante inicial con reloj monotónico. Si hay retrasos se recuperan los turnos pendientes dentro del plazo, sin superar cuatro lotes en vuelo. Una ejecución temporizada que no alcance el objetivo se registra como parcial. La tasa real aparece en la comparación.
3. **Recorrido** muestra tasas de Prometheus sobre 30 segundos, separadas por origen y tópico. Un guion indica que falta una muestra. El tráfico de la última ejecución se calcula por diferencias entre sus muestras; tener Kafka confirmado y tener el evento persistido son mediciones de dos etapas distintas.
4. El botón **Detener** cierra la emisión y espera a los lotes pendientes. Después hay hasta 30 s para conciliar los eventos confirmados con los persistidos. Una diferencia o un lote fallido deja el estado **Parcial**. Si se reinicia el controlador, las ejecuciones abiertas quedan **Interrumpidas** y conservan las muestras guardadas.
5. Al cerrar la primera prueba, aplica dos réplicas de Monitoreo y repite los parámetros. En **Comparar**, selecciona ambas ejecuciones. Compara tasa real, percentil 95 de demora, CPU, memoria, pendientes, asignación de consumidores y alertas. La base compartida permite identificar actividad móvil simultánea durante cada intervalo.

## Preguntas de la tesis y criterios de lectura

| Problema observable | Evidencia |
|---|---|
| El teléfono obtiene confirmación, pero la tabla tarda en mostrar el evento | Diferencia entre publicaciones y escrituras, retraso del grupo Kafka y p95 de recepción en Gateway a inserción en PostGIS. |
| Aumenta la carga y cae la tasa real | Comparar consumo por réplica, límites efectivos, lotes fallidos, tráfico y demoras a igual perfil. |
| Se desconoce qué datos personales atraviesan el sistema | Gateway registra la decisión de protección al recibir el evento y aplica HMAC antes de publicar. El dashboard cuenta los campos de los eventos persistidos por decisión, los ausentes y los históricos desconocidos. HMAC seudonimiza identificadores; las coordenadas conservan precisión. |
| Una captura parece alejada en el mapa | Seleccionar zona y período, revisar tamaño de muestra, centro del grupo, distancia y umbral. |

Las alertas del laboratorio se activan tras dos muestras consecutivas que superan o igualan su umbral y se recuperan con una muestra por debajo. Los valores iniciales son 85 % del límite de CPU o RAM, 100 mensajes pendientes y 2000 ms de demora p95. Los umbrales se guardan con el perfil. El p95 resume los eventos de la ejecución que ya llegaron a PostGIS. Kafka entrega el desfase del grupo completo. Una métrica ausente se muestra sin valor. Las muestras registran alertas activas para comparar pruebas después.

El panel **Zonas** permite dibujar, nombrar y guardar un polígono. Guardar con el mismo nombre actualiza el perímetro. PostGIS incluye la frontera y evalúa cada zona por separado; una captura puede pertenecer a zonas superpuestas. La ventana se basa en la hora del evento. En el entorno de Quito se obtiene la mediana geométrica sobre las coordenadas y se mide la distancia geográfica en metros. El umbral propuesto es Q3 + 1,5 × (Q3 − Q1). Con menos de ocho capturas se muestra «Muestra insuficiente». La estadística usa todas las capturas seleccionadas y el mapa dibuja hasta 500, dando prioridad a las más lejanas. Ocho capturas y los umbrales operativos son valores iniciales para calibrar con el tutor. La cartografía base utiliza OpenStreetMap y requiere Internet.

Los resultados quedan en lab.experiments y lab.samples; los polígonos, en lab.zones. La comparación usa tasas solicitadas al generador y confirmaciones de lotes completos; un fallo parcial puede dejar más filas persistidas que confirmaciones conocidas. El tamaño persistido mide la representación JSON en PostgreSQL. El contador Kafka mide bytes UTF-8 del mensaje confirmado. Los registros de pruebas cerradas se conservan aunque se detenga el laboratorio.

Para apagar solo las aplicaciones del laboratorio, cierra el controlador y ejecuta `docker compose -p tbj-laboratorio -f docker/docker-compose.apps.yml -f lab/compose.lab.yml stop` con la variable TBJ_LAB_KEY definida para que Compose pueda leer el archivo. Las APIs de F5 se controlan desde Visual Studio.

## Reglas y navegación

La guía de pantallas, referencias de CPU y RAM, niveles y pruebas se encuentra en [IMPLEMENTACION_TBJ.md](../IMPLEMENTACION_TBJ.md#pantallas-independientes-y-reglas-de-recursos). Configura cada métrica en /configuracion/alertas antes de iniciar la ejecución. El controlador toma las muestras incluso fuera de Recursos. Para comprobar una transición sin generar carga, con una referencia de RAM conocida se pueden establecer temporalmente umbrales absolutos por debajo del consumo residente y después restaurar la configuración.
