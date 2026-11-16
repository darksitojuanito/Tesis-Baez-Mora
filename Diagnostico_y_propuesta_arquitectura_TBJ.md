# Diagnóstico del repositorio de referencia y propuesta para TBJ

**Fecha del análisis:** 16 de noviembre de 2026  
**Repositorio analizado:** `C:\Users\Usuario\CoreFinanciero` (solo lectura)  
**Estado:** diagnóstico y propuesta; todavía no se han generado la solución ni los archivos de infraestructura.

## 1. Alcance y método

Se inspeccionaron el árbol de carpetas, las soluciones, proyectos C#, archivos `appsettings*.json`, `launchSettings.json`, archivos Docker Compose, registros de dependencias y ejemplos de mensajería Kafka. No se leyó ni se reprodujo el contenido de `.env` ni valores de credenciales. Se contabilizaron las declaraciones de puertos en todos los archivos Compose y perfiles `launchSettings.json` encontrados en el repositorio.

El entorno no permitió consultar los sockets TCP activos de Windows (`Get-NetTCPConnection` no obtuvo acceso al proveedor CIM). Por eso, “sin declarar” significa que el puerto no aparece asignado en los launch settings ni en Compose de `CoreFinanciero`; no certifica que otro programa externo al repositorio no lo esté usando.

## 2. Diagnóstico de estructura

### 2.1 Raíz y solución

La raíz contiene, entre otros, `src/`, `monitoreo/`, `nginx/`, `documentacion/`, `script/` y `procedimientos(sp)/`, junto con múltiples Compose de despliegue y monitoreo. La solución principal es `src/Core.sln`; también existe `src/Core.slnx`.

Dentro de `src/` hay **98 proyectos C#**, **27 archivos `launchSettings.json`** y una estructura modular por capacidades. Los nombres de carpeta más representativos son `Auth`, `MensajesGateway`, `Transacciones`, `Movimientos`, `Credito`, `Clientes`, `Catalogos`, `Organizacion`, `Shared`, `Test` y `UI`. El repositorio mezcla módulos actuales con componentes heredados y varias formas de nombrar configuraciones.

