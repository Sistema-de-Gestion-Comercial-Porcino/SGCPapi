# SGCPapi

API del Sistema de Gestión Comercial Porcino. ASP.NET Core 10 con controladores, Entity Framework Core 10 y **SQL Server** o **MySQL 8** (elegible). La web MVC y Android consumen esta API; no acceden directamente a la base de datos.

## Versión en línea

El equipo acordó que la versión en línea del SGCP la aloja Dario Tambo (Nexus Forge). El código sigue siendo del equipo; los cambios entran por pull request a `main`.

## Despliegue con Docker (Sprint 6)

Un solo comando levanta todo el sistema en un servidor o en una laptop: MySQL 8.4, las migraciones, la API y la web. Hace falta Docker con Compose y los dos repositorios clonados uno al lado del otro (`SGCPapi` y `SGCPuiweb`).

```bash
cd SGCPapi
cp .env.ejemplo .env          # cambiar TODAS las claves
docker compose up -d --build
docker compose ps             # mysql y api «healthy», migrar «exited (0)», web «running»
```

| Servicio | Qué hace |
|---|---|
| `mysql` | Base de datos con su volumen `mysql_datos`; no publica el puerto 3306 hacia afuera |
| `migrar` | Aplica las migraciones pendientes con el ejecutable `migrar` de la imagen y termina; la API arranca solo si terminó bien |
| `api` | `http://localhost:5081/api/v1` (salud en `/salud`); crea la cuenta `admin` con `CLAVE_ADMIN` la primera vez |
| `web` | `http://localhost:5080`; llama a la API por la red interna (`http://api:8080`) |

Actualizar a una versión nueva: `git pull` en los dos repositorios y otra vez `docker compose up -d --build` (las migraciones nuevas se aplican solas). Respaldo de la base: `scripts/respaldo.sh`.

**Escenario de demostración.** Con la API levantada, `SGCP_CLAVE_ADMIN=<clave> python3 scripts/escenario-demostracion.py` carga un negocio pequeño a través de la API (stock, clientes, ventas directas al contado y a crédito con garantía, un cliente frecuente, un crédito que vence a los 2 minutos y un pedido con un producto por producir) y una cuenta por rol. Solo corre sobre una base sin el escenario; al terminar dice qué mostrar.

## Entrega Web III · API Integrador

| Dato | Valor |
|---|---|
| Proyecto | **SGCPapi**: Web API del Sistema de Gestión Comercial Porcino (SGCP) |
| Versión de .NET | **.NET 10** (SDK 10.0.100, `net10.0`), ASP.NET Core 10, Entity Framework Core 10.0.12 |
| Base de datos | **SQL Server 2019 o posterior** (LocalDB, Express o Docker) con migración propia; MySQL 8 sigue disponible |
| Repositorio | https://github.com/Sistema-de-Gestion-Comercial-Porcino/SGCPapi |
| Evidencias | [`docs/Evidencias_API_Integrador.pdf`](docs/Evidencias_API_Integrador.pdf), capturas en [`evidencias/WebIII`](evidencias/WebIII) y pruebas reproducibles en [`pruebas/API_Integrador.http`](pruebas/API_Integrador.http) |

### Integrantes