La mayoría de los proyectos inspeccionados apuntan a `net9.0` o `net10.0` (49 y 47 proyectos respectivamente). Para TBJ recomiendo fijar `net10.0` en todos los proyectos. Aunque el contexto inicial menciona .NET 8/9, ambas versiones llegaron al fin de soporte el 10 de noviembre de 2026; .NET 10 figura como LTS activo en la política oficial de Microsoft. Referencia: [política oficial de soporte de .NET](https://dotnet.microsoft.com/en-us/platform/support/policy).

### 2.2 Capas y solución de Visual Studio

El patrón más repetido por microservicio es:

- `[Servicio].Api`: endpoints, composición de la aplicación y configuración del pipeline.
- `[Servicio].Application`: casos de uso, handlers, mapeos y abstracciones.
- `[Servicio].Domain`: entidades y contratos del dominio.
- `[Servicio].Infrastructure`: persistencia, repositorios e integraciones externas.

Las capas se ubican como carpetas de proyectos bajo `src/[Servicio]/`. La solución agrega carpetas de solución para servicios, capas y UI. El patrón aparece claramente en `Clientes`, `Catalogos`, `Transacciones` y `MensajesGateway`. No todos los componentes lo siguen: `Auth` tiene `Auth.Api`, `Auth.Application` y `Auth.Infrastructure` sin un proyecto `Auth.Domain`; hay servicios Worker y algunos proyectos de capa única. Para TBJ propongo usar las cuatro capas en los cinco microservicios de backend y mantener CoreUI como aplicación Blazor independiente.

### 2.3 Inyección de dependencias

Las capas suelen exponer métodos de extensión `AddApplicationLayer`, `Add...Infrastructure` y `AddRepositories` en carpetas `Extensions/ServiceCollectionExtensions.cs`. El `Program.cs` del API los invoca durante el arranque y registra controladores, Swagger, autenticación y servicios compartidos. Algunos módulos usan `Startup.cs` además de `Program.cs`; otros usan solo minimal hosting. Para TBJ recomiendo el estilo de hosting actual con un `Program.cs` por ejecutable y métodos de extensión por capa, manteniendo el límite hexagonal: Application no depende de Infrastructure y Domain no conoce las otras capas.

En el Worker `MensajesGateway.Worker`, Kafka se registra como consumidor singleton y un `BackgroundService` consume mensajes. Esto es un patrón de infraestructura útil para el procesamiento asíncrono. La solución de referencia también muestra productores en `Transacciones.Api`.

### 2.4 `appsettings.json`

Los servicios mantienen `appsettings.json` y, con frecuencia, `appsettings.Development.json` junto al proyecto ejecutable. Los archivos contienen secciones de logging, `ConnectionStrings`, JWT, clientes HTTP y/o Kafka. Se observan inconsistencias de capitalización (`AppSettings.json`, `Appsettings.json`, `appsettings.json`) y configuración mediante variables de entorno en algunos Workers y Compose.

Para TBJ propongo normalizar exactamente a `appsettings.json` y `appsettings.Development.json` en cada ejecutable. Las cadenas de conexión, brokers, endpoints y parámetros quedarán documentados ahí, como solicitaste. Las claves JWT de firma deben ser valores locales de desarrollo y quedar claramente marcadas como tales; no se deben reutilizar secretos del repositorio de referencia.

### 2.5 Kafka en Docker

El Compose raíz `docker-compose.yml` contiene un clúster de un broker Kafka de Confluent (`confluentinc/cp-kafka:7.5.0`) y Zookeeper. El broker anuncia dos listeners: `kafka:9092` para contenedores en la red y `localhost:29092` para clientes del host. Los puertos declarados son `2181`, `9092` y `29092`. También aparece Kafka UI, publicada en `8080`.

`Transacciones.Api` configura el broker interno como `kafka:9092`. `MensajesGateway.Worker` enlaza `Kafka:BootstrapServers`, `GroupId` y `Topic` desde su configuración; el ejemplo local usa `localhost:29092`. El repositorio tiene, por tanto, Kafka en el Compose principal, no en un archivo dedicado independiente. Para TBJ recomiendo aislar Kafka en el Compose de observabilidad/infraestructura solicitado, con red propia, listener interno para contenedores y otro puerto host no ocupado por los Compose revisados.

## 3. Inventario de puertos declarados en CoreFinanciero

El escaneo encontró puertos repetidos entre perfiles alternativos; distintos Compose no necesariamente se levantan a la vez. Los puertos host más relevantes declarados son:

| Grupo | Puertos host encontrados |
|---|---|
| APIs y UI en `launchSettings.json` | 5007, 5011, 5028, 5063, 5084–5091, 5130, 5155, 5163, 5174, 5187, 5241, 5271 |
| Perfiles HTTPS de desarrollo | 64006, 7023, 7053, 7083, 7089, 7094, 7099, 7175, 7195, 7206, 7250, 7506, 9586 |
| APIs en Compose | 3254, 5000, 5010, 6060, 7000, 7568, 8000, 8081–8085, 8090, 9082–9085, 9000 |
| Infraestructura en Compose | 80, 81, 443, 2181, 29092, 3000, 3306, 5432, 5540, 5678, 6379, 8080, 8086, 8888, 9090, 9092, 9093, 9308, 17001–17006 |

Los Compose raíz y de monitoreo alternativos exponen varias veces, entre otros, `3000`, `5432`, `8080`, `9090` y `9092`; no se deben iniciar todos esos perfiles simultáneamente sin revisar colisiones.

**Rango candidato para los seis ejecutables TBJ:** `7100-7105` (cinco APIs y CoreUI); `7106` queda como reserva. Ninguno de estos puertos aparece en los `launchSettings.json` ni en los archivos Compose analizados; su disponibilidad real queda pendiente de comprobar en el host al ejecutar.

## 4. Propuesta de proyectos y árbol

Nombre de solución propuesto: `TBJ.Observabilidad.sln`. Raíz de fuentes: `src/`. Se mantienen las seis aplicaciones ejecutables solicitadas; los proyectos `Application`, `Domain` e `Infrastructure` son bibliotecas internas y no generan contenedores independientes.

```text
TBJ/
├── TBJ.Observabilidad.sln
├── README.md
├── src/
│   ├── Auth/
│   │   ├── Auth.Api/                  # ejecutable, puerto 7100
│   │   ├── Auth.Application/
│   │   ├── Auth.Domain/
│   │   └── Auth.Infrastructure/
│   ├── Generador/
│   │   ├── Generador.Api/             # ejecutable/control, puerto 7101
│   │   ├── Generador.Application/
│   │   ├── Generador.Domain/
│   │   └── Generador.Infrastructure/   # OpenTelemetry y productor Kafka
│   ├── MensajesGateway/
│   │   ├── MensajesGateway.Api/       # ejecutable, puerto 7102
│   │   ├── MensajesGateway.Application/
│   │   ├── MensajesGateway.Domain/
│   │   └── MensajesGateway.Infrastructure/ # Kafka producer/consumer
│   ├── Monitoreo/
│   │   ├── Monitoreo.Api/             # ejecutable, puerto 7103
│   │   ├── Monitoreo.Application/
│   │   ├── Monitoreo.Domain/
│   │   └── Monitoreo.Infrastructure/
│   ├── Graficador/
│   │   ├── Graficador.Api/            # ejecutable, puerto 7104
│   │   ├── Graficador.Application/
│   │   ├── Graficador.Domain/
│   │   └── Graficador.Infrastructure/
│   └── UI/
│       └── CoreUI/                    # Blazor Web App, puerto 7105
├── database/
│   └── scripts/
│       ├── 01_init_extensions.sql
│       ├── 02_schema.sql
│       └── 03_seed.sql
└── docker/
    ├── docker-compose.postgres.yml
    ├── docker-compose.observability.yml
    ├── docker-compose.apps.yml
    ├── otel-collector-config.yaml
    ├── prometheus.yml
    └── grafana/                       # provisioning de datasources y dashboards
```

**Asignación de puertos:** la solución tiene seis ejecutables: cinco APIs y la UI. Auth `7100`, Generador `7101`, MensajesGateway `7102`, Monitoreo `7103`, Graficador `7104` y CoreUI `7105`; `7106` queda como reserva.

### Solución de Visual Studio

Carpetas de solución: `Servicios/Auth`, `Servicios/Generador`, `Servicios/MensajesGateway`, `Servicios/Monitoreo`, `Servicios/Graficador`, `UI`, `Database` y `Docker`. Cada carpeta de servicio contiene sus proyectos por capa. Solo los seis proyectos ejecutables se incluirán en `docker-compose.apps.yml`.

### Responsabilidades propuestas

- **Auth:** emisión y validación JWT para los consumidores del sistema.
- **Generador:** API para iniciar/configurar/detener escenarios y generar concurrentemente eventos sintéticos; actividad de generación instrumentada con OpenTelemetry y envío de eventos al gateway.
- **MensajesGateway:** productor y consumidor Kafka, contratos de eventos y mecanismos de reintento/confirmación.
- **Monitoreo:** validación, adaptación, reglas de umbrales/anomalías y publicación/consulta de alertas.
- **Graficador:** agregación y consulta de PostGIS y APIs de Prometheus, Tempo y Loki; no se recomienda consultar directamente las bases internas de esos productos.
- **CoreUI:** Blazor para operar el simulador, consultar alertas, consumir Graficador y enlazar dashboards de Grafana. Los endpoints quedan en su `appsettings.json`.

## 5. Mapa preliminar de puertos TBJ

### Aplicaciones

| Servicio | Host | Puerto del contenedor | URL local propuesta |
|---|---:|---:|---|
| Auth.Api | 7100 | 8080 | `http://localhost:7100` |
| Generador.Api | 7101 | 8080 | `http://localhost:7101` |
| MensajesGateway.Api | 7102 | 8080 | `http://localhost:7102` |
| Monitoreo.Api | 7103 | 8080 | `http://localhost:7103` |
| Graficador.Api | 7104 | 8080 | `http://localhost:7104` |
| CoreUI | 7105 | 8080 | `http://localhost:7105` |

### Infraestructura propuesta para evitar los puertos ya usados en Compose de referencia

| Componente | Publicación host:contenedor | Observación |
|---|---|---|
| PostgreSQL + PostGIS | `5435:5432` | Mantiene intacta la instancia local existente en `5432`. Red Docker dedicada. |
| Prometheus | `7400:9090` | No ocupa el `9090` declarado por CoreFinanciero. |
| Grafana | `7401:3000` | Acceso local `http://localhost:7401`; evita `3000`. |
| Loki | `7402:3100` | Puerto host separado. |
| Tempo | `7403:3200` | Puerto host separado. |
| Kafka | `7410:9092`, `7411:29092` | Red propia; consumidores Docker usan nombre de servicio/puerto interno. |
| Kafka UI (opcional) | `7412:8080` | Evita la publicación host `8080` del repositorio. |
| OTLP gRPC/HTTP | `4317:4317`, `4318:4318` | Recepción del Collector desde apps; estos puertos no aparecen en el escaneo de Compose/launch settings. |

Estos puertos de infraestructura también son candidatos libres frente a los archivos del repositorio, no un sondeo del estado TCP del equipo.

## 6. Propuesta de configuración y ejecución Docker

- `docker-compose.postgres.yml`: solo Postgres con PostGIS, volumen persistente y red exclusiva. La guía README incluirá el registro en el pgAdmin ya existente usando host `localhost`, puerto `5435`, credenciales de la base nueva y nombre de mantenimiento `postgres`; la conexión antigua por `5432` seguirá configurada aparte.
- `docker-compose.observability.yml`: Collector `otel/opentelemetry-collector-contrib`, Prometheus, Loki, Tempo, Grafana y Kafka aislados en una red independiente. Collector recibirá OTLP gRPC/HTTP, expondrá métricas para Prometheus y exportará trazas a Tempo y logs a Loki. Grafana provisionará los datasources y dashboards.
- `docker-compose.apps.yml`: solo Auth, Generador, MensajesGateway, Monitoreo, Graficador y CoreUI. Los servicios accederán a dependencias por nombres DNS Docker y puertos internos; las URLs públicas de desarrollo se reflejarán en `appsettings.json`.
- No se usarán migraciones de Entity Framework. `database/scripts/` contendrá SQL puro para extensiones, esquema, índices espaciales y seed inicial.

## 7. Decisiones pendientes de confirmación

1. Confirmar el nombre de solución y proyecto: `TBJ.Observabilidad` y `CoreUI`.
2. Confirmar puertos de aplicaciones `7100–7105` y puertos de infraestructura propuestos (`5435`, `7400–7403`, `7410–7412`, `4317–4318`).
3. Confirmar que Kafka vaya dentro de `docker-compose.observability.yml`, junto con el stack de telemetría, para cumplir el aislamiento de los tres archivos Compose solicitados.
4. Confirmar el TFM único `net10.0` y que CoreUI sea Blazor Web App. (Recomendación: .NET 10 LTS, ya que .NET 8 y 9 finalizaron soporte el 10 de noviembre de 2026.)

Una vez aprobadas estas decisiones, el siguiente paso será generar la solución, proyectos/capas, SQL, configuración OTEL/Prometheus, Compose, Dockerfiles y README operativo.