| Integrante | Usuario de GitHub | Aporte en este repositorio |
|---|---|---|
| Dario Haziel Tambo Parra | [`SuperGenio56`](https://github.com/SuperGenio56) | API de los sprints 1 a 4, SQL Server como motor con su migración, verificador y entrega |
| Angel Sebastian Eguez Mur | [`sebaxtianmur89`](https://github.com/sebaxtianmur89) | Clientes como recurso REST: DTO de salida, 201 con `Location`, `DELETE` con regla de dominio, pedidos del cliente y 20 comprobaciones |
| Victor Manuel Manrique Arancivia | [`VictorManrique01`](https://github.com/VictorManrique01) | Swagger documentado, 12 pruebas HTTP, evidencias, roles jerárquicos y reportes protegidos |
| Sofia Cuellar Roca | [`sof1345`](https://github.com/sof1345) | Script de la entrega: ZIP limpio con el proyecto, las migraciones y el PDF, sin `bin`, `obj` ni `.vs` |

### Recurso evaluado

El recurso principal es **Cliente** y su recurso relacionado es **Pedido** (un cliente tiene muchos pedidos, clave foránea `Pedidos.ClienteId`). Todas las rutas van bajo `/api/v1` y requieren el token de `POST /api/v1/auth/login`.

| Operación | Ruta | Respuestas |
|---|---|---|
| Listado paginado | `GET /clientes?pagina=1&tamanoPagina=20` | 200 |
| Consulta por id | `GET /clientes/{id}` | 200, 404 |
| Alta | `POST /clientes` | 201 con `Location`, 400, 409 |
| Edición | `PUT /clientes/{id}` | 200, 400, 404, 409 |
| Baja | `DELETE /clientes/{id}` | 204, 404, 409 `CLIENTE_CON_HISTORIAL` |
| Recurso relacionado | `GET /clientes/{id}/pedidos` | 200, 404 |

Organización: entidades en `Dominio/`, DTO de entrada en `Contratos/Peticiones` y de salida en `Contratos/Respuestas`, controladores en `Controllers/`, reglas en `Servicios/` y datos (contexto, configuraciones y migraciones) en `Datos/`. El contexto se inyecta por constructor y todas las operaciones son asíncronas. Los errores se devuelven con un código (`DATOS_INVALIDOS`, `NO_ENCONTRADO`, `CLIENTE_NO_ACTIVO`, etc.).

### Pasos con SQL Server

El detalle está en [Usar SQL Server en lugar de MySQL](#usar-sql-server-en-lugar-de-mysql). En resumen, desde la raíz del repositorio:

```bash
dotnet restore
dotnet tool restore
dotnet user-secrets set "BaseDatos:Proveedor" "SqlServer" --project src/SGCP.Api
# Cadena de ejemplo, sin credenciales reales:
dotnet user-secrets set "ConnectionStrings:Sgcp" "Server=(localdb)\MSSQLLocalDB;Database=sgcp;Trusted_Connection=True;TrustServerCertificate=True" --project src/SGCP.Api
dotnet user-secrets set "Jwt:Clave" "<clave de al menos 32 bytes en Base64>" --project src/SGCP.Api
dotnet user-secrets set "DatosIniciales:ClaveAdministrador" "<contraseña inicial de admin>" --project src/SGCP.Api
dotnet user-secrets set "DatosIniciales:Ejemplos" "true" --project src/SGCP.Api
dotnet ef database update --project src/SGCP.Api --context SgcpContextSqlServer
dotnet run --project src/SGCP.Api
```

1. La migración crea las tablas en SQL Server (`Datos/MigracionesSqlServer`).
2. El primer arranque carga los datos de prueba: permisos, roles, la cuenta `admin` y el catálogo de ejemplo. La carga es idempotente.
3. Swagger queda en `http://localhost:5081/swagger`. Inicia sesión con `POST /api/v1/auth/login`, pulsa **Authorize** y pega el token.
4. Para comprobar la persistencia, detén la API, vuelve a iniciarla y repite `GET /api/v1/clientes/{id}`: los datos siguen en SQL Server.

### ZIP de entrega

Desde la raíz, en PowerShell:

```powershell
./scripts/Armar-Entrega.ps1
```

Genera `artifacts/SGCPapi-WebIII.zip`. El archivo queda fuera de Git. Incluye el proyecto completo, las migraciones de SQL Server (`Datos/MigracionesSqlServer`) y de MySQL, el README, el PDF de evidencias y las pruebas HTTP. Excluye `bin`, `obj` y `.vs`, y también `.git`, `artifacts`, `TestResults` y los archivos locales de secretos (`*.user`, `appsettings.Development.json`, `appsettings.Local.json`). La cadena de conexión de ejemplo está en este README; no hay credenciales reales dentro del ZIP. El script rechaza el archivo si falta el README, la migración de SQL Server, el PDF o las pruebas, o si se coló alguna carpeta prohibida.

Para dejar el ZIP en otra ruta: `./scripts/Armar-Entrega.ps1 C:\entrega\SGCPapi-WebIII.zip`.

## Equipo

- Dario Haziel Tambo Parra
- Angel Sebastian Eguez Mur
- Sofia Cuellar Roca
- Victor Manuel Manrique Arancivia

## Sprint 1

Acceso, registro público de comprador, recuperación de contraseña, usuarios y permisos, clientes, clasificaciones, productos, vigencias de costo/precio, cotizaciones versionadas y pedidos con margen histórico. CU01, CU03, CU05–CU09. Builder construye el pedido. Los módulos de producción, inventario, cobranza, entregas y reportes se agregan en la implementación P1 de los sprints 2–4 descrita más abajo.

Crear producto no crea stock. Una cotización rechazada o vencida no crea pedido. El precio del pedido procede de la cotización aceptada y el costo vigente se conserva al confirmar. Los cambios posteriores no recalculan su margen.

**CU08 · Solicitud del comprador:** `POST cotizaciones/solicitudes` recibe productos y cantidades de su propia cuenta; `PUT cotizaciones/{id}/solicitud` permite corregirla antes de la revisión. Ventas prepara precios y vigencia, presenta la cotización y confirma el pedido después de la aceptación. [Contrato, actualización y comprobaciones](docs/CU08_SolicitudComprador.md).

## Requisitos

- SDK .NET 10.
- Una instancia MySQL 8.0.13 o posterior accesible desde el equipo. Puede estar en otra computadora, o en un contenedor.
- Permisos para crear/aplicar el esquema de la base `sgcp`. Para las pruebas aisladas se requiere CREATE DATABASE.
- Red habilitada en el servidor cuando sea remoto. No expongas el puerto de MySQL directamente a internet.
- MariaDB no sirve: el proveedor oficial de Oracle habla el protocolo de MySQL y el esquema usa columnas generadas de MySQL 8.

## Preparación

Desde la raíz de este repositorio:

```bash
dotnet restore
dotnet tool restore
```

Configura los secretos del proyecto `src/SGCP.Api` con `dotnet user-secrets` o mediante variables de entorno. Las claves requeridas son:

| Clave | Uso |
|---|---|
| `ConnectionStrings:Sgcp` | Conexión real de MySQL. **Obligatoria**: la API no arranca sin ella |
| `Jwt:Clave` | Clave aleatoria de al menos 32 bytes |
| `DatosIniciales:ClaveAdministrador` | Contraseña inicial de 10 caracteres o más |
| `DatosIniciales:Ejemplos` | `true` para sembrar cortes/derivados ilustrativos |
| `DatosIniciales:CorreoAdministrador` | Correo de la primera cuenta |

Ejemplos de formato de conexión, sin credenciales reales:

```text
Local:   Server=localhost;Port=3306;Database=sgcp;User ID=sgcp;Password=CONTRASEÑA;SslMode=Preferred
Remoto:  Server=192.168.1.50;Port=3306;Database=sgcp;User ID=sgcp;Password=CONTRASEÑA;SslMode=Required
```

MySQL no tiene autenticación integrada de Windows: siempre hay usuario y contraseña. `appsettings.json` deja `ConnectionStrings:Sgcp` vacío a propósito, para que no haya credenciales en el repositorio; si falta, la API se detiene al arrancar con un mensaje que indica el formato, igual que con `Jwt:Clave`. Contra un servidor remoto usa `SslMode=Required`.

Si el usuario SQL no puede crear bases, crea previamente `sgcp`; la migración construye las tablas. En PowerShell 7, `./scripts/Preparar-Desarrollo.ps1` pide los valores sin mostrarlos, guarda secretos y ejecuta la migración. Si usas Visual Studio/PowerShell anterior, configura las claves con el administrador de secretos del proyecto.

```bash
dotnet ef database update --project src/SGCP.Api --context SgcpContext
dotnet run --project src/SGCP.Api
```

La primera ejecución siembra permisos, responsabilidades y la cuenta `admin` con la contraseña configurada. La operación es idempotente y no sobrescribe cuentas existentes. La migración crea el esquema; el sembrado de datos se ejecuta al arrancar la API. No se cargan precios, clientes, cotizaciones ni pedidos ficticios.

API local: `http://localhost:5081/api/v1/`. Swagger: `http://localhost:5081/swagger`. Para acceso desde otro equipo, configura la escucha en la IP de red y permite solo la red del equipo en el firewall. Los clientes deben usar esa dirección en lugar de `localhost`.

## Usar SQL Server en lugar de MySQL

La API funciona con **MySQL 8** (valor por defecto) o con **SQL Server 2019 o posterior**, incluido LocalDB y Express. El motor se elige con `BaseDatos:Proveedor`, y cada motor tiene su propia migración:

| Motor | `BaseDatos:Proveedor` | Contexto de EF Core | Migraciones |
|---|---|---|---|
| MySQL 8 | `MySql` (o vacío) | `SgcpContext` | `src/SGCP.Api/Datos/Migraciones/` |
| SQL Server | `SqlServer` | `SgcpContextSqlServer` | `src/SGCP.Api/Datos/MigracionesSqlServer/` |

**Como hay dos contextos, todo comando `dotnet ef` lleva `--context`:** `SgcpContext` para MySQL y `SgcpContextSqlServer` para SQL Server. Sin él, EF responde «More than one DbContext was found».

El modelo es el mismo. Solo cambian tres cosas:

- Las columnas calculadas usan `[Columna]` en lugar de `` `Columna` ``.
- El contenido de las evidencias va en `varbinary(max)` en lugar de `mediumblob`.
- La unicidad condicional cambia de forma. MySQL usa un índice único sobre una columna calculada `CASE WHEN condición THEN Columna END`. SQL Server no permite filtrar por una columna calculada, así que ahí es un índice único filtrado sobre la columna real, `... WHERE condición`. Por ejemplo, una sola recepción CONFIRMADA por entrega: `UNIQUE (EntregaId) WHERE [Estado] = 'CONFIRMADA'`.

**1. Configurar la conexión local** con user-secrets, sin dejar credenciales en el repositorio. Las cadenas son ejemplos, no credenciales reales:

```bash
dotnet user-secrets set "BaseDatos:Proveedor" "SqlServer" --project src/SGCP.Api
# Windows, autenticación integrada (LocalDB o instancia local):
dotnet user-secrets set "ConnectionStrings:Sgcp" "Server=(localdb)\MSSQLLocalDB;Database=sgcp;Trusted_Connection=True;TrustServerCertificate=True" --project src/SGCP.Api
# O con usuario SQL (Linux, Docker o servidor remoto):
dotnet user-secrets set "ConnectionStrings:Sgcp" "Server=localhost,1433;Database=sgcp;User ID=sgcp_app;Password=CAMBIAR_CLAVE;TrustServerCertificate=True" --project src/SGCP.Api
dotnet user-secrets set "Jwt:Clave" "<clave de al menos 32 bytes en Base64>" --project src/SGCP.Api
dotnet user-secrets set "DatosIniciales:ClaveAdministrador" "<contraseña inicial de admin>" --project src/SGCP.Api
```

**2. Aplicar las migraciones**. Se indica `--context SgcpContextSqlServer`, porque si no EF usa el contexto de MySQL:

```bash
dotnet tool restore
dotnet ef database update --project src/SGCP.Api --context SgcpContextSqlServer
```

También se puede aplicar `database/EsquemaSqlServer.sql`, que es idempotente, desde SSMS o `sqlcmd`.

**3. Cargar los datos de prueba**. Con `DatosIniciales:Ejemplos = true`, el primer arranque siembra los permisos, los roles, la cuenta `admin` y el catálogo de ejemplo. La carga es idempotente: no duplica registros ni sobrescribe cuentas existentes.

```bash
dotnet user-secrets set "DatosIniciales:Ejemplos" "true" --project src/SGCP.Api
dotnet run --project src/SGCP.Api
```

**4. Abrir Swagger** en `http://localhost:5081/swagger`. Pulsa **Authorize**, pega el token que devuelve `POST /api/v1/auth/login` y prueba los endpoints. Si detienes la API y la vuelves a arrancar, los datos siguen en SQL Server. Un `GET` posterior lo demuestra.

**Volver a MySQL:** `dotnet user-secrets remove "BaseDatos:Proveedor" --project src/SGCP.Api` y restaura la cadena de MySQL.

**Comprobación:** el flujo `.github/workflows/sqlserver.yml` levanta SQL Server 2022, revisa que no haya cambios de modelo sin migrar, aplica la migración dos veces y ejecuta el verificador completo con `SGCP_SQLSERVER_TEST`. Para correrlo en tu equipo:

```bash
SGCP_SQLSERVER_TEST="Server=localhost,1433;User ID=sa;Password=CAMBIAR_CLAVE;TrustServerCertificate=True" dotnet run --project tests/SGCP.Verificacion
```

El verificador crea una base `sgcp_pruebas_<uuid>` y la elimina al terminar.

## Migraciones y pruebas

Para repetir los 12 casos de Web III, abre [pruebas/API_Integrador.http](pruebas/API_Integrador.http) en Visual Studio con la API en ejecución. Selecciona el entorno `local` y crea `pruebas/http-client.env.json.user` con `{ "local": { "claveAdministrador": "TU_CLAVE_LOCAL" } }`, usando tu contraseña local de administrador. Los archivos `*.user` están excluidos de Git. Puedes cambiar `api` y `usuarioAdministrador` en ese mismo entorno si usas otro puerto o cuenta.

Ejecuta los bloques de arriba hacia abajo, incluidas las preparaciones de catálogo, precio, cotización aceptada y pedido. Los valores son sintéticos y cada recorrido crea datos propios. El cliente principal se conserva para la persistencia y el DELETE exitoso usa un segundo cliente sin historial. Antes del caso 12, detén y vuelve a iniciar la API con la misma base, manteniendo abierto el editor HTTP. El archivo indica qué código y datos comprobar en cada respuesta.

Las [evidencias de Web III](evidencias/WebIII/LEEME.md) reúnen las capturas de Swagger y los 12 casos, incluida la comparación antes y después de reiniciar la API.

La migración inicial fue generada con **MySql.EntityFrameworkCore**, el proveedor oficial de Oracle, no convertida desde otro motor. `database/InicialSprint1.sql` es el script MySQL para revisión.

No uses `--idempotent` con MySQL: EF genera `IF NOT EXISTS(...) BEGIN ... END`, que es sintaxis de T-SQL y MySQL rechaza. El script del repositorio es el plano, sin esa envoltura; se aplica una sola vez sobre una base vacía. Para reaplicar sin riesgo usá `dotnet ef database update`, que sí consulta `__EFMigrationsHistory`.

```bash
dotnet build --warnaserror
dotnet ef migrations has-pending-model-changes --project src/SGCP.Api --context SgcpContext
dotnet ef migrations script --project src/SGCP.Api --context SgcpContext --output artifacts/EsquemaCompleto.sql
dotnet run --project tests/SGCP.Verificacion
```

Sin `SGCP_MYSQL_TEST`, las pruebas usan SQLite en un archivo temporal solo para verificar comportamiento: **esto no certifica MySQL**. La aplicación principal únicamente referencia el proveedor MySQL; SQLite pertenece al proyecto de pruebas.

Para verificar con MySQL, configura `SGCP_MYSQL_TEST` con una conexión de pruebas o ejecuta `scripts/Verificar-MySql.ps1`. El verificador crea una base `sgcp_pruebas_<uuid>`, aplica la migración dos veces, comprueba que no queden migraciones pendientes, ejecuta el recorrido HTTP y elimina únicamente esa base aislada al terminar. El usuario necesita CREATE DATABASE; concedelo acotado al prefijo con ``GRANT ALL ON `sgcp%`.* TO 'sgcp'@'%';`` en lugar de dar permiso sobre todo el servidor.

Aparte de esa verificación completa hay una corta, `scripts/Verificar-Sprint1.py`, que recorre por HTTP el criterio de aceptación del Sprint 1 contra una API **ya levantada**: que el pedido se niegue si la cotización no está aceptada, que el pedido confirmado guarde costo Bs 112,00 y margen Bs 28,00, y que una vigencia de precio posterior no recalcule ese margen. Sirve para comprobar en segundos la base que se va a mostrar en una demostración; no reemplaza a `tests/SGCP.Verificacion`, que aplica las migraciones en una base aislada y cubre los cuatro sprints.

```bash
SGCP_CLAVE_ADMIN='la-clave-del-administrador' python3 scripts/Verificar-Sprint1.py
```

Necesita Python 3.8 o posterior y no usa paquetes externos. La dirección se cambia con `SGCP_API` y el usuario con `SGCP_USUARIO`. Deja en la base los registros que crea, con códigos marcados con la hora para no chocar con los índices únicos.

El flujo `.github/workflows/sprint1-mysql.yml` ejecuta esa verificación con un MySQL 8.4 temporal en GitHub Actions. Su presencia no significa que se haya ejecutado: comprueba el resultado de la ejecución en GitHub antes de afirmar que pasó.

## Seguridad y reglas

- JWT con firma, emisor, audiencia, vencimiento e identificador de sesión. Cada solicitud verifica la sesión y recupera permisos efectivos del servidor.
- Contraseñas con PasswordHasher; bloqueo tras un umbral configurable. Administración habilita la cuenta bloqueada. Conviene disponer de una segunda cuenta administradora para la demostración del bloqueo.
- Se protege el último administrador habilitado al desactivar o quitar su responsabilidad. No existen borrados físicos en los endpoints.
- El registro público crea una ficha nueva vinculada al comprador. No permite apropiarse de una ficha previa por conocer su teléfono o identificación.
- El comprador solo consulta sus cotizaciones/pedidos. Nunca recibe costos ni márgenes internos.
- Cotizaciones sustituidas se conservan y no pueden generar operaciones nuevas; cada versión tiene código propio y enlace a su antecesora.
- Vigencias expresadas como intervalos `[desde, hasta)`. Las fechas del contrato API son UTC; la web las presenta en hora de Bolivia.
- Unicidad en base de datos y transacciones serializables protegen pedidos, versiones, códigos y vigencias. Un conflicto se comunica al cliente para actualizar y reintentar.
- MySQL no tiene índices filtrados. Las tres reglas que los usaban se sostienen con columnas generadas que valen `NULL` cuando la fila no participa, más un índice único sobre ellas: `PreciosProducto.ProductoConVigenciaAbierta` deja una sola vigencia abierta por producto, `Clientes.IdentificacionFiscalUnica` exige NIT único solo entre clientes activos con NIT, y el índice único de `Cotizaciones.CotizacionOrigenId` admite varias raíces porque MySQL considera distintos los `NULL`. Son columnas de la base, no propiedades del modelo, y la garantía es la misma.
- El margen es estimado por productos, no utilidad real por animal. Cantidades de hasta tres decimales; precios e importes monetarios con dos.

## Recuperación de acceso

En desarrollo, los mensajes se escriben fuera del repositorio, en la carpeta local de datos del usuario `SGCP/recuperaciones` (Linux: `~/.local/share/SGCP/recuperaciones`). Solo el operador del equipo puede leerlos. No se devuelve el token en el endpoint público. Esta es una bandeja local de demostración, no una verificación por correo de producción.

En producción configura `Correo:Servidor`, `Correo:Puerto`, `Correo:Usuario`, `Correo:Clave`, `Correo:Remitente` y `Recuperacion:UrlWeb` HTTPS. El envío SMTP requiere un servicio real. El token dura 30 minutos, se usa una vez y al restablecer se revocan las sesiones anteriores.

## Rutas principales

Todas bajo `/api/v1`, JSON y autenticación Bearer salvo acceso/registro/recuperación:

| Módulo | Rutas |
|---|---|
| Acceso | `POST auth/login`, `auth/registro-comprador`, `auth/recuperar`, `auth/restablecer`, `auth/cerrar-sesion`; `GET auth/yo` |
| Usuarios | `GET/POST usuarios`, `GET/PUT usuarios/{id}`, `POST usuarios/{id}/estado`; `GET roles`, `permisos`, `auditoria` |
| Clientes | `GET/POST clientes`, `GET/PUT/DELETE clientes/{id}`, `GET clientes/{id}/pedidos`, `POST clientes/{id}/activar`, `desactivar` |
| Clasificaciones | `GET/POST clasificaciones`, `GET/PUT clasificaciones/{id}`, `POST clasificaciones/{id}/estado` |
| Productos | `GET/POST productos`, `GET/PUT productos/{id}`, `POST productos/{id}/estado` |
| Costos | `GET/POST productos/{id}/precios`, `PUT precios/{id}`, `POST precios/{id}/finalizar` |
| Cotizaciones | `GET/POST cotizaciones`, `GET/PUT cotizaciones/{id}`, `POST .../presentar`, `aceptar`, `rechazar`, `nueva-version` |
| Pedidos | `GET/POST pedidos`, `GET pedidos/{id}`, `POST pedidos/{id}/cancelar` |
| Resumen | `GET resumen`, filtrado según permisos |

**Clientes como recurso REST (Web III).** Responde con el DTO `ClienteRespuesta`, nunca con la entidad de EF Core. Pedidos es su recurso relacionado.

| Operación | Éxito | Errores |
|---|---|---|
| `GET clientes` | 200, paginado | 400 si la paginación es inválida |
| `GET clientes/{id}` | 200 | 404 `NO_ENCONTRADO` |
| `POST clientes` | **201 con cabecera `Location`** a `clientes/{id}` | 400 si faltan campos obligatorios; 409 `CLIENTE_DUPLICADO` |
| `PUT clientes/{id}` | 200 | 400, 404, 409 |
| `DELETE clientes/{id}` | 204, con registro `ELIMINAR_CLIENTE` en la auditoría | 404; **409 `CLIENTE_CON_HISTORIAL`** si tiene cotizaciones, pedidos, pagos o cuenta de comprador (se desactiva en lugar de borrarse, para no romper la trazabilidad de saldos) |
| `GET clientes/{id}/pedidos` | 200, paginado: código, fecha, estado comercial y total | 404 si el cliente no existe; 403 si un comprador pide los de otro cliente |

`POST productos` y `POST cotizaciones` también responden 201 con `Location`.

Swagger documenta cuerpos y enumeraciones. Los listados aceptan `pagina`, `tamanoPagina` (10/20/50/100), `busqueda` y filtros de módulo. Los errores contienen `codigo`, `mensaje` y `detalles`.

## Ejecución paso a paso

Para levantar el sistema completo (API, web y Android) en orden, hay una guía del equipo en `SGCPdocumentacion/00_Definicion/Como_ejecutar_el_sistema.md`, con la configuración de MySQL local, el recorrido de comprobación y una tabla de errores frecuentes.

El motor pasó de SQL Server a MySQL el 6 de noviembre de 2026. Qué se cambió, por qué el proveedor de Oracle y no Pomelo, y las tres trampas de MySQL: `SGCPdocumentacion/00_Definicion/Cambio_a_MySQL.md`.

## Control de versiones

Formato `vMAYOR.MENOR.PARCHE`, donde **MAYOR es el número de sprint**:

| Posición | Significado | Ejemplo |
|---|---|---|
| MAYOR | número de sprint. `0` es el trabajo anterior a la primera entrega | `v2.4.0` pertenece al Sprint 2 |
| MENOR | número de parte del reparto: P1, P2, P3 o P4 | `v2.1.0` es la parte 1 del Sprint 2 |
| PARCHE | corrección sobre esa misma parte, sin agregar funcionalidad | `v2.1.1` |

Los cuatro repositorios comparten MAYOR y MENOR, porque el sprint y la parte son los mismos para todos; el PARCHE avanza por separado en cada repositorio.

**La etiqueta de cierre de un sprint es `vN.4.0`**, la versión del commit de P4, que es siempre el último. Desde el Sprint 2 no se crea `vN.0.0`: quedaría por detrás de versiones ya entregadas. El Sprint 1 conserva su `v1.0.0` porque se entregó en un solo bloque.

Cada versión de la tabla tiene su etiqueta en git, así que `git show v1.0.0` muestra el código exacto de esa fila. **La etiqueta se crea después del commit**, nunca antes, o apunta al estado anterior:

```bash
git commit -m "v1.0.0 - Sprint 1"
git tag -a v1.0.0 -m "Sprint 1 entregado"
git push origin main --follow-tags
```

En la columna *Cambio*, los prefijos son fijos para que la tabla se pueda leer de un tirón: `Corrección:`, `Documentación:`, `Infraestructura:`, o nada cuando es funcionalidad nueva. Si el cambio llegó por una rama, la fila termina en `(PR #n)`; la rama en sí no se anota, porque git ya la guarda en el commit de fusión.

Desde `v1.0.0` el prefijo es `v` sin punto, que es la convención y lo que admite una etiqueta de git. Las filas anteriores se conservan como se escribieron.

### Historial

Más reciente arriba.

| Versión | Fecha | Sprint | Cambio | Autor |
|---|---|---|---|---|
| v6.1.18 | 2026-12-22 | 6 | **Catálogo sin señal** para la app del dueño. `GET api/v1/catalogo/sin-senal` (`catalogo.administrar`): productos con su **versión**, precio y costo vigentes, `precioBase` (el último precio abierto, aunque esté programado), precio programado y fotos, más las clasificaciones activas y el plazo de 12 horas. `POST api/v1/catalogo/cambios`: sube un cambio hecho sin señal (`CREAR`, `EDITAR` o `PRECIO`) con su `claveUnica`, la hora en que se escribió y la de envío (ambas del teléfono). Responde `APLICADO`, `YA_APLICADO` (el envío se repitió: no se aplica dos veces), `CONFLICTO` (otra persona cambió el mismo campo o el precio mientras tanto: no se pisa y vuelven los tres valores y quién lo cambió; los campos que solo tocó uno se juntan solos) o `CONFIRMAR` (esperó más de 12 horas; se reenvía con `sigueValiendo`). Al crear, la app pone el identificador del producto, para encolar su precio y fotos antes de que exista en el servidor. **Un precio rige desde que llega, nunca hacia atrás**: si el inicio pedido ya pasó (también desde la web), rige desde que se guarda; se puede programar para más adelante. Una vigencia que ya empezó no se corrige (`PRECIO_YA_RIGE`): se abre otra. El historial de precios trae `registradoEn`, `registradoPor` y `escritoEn`. Editar un producto acepta `versionBase`: si cambió desde que se abrió, `PRODUCTO_CAMBIADO` con quién y a qué hora. Las fotos aceptan `clave` (repetir la subida devuelve la misma foto) y ordenar acepta `portadaBase` (`PORTADA_CAMBIADA`). La cotización sin precio muestra al personal `cambiosDePrecio`: los productos cuyo precio cambió desde que el cliente pidió. Lo ya acordado en cotizaciones y pedidos no cambia. Migraciones `Sprint6CatalogoSinSenal` (MySQL y SQL Server). Verificador: SIN SEÑAL 1–17 (792 comprobaciones en total). | Dario Haziel Tambo Parra |
| v6.1.21 | 2026-12-22 | 6 | **Filtros en los listados que solo paginaban.** `transportes` (búsqueda por código, placa, transportista o vehículo; `activo`), `rutas` (búsqueda por código, zona, transporte o responsable; `desde`/`hasta`), `entregas` (búsqueda por pedido, cliente o quién recibió; `modalidad`; `desde`/`hasta` sobre la fecha prevista), `recepciones/conflictos` (búsqueda por pedido, cliente, repartidor o motivo), `controles-frio` (búsqueda por cámara, lote, ubicación o responsable; `evaluacion`; fechas), `ordenes-produccion` (búsqueda por código, animal, responsable u observación; `estado`, `tipo`; fechas sobre el inicio previsto), `pesajes` y `entradas-inventario` (búsqueda por lote o producto; fechas; `anulada` en entradas) y `movimientos-stock` (búsqueda por tipo, motivo o responsable; fechas). Las fechas son días de Bolivia, ambos incluidos; un rango al revés responde `FILTRO_INVALIDO`. Verificación: 7 comprobaciones nuevas (`FiltrosListados`). |
| v6.1.20 | 2026-12-22 | 6 | **Barrido de la web fusionada.** En la **papelera**, la cuenta que borró su titular ya no muestra su usuario técnico (`eliminada-…`): dice «Cuenta eliminada por su titular» y no se restaura, igual que su ficha de cliente (`DATOS_BORRADOS`): sus datos personales ya no existen. La papelera trae `restaurable` en cada registro. El **inicio** trae la preparación y la entrega de los últimos pedidos, para mostrar «Despachado» o «Entregado» en vez de «Confirmado». Verificador: una comprobación nueva en «Mi cuenta» y CORRECCIONES 13. | Dario Haziel Tambo Parra |
| v6.1.19 | 2026-12-22 | 6 | **Correcciones tras el recorrido completo.** **Contado al confirmar**: `POST pedidos` con `condicionPago = CONTADO` registra la condición de pago en la misma operación y responde `condicionRegistrada: true` (antes la web la registraba aparte y un pedido confirmado por otro medio quedaba «Sin condición acordada»). **Descuentos en Cobranza**: `GET saldos` resta el descuento del pedido (fidelización, oferta, cupón o resolución comercial) de sus cargos de producto (la oferta, del producto que la tuvo; el cupón, la fidelización o una resolución comercial, en proporción a lo que debe cada uno) y lo informa en `descontado`; el cargo del descuento queda en 0 y el total no cambia. Un pago se reparte sobre lo que de verdad se debe (en un pedido de costilla Bs 84 y chorizo Bs 36 con Bs 12,60 de oferta, Bs 71,40 y Bs 36; antes 84 y 23,40, con el descuento como cargo suelto). **Margen con descuento**: `GET pedidos/{id}` devuelve `margenEstimadoConfirmado` menos los descuentos del pedido y `descuentos` aparte; el reporte de pedidos también los resta. **Mensajes**: los errores de validación por defecto de ASP.NET («The Detalles field is required», «maximum length») se traducen con el nombre del campo; con un solo campo, el mensaje dice qué pasa con él («Agrega al menos un producto.»); los rótulos genéricos («Vigencia del producto seleccionado: …») ya no se anteponen y el «Revisa … antes de volver a guardar» técnico pasa a «Revisa «Campo» y vuelve a intentarlo» solo cuando hace falta. **Descuento sin ganancia**: crear una promoción, subirle el porcentaje o cambiar el producto de una oferta pide `confirmarMargenNoPositivo` (código `CONFIRMAR_MARGEN`, con los productos que quedarían en su costo o por debajo) si el descuento deja alguno sin ganancia. Sin migraciones. Verificador: CORRECCIONES 1–12 (804 comprobaciones en total). | Dario Haziel Tambo Parra |
| v6.1.14 | 2026-12-20 | 6 | **Stock mínimo**: cada producto puede tener un mínimo (`stockMinimo`, opcional, en su unidad de venta). `GET /api/v1/inventario/stock-bajo` (inventario) lista los activos cuyo disponible (lotes aptos y no vencidos menos reservas activas) está por debajo de su mínimo, con lo que falta y lo que ya está en producción; los agotados primero. `PUT /api/v1/productos/{id}/stock-minimo` lo cambia quien administra el catálogo o el inventario (política `stock.minimo`). El tablero avisa del stock bajo (`STOCK_BAJO`, una alerta por producto hasta cinco y luego una que los suma). **Fotos del producto**: hasta 6 por producto (JPG, PNG o WebP de hasta 3 MB, reconocidos por su contenido; la web las reduce antes de subirlas), guardadas en la base para que sobrevivan a cada despliegue. `GET/POST /productos/{id}/fotos`, `DELETE /productos/{id}/fotos/{fotoId}` y `PUT /productos/{id}/fotos/orden` (la primera es la portada; subir, quitar u ordenar pide `catalogo.administrar`; errores `FOTO_VACIA`, `FOTO_GRANDE`, `FOTO_INVALIDA`, `FOTOS_COMPLETAS`). `GET /api/v1/fotos/{id}`, sin sesión y con caché pública permanente (cada foto tiene su propia dirección). **Catálogo público**: `GET /api/v1/catalogo-publico`, sin sesión, lista los productos activos que se venden (no los insumos ni los de clasificaciones inactivas) con precio base vigente, si hay hoy, sus fotos y su clasificación, para la tienda de la web. El escenario de demostración suma cuatro productos, derivados y descripciones. Migraciones `Sprint6StockMinimo` y `Sprint6FotosProducto` (MySQL y SQL Server). Verificador: S6 115–124 (124 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.17 | 2026-12-21 | 6 | **Mi cuenta y extras del comprador**. `api/v1/mi-cuenta` (con sesión): datos de la cuenta y **sesiones abiertas** con el navegador y el sistema de cada una (el inicio de sesión acepta `dispositivo`, el agente del navegador, y guarda un texto corto como «Chrome en Windows»); `POST cerrar-sesiones` cierra las demás o, con `incluirActual=true`, todas; `DELETE sesiones/{id}` cierra una; `PUT clave` cambia la contraseña con la actual (`CLAVE_INCORRECTA`, `CLAVE_IGUAL`) y cierra las demás sesiones. Solo el comprador: `PUT preferencias` (**quiero recibir ofertas**, con la fecha del consentimiento) y `POST eliminar` (**eliminar la cuenta** con su contraseña: la cuenta pierde sus datos y no vuelve a entrar; se cancelan sus solicitudes del portal que no son pedido y sus «avísame»; la ficha de cliente se conserva si tiene pedidos o cotizaciones, y si no, se borran sus datos y va a la papelera; el personal recibe `CUENTA_DEL_PERSONAL`). El registro y la activación aceptan `recibirOfertas`, y la ficha del cliente `recibeOfertas` (lo marca el personal si el cliente lo pidió). `POST cotizaciones/{id}/cancelar-solicitud`: el comprador **cancela su solicitud o cotización** mientras no sea pedido (nuevo estado `CANCELADA`; `COTIZACION_YA_TIENE_PEDIDO`); una cancelación y una confirmación al mismo tiempo no pueden quedar las dos. «Por avisar» suma las **ofertas y cupones vigentes** para los clientes que aceptaron recibirlos, con la plantilla `OFERTA_NUEVA`. Migraciones `Sprint6Cuenta` (MySQL y SQL Server). Verificador: S6 141–147 (147 comprobaciones del Sprint 6 en MySQL, 146 en SQLite). | Dario Haziel Tambo Parra |
| v6.1.16 | 2026-12-20 | 6 | **Plantillas de WhatsApp, «Por avisar» y «Cómo va tu negocio»**. `api/v1/mensajes/plantillas`: los 8 mensajes que el sistema arma (estado del pedido, cobro vencido y por vencer, producto que volvió, descuento de fidelización, atención, invitación al portal y resumen del mes) con su texto por defecto, variables `{cliente}`, `{pedido}`… y un ejemplo; las cambia y restaura quien administra clientes (`TEXTO_INVALIDO`, `VARIABLE_DESCONOCIDA`, `VARIABLE_REQUERIDA` si falta, por ejemplo, el enlace de seguimiento). Los recordatorios de cobro ya usan la plantilla. `GET /mensajes/pendientes` (`clientes.consultar`) junta a quién le falta un mensaje: cobros vencidos o por vencer (vuelven a los 7 días), pedidos listos o en camino de los últimos 3 días, productos que volvieron para quien pidió «avísame» y descuentos de clientes fidelizados (cada 90 días), cada uno con el texto ya armado y su enlace `wa.me`. `POST /mensajes/enviados` registra lo enviado u omitido (sin duplicar en 2 minutos) y lo saca de la lista; el aviso de un producto que volvió queda marcado. `GET api/v1/negocio?mes=&dias=` (`saldos.consultar`): vendido y cobrado de los últimos 12 meses, lo que más se vende y los mejores clientes del periodo, productos con stock sin venderse en 60 días y el resumen del mes comparado con los mismos días del mes anterior, listo para WhatsApp (`MES_INVALIDO`, `DIAS_INVALIDOS`). El código de seguimiento se muestra en dos grupos de 5. Migraciones `Sprint6Mensajes` (MySQL y SQL Server). Verificador: S6 134–140 (141 comprobaciones del Sprint 6 en MySQL, 140 en SQLite). | Dario Haziel Tambo Parra |
| v6.1.15 | 2026-12-20 | 6 | **Ofertas y cupones**: `api/v1/promociones` (ver con `costos.consultar`; crear, editar y pausar con `costos.administrar`). Una **oferta** descuenta un porcentaje a un producto entre dos fechas y se ve en `catalogo-publico` (`oferta`: porcentaje, hasta y nombre; el precio sigue siendo el base). Un **cupón** es un código (`^[A-Z0-9-]{4,30}$`, único) que descuenta todo el pedido, con tope de usos opcional; `GET /promociones/cupon/{codigo}` lo valida con sesión. El comprador lo escribe al solicitar la cotización y el vendedor en la cotización o la venta directa (`cupon`; vacío lo quita). **Un solo descuento por pedido**: al confirmar se calcula fidelización, suma de ofertas y cupón y se aplica el mayor (empate: fidelización, luego cupón); el cupón solo gasta un uso si gana. Se guarda como un cargo de ajuste `PROMOCION` que se recalcula al ajustar el pedido o al registrar el peso real; la confirmación responde `descuento` (tipo, importe, detalle). Errores `FECHAS_INVALIDAS`, `PORCENTAJE_INVALIDO`, `CODIGO_INVALIDO`, `CODIGO_REPETIDO`, `PRODUCTO_REQUERIDO`, `TIPO_FIJO`, `CUPON_INVALIDO`. **Avísame cuando vuelva**: `api/v1/avisos-disponibilidad` (el comprador pide, ve `mios` y cancela; el personal de clientes ve los pendientes con `disponibleAhora` primero y marca `avisado`). **Atención a clientes**: `api/v1/atenciones` (el comprador envía consulta, pedido grande, reclamo u otro, con «prefiero llamada», hasta 5 pendientes; el personal de clientes las ve y las atiende con una respuesta que el comprador lee). Migraciones `Sprint6Promociones` (MySQL y SQL Server). Verificador: S6 125–134 (134 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.13 | 2026-12-20 | 6 | **QR del producto**: cada producto tiene su QR desde que se crea, con el enlace `/p/{id}` de la web (el identificador no cambia aunque se edite el código o el nombre, así que la etiqueta impresa sigue sirviendo). `GET /api/v1/catalogo-publico/{id}`, sin sesión y con el límite por IP del seguimiento, devuelve nombre, clasificación, presentación, precio de venta vigente y si hay stock hoy, sin costos ni existencias exactas; un producto inactivo da 404. **Trazabilidad**: `GET /api/v1/trazabilidad/lotes/{id o código}` (inventario) da el recorrido del lote hacia atrás (producto, orden de producción, animal con su último control sanitario, lotes usados como insumo, procedencia y referencia del lote externo, pesajes) y hacia adelante (cámara y reservado, reservas con su pedido, entrega y nota de venta, órdenes en que se usó y los lotes que salieron, incidencias, movimientos); el cliente solo con pedidos o clientes, la nota solo con saldos. `GET /api/v1/trazabilidad/pedidos/{id}/lotes` (inventario) dice de qué lotes sale cada línea del pedido (reservados o entregados). `GET /api/v1/trazabilidad/productos/{id}` da lo que cada perfil ve de un producto: stock y lotes (inventario), pedidos recientes con su estado: confirmado, en preparación, despachado o entregado (pedidos), y órdenes (producción); el comprador no la consulta. **Buscador**: `GET /api/v1/buscar?q=` encuentra productos, lotes, pedidos (también por código de seguimiento), cotizaciones, clientes, notas de venta, órdenes y animales, según los permisos, con la coincidencia exacta primero; el comprador solo sus pedidos, cotizaciones y notas. La alerta «Lote por vencer» del tablero apunta a la ficha del lote. Sin cambios en la base. Verificador: S6 105–114 (114 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.12 | 2026-12-18 | 6 | **QR del seguimiento en la nota de venta**: el PDF lleva entre las firmas un QR con el enlace público de seguimiento (`Recuperacion:UrlWeb` + `/Seguimiento/CODIGO`), «Sigue tu pedido» y el código en grupos de cuatro; una nota anulada no lo lleva (`CodigoQr`, con QRCoder 1.9.0, MIT; sin servicios externos). `GET notas-venta/{id}` devuelve `codigoSeguimiento` para que la web imprima el mismo QR. **Avisar al cliente**: `GET entregas` trae `codigoSeguimiento` y `clienteId`, para que quien prepara, despacha o recibe una entrega (también el repartidor, que no consulta pedidos) arme el aviso de WhatsApp. Sin cambios en la base. Verificador: S6 99–101 y NV 15 (104 comprobaciones del Sprint 6 en MySQL); el QR del PDF se comprobó además con un lector de códigos. | Dario Haziel Tambo Parra |
| v6.1.11 | 2026-12-18 | 6 | El código de seguimiento pasa de 10 a **16 caracteres** (32¹⁶ combinaciones, dentro de lo habitual de 10 a 22) y, al crear el pedido, se comprueba que no exista antes de guardarlo (la base ya lo exigía único). Los códigos de 10 caracteres de los primeros pedidos siguen valiendo. Migración `Sprint6SeguimientoLargo` (MySQL y SQL Server; en SQL Server se rehace el índice único filtrado). Verificador: S6 92–101 (101 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.10 | 2026-12-18 | 6 | Observaciones de la defensa · venta directa y seguimiento del pedido. La «venta rápida» pasa a llamarse **venta directa** (la ruta sigue siendo `POST /ventas-rapidas`): el personal toma la venta de quien llega al local o escribe, aunque sea su primera compra. `clienteNuevo` (nombre, teléfono, tipo y documento opcional) registra al cliente en la misma operación, en lugar de `clienteId`; si la venta falla, el cliente tampoco queda (`CLIENTE_REQUERIDO`, `VENTA_INVALIDA` con los dos, `CLIENTE_YA_REGISTRADO` si su teléfono ya es de una ficha activa). Cada pedido nace con un `codigoSeguimiento` al azar de 10 caracteres (sin O/0 ni I/1; los pedidos anteriores lo reciben al arrancar) y `GET /api/v1/seguimiento/{codigo}`, sin sesión y con su propio límite por IP, devuelve la barra de estado (Confirmado → En preparación → Listo para recoger, o Preparado → En camino, → Entregado) con la fecha de cada paso, y lo pedido sin precios, teléfono ni dirección; acepta el código en minúsculas o con guion. La entrega guarda `PreparadaEn` y `DespachadaEn`. Migración `Sprint6Seguimiento` (MySQL y SQL Server). Verificador: S6 92–100 (100 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.9 | 2026-12-18 | 6 | Corrige la integración continua: la compilación en Release con `--warnaserror` fallaba por comentarios XML de la documentación de la API que no coincidían con sus parámetros (`recordatorios-cobro`, `seguimientos-cobro`, `reservas`, `incidencias` y la lista de pedidos). Un pedido entregado deja de contar como «pedido abierto»: antes ningún cliente ni producto con una venta entregada se podía desactivar o eliminar, porque el estado `CERRADO` no se asignaba nunca; lo que se deba se sigue revisando como saldo. «Descuento de casero» pasa a llamarse «Descuento por fidelización». Verificador: S6 83 (91 comprobaciones del Sprint 6 en MySQL). | Dario Haziel Tambo Parra |
| v6.1.8 | 2026-12-18 | 6 | Observaciones de la defensa · nota de venta real, mostrador, tipos de cliente y portal: la nota de venta guarda `condicion` (contado o crédito), `pagadoAlEmitir`, `saldoAlEmitir` y `vencimiento` tal como estaban al entregar; el PDF de una venta a crédito lleva «a cuenta», «saldo a crédito», «vence» y el reconocimiento de deuda «Reconozco adeudar Bs X… que pagaré hasta…» junto a la firma (Ley 843 art. 4 a: la venta nace con la entrega, al contado o a crédito). `POST /ventas-rapidas` con `seLlevaAhora` entrega en mostrador en la misma operación (entrega `RETIRO_LOCAL` ya entregada, consumo de las reservas y nota emitida; responde `notaVentaId` y `notaVenta`); exige todo en cámara (`FALTA_STOCK`) y, al contado, el pago completo (`PAGO_PENDIENTE`); `pago.todo` cobra el total exacto con el descuento de casero. Catálogo `GET/POST/PUT /tipos-cliente` y `POST /tipos-cliente/{id}/estado` con clientes, pedidos, lo vendido y la participación de 12 meses; el tipo del cliente debe existir en el catálogo (`TIPO_CLIENTE_INVALIDO`) y renombrar un tipo actualiza a sus clientes. Portal para clientes registrados por el personal: `POST /clientes/{id}/invitacion-portal` genera un código de un solo uso (7 días, cifrado, se anula tras 5 intentos fallidos) y `POST /auth/activar-cliente` crea el usuario comprador de esa misma ficha con el teléfono y el código (error único `ACTIVACION_INVALIDA`). El cliente tiene `correo` (opcional) y `cuentaPortal`. El descuento se llama «Descuento de casero». Migración `Sprint6ClientesYNotaVenta` (MySQL y SQL Server). Verificador: S6 77–90. | Dario Haziel Tambo Parra |
| v6.1.7 | 2026-12-17 | 6 | Observaciones de la defensa · numeración automática y velocidad: el número del pago y de la seña lo pone el sistema (`REC-001`, `REC-002`…) y el del lote también (`LOT-001`…) cuando no se escribe uno; el número que da el banco, el QR o el cheque va aparte en `comprobante` (opcional) y no se puede usar dos veces con el mismo medio (`COMPROBANTE_REPETIDO`). `POST /pagos` sin `aplicaciones` reparte el importe solo, de la deuda más antigua a la más nueva (o solo en `pedidoId`), rechaza cobrar más de lo que se debe y devuelve el número del recibo; con `claveOperacion` un doble envío registra un solo pago (la segunda vez responde 200 con el mismo recibo). Si dos operaciones chocan en la base (interbloqueo), se reintentan solas hasta 5 veces con una espera al azar (probado con 10 ventas rápidas a la vez). Filtros nuevos para no descargar listas completas: `id` en casi todos los listados, `ids` en lotes, rutas, animales, pedidos y entregas, y `estado`, `sinPesaje`, `sinEntrada`, `pesajeIds`, `pedidosEnCurso`, `sinEntrega`. `GET /saldos` y `GET /clientes-fieles` calculan sin listas enormes de identificadores. Migración `Sprint6NumeracionAutomatica` (MySQL y SQL Server). Verificador: S6 66–76. | Dario Haziel Tambo Parra |
| v6.1.6 | 2026-12-17 | 6 | Observaciones de la defensa · despliegue y demostración: `docker-compose.yml` levanta MySQL 8.4, aplica las migraciones (servicio `migrar`, que debe terminar bien antes de arrancar la API), la API con chequeo de salud y la web (`../SGCPuiweb`) apuntando a la API por la red interna; las claves van en `.env` (modelo en `.env.ejemplo`). `scripts/escenario-demostracion.py` carga por la API un escenario listo para mostrar lo que el sistema hace solo. Probado de punta a punta con Docker: migraciones aplicadas, API sana, web respondiendo y escenario cargado. | Dario Haziel Tambo Parra |
| v6.1.5 | 2026-12-17 | 6 | Observaciones de la defensa · venta rápida: `POST /api/v1/ventas-rapidas` recibe el cliente, los productos con su cantidad y cómo paga (contado o crédito, pago inicial y garantía opcionales) y en una sola operación arma la cotización con el precio vigente, la presenta y la acepta, confirma el pedido (reserva solo el stock que hay y deja el resto por producir), registra el pago, la garantía y la condición de pago; el crédito queda solo por lo que falta pagar. Si algo falla (garantía insuficiente, deuda vencida, pago mayor que la venta, producto sin precio) no queda nada registrado. Verificador: 9 comprobaciones nuevas. | Dario Haziel Tambo Parra |
| v6.1.4 | 2026-12-17 | 6 | Observaciones de la defensa · automatización del cobro: la nota de venta se emite sola cuando la entrega queda ENTREGADA (recepción conforme del repartidor o resolución comercial), una sola vez aunque la app reintente; la emisión manual queda para volver a emitir una nota anulada (la lógica pasa a `ServicioNotasVenta`). Un cliente con crédito vencido y saldo no recibe otro crédito (`CLIENTE_CON_DEUDA_VENCIDA`); puede comprar al contado. Nuevo `GET /api/v1/recordatorios-cobro?dias=3`: créditos vencidos o por vencer con saldo, con el mensaje y el enlace de WhatsApp (`wa.me/591…`) listos para enviar. Verificador: 4 comprobaciones nuevas en Sprint 6 y 1 en P1; la prueba de notas lee la nota emitida sola. | Dario Haziel Tambo Parra |
| v6.1.3 | 2026-12-17 | 6 | Observaciones de la defensa · descuento por fidelidad para los clientes más antiguos: al confirmar el pedido de un cliente con la antigüedad y los pedidos anteriores que pide la regla (por defecto 6 meses y 5 pedidos no cancelados), se agrega un cargo de ajuste negativo «Descuento por fidelidad (5 %)» sobre sus productos, que se recalcula si cambia el peso real o se ajusta el pedido. La ficha del pedido y la respuesta de la confirmación traen `descuentoFidelidad`. `GET/PUT /api/v1/fidelidad` consulta y cambia la regla (activa, meses, pedidos, porcentaje hasta 30 %); `GET /api/v1/clientes-fieles` lista a los clientes con su antigüedad, pedidos, total comprado y si ya tienen el descuento. Migración `Sprint6Fidelidad` (MySQL y SQL Server). Verificador: 11 comprobaciones nuevas. | Dario Haziel Tambo Parra |
| v6.1.2 | 2026-12-17 | 6 | Observaciones de la defensa · garantía para vender a crédito: el crédito acordado solo se autoriza si el pedido tiene garantías vigentes por al menos el 30 % del importe (`GARANTIA_REQUERIDA`). Nueva tabla `Garantias` (depósito, cheque, pagaré o prenda, con importe, descripción y referencia). `POST /api/v1/pedidos/{id}/garantias` la registra; `POST /api/v1/garantias/{id}/devolver` la devuelve cuando el pedido ya no debe o se canceló (`GARANTIA_CON_SALDO`); `POST /api/v1/garantias/{id}/ejecutar` cobra con ella un crédito vencido con saldo: registra un pago por lo que cubre y lo aplica a los cargos (`GARANTIA_NO_EJECUTABLE`, `GARANTIA_CERRADA`); `GET /api/v1/garantias` las lista por pedido, cliente o estado. El contado no pide garantía. Migración `Sprint6Garantias` (MySQL y SQL Server). Verificador: 12 comprobaciones nuevas y las pruebas de crédito anteriores registran su garantía. | Dario Haziel Tambo Parra |
| v6.1.1 | 2026-12-17 | 6 | Observaciones de la defensa · ajuste del pedido confirmado: `POST /api/v1/pedidos/{id}/ajustar` baja cada línea a su nueva cantidad o la quita (0), con motivo y antes de preparar; libera y vuelve a reservar, el cargo pasa a lo que se entrega (el de una línea quitada queda anulado) y no baja por debajo de lo pagado (`PAGO_MAYOR_AL_AJUSTE`). `POST /api/v1/pedidos/{id}/entregar-lo-reservado` deja cada línea en lo ya reservado para entregar lo que hay sin esperar la producción. `POST /api/v1/por-producir/reservar` reparte el stock libre entre los pedidos que esperan. Preparar la entrega y comparar el peso recibido ignoran las líneas quitadas. Verificador: 15 comprobaciones nuevas. | Dario Haziel Tambo Parra |
| v6.1.0 | 2026-12-17 | 6 | Observaciones de la defensa · reserva automática: al confirmar un pedido se reserva solo el stock físico apto, empezando por el lote que vence primero; lo que falta queda «por producir» y se reserva solo cuando entra a la cámara, del pedido más urgente al menos urgente. Tolerancia de peso de ±5 % en productos por kg o g: dentro de ese margen la línea se da por completa y se cobra el peso real (cambia la cantidad confirmada y el cargo; la acordada se conserva en `CantidadAcordada`), sin bajar el cargo por debajo de lo ya pagado. Nuevos `GET /api/v1/disponibilidad` (stock, reservado, disponible, por producir y previsto por producto) y `GET /api/v1/por-producir` (lo que falta, con sus pedidos). `POST /api/v1/pedidos` devuelve además qué se reservó y qué falta de cada línea, y la ficha del pedido trae `reservado` y `falta`. Migración `Sprint6ReservaAutomatica` (MySQL y SQL Server). Verificador: 15 comprobaciones nuevas (`ObservacionesDefensa.cs`). | Dario Haziel Tambo Parra |
| v5.1.33 | 2026-12-16 | 5 | Correcciones de los documentos comerciales: el COMPRADOR ve la nota, el recibo y el estado de cuenta de su cliente (`ActorActual.VerDocumentoComercial`); el saldo del recibo es solo el del cliente, igual a Cobranza; el recibo de seña dice «Anticipo del pedido PED-…», con recuadro de devolución y sello ANULADO en diagonal; el estado de cuenta tiene «Saldo anterior», señas al haber, devoluciones al debe, «PED-… · NV-…», totales, saldo en letras y pedidos con vencimiento y días de atraso; su PDF es la tabla Fecha \| Documento \| Concepto \| Debe \| Haber \| Saldo; anular una nota sin motivo responde `MOTIVO_REQUERIDO`. La seña retenida por acuerdo (devolución parcial o sin devolución) pasa al debe en la fecha del acuerdo, así el saldo cumple «Cobranza menos señas vigentes sin aplicar»; la devolución va después de su seña y el descuento acordado va al haber. El PDF de la nota es carta, blanco y negro, con los datos de `Negocio`, recuadro del número, tabla con bordes, conceptos largos en varios renglones y continuación en otra hoja (antes se perdían líneas); «Entregado el» toma la fecha de la resolución comercial si no hubo recepción. Verificador: 43 comprobaciones nuevas en `NotasVenta.cs`. | Dario Haziel Tambo Parra |
| v5.3.7 | 2026-12-15 | 5 | Estado de cuenta del cliente sin valor fiscal: movimientos con saldo corrido, rango de fechas, permisos, vencidos y PDF. | Sofia Cuellar Roca |
| v5.3.6 | 2026-12-15 | 5 | Recibo de pago y seña sin valor fiscal: consulta a partir de `Pago`, aplicaciones a cargos, saldo actual, PDF blanco y negro, devolución de seña y sello de pago anulado. | Sofia Cuellar Roca |
| v5.3.5 | 2026-12-15 | 5 | Nota de venta sin valor fiscal: entidades y migraciones MySQL/SQL Server, numeración correlativa, emisión, consulta, listado, anulación, permisos y PDF blanco y negro con importe en letras. Verificador `NotasVenta.cs`. | Sofia Cuellar Roca |
| v5.2.0 | 2026-12-14 | 5 | Pesaje de lotes por unidad: `PesajePeticion` acepta `Cantidad` y deja `PesoBruto`/`Tara` opcionales. Un lote por unidad exige una cantidad entera mayor que cero (`PESAJE_CANTIDAD_INVALIDA`), rechaza bruto y tara (`PESAJE_UNIDAD_SIN_PESO`, con el lote y el producto) y guarda bruto = neto = cantidad con tara 0, así la entrada física suma 5 unidades y no 5 kg. Un lote en kg o g sigue exigiendo bruto y tara, con el lote en el mensaje y el campo en `detalles`, y rechaza `Cantidad` (`PESAJE_CANTIDAD_NO_CORRESPONDE`). Verificador: 7 comprobaciones nuevas en `PendientesSebastian.cs`. | Angel Sebastian Eguez Mur |
| v5.2.1 | 2026-12-14 | 5 | Orden de producción: errores que nombran el producto. `PREVISION_INVALIDA` se separa en `PRODUCTO_NO_ENCONTRADO` (404, campo `Previsiones[i].ProductoId`), `PREVISION_CLASIFICACION_INACTIVA`, `PREVISION_PRODUCTO_INACTIVO`, `PREVISION_UNIDAD_INCOMPATIBLE` (dice la unidad esperada y la recibida) y `PREVISION_FAMILIA_INCOMPATIBLE` (faeneo → carne fresca, fabricación → derivados). La confirmación de resultados y `FabricaResultado` usan los mismos mensajes con nombre, y el consumo de insumos dice el lote, el producto, lo disponible y lo pedido. Verificador: 8 comprobaciones nuevas en `PendientesSebastian.cs`. | Angel Sebastian Eguez Mur |
| v5.2.2 | 2026-12-14 | 5 | Cámaras y lugares de almacén: entidad `Camara` (código único, nombre, tipo REFRIGERACION/CONGELACION/AMBIENTE, capacidad en kg y rango de temperatura) con `IEliminable`; `Existencia.CamaraId` y `ControlFrio.CamaraId` (el texto `Ubicacion` se conserva); migración `Camaras` en MySQL y SQL Server; al arrancar, cada ubicación escrita a mano pasa a ser una cámara `CAM-001`… y se enlazan sus existencias y lecturas (idempotente). `api/v1/camaras`: listado con búsqueda sin mayúsculas ni tildes, ficha, `ocupacion` (kg ocupados y libres, porcentaje, unidades aparte y lotes), alta, edición, estado y `DELETE ?motivo=`. La entrada física elige la cámara (`CamaraId` y detalle opcional) y se rechaza con `CAMARA_INACTIVA` o `CAMARA_SIN_ESPACIO` (dice los kg libres y sugiere cámaras con lugar); el control de frío elige la cámara, el rechazo bloquea solo sus lotes y la consulta marca `FueraDeRango`; `existencias?camaraId=` con `CamaraId` y `CamaraNombre`. Errores con el campo en `detalles`, auditoría `CREAR_CAMARA`/`EDITAR_CAMARA`/`ESTADO_CAMARA` y cámaras en la papelera. Verificador `PendientesSebastian.cs`. | Angel Sebastian Eguez Mur |
| v5.3.4 | 2026-12-14 | 5 | Papelera (permiso `registros.eliminar`): `GET /papelera?tipo=&busqueda=&pagina=&tamanoPagina=` reúne los registros eliminados de forma lógica de los 23 tipos, lo más reciente primero, con tipo, código, descripción, importe si lo tiene, fecha, quién lo eliminó y motivo; `GET /papelera/tipos` da los tipos para el filtro. `POST /papelera/{tipo}/{id}/restaurar?motivo=` lo devuelve a su listado y queda en la auditoría (`RESTAURAR: motivo`). Restaurar no deshace nada más: un pago, un cargo o una entrada anulados siguen anulados, y un cliente, producto, clasificación, animal o transporte queda inactivo hasta activarlo desde su ficha (la respuesta lo avisa). Se rechaza con `PADRE_ELIMINADO` si el registro del que depende también está en la papelera (por ejemplo, un producto cuya clasificación se eliminó) y con `CODIGO_EN_USO` si otro registro vigente usa su código (los índices únicos de la base ya lo evitan; la regla protege datos cargados a mano). Verificador: 13 comprobaciones nuevas (132 en total). | Dario Haziel Tambo Parra |
| v5.3.3 | 2026-12-14 | 5 | Eliminar registros comerciales (`DELETE ...?motivo=`, permiso `registros.eliminar`): cotización (borrador sin versiones ni pedido: se borra con sus productos; presentada, rechazada, vencida o aceptada sin pedido vigente: papelera; con pedido vigente: `COTIZACION_CON_PEDIDO`), pedido (cancelado o cerrado: papelera; abierto: `PEDIDO_ABIERTO`), cargo (se anula con el mismo motivo si está vigente y va a la papelera; con pagos: `CARGO_CON_PAGOS`), pago (se anula si está vigente y va a la papelera; el de una seña: `SENA_REQUIERE_ACUERDO`), seña (resuelta o aplicada: papelera, y su pago sale de Cobranza; sin resolver: `SENA_SIN_RESOLVER`), seguimiento de cobro (sin gestiones: se borra; cerrado: papelera; abierto con gestiones: `SEGUIMIENTO_CON_GESTIONES`) y entrega (preparada: se borra y el pedido queda sin entrega; entregada, cancelada u observada resuelta: papelera; despachada u observada sin resolver: `ENTREGA_EN_CURSO`). Los listados no muestran lo eliminado; una cotización en la papelera no cambia de estado, no tiene versiones nuevas ni genera pedidos. Verificador: 31 comprobaciones nuevas (119 en total). | Dario Haziel Tambo Parra |
| v5.3.2 | 2026-12-14 | 5 | Eliminar registros de operación (`DELETE ...?motivo=`, permiso `registros.eliminar`): orden de producción (planificada o anulada sin consumos: se borra con sus previsiones; confirmada: papelera; en proceso: `ORDEN_EN_PROCESO`), lote (sin pesaje ni existencia: se borra; existencia en cero: papelera; con stock: `LOTE_CON_STOCK` con los kg), pesaje (sin entrada: se borra y el lote se puede volver a pesar; entrada anulada: papelera; entrada vigente: `PESAJE_CON_ENTRADA`), entrada de inventario (se anula con el mismo motivo si está vigente y va a la papelera; `ENTRADA_EN_USO` si su stock ya se usó), reserva (se libera si está activa y va a la papelera; despachada: `RESERVA_DESPACHADA`), control de frío (apto u observado: se borra; rechazado: papelera y los lotes siguen bloqueados) e incidencia (resuelta: papelera; abierta: `INCIDENCIA_ABIERTA`). Los listados no muestran lo eliminado y un lote en la papelera no recibe pesajes ni controles nuevos (`REGISTRO_ELIMINADO`). El verificador suma 37 comprobaciones (88 en total) y la de previsiones de Sprints 2–4 mira solo su producto. | Dario Haziel Tambo Parra |
| v5.3.1 | 2026-12-14 | 5 | Eliminar datos maestros: `DELETE` con `?motivo=` y el permiso `registros.eliminar` para clasificaciones, productos, precios, clientes, usuarios, transportes, rutas, animales y controles sanitarios. Cada uno con su regla: borrado físico si nada lo referencia, a la papelera (e inactivo) si tiene historial, o rechazo que dice qué resolver (`CLASIFICACION_CON_PRODUCTOS`, `PRODUCTO_CON_EXISTENCIA`, `PRODUCTO_CON_PEDIDOS`, `PRECIO_VIGENTE_UNICO`, `CLIENTE_CON_PEDIDOS`, `CLIENTE_CON_SALDO`, `USUARIO_PROPIO`, `TRANSPORTE_EN_REPARTO`, `RUTA_EN_REPARTO`, `ANIMAL_EN_PRODUCCION`, `CONTROL_SANITARIO_CON_HISTORIAL`). Los listados usan `Vigentes()`; lo eliminado no se reactiva ni se usa en operaciones nuevas. El `DELETE` de clientes pasa de 204 a 200 con el modo. Verificador: 51 comprobaciones de eliminación. | Dario Haziel Tambo Parra |
| v5.3.0 | 2026-12-14 | 5 | Base de la eliminación de registros: interfaz `IEliminable` en las 23 entidades que se pueden eliminar (columnas `EliminadoEn`, `EliminadoPorId` y `MotivoEliminacion`, migración `EliminacionLogica` en MySQL y SQL Server), extensión `Vigentes()` en lugar de un filtro global de EF Core, permiso `registros.eliminar` solo para superadministrador y propietario, `ServicioEliminacion` (borrado físico sin vínculos, a la papelera con historial, auditoría `ELIMINAR_FISICO`/`ELIMINAR_LOGICO` con el motivo), `EliminacionRespuesta` y `Validar.NoEliminado` (`REGISTRO_ELIMINADO`). Verificador `Eliminacion.cs`. | Dario Haziel Tambo Parra |
| v5.4.5 | 2026-12-13 | 5 | Actualiza Microsoft.Bcl.Cryptography a 10.0.16 para corregir una vulnerabilidad. | Angel Sebastian Eguez Mur |
| v5.1.26 | 2026-12-01 | 5 | Segunda prueba web del 1 dic: la resolución de una entrega se guarda como frase legible («Acepta lo entregado tal cual», «Descuento de Bs …», «Se anula el cargo …») en lugar del código del tipo; la auditoría conserva el código para filtrar (H-04). Corrección idempotente al arrancar para los datos guardados antes de v5.1.22: anula los cargos que quedaron vigentes en pedidos cancelados sin despacho ni pagos aplicados (H-02), pone el nombre del producto a los cargos de concepto genérico (M-06) y pasa a frase legible las resoluciones con código (H-04). Verificación SQLite: 176 comprobaciones S2–S4 | Dario Haziel Tambo Parra |
| v5.1.22 | 2026-12-01 | 5 | Correcciones de la prueba web del 1 dic (un commit por hallazgo): cancelar un pedido anula sus cargos (H-02); recepción conforme sin observación y con el peso despachado (H-03); `POST entregas/{id}/resolucion` para resolver una entrega observada o un pedido despachado (aceptar, descontar con cargo `AJUSTE` o anular el cargo de un producto; migración `ResolucionComercialEntrega` en MySQL y SQL Server) (H-04); estado de la entrega en pedidos y reporte, y una sola entrega por pedido (H-05); crédito y seña no mayores al saldo (H-06, H-07); estado de la seña en señas y pagos (H-08, H-09); código y zona de la ruta en `GET entregas` (H-10); filtros de auditoría (H-12); constancia en hora de Bolivia (H-13) y para el repartidor de la entrega y el Administrador, sin saldo (H-14); mensajes de vencimiento y de duplicado, y nombre del producto en el cargo (M-02, M-04, M-06). Opción `--s234-sqlite` del verificador. Verificación SQLite: 171 comprobaciones S2–S4 | Dario Haziel Tambo Parra |
| v5.1.12 | 2026-11-29 | 5 | Referencias a casos de uso con la numeración del diagrama vigente desde el 29 nov (CU01–CU15 de arriba hacia abajo; equivalencia en SGCPdocumentacion `00_Definicion/Matriz_trazabilidad.md`). Solo comentarios, textos y documentación; sin cambios de comportamiento. | Dario Haziel Tambo Parra |
| v5.1.8 | 2026-11-29 | 5 | Accesos por rol definitivos: permiso `entregas.repartir` para el repartidor (app y su ruta), que deja de gestionar rutas, transportes y catálogo; Administrador ve costos sin editarlos y suma el reporte de pedidos; Producción gestiona productos y clasificaciones; `GET entregas` con código de pedido y cliente. Ejecutar una vez con `DatosIniciales:Habilitar=true`. Verificación MySQL: 248 comprobaciones | Dario Haziel Tambo Parra |
| v5.1.5 | 2026-11-26 | 5 | Correcciones de la revisión del Sprint 2: un animal rechazado o faenado no admite otro control (sin incidencias duplicadas); rechazar un animal apto exige motivo y la incidencia lo explica; filtro de animales por arete; una fabricación con consumos no se anula; falla de frío de una cámara completa con hora de inicio (solo lo posterior queda comprometido; migración `InicioFallaFrio` en MySQL y SQL Server); existencias con procedencia, orden y quién/cuándo ingresó a la cámara; `GET usuarios/nombres` (solo id y nombre) y nombre en la auditoría; permiso `entregas.atender`: Ventas atiende retiros en local, a domicilio solo un repartidor; Administrador consulta pedidos para preparar entregas. Verificación MySQL: 236 comprobaciones | Dario Haziel Tambo Parra |
| v4.3.2 | 2026-11-20 | 4 | Resolver incidencias para Producción (endpoint, filtro opcional y verificación) sin rehabilitar el animal ni el lote | Sofia Cuellar Roca |
| v4.3.1 | 2026-11-20 | 4 | Corrección: una orden de producción anulada permanece anulada cuando Sanidad rechaza el animal; no pasa a bloqueada | Sofia Cuellar Roca |
| v4.3.0 | 2026-11-19 | 4 | Seguimiento de cobros para Finanzas (entidad, migraciones MySQL y SQL Server, endpoints y verificación) | Sofia Cuellar Roca |
| v4.1.4 | 2026-11-19 | 4 | Corrección (W3-P1): PDF de evidencias rehecho en A4, una prueba por página con la captura de Swagger a todo el ancho, identificada por operación y código HTTP | Dario Haziel Tambo Parra |
| v4.1.3 | 2026-11-19 | 4 | Web III (W3-P1): sección de entrega al inicio del README (proyecto, versión de .NET, integrantes con usuario de GitHub, repositorio, recurso evaluado y pasos con SQL Server) y PDF de evidencias `docs/Evidencias_API_Integrador.pdf` armado con las capturas de `evidencias/WebIII` | Dario Haziel Tambo Parra |
| v4.4.1 | 2026-11-18 | 4 | Web III (W3-P4): comentarios XML y respuestas de Swagger en Productos, Cotizaciones y Pedidos, contacto del equipo y 12 casos reproducibles en `pruebas/API_Integrador.http`, con preparación del historial comercial y comprobación de persistencia tras reiniciar la API; capturas en `evidencias/WebIII` | Victor Manuel Manrique Arancivia |
| v4.2.0 | 2026-11-18 | 4 | Web III (W3-P2): Clientes como recurso REST. DTO de salida `ClienteRespuesta`; `POST` con 201 y `Location` en clientes, productos y cotizaciones; `DELETE clientes/{id}` con la regla `CLIENTE_CON_HISTORIAL` (409) y auditoría; `GET clientes/{id}/pedidos` con aislamiento del comprador; `ProducesResponseType` y comentarios en `ClientesController`; 20 comprobaciones nuevas en el verificador | Angel Sebastian Eguez Mur |
| v4.1.2 | 2026-11-18 | 4 | SQL Server como segundo motor, elegible con `BaseDatos:Proveedor`: `SgcpContextSqlServer` con migración propia (`Datos/MigracionesSqlServer`) y script `database/EsquemaSqlServer.sql`; manejo de interbloqueos de SQL Server; verificador con `SGCP_SQLSERVER_TEST` y flujo de CI con SQL Server 2022. MySQL sigue siendo el motor por defecto y no cambia | Dario Haziel Tambo Parra |
| v4.1.1 | 2026-11-18 | 4 | Corrección pedida por la web (S3/S4-P2): `GET recepciones/conflictos` y `GET recepciones/{id}` devuelven la versión y el estado actuales de la entrega, para que Ventas revise conflictos sin `entregas.administrar`; el reporte ENTREGAS trae la columna «Entrega» con el id, y `GET pedidos/{pedidoId}/constancia` emite la constancia a Ventas y al comprador conociendo solo el pedido | Dario Haziel Tambo Parra |
| v4.1.0 | 2026-11-07 | 2, 3 y 4 | Parte de API de los tres sprints (S2-P1, S3-P1, S4-P1): producción, sanidad, lotes, pesajes, inventario, reservas y frío; pagos, señas, saldos, transportes, entregas y sincronización con evidencias; reportes por perfil con exportación PDF y Excel, constancia y Adapter fiscal sin proveedor. Patrones Factory Method, Strategy, Facade y Adapter | Dario Haziel Tambo Parra |
| v1.0.1 | 2026-11-07 | 1 | Corrección: el esquema de versiones aclara que MENOR es el número de parte y que la etiqueta de cierre del sprint es `vN.4.0` | Dario Haziel Tambo Parra |
| v1.0.0 | 2026-11-06 | 1 | Corrección: la fábrica de contexto de diseño ya no exige credenciales, de modo que el flujo de CI genera y revisa migraciones sin configurarlas | Dario Haziel Tambo Parra |
| v.0.1.0 | 2026-11-06 | 1 | CU01, CU03, CU05–CU09, permisos, catálogo, vigencias de precio, cotizaciones versionadas, pedidos con margen histórico y Builder, sobre MySQL 8 con tres índices filtrados reemplazados por columnas generadas | Dario Haziel Tambo Parra |

En SGCPapi hay dos versiones distintas que no hay que confundir. La de esta tabla es la del repositorio. El `v1` de `/api/v1/` es la versión del **contrato** que consumen la web y Android, y solo sube si se rompe la compatibilidad con ellos: en el Sprint 2 habrá `v2.x.x` sirviendo en `/api/v1/` y eso es correcto.

## Contrato P1: sprints 2, 3 y 4

Decisiones de Dario confirmadas el 7 de noviembre de 2026: se conservan los seis actores actuales; ventas incluye cobranza (no se agrega «finanzas»). RF-11 no tiene proveedor confirmado: el Adapter registra la operación SIN_PROVEEDOR y no emite comprobantes fiscales. Esta implementación es la base de API que P2 integrará; no implica que las pantallas, Android, diagramas o validación de P3/P4 estén terminados.

### Sincronización de recepción para Android

`POST /api/v1/recepciones/sincronizar`, JWT de ENTREGA. Cuerpo `{ "recepciones": [...] }`, de 1 a 20 elementos. Cada elemento:

```json
{
  "claveUnica": "UUID generado por el teléfono, conservado en reintentos",
  "entregaId": "UUID descargado de mis-entregas",
  "versionBase": 2,
  "autorId": "UUID del usuario autenticado",
  "fechaReal": "2026-11-07T18:00:00Z",
  "pesoRecibido": 12.375,
  "unidad": "kg",
  "conforme": true,
  "receptor": "Nombre de quien recibe",
  "observacion": "",
  "evidencias": [{ "tipo": "image/jpeg", "contenidoBase64": "..." }]
}
```

La evidencia viaja en el mismo cuerpo para guardar recepción y evidencia atómicamente: 1–3 imágenes JPEG/PNG, hasta 512 KiB cada una; el móvil debe reducirlas antes de enviar. El lote completo admite hasta 12 MiB de JSON; si excede, dividir en lotes menores. No enviar rutas locales ni URLs públicas. El servidor valida formato, tamaño, autor y asignación. Guarda los archivos en la base, con hash SHA-256 y acceso autenticado.

Respuesta `{ "resultados": [{ "claveUnica", "recepcionId", "estado", "duplicada", "fechaSincronizacion" }] }`. `estado` es CONFIRMADA o CONFLICTO (y posteriormente DESCARTADA si se resuelve así). Un reintento devuelve la recepción original y no crea filas, incluso tras reasignaciones posteriores; solo su autor o administración puede consultarla. Reutilizar una clave con otro contenido devuelve CLAVE_REUTILIZADA. La clave única tiene índice en MySQL.

Una versión distinta o una entrega que ya no esté DESPACHADA produce una recepción CONFLICTO: queda para revisión y no cambia la entrega. Los demás errores de validación rechazan todo el lote sin escrituras parciales. Un fallo de concurrencia devuelve 409; el cliente reintenta el lote con las mismas claves. La revisión requiere motivo y versión actual; permite aplicar o descartar, conservando la captura original. Conforme -> ENTREGADA; observada -> OBSERVADA. Fecha real y fecha de sincronización se conservan separadas. La recepción registra peso positivo con hasta tres decimales y unidad kg/g, sin modificar stock. Ninguna recepción modifica pagos ni saldos.

`GET /api/v1/mis-entregas` descarga solo entregas del responsable autenticado, previamente despachadas/autorizadas a domicilio. Los retiros locales no se descargan a Android; la web registra su recepción online mediante el mismo contrato de recepción y el responsable asignado. Nunca recibe costos, precios, márgenes ni saldos. Las fechas JSON son UTC. La captura offline queda pendiente en Android hasta recibir confirmación; esta API no implementa la cola local de P2.

### Matriz de reportes propuesta y autorizada para implementar

| Perfil | Clientes | Cotizaciones | Pedidos | Producción | Inventario | Pagos | Entregas |
|---|---|---|---|---|---|---|---|
| ADMINISTRACION | Todos | Todas | Todos, costo y margen históricos | Toda | Todo | Todos | Todas |
| VENTAS | Todos | Todas | Todos, costo y margen históricos | No | No | Todos | Todas |
| PRODUCCION | No | No | No | Toda, sin importes | Todo, sin importes | No | No |
| ALMACEN | No | No | No | Toda, sin importes | Todo, sin importes | No | No |
| ENTREGA | No | No | No | No | No | No | Solo asignadas, sin importes |
| COMPRADOR | No | Propias | Propios, sin costos ni márgenes | No | No | Propios | Propias |

Misma matriz para consulta, PDF y Excel. Filtros admitidos: desde/hasta (UTC), productoId, clasificacionId (tipo de corte/derivado), clienteId y estado según el reporte; los filtros incompatibles se rechazan, no se ignoran. Comprador solicitando cliente ajeno recibe 403. Roles múltiples acumulan permisos operativos, pero una cuenta con COMPRADOR mantiene siempre el aislamiento por cliente y no ve costos/márgenes. P3 puede revisar esta matriz con el equipo.


## Rutas P1 de sprints 2–4

Todas requieren JWT. Swagger muestra los DTO, tipos y enumeraciones. Los listados usan `pagina` y `tamanoPagina` (10/20/50/100), salvo consultas de operación acotadas o reportes (máximo 10000 filas, sin truncar: se pide acotar filtros).

| Módulo | Contrato bajo `/api/v1` |
|---|---|
| Animales y sanidad | `GET/POST animales`, `PUT animales/{id}`, `POST animales/{id}/estado`, `GET/POST animales/{id}/controles-sanitarios` |
| Producción | `GET/POST ordenes-produccion`, `GET ordenes-produccion/{id}`, `POST .../iniciar`, `consumos`, `confirmar`, `anular` |
| Catálogo de resultados | La confirmación recibe una lista de productos y códigos de lote; la consulta muestra producto, familia y tipo de corte/derivado |
| Lotes | `GET lotes`, `POST lotes/externos`, `POST lotes/{id}/rechazar` |
| Almacén | `GET/POST pesajes`, `GET/POST entradas-inventario`, `POST entradas-inventario/{id}/anular`, `GET existencias`, `GET movimientos-stock` |
| Reservas | `GET/POST reservas`, `POST reservas/{id}/liberar`, `GET pedidos-operativos` (sin precios) |
| Frío e incidencias | `GET/POST controles-frio`, `GET incidencias?resuelta=`, `POST incidencias/{id}/resolver`. Frío referencia un lote o una entrega y usa °C con evaluación humana |
| Cargos | `GET/POST cargos`, `POST cargos/{id}/anular`. El POST exige acuerdoServicio y prestadoEn para servicios ya prestados; los cargos de producto nacen al confirmar el pedido |
| Condición acordada | `GET/POST pedidos/{id}/condiciones-pago` |
| Cobranza | `GET/POST pagos`, `POST pagos/{id}/anular`, `GET saldos?clienteId=...&pedidoId=...` |
| Señas | `GET/POST senas`, `POST senas/{id}/aplicar`, `resolver` |
| Seguimiento de cobros | `GET seguimientos-cobro`, `POST condiciones-pago/{id}/seguimientos`, `POST seguimientos-cobro/{id}/gestion`, `cerrar` |
| Transporte | `GET/POST transportes`, `PUT transportes/{id}`, `POST transportes/{id}/estado`, `GET responsables-entrega` |
| Rutas | `GET/POST rutas`, `POST rutas/{id}/finalizar` |
| Entregas | `GET/POST entregas`, `POST entregas/{id}/despachar`, `reasignar`, `GET mis-entregas` |
| Recepción | `POST recepciones/sincronizar`, `GET recepciones/{id}` (incluye `entrega.version`), `GET recepciones/conflictos` (incluye `versionEntrega`, `estadoEntrega` y `pedido`), `POST recepciones/{id}/revisar` (`versionActual` = la versión leída), `GET recepciones/{id}/evidencias/{evidenciaId}` |
| Reportes | `GET reportes` devuelve tipos permitidos; `GET reportes/{tipo}`, `GET reportes/{tipo}/exportar/pdf`, `.../xlsx` |
| Constancia | `GET entregas/{id}/constancia` o `GET pedidos/{pedidoId}/constancia` (toma la entrega ENTREGADA más reciente del pedido; el id de la entrega también sale en el reporte ENTREGAS): PDF con receptor, peso/unidad, fechas UTC, saldo histórico, hashes y evidencia gráfica; solo recepción conforme confirmada y acceso de administración/ventas o comprador propio |
| Fiscal condicional | `GET/POST pedidos/{pedidoId}/registro-fiscal`: referencia estable, estado SIN_PROVEEDOR, sin emisión fiscal real |

### Reglas de operación y migración

- Las órdenes admiten previsiones con producto, cantidad estimada y unidad; no generan disponibilidad ni rendimientos garantizados. El catálogo nunca genera stock. Un faeneo requiere animal aprobado; una fabricación consume existencias aptas no reservadas. La confirmación crea varios lotes con producto y clasificación, todavía sin cantidad confirmada. Pesaje confirma bruto/tara/neto; entrada física incrementa stock una sola vez por lote y producto.
- La recepción externa documentada permite abastecer sin obligar a faenar un animal. Debe pasar igualmente por pesaje y entrada física. Cada consumo envía referenciaUnica UUID, existenciaId y cantidad: reintentar con el mismo contenido devuelve el original; cambiar el contenido con la misma referencia se rechaza. Una existencia tiene una ubicación textual; no hay transferencias entre cámaras ni reposiciones parciales sobre el mismo lote en este alcance.
- Una reserva se puede repartir entre lotes: una abierta por detalle/existencia; la suma no puede exceder el detalle. El despacho exige reserva completa, lote apto y condición comercial satisfecha. Descuenta stock una sola vez y conserva el movimiento. Cancelar un pedido exige acuerdo de resolución para sus señas, libera reservas y marca CANCELADA su entrega preparada; después de despachar requiere resolución comercial.
- El rechazo bloquea los lotes afectados y sus derivados, libera reservas activas y registra incidencias. Nunca suma de vuelta insumos ya consumidos. Una orden ya anulada permanece anulada: el rechazo no la pasa a bloqueada. Resolver una incidencia guarda el motivo y la fecha, y no rehabilita el animal ni el lote. Las anulaciones conservan fila, motivo y auditoría; no existe DELETE físico.
- Los cargos de productos se crean con los importes históricos del pedido. Se usa redondeo acumulado por detalle para que sumen exactamente el total acordado, incluso con fracciones de kilo; no se recalcula el margen histórico. La migración de Sprint 2 también crea cargos para los pedidos confirmados anteriores, sin recalcular precios. Los servicios se registran por separado.
- Saldo = cargos vigentes − aplicaciones de pagos no anulados. Si todavía no existe acuerdo registrado, la consulta indica SIN_ACUERDO; no presume contado ni inventa vencimiento. La seña registra dinero recibido antes de aplicarlo, se aplica completa a un cargo del mismo pedido una sola vez, o se conserva un acuerdo de resolución sin devolución/retención automática. No se aplican pagos entre clientes distintos ni por encima del saldo.
- El acuerdo de crédito exige importe y vencimiento explícitos. Sustituirlo conserva el anterior; después del despacho se conserva el acuerdo histórico. Contado exige saldo cero para despachar. La recepción nunca escribe pagos ni saldos.
- Sanidad: un animal rechazado (BLOQUEADO) o faenado no admite otro control; rechazar exige motivo y, si el animal estaba apto, la incidencia empieza con «Pasó de apto a rechazado». Una fabricación que ya registró consumos no se anula (`ORDEN_CON_CONSUMOS`): el consumo es irreversible.
- Frío: `POST controles-frio` sin lote ni entrega controla la cámara completa (`ubicacion`). Rechazarla exige `inicioFalla`, la hora desde la que estuvo fuera de temperatura según su registro. Quedan en revisión (bloqueados) los lotes que estaban en la cámara en ese lapso; los derivados solo si consumieron después del inicio, y la incidencia anota lo despachado en ese lapso. `inicioFalla` también se acepta al rechazar un lote o una entrega.
- Entregas: a domicilio responde un repartidor (ENTREGA); en retiro en local, un vendedor (VENTAS) o un repartidor que esté en el local. Ventas, con `entregas.atender`, prepara y despacha solo retiros en local, ve solo sus entregas y registra la recepción de las que tiene asignadas (`recepciones/sincronizar` pide `entregas.atender` y sigue exigiendo que la captura sea del responsable).
- Accesos por rol (v5.1.8), sembrados por `DatosIniciales`:
  - SUPERADMIN y PROPIETARIO: todos los permisos salvo `entregas.repartir`.
  - ADMINISTRADOR: usuarios, clientes, catálogo, producción, inventario, frío, pedidos (consulta), rutas y transportes (`entregas.administrar`), conflictos (`entregas.revisar`), `entregas.atender` y `costos.consultar` sin editar. Sin cobranza ni auditoría. Reportes: clientes, pedidos, producción, inventario y entregas.
  - PRODUCCION: además de producción, gestiona el catálogo (`catalogo.administrar`: productos y clasificaciones, incluido activar y desactivar).
  - ENTREGA: `entregas.repartir` (`GET mis-entregas` y finalizar su ruta), `entregas.atender`, `frio.administrar` y `reportes.consultar`. Ya no gestiona rutas ni transportes ni consulta el catálogo. `POST rutas/{id}/finalizar` admite `entregas.administrar` o `entregas.repartir`; con este último, solo la ruta propia.
  - `GET entregas` incluye `pedidoCodigo` y `cliente`, para que quien atiende sus entregas las identifique sin consultar pedidos.
- Las entregas son completas, una por pedido; no se implementa entrega parcial. Retiros locales tienen responsable sin ruta obligatoria; domicilio requiere ruta. Una reasignación cambia la versión y las capturas antiguas requieren revisión. Ruta terminada requiere entregas confirmadas, observadas o canceladas y conflictos resueltos. La API no puede detectar capturas que nunca salieron del teléfono: P2 debe impedir el cierre mientras su cola local tenga envíos pendientes.
- Tras actualizar una base existente, ejecuta la API con `DatosIniciales:Habilitar=true` una vez: incorpora permisos y actualiza las seis responsabilidades estándar sin reemplazar cuentas. Las responsabilidades estándar se mantienen desde el código; las adicionales no se reescriben.
- Se conservan las migraciones InicialSprint1, Sprint2Produccion, Sprint3PagosEntregas, Sprint4ReportesFiscal y PrecisionesAceptacionP1. La última incorpora detalles explícitos del Excel omitidos en el reparto resumido: peso/unidad de recepción, saldo histórico de constancia, referencia del consumo, previsiones y evidencia de prestación del servicio. `database/Sprint2Produccion.sql`, `Sprint3PagosEntregas.sql` y `Sprint4ReportesFiscal.sql` son incrementales desde el sprint anterior; después debe aplicarse `database/PrecisionesAceptacionP1.sql`. `database/EsquemaCompleto.sql` es para base vacía. No ejecutar un script incremental sobre un esquema distinto; preferir `dotnet ef database update`.

### Exportaciones y patrones

[ClosedXML 0.105.1](https://www.nuget.org/packages/ClosedXML/0.105.1) genera XLSX tipados sin requerir Excel instalado. [PDFsharp 6.2.4](https://www.nuget.org/packages/PDFsharp/6.2.4) genera los PDF en .NET; la fuente DejaVu Sans está incluida con su licencia para evitar depender de fuentes del equipo. [QRCoder 1.9.0](https://www.nuget.org/packages/QRCoder/1.9.0) (MIT) arma el QR del seguimiento que va en la nota de venta. No se usa Office, Chromium ni un servicio externo. Los valores textuales del XLSX se escriben como texto, no como fórmulas.

- Builder: pedido histórico desde cotización aceptada (Sprint 1).
- Factory Method: resultados de faeneo/fabricación; selector por fábricas registradas en DI (Sprint 2).
- Strategy: contado y crédito acordado antes de despacho (Sprint 3).
- Facade: autorización y consulta única para JSON, PDF y XLSX (Sprint 4).
- Adapter: contrato fiscal con implementación sin proveedor; no simula emisión fiscal (Sprint 4).
- Command y State del Android corresponden a P2 y no se declaran implementados por esta API.

Las fechas de inventario filtran por fecha de producción del lote y muestran existencias actuales, no reconstruyen un inventario histórico. Un filtro por producto en pedidos/cotizaciones selecciona documentos que lo incluyen y conserva su total completo. Reportes de clientes y pagos no admiten producto; producción e inventario no admiten cliente. No se modifica el estado de una cotización vencida al reportarla. La constancia conserva el saldo al confirmar la recepción; no lo reemplaza con pagos posteriores. Como contiene saldo, se restringe a administración/ventas y comprador propio, no al repartidor.

### Comprobación P1

Con `SGCP_MYSQL_TEST` configurada, `dotnet run --project tests/SGCP.Verificacion` ejecuta Sprint 1 y S2–S4 en una base nueva y la elimina al terminar. Repetir con `LANG=es_BO.UTF-8 LC_ALL=es_BO.UTF-8` y con `LANG=C LC_ALL=C`. `--solo-sprint1` limita el recorrido al anterior. Sin la variable se conserva la prueba SQLite del Sprint 1; la certificación de producción/inventario y reportes se hace sobre MySQL real.

El ensayo de volumen siembra 2000 pedidos adicionales exclusivamente en esa base temporal y mide la consulta HTTP del reporte. Es una medición técnica local, no sustituye RNF de usabilidad, hardware del docente ni pruebas Android en teléfono.
