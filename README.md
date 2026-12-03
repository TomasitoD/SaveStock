# SaveStock

SaveStock es un inventario para negocios pequeños. La **Práctica 1** entrega la primera pieza del Core
funcionando completa, el **control de acceso** (registro con activación por correo, sesión con bloqueo
por intentos, roles y administración de usuarios, recuperación y cambio de contraseña, y la cola de
correos con su enviador aparte), y deja declarada la **estructura de la máquina de estados** de la orden
de compra, la entidad central del inventario.

La **Asignación 2** agrega la segunda pieza del Core, la **gestión de permisos**: un usuario Estándar
pide un permiso que su rol no le da, un Administrador lo aprueba o lo rechaza con un motivo, y al
aprobarlo el sistema lo aplica solo. Se verifica en la [sección 8](#8-gestión-de-permisos-rf-gp-01-a-rf-gp-07-rd-04-rd-06-rd-07-rd-09)
y sus pruebas se ejecutan como dice [Pruebas](#pruebas).

La **Práctica 2** amplía esa suite hasta cubrir las siete reglas RF-GP y demuestra que detecta los seis
defectos de la variante B: cada defecto está plantado en su propia etiqueta, y la sección
[Defectos](#defectos) dice qué prueba lo detecta.

La **Práctica 3** pone a funcionar el **módulo de inventario**: las órdenes de compra se crean, se
consultan, se envían, se reciben y se cancelan (ver la [sección 9](#9-órdenes-de-compra-rf-neg-02-a-rf-neg-06-rf-neg-09-rd-04-rd-07-rd-09)).
Un Estándar solo puede recibir una orden si un Administrador le aprobó el permiso, y solo recibe las
suyas: la orden de otro usuario le responde `404`, igual que al consultarla.

La **Práctica 4** agrega la tercera pieza del Core, el **manejador de documentos** (subir, listar,
descargar y eliminar de forma lógica, ver la [sección 10](#10-documentos-rf-doc-01-a-rf-doc-05-rd-06-rd-07)),
empaqueta todo para que levante con **un solo comando de Docker** (ver [Contenedor](#contenedor)) e
integra una **API externa** de tasa de cambio para calcular el total en dólares de una orden (ver
[API externa](#api-externa)).

La **Práctica 5** agrega la cuarta y la quinta pieza del Core: las **notificaciones** (bandeja interna y
correo por la cola, con el correo desactivable, ver [Notificaciones](#notificaciones)) y los **reportes
con agregación** filtrables por fechas (ver [Reportes](#reportes)), y completa la **cola de correos** con
reintentos limitados, estado `Fallido` y consulta para el Administrador (ver la
[sección 5](#5-correo-por-cola-con-el-servidor-smtp-apagado-rf-not-08-rf-not-09-rf-not-10-rf-not-11-rf-not-12-rf-not-13)).

Las **Asignaciones 3 y 4** auditan lo delegado en la Práctica 5 y agregan la sexta pieza del Core, el
**historial de auditoría** (ver [Auditoría](#auditoría)).

El **proyecto final** completa el ciclo del inventario: **catálogo de productos** con marca de stock bajo
(ver [Productos](#productos)), **proveedores** con el costo de cada producto y **órdenes de compra por
productos** donde lo que realmente llega entra al stock y define lo que se paga (ver
[Proveedores](#proveedores)), **ventas** que descuentan el stock solas (ver [Ventas](#ventas)) y reportes
de compras, ventas y **ganancia o pérdida** exportables a Excel (ver [Reportes](#reportes)). Además corrige los hallazgos de seguimiento (un Estándar solo recibe sus propias
órdenes, dos cambios simultáneos de estado no se pisan y un correo interrumpido vuelve a la cola) y
entrega una **interfaz web completa** en **<http://localhost:5080/app/>** para usar todo el sistema desde
el navegador (ver [Interfaz web](#interfaz-web)).

Todos los comandos de este README se ejecutan **desde la raíz del repositorio**.

## Contenedor

La forma recomendada de correr SaveStock: solo hace falta [Docker](https://docs.docker.com/get-docker/)
(Docker Desktop, OrbStack o Docker Engine con el plugin `compose`). No hay que instalar .NET ni crear
ninguna base a mano.

```bash
git clone https://github.com/TomasitoD/SaveStock.git
cd SaveStock
git checkout proyecto-final
cp .env.example .env
docker compose up --build
```

La aplicación responde en **<http://localhost:5080>**: la interfaz web está en
**<http://localhost:5080/app/>** y la documentación de la API en <http://localhost:5080/scalar>. Para
comprobarlo, en otra terminal:

```bash
curl http://localhost:5080/api/salud
```

`{"estado":"ok"}`. La primera construcción tarda unos minutos porque descarga las imágenes de .NET.

**Detener el proyecto:** `Ctrl+C` en la terminal donde corre, o desde otra terminal en la raíz:

```bash
docker compose down
```

`docker compose down` **sin `-v`** conserva los datos. Con `-v` se borran los volúmenes y se empieza de
cero.

**Qué levanta `docker-compose.yml`:**

| Pieza | Qué es |
|---|---|
| Servicio `web` | La aplicación (API, páginas y documentación). Es el único que publica un puerto: `5080`. |
| Servicio `enviador` | El enviador de correos. No arranca con `up`: se ejecuta cuando hace falta con `docker compose run --rm enviador`, procesa la cola y termina. |
| Volumen `datos` | Las bases SQLite (`savestock.db` y `inventario.db`): usuarios, sesiones, solicitudes, órdenes y registros de documentos (RD-09). |
| Volumen `documentos` | Los archivos de los documentos subidos, fuera de la imagen (RF-DOC-05). |

No hay un motor de base de datos aparte: SQLite es un archivo y vive en el volumen `datos`. Las
variables llegan desde el `.env` (que no se versiona); `docker-compose.yml` solo fija las rutas de los
volúmenes dentro del contenedor.

**Con los valores de `.env.example`:** el administrador inicial es `admin@example.com` con contraseña
`Admin12345`; el servidor SMTP es de ejemplo, así que el enviador deja los correos `Pendiente` y los
enlaces se leen de la cola (como en el resto de este README); y la clave de la API externa es de
ejemplo, así que el total en dólares responde un rechazo controlado (ver [API externa](#api-externa)).

**Seguir las secciones "Cómo verificar" con el contenedor.** Esas secciones están escritas para
`dotnet run`. Con el contenedor funcionan igual con dos cambios:

1. Las consultas `sqlite3 datos/...` se hacen dentro del contenedor. Define una vez esta función en la
   terminal donde vas a probar (bash o zsh), y todos los comandos `sqlite3` del README funcionan tal
   como están escritos:

   ```bash
   sqlite3() { docker compose exec -T web sqlite3 "$@"; }
   ```

2. Donde diga `dotnet run --project src/SaveStock.Enviador`, ejecuta `docker compose run --rm enviador`.
   En la Preparación, `ADMIN_CORREO=admin@example.com` y `ADMIN_CONTRASENA=Admin12345`.

**Los datos sobreviven a destruir el contenedor (RF-DOC-05, RD-09).** Después de subir un documento
(sección 10):

```bash
docker compose down
docker compose up -d
```

El documento sigue en `GET /api/documentos`, se descarga, y el usuario registrado inicia sesión. Los
volúmenes se ven con `docker volume ls` (`<carpeta>_datos` y `<carpeta>_documentos`).

## API externa

SaveStock usa **[ExchangeRate-API](https://www.exchangerate-api.com)** para saber cuántos pesos
dominicanos vale un dólar hoy.

- **Operación que la usa:** `GET /api/ordenes/{id}/total-usd`. Toma el monto en pesos de una orden de
  compra (`montoDop`, se indica al crearla) y devuelve su total en dólares con la tasa del día. Es una
  operación del módulo de inventario: la tasa no se reenvía tal cual, se usa para calcular el total.
- **Variable:** `EXCHANGE_API_KEY` (RD-10). Se lee del entorno; llega al contenedor desde el `.env`, que
  no se versiona. La clave no está en el código, en el `Dockerfile`, en `docker-compose.yml`, en la
  imagen ni en el historial. Una clave gratis se obtiene en <https://www.exchangerate-api.com> con un
  correo.
- **Dónde está:** `src/SaveStock.Inventario/TasaDeCambio/ClienteExchangeRateApi.cs` (la llamada) y
  `ServicioOrdenesCompra.TotalEnDolaresAsync` (el cálculo).

**Probarlo.** Con la sesión del administrador inicial (los valores de `.env.example`):

```bash
API=http://localhost:5080
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"admin@example.com","contrasena":"Admin12345"}' | jq -r .token)
ORDEN=$(curl -s -X POST "$API/api/ordenes" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"proveedor":"Distribuidora Central","montoDop":15000}' | jq .id)
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes/$ORDEN/total-usd" -H "Authorization: Bearer $TOKEN"
```

Con una clave real en el `.env`, esta es la respuesta real que se obtuvo el 10 de noviembre de 2026
(15 000 pesos ÷ 60.7489 pesos por dólar = 246.92 dólares; la clave no aparece en ella):

```json
{"ordenId":2,"montoDop":15000.0,"pesosPorDolar":60.7489,"montoUsd":246.92,"fechaTasa":"Wed, 11 Nov 2026 00:00:02 +0000"} -> 200
```

**Rechazos controlados (RD-07, RD-08).** Si la API no se puede usar, la operación responde `503` con un
mensaje comprensible y el resto del sistema sigue funcionando (la orden se puede consultar, enviar,
etc.):

| Situación | Respuesta |
|---|---|
| Con la clave de ejemplo de `.env.example` | `{"mensaje":"El servicio de tasa de cambio rechazó la clave configurada en EXCHANGE_API_KEY."} -> 503` |
| `EXCHANGE_API_KEY` vacía o sin definir | `{"mensaje":"La consulta de la tasa de cambio no está configurada: falta la variable EXCHANGE_API_KEY."} -> 503` |
| La API no responde (sin red, caída o lenta: espera 10 segundos) | `{"mensaje":"El servicio de tasa de cambio no responde. Intenta más tarde."} -> 503` |

## Notificaciones

Cuarta pieza del Core (RF-NOT-01 a RF-NOT-07). Cuando pasa algo que le importa a un usuario, el sistema
le deja un aviso en su **bandeja interna** y, además, le **encola un correo** con el mismo título (el
asunto) y el mismo mensaje (RF-NOT-06). La operación nunca habla con el servidor SMTP: el correo sale
cuando se ejecuta el enviador (`docker compose run --rm enviador`, o `dotnet run --project src/SaveStock.Enviador`).
Solo se notifica si la operación tuvo éxito.

| Evento | Quién recibe el aviso | Título |
|---|---|---|
| Un usuario crea una solicitud de permiso (RF-NOT-01) | Cada Administrador **activo** (uno desactivado no recibe nada) | `Nueva solicitud de permiso` |
| Un Administrador aprueba la solicitud (RF-NOT-02) | El solicitante | `Solicitud de permiso aprobada` |
| Un Administrador rechaza la solicitud (RF-NOT-02) | El solicitante; el mensaje trae el permiso y el motivo | `Solicitud de permiso rechazada` |
| Se recibe una orden de compra (RF-NOT-03) | Quien creó la orden; el mensaje trae el número y el proveedor | `Orden de compra recibida` |

Crear, enviar o cancelar una orden no notifica a nadie.

| Operación | Ruta | Acceso |
|---|---|---|
| Consultar mis notificaciones, de la más nueva a la más vieja (RF-NOT-04) | `GET /api/notificaciones` (opcional `?soloNoLeidas=true`) | Sesión válida |
| Marcar una como leída (RF-NOT-05) | `POST /api/notificaciones/{id}/leer` | Sesión válida, solo las propias |
| Ver mi preferencia de correo (RF-NOT-07) | `GET /api/notificaciones/preferencias` | Sesión válida |
| Cambiar mi preferencia de correo (RF-NOT-07) | `PUT /api/notificaciones/preferencias` con `{"recibirPorCorreo": false}` | Sesión válida |

Cada notificación se devuelve con `id`, `titulo`, `mensaje`, `leida` y `fechaCreacion` (UTC). Marcar la
de otro usuario responde `404` igual que un id que no existe, así nadie sabe qué ids son de otros
(RD-06). La preferencia arranca en `true` y solo afecta a las notificaciones: los correos de activación
y de recuperación de contraseña se encolan siempre.

- **Dónde está:** `src/SaveStock.Core/Notificaciones/ServicioNotificaciones.cs` (bandeja, preferencia y
  los dos canales). Los eventos se disparan en `ServicioGestionPermisos` (crear, aprobar y rechazar) y en
  `ServicioOrdenesCompra.RecibirAsync`; los endpoints están en `src/SaveStock.Web/Endpoints/NotificacionesEndpoints.cs`.

> **Si ya habías ejecutado una versión anterior**, borra los datos antes de arrancar
> (`docker compose down -v`, o `rm -rf datos` sin Docker): `EnsureCreated` no agrega la tabla
> `Notificaciones` ni la columna `RecibirNotificacionesPorCorreo` a una base que ya existe.

**Probarlo.** Con el contenedor levantado y los valores de `.env.example`. Las consultas `sqlite3` usan la
función de [Contenedor](#contenedor) (`sqlite3() { docker compose exec -T web sqlite3 "$@"; }`).

1. Sesión del administrador inicial y de un usuario Estándar, Luis (su enlace de activación se lee de la
   cola porque usa `example.com`):

   ```bash
   API=http://localhost:5080
   ADMIN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
     -d '{"correo":"admin@example.com","contrasena":"Admin12345"}' | jq -r .token)
   curl -s -o /dev/null -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
     -d '{"nombre":"Luis","correo":"luis@example.com","contrasena":"clave1234"}'
   ENLACE=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='luis@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
   curl -s -o /dev/null "$ENLACE"
   LUIS=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
     -d '{"correo":"luis@example.com","contrasena":"clave1234"}' | jq -r .token)
   ```

2. **Crear una solicitud** avisa al Administrador (RF-NOT-01):

   ```bash
   SOLICITUD=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $LUIS" \
     -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}' | jq .id)
   curl -s -w ' -> %{http_code}\n' "$API/api/notificaciones" -H "Authorization: Bearer $ADMIN"
   ```

   `[{"id":1,"titulo":"Nueva solicitud de permiso","mensaje":"luis@example.com solicitó el permiso VerListadoUsuarios.","leida":false,...}] -> 200`

3. **Aprobarla** avisa a Luis (RF-NOT-02):

   ```bash
   curl -s -o /dev/null -X POST "$API/api/permisos/solicitudes/$SOLICITUD/aprobar" -H "Authorization: Bearer $ADMIN"
   curl -s -w ' -> %{http_code}\n' "$API/api/notificaciones" -H "Authorization: Bearer $LUIS"
   ```

   `[{"id":2,"titulo":"Solicitud de permiso aprobada","mensaje":"Tu solicitud del permiso VerListadoUsuarios fue aprobada y el permiso ya está aplicado.",...}] -> 200`

4. **Rechazar** otra solicitud avisa a Luis con el motivo (RF-NOT-02):

   ```bash
   SOLICITUD2=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $LUIS" \
     -H 'Content-Type: application/json' -d '{"permiso":"RecibirOrdenesDeCompra"}' | jq .id)
   curl -s -o /dev/null -X POST "$API/api/permisos/solicitudes/$SOLICITUD2/rechazar" -H "Authorization: Bearer $ADMIN" \
     -H 'Content-Type: application/json' -d '{"motivo":"Todavía no recibes mercancía"}'
   curl -s -w ' -> %{http_code}\n' "$API/api/notificaciones?soloNoLeidas=true" -H "Authorization: Bearer $LUIS"
   ```

   La primera de la lista: `"titulo":"Solicitud de permiso rechazada","mensaje":"Tu solicitud del permiso RecibirOrdenesDeCompra fue rechazada. Motivo: Todavía no recibes mercancía"`.

5. **Recibir una orden** avisa a quien la creó (RF-NOT-03):

   ```bash
   ORDEN=$(curl -s -X POST "$API/api/ordenes" -H "Authorization: Bearer $LUIS" -H 'Content-Type: application/json' \
     -d '{"proveedor":"Distribuidora Caribe","montoDop":15000}' | jq .id)
   curl -s -o /dev/null -X POST "$API/api/ordenes/$ORDEN/enviar" -H "Authorization: Bearer $LUIS"
   curl -s -o /dev/null -X POST "$API/api/ordenes/$ORDEN/recibir" -H "Authorization: Bearer $ADMIN"
   curl -s "$API/api/notificaciones" -H "Authorization: Bearer $LUIS" | jq '.[0]'
   ```

   `"titulo": "Orden de compra recibida"`, `"mensaje": "La orden de compra número 1 del proveedor Distribuidora Caribe fue recibida."`.

6. **Marcar como leída** solo la propia (RF-NOT-05, RD-06):

   ```bash
   NOTIFICACION=$(curl -s "$API/api/notificaciones" -H "Authorization: Bearer $LUIS" | jq '.[0].id')
   curl -s -w ' -> %{http_code}\n' -X POST "$API/api/notificaciones/$NOTIFICACION/leer" -H "Authorization: Bearer $LUIS"
   curl -s -w ' -> %{http_code}\n' -X POST "$API/api/notificaciones/$NOTIFICACION/leer" -H "Authorization: Bearer $ADMIN"
   curl -s -w ' -> %{http_code}\n' "$API/api/notificaciones"
   ```

   La de Luis responde `200` con `"leida":true` (marcarla otra vez también responde `200` y no cambia
   nada); la misma con la sesión del Administrador responde `{"mensaje":"No existe una notificación con ese id."} -> 404`;
   sin token, `401`.

7. **Desactivar el correo** (RF-NOT-07): desde ahí, los avisos del Administrador solo quedan en su bandeja.

   ```bash
   curl -s -w ' -> %{http_code}\n' "$API/api/notificaciones/preferencias" -H "Authorization: Bearer $ADMIN"
   curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/notificaciones/preferencias" -H "Authorization: Bearer $ADMIN" \
     -H 'Content-Type: application/json' -d '{"recibirPorCorreo":false}'
   ```

   `{"recibirPorCorreo":true} -> 200` y `{"recibirPorCorreo":false} -> 200`. Sin el valor (`{}`) responde
   `400`. Para volver a activarlo, el mismo `PUT` con `true`.

8. **Los correos** quedan en la cola como `Pendiente`, uno por aviso (RF-NOT-06):

   ```bash
   sqlite3 datos/savestock.db "select Id, Destinatario, Asunto, Estado from CorreosEnCola;"
   docker compose run --rm enviador
   ```

   La consulta muestra un correo por cada aviso de los pasos 2 a 5 (además del de activación de Luis);
   si Luis crea otra solicitud después del paso 7, el Administrador recibe la notificación pero no se
   encola ningún correo para él. El enviador es el que intenta mandarlos por SMTP; con el servidor de
   ejemplo de `.env.example` no llegan a ningún lado, pero las operaciones respondieron igual.

## Reportes

Dos reportes que exigen sesión (RF-REP-01 a RF-REP-05). La base agrupa los datos (consulta con
`GROUP BY`): la respuesta trae **un elemento por grupo**, nunca la lista de registros.

| Reporte | Ruta | Pregunta que responde |
|---|---|---|
| Solicitudes de permiso por estado (Core) | `GET /api/reportes/solicitudes-permiso` | ¿Cuántas solicitudes de permiso hay en cada estado en el período? |
| Compras por proveedor (inventario) | `GET /api/reportes/compras-por-proveedor` | ¿A qué proveedores le estamos comprando más, y cuánto dinero en pesos le hemos comprometido a cada uno en el período? |

- **Solicitudes por estado:** `porEstado` con un `{estado, cantidad}` por cada estado que tenga
  solicitudes, y el `total`.
- **Compras por proveedor:** un `{proveedor, cantidadOrdenes, totalDop, promedioDop}` por proveedor, de
  mayor a menor `totalDop`. Las órdenes `Cancelada` no cuentan; el promedio se redondea a centavos.
- **Rango de fechas:** `?desde=AAAA-MM-DD&hasta=AAAA-MM-DD`, en UTC y **las dos inclusivas**:
  `hasta=2026-11-30` incluye todo el 30 de noviembre hasta las 23:59:59. Se filtra por la fecha de
  creación. Las dos son opcionales; sin ellas el reporte abarca todo. Una fecha con otro formato o
  `desde` posterior a `hasta` responde `400` con un mensaje que dice cuál está mal.
- **Un Estándar solo ve lo suyo:** sus solicitudes y las órdenes que creó. Un Administrador ve las de
  todos. Sin sesión, `401`.

**Probarlo.** Con la sesión del administrador inicial (los valores de `.env.example`):

```bash
API=http://localhost:5080
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"admin@example.com","contrasena":"Admin12345"}' | jq -r .token)
curl -s -w ' -> %{http_code}\n' "$API/api/reportes/solicitudes-permiso?desde=2026-11-01&hasta=2026-11-30" \
  -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/reportes/compras-por-proveedor?desde=2026-11-01&hasta=2026-11-30" \
  -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/reportes/compras-por-proveedor?desde=30-11-2026" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/reportes/solicitudes-permiso"
```

Con una solicitud pendiente y tres órdenes creadas en noviembre (dos a `Distribuidora Caribe` por 10 000 y
20 000 pesos y una a `Agro Cibao` por 5 000), se obtiene:

```json
{"porEstado":[{"estado":"Pendiente","cantidad":1}],"total":1} -> 200
[{"proveedor":"Distribuidora Caribe","cantidadOrdenes":2,"totalDop":30000.0,"promedioDop":15000.0},{"proveedor":"Agro Cibao","cantidadOrdenes":1,"totalDop":5000.0,"promedioDop":5000.0}] -> 200
{"mensaje":"La fecha «desde» no es válida. Usa el formato AAAA-MM-DD."} -> 400
{"mensaje":"Necesitas iniciar sesión."} -> 401
```

Con el token de un Estándar, los mismos comandos cuentan solo sus solicitudes y sus órdenes.

### Compras, ventas y ganancia (RF-REP-06 a RF-REP-08)

Aceptan el mismo `?desde=&hasta=` y también agrupan en la base. Responden `{ filas, totales }`.

| Reporte | Ruta | Quién | Qué trae |
|---|---|---|---|
| Compras recibidas | `GET /api/reportes/compras` | Con sesión (el Estándar, solo las órdenes que creó) | Por proveedor y producto: `cantidadSolicitada`, `cantidadRecibida` y `montoPagadoDop` (recibido × costo). Solo órdenes `Recibida`, por su fecha de recepción. Totales: `ordenes`, unidades y monto. |
| Ventas | `GET /api/reportes/ventas` | Con sesión (el Estándar, solo sus ventas) | Por producto: `unidades` e `ingresosDop`, de mayor a menor ingreso. Totales: `ventas`, `unidades`, `ingresosDop`. |
| General | `GET /api/reportes/general` | Solo Administrador (Estándar: `403`) | Por producto: proveedores, unidades compradas y su costo, `costoPromedioDop`, unidades vendidas, ingresos, `costoDeLoVendidoDop`, `gananciaDop` y `stockActual`. Totales: `comprasDop`, `ingresosDop`, `costoDeLoVendidoDop`, `gananciaDop`. |
| General en CSV | `GET /api/reportes/general.csv` | Solo Administrador | El reporte general como archivo para Excel. |

**Ganancia bruta = ingresos por ventas − costo de lo vendido**, y el costo de lo vendido es
**unidades vendidas × costo promedio de compra**. Si se compraron 10 a 50 y 10 a 70, el promedio es 60;
al vender 5 a 100 hay 500 de ingresos, 300 de costo y 200 de ganancia. El promedio es el de las compras
recibidas en el período; si en el período no se compró ese producto se usa el de todas sus compras, y si
nunca se compró es 0. Una ganancia negativa es una pérdida.

**El CSV** está en UTF-8 con BOM (así Excel muestra bien las tildes), separado por `;` (el separador que
espera Excel en español), con los números en formato `1234.50`, una fila de encabezados en español y una
fila `TOTAL` al final. Llega como adjunto `reporte-general-<desde>-<hasta>.csv`. En la web, la pestaña
**General** de Reportes tiene el botón **Exportar a Excel**.

```bash
curl -s "$API/api/reportes/compras?desde=2026-11-01&hasta=2026-11-30" -H "Authorization: Bearer $TOKEN"
curl -s "$API/api/reportes/ventas?desde=2026-11-01&hasta=2026-11-30" -H "Authorization: Bearer $TOKEN"
curl -s "$API/api/reportes/general?desde=2026-11-01&hasta=2026-11-30" -H "Authorization: Bearer $TOKEN"
curl -s -o reporte.csv "$API/api/reportes/general.csv?desde=2026-11-01&hasta=2026-11-30" -H "Authorization: Bearer $TOKEN"
```

## Productos

Catálogo de productos del inventario con su stock (RF-NEG-10 a RF-NEG-14). Vive en la tabla `Productos`
de `datos/inventario.db`; las reglas están en `src/SaveStock.Inventario/Productos/ServicioProductos.cs`.

| Operación | Ruta | Quién puede |
|---|---|---|
| Listar y buscar (RF-NEG-10) | `GET /api/productos?buscar=texto` | Cualquier usuario con sesión |
| Consultar uno (RF-NEG-10) | `GET /api/productos/{id}` | Cualquier usuario con sesión |
| Crear (RF-NEG-11) | `POST /api/productos` → `201` | Administrador |
| Editar (RF-NEG-12) | `PUT /api/productos/{id}` → `200` | Administrador |
| Eliminar (RF-NEG-13) | `DELETE /api/productos/{id}` → `204` | Administrador |

- **Cuerpo de crear y editar:** `{ "nombre", "sku", "descripcion", "precioDop", "stock", "stockMinimo" }`.
  El nombre (hasta 100 caracteres) y el SKU (hasta 40) son obligatorios; la descripción (hasta 500) es
  opcional. Precio, stock y stock mínimo no pueden ser negativos; si no se envían quedan en `0`.
- **SKU único sin distinguir mayúsculas:** si ya existe `ARR-001`, crear o editar otro con `arr-001`
  responde `409`.
- **Búsqueda:** `buscar` filtra por nombre o SKU que contengan el texto, sin distinguir mayúsculas. El
  listado sale ordenado por nombre.
- **Stock bajo (RF-NEG-14):** cada producto trae `stockBajo`, que es `true` cuando `stock <= stockMinimo`.
- **Respuesta:** `{ "id", "nombre", "sku", "descripcion", "precioDop", "stock", "stockMinimo", "stockBajo", "fechaCreacion" }`
  (la fecha en UTC).
- **Errores:** datos inválidos `400`, producto que no existe `404`, SKU repetido `409`, un Estándar que
  crea, edita o elimina `403`, sin sesión `401`.

> **Si ya habías ejecutado una versión anterior**, borra los datos antes de arrancar
> (`docker compose down -v`, o `rm -rf datos` sin Docker): `EnsureCreated` no agrega la tabla
> `Productos` a una base `inventario.db` que ya existe.

**Probarlo.** Con la sesión del administrador inicial (los valores de `.env.example`):

```bash
API=http://localhost:5080
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"admin@example.com","contrasena":"Admin12345"}' | jq -r .token)
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/productos" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"nombre":"Arroz Selecto 5 lb","sku":"ARR-001","descripcion":"Saco de arroz","precioDop":250,"stock":3,"stockMinimo":5}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/productos" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"nombre":"Otro arroz","sku":"arr-001","precioDop":100,"stock":1,"stockMinimo":0}'
curl -s -w ' -> %{http_code}\n' "$API/api/productos?buscar=arroz" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/productos/1" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"nombre":"Arroz Selecto 5 lb","sku":"ARR-001","descripcion":"Saco de arroz","precioDop":250,"stock":40,"stockMinimo":5}'
curl -s -w ' -> %{http_code}\n' -X DELETE "$API/api/productos/1" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/productos"
```

El primero responde `201` con `"stockBajo":true` (3 no supera el mínimo de 5), el segundo `409` porque
el SKU ya existe en otras mayúsculas, la búsqueda `200` con el producto, la edición `200` con
`"stockBajo":false`, la eliminación `204` y el último `401` porque no lleva sesión. Con el token de un
Estándar, el listado y la consulta responden `200` y crear, editar o eliminar responden `403`.

## Proveedores

Proveedores con los productos que ofrecen y su costo (RF-NEG-15, RF-NEG-16), órdenes de compra por
productos (RF-NEG-17) y recepción real al stock (RF-NEG-18, RF-NEG-19). Tablas `Proveedores`,
`ProductosDeProveedor` y `LineasOrdenCompra` de `datos/inventario.db`; las reglas están en
`src/SaveStock.Inventario/Proveedores/ServicioProveedores.cs` y
`src/SaveStock.Inventario/OrdenesDeCompra/ServicioOrdenesCompra.cs`. En la interfaz: **Administración → Proveedores**.

| Operación | Ruta | Quién puede |
|---|---|---|
| Listar con productos y costos (RF-NEG-15) | `GET /api/proveedores` | Administrador |
| Consultar uno | `GET /api/proveedores/{id}` | Administrador |
| Crear | `POST /api/proveedores` `{ "nombre", "contacto" }` → `201` | Administrador |
| Editar | `PUT /api/proveedores/{id}` | Administrador |
| Eliminar | `DELETE /api/proveedores/{id}` → `204` (`409` si tiene órdenes) | Administrador |
| Ofrecer un producto o cambiar su costo (RF-NEG-16) | `PUT /api/proveedores/{id}/productos/{productoId}` `{ "costoDop" }` | Administrador |
| Dejar de ofrecerlo | `DELETE /api/proveedores/{id}/productos/{productoId}` | Administrador |
| Opciones para el formulario de órdenes, **sin costos** (RF-NEG-17) | `GET /api/proveedores/opciones` | Cualquier usuario con sesión |

- El nombre es obligatorio (hasta 100) y único sin distinguir mayúsculas (`409`); el contacto es opcional (hasta 200).
- **Crear una orden por productos:** `POST /api/ordenes` con `{ "proveedorId", "lineas": [{ "productoId", "cantidad" }] }`.
  Quien pide no escribe precios: el costo de cada línea se **copia** del catálogo del proveedor en ese
  momento (si después cambia, la orden conserva el suyo) y `montoDop` = Σ cantidad × costo. Responde `400`
  si el proveedor no existe, no hay líneas, el proveedor no ofrece un producto, una cantidad no es mayor
  que 0 o un producto se repite. `proveedor` guarda el nombre del proveedor, así el reporte de compras por
  proveedor sigue igual.
- **Formato anterior (legado):** `{ "proveedor", "montoDop" }` se sigue aceptando para no romper los
  clientes y las pruebas existentes. Crea una orden sin líneas; al recibirla no cambia el stock.
- **Recibir:** `POST /api/ordenes/{id}/recibir` con el cuerpo opcional
  `{ "lineas": [{ "productoId", "cantidadRecibida" }] }`. Lo que no se indica llegó completo. Cada cantidad
  debe estar entre 0 y lo pedido (`400` si no, y nada cambia). En el mismo guardado que el paso a
  `Recibida` se anota lo recibido por línea, se suma al `stock` del producto y se calcula
  `montoRecibidoDop` = Σ recibido × costo copiado. Si llegó menos, la orden igual queda `Recibida` y la
  diferencia queda en cada línea. Siguen igual el permiso `RecibirOrdenesDeCompra`, el `404` de una orden
  ajena para un Estándar, el `409` de concurrencia y la notificación a quien creó la orden.
- **Respuesta de una orden:** además de lo anterior trae `proveedorId`, `montoRecibidoDop` y
  `lineas: [{ productoId, nombreProducto, costoUnitarioDop, cantidadSolicitada, cantidadRecibida, subtotalSolicitadoDop, subtotalRecibidoDop }]`.

> **Si ya habías ejecutado una versión anterior**, borra los datos antes de arrancar
> (`docker compose down -v`, o `rm -rf datos` sin Docker): `EnsureCreated` no agrega las tablas nuevas
> ni las columnas `ProveedorId` y `MontoRecibidoDop` a una base `inventario.db` que ya existe.

**Probarlo.** Con el `TOKEN` del administrador del ejemplo de productos y un producto con id `1`:

```bash
curl -s -X POST "$API/api/proveedores" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"nombre":"Distribuidora Caribe","contacto":"809-555-0101"}'
curl -s -X PUT "$API/api/proveedores/1/productos/1" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"costoDop":180}'
ORDEN=$(curl -s -X POST "$API/api/ordenes" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"proveedorId":1,"lineas":[{"productoId":1,"cantidad":10}]}' | jq -r .id)
curl -s -o /dev/null -X POST "$API/api/ordenes/$ORDEN/enviar" -H "Authorization: Bearer $TOKEN"
curl -s -X POST "$API/api/ordenes/$ORDEN/recibir" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"lineas":[{"productoId":1,"cantidadRecibida":7}]}'
curl -s "$API/api/productos/1" -H "Authorization: Bearer $TOKEN" | jq .stock
```

La orden se crea con `"montoDop":1800`; al recibirla queda `Recibida` con `"montoRecibidoDop":1260`
(7 × 180) y el stock del producto sube 7 unidades. Con el token de un Estándar, `GET /api/proveedores`
responde `403` y `GET /api/proveedores/opciones` responde `200` sin ningún costo.

## Ventas

Órdenes de venta con descuento automático de stock (RF-NEG-20 a RF-NEG-22). Viven en las tablas
`OrdenesVenta` y `LineasVenta` de `datos/inventario.db`; las reglas están en
`src/SaveStock.Inventario/Ventas/ServicioVentas.cs`. En la interfaz web, la vista **Ventas** (`#/ventas`).

| Operación | Ruta | Quién puede |
|---|---|---|
| Registrar (RF-NEG-20, RF-NEG-21) | `POST /api/ventas` → `201` | Cualquier usuario con sesión |
| Listar (RF-NEG-22) | `GET /api/ventas` | El Estándar ve las suyas; el Administrador, todas |
| Consultar una (RF-NEG-22) | `GET /api/ventas/{id}` | Igual; una venta ajena para un Estándar responde `404` |

- **Cuerpo:** `{ "cliente", "lineas": [{ "productoId", "cantidad" }] }`. El cliente es opcional (hasta 100
  caracteres). Al menos una línea, cantidad mayor que 0 y sin productos repetidos.
- **Precio copiado:** cada línea guarda el nombre y el `precioDop` del producto en el momento de la venta;
  si después cambia el catálogo, la venta conserva lo que se cobró.
- **Stock (RF-NEG-21):** la venta y el descuento del stock van en la misma transacción. Si a un producto
  no le alcanza el stock responde `409` con el nombre y lo que queda, y no cambia nada (tampoco las
  líneas anteriores). Cada descuento es un `UPDATE ... WHERE Stock >= cantidad`: si dos ventas compiten
  por la última unidad, solo una la consigue.
- **Respuesta:** `{ "id", "usuarioId", "cliente", "fecha", "totalDop", "lineas": [{ "productoId", "nombreProducto", "precioUnitarioDop", "cantidad", "subtotalDop" }] }`.
  El listado sale de la más reciente a la más antigua.
- **Errores:** datos inválidos `400`, producto o venta que no existe `404`, stock insuficiente `409`, sin
  sesión `401`.

> **Si ya habías ejecutado una versión anterior**, borra los datos antes de arrancar
> (`docker compose down -v`, o `rm -rf datos` sin Docker): `EnsureCreated` no agrega las tablas de
> ventas a una base `inventario.db` que ya existe.

**Probarlo.** Con la sesión del administrador inicial, crea un producto con 3 unidades y véndelo:

```bash
API=http://localhost:5080
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"admin@example.com","contrasena":"Admin12345"}' | jq -r .token)
PRODUCTO=$(curl -s -X POST "$API/api/productos" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"nombre":"Aceite 1 L","sku":"ACE-001","precioDop":400,"stock":3,"stockMinimo":1}' | jq -r .id)
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ventas" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d "{\"cliente\":\"Juan\",\"lineas\":[{\"productoId\":$PRODUCTO,\"cantidad\":2}]}"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ventas" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d "{\"lineas\":[{\"productoId\":$PRODUCTO,\"cantidad\":2}]}"
curl -s -w ' -> %{http_code}\n' "$API/api/productos/$PRODUCTO" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/ventas" -H "Authorization: Bearer $TOKEN"
```

La primera venta responde `201` con `"totalDop":800`, la segunda `409` ("No hay stock suficiente de
"Aceite 1 L": quedan 1 unidades."), el producto queda con `"stock":1` y el listado trae una sola venta.

## Auditoría

SaveStock guarda un **historial de auditoría** de los cambios importantes del Core (RF-AUD-01 a
RF-AUD-07): quién actuó (id y correo), qué acción, sobre qué entidad y cuál de sus registros, cuándo
(UTC) y qué había antes y después. Vive en la tabla `RegistrosAuditoria` de `savestock.db`, así que
sobrevive a reiniciar la web y al contenedor (RD-09).

| Acción | Entidad | Valor anterior → valor nuevo | Quién actúa |
|---|---|---|---|
| `AprobarSolicitudPermiso` | `SolicitudPermiso` | `{"Estado":"Pendiente"}` → `{"Estado":"Aplicada"}` | El Administrador |
| `RechazarSolicitudPermiso` | `SolicitudPermiso` | `{"Estado":"Pendiente"}` → `{"Estado":"Rechazada","MotivoRechazo":"..."}` | El Administrador |
| `SubirDocumento` | `Documento` | `{}` → `{"Nombre":..,"Tipo":..,"TamanoBytes":..}` | Quien lo sube |
| `EliminarDocumento` | `Documento` | `{"Eliminado":false}` → `{"Eliminado":true}` | El dueño o un Administrador |
| `CambiarRol` | `Usuario` | `{"Rol":"Estandar"}` → `{"Rol":"Administrador"}` | El Administrador |
| `DesactivarUsuario` / `ReactivarUsuario` | `Usuario` | `{"Activo":true}` ↔ `{"Activo":false}` | El Administrador |
| `ForzarRestablecimientoContrasena` | `Usuario` | `{}` → `{"IniciadoPor":"Administrador"}` | El Administrador |
| `RestablecerContrasena` | `Usuario` | `{}` → `{"IniciadoPor":"Usuario"}` o `{"IniciadoPor":"Administrador"}` | El propio usuario |

Los valores son JSON con **solo los campos que cambian**; `{}` significa que el dato no existía antes (o
que no hay nada que se pueda mostrar). En los restablecimientos de contraseña `IniciadoPor` dice si el
código lo pidió el propio usuario o lo emitió un Administrador; **nunca** se guardan la contraseña, su
hash ni el código (RF-AUD-05). Solo se auditan entidades del Core (RD-03).

> **Si ya habías ejecutado una versión anterior**, detén la web y borra `datos/` antes de arrancarla
> (`rm -rf datos`): `EnsureCreated` no agrega la tabla `RegistrosAuditoria` a una base que ya existe.

**Preparar.** Con la web corriendo y las variables `API`, `ADMIN_CORREO`, `ADMIN_CONTRASENA` y
`CONTRASENA` de la [Preparación](#preparación) (con `.env.example`: `admin@example.com` y
`Admin12345`). Rosa y Beto son dos usuarios Estándar:

```bash
for NOMBRE in rosa beto; do
  curl -s -o /dev/null -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
    -d "{\"nombre\":\"$NOMBRE\",\"correo\":\"$NOMBRE@example.com\",\"contrasena\":\"$CONTRASENA\"}"
  ENLACE=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$NOMBRE@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
  curl -s -o /dev/null "$ENLACE"
done
ADMIN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$ADMIN_CORREO\",\"contrasena\":\"$ADMIN_CONTRASENA\"}" | jq -r .token)
ROSA=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"rosa@example.com\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
ADMIN_ID=$(sqlite3 datos/savestock.db "select Id from Usuarios where Correo='$ADMIN_CORREO';")
ROSA_ID=$(sqlite3 datos/savestock.db "select Id from Usuarios where Correo='rosa@example.com';")
BETO_ID=$(sqlite3 datos/savestock.db "select Id from Usuarios where Correo='beto@example.com';")
```

**Provocar cada evento.** Cada comando responde `200` (o `201`):

```bash
# RF-AUD-02: Rosa pide dos permisos; el Administrador aprueba uno y rechaza el otro.
S1=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $ROSA" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}' | jq .id)
S2=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $ROSA" \
  -H 'Content-Type: application/json' -d '{"permiso":"RecibirOrdenesDeCompra"}' | jq .id)
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/permisos/solicitudes/$S1/aprobar" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/permisos/solicitudes/$S2/rechazar" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"motivo":"Tu área no recibe mercancía."}'

# RF-AUD-03: Rosa sube un documento y lo elimina.
echo "Factura 001" > factura.txt
DOC=$(curl -s -X POST "$API/api/documentos" -H "Authorization: Bearer $ROSA" -F "archivo=@factura.txt;type=text/plain" | jq .id)
curl -s -o /dev/null -w '%{http_code}\n' -X DELETE "$API/api/documentos/$DOC" -H "Authorization: Bearer $ROSA"

# RF-AUD-04: el Administrador cambia el rol de Beto, lo desactiva y lo reactiva.
curl -s -o /dev/null -w '%{http_code}\n' -X PUT "$API/api/admin/usuarios/$BETO_ID/rol" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"rol":"Administrador"}'
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/admin/usuarios/$BETO_ID/desactivar" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/admin/usuarios/$BETO_ID/reactivar" -H "Authorization: Bearer $ADMIN"

# RF-AUD-05: Rosa recupera su contraseña ella misma; a Beto se la fuerza el Administrador y él define una nueva.
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/contrasena/recuperar" -H 'Content-Type: application/json' \
  -d '{"correo":"rosa@example.com"}'
CODIGO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='rosa@example.com' order by Id desc limit 1;" | sed -n 's/^Código: //p')
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/contrasena/restablecer" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"rosa@example.com\",\"codigo\":\"$CODIGO\",\"contrasenaNueva\":\"nueva5678\"}"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/admin/usuarios/$BETO_ID/forzar-restablecimiento" -H "Authorization: Bearer $ADMIN"
CODIGO_BETO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='beto@example.com' order by Id desc limit 1;" | sed -n 's/^Código: //p')
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/contrasena/restablecer" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"beto@example.com\",\"codigo\":\"$CODIGO_BETO\",\"contrasenaNueva\":\"otra5678\"}"
```

**Consultar el historial (RF-AUD-07).** `GET /api/admin/auditoria`, del más nuevo al más viejo:

```bash
curl -s "$API/api/admin/auditoria" -H "Authorization: Bearer $ADMIN" | jq -c '.[]'
```

Respuesta real en una base recién creada (Administrador id 1, Rosa id 2, Beto id 3; las fechas serán
otras):

```json
{"id":10,"usuarioId":3,"usuarioCorreo":"beto@example.com","accion":"RestablecerContrasena","entidad":"Usuario","entidadId":3,"fecha":"2026-11-30T01:44:42.0857Z","valorAnterior":"{}","valorNuevo":"{\"IniciadoPor\":\"Administrador\"}"}
{"id":9,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"ForzarRestablecimientoContrasena","entidad":"Usuario","entidadId":3,"fecha":"2026-11-30T01:44:42.058532Z","valorAnterior":"{}","valorNuevo":"{\"IniciadoPor\":\"Administrador\"}"}
{"id":8,"usuarioId":2,"usuarioCorreo":"rosa@example.com","accion":"RestablecerContrasena","entidad":"Usuario","entidadId":2,"fecha":"2026-11-30T01:44:42.033311Z","valorAnterior":"{}","valorNuevo":"{\"IniciadoPor\":\"Usuario\"}"}
{"id":7,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"ReactivarUsuario","entidad":"Usuario","entidadId":3,"fecha":"2026-11-30T01:44:41.978607Z","valorAnterior":"{\"Activo\":false}","valorNuevo":"{\"Activo\":true}"}
{"id":6,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"DesactivarUsuario","entidad":"Usuario","entidadId":3,"fecha":"2026-11-30T01:44:41.965207Z","valorAnterior":"{\"Activo\":true}","valorNuevo":"{\"Activo\":false}"}
{"id":5,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"CambiarRol","entidad":"Usuario","entidadId":3,"fecha":"2026-11-30T01:44:41.955036Z","valorAnterior":"{\"Rol\":\"Estandar\"}","valorNuevo":"{\"Rol\":\"Administrador\"}"}
{"id":4,"usuarioId":2,"usuarioCorreo":"rosa@example.com","accion":"EliminarDocumento","entidad":"Documento","entidadId":1,"fecha":"2026-11-30T01:44:41.941644Z","valorAnterior":"{\"Eliminado\":false}","valorNuevo":"{\"Eliminado\":true}"}
{"id":3,"usuarioId":2,"usuarioCorreo":"rosa@example.com","accion":"SubirDocumento","entidad":"Documento","entidadId":1,"fecha":"2026-11-30T01:44:41.922205Z","valorAnterior":"{}","valorNuevo":"{\"Nombre\":\"factura.txt\",\"Tipo\":\"text/plain\",\"TamanoBytes\":12}"}
{"id":2,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"RechazarSolicitudPermiso","entidad":"SolicitudPermiso","entidadId":2,"fecha":"2026-11-30T01:44:41.901325Z","valorAnterior":"{\"Estado\":\"Pendiente\"}","valorNuevo":"{\"Estado\":\"Rechazada\",\"MotivoRechazo\":\"Tu área no recibe mercancía.\"}"}
{"id":1,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"AprobarSolicitudPermiso","entidad":"SolicitudPermiso","entidadId":1,"fecha":"2026-11-30T01:44:41.8839Z","valorAnterior":"{\"Estado\":\"Pendiente\"}","valorNuevo":"{\"Estado\":\"Aplicada\"}"}
```

**Filtros.** Se pueden combinar; los que no se envían no filtran. `desde` y `hasta` son días
`AAAA-MM-DD` en UTC y **los dos se incluyen completos** (`hasta=2026-11-30` abarca todo el 30):

```bash
HOY=$(date -u +%F)
curl -s "$API/api/admin/auditoria?usuarioId=$ROSA_ID" -H "Authorization: Bearer $ADMIN" | jq -c '.[] | [.accion, .entidadId]'
curl -s "$API/api/admin/auditoria?entidad=Documento" -H "Authorization: Bearer $ADMIN" | jq -c '.[] | [.accion, .usuarioCorreo]'
curl -s "$API/api/admin/auditoria?desde=$HOY&hasta=$HOY" -H "Authorization: Bearer $ADMIN" | jq length
curl -s "$API/api/admin/auditoria?hasta=2020-01-01" -H "Authorization: Bearer $ADMIN" | jq length
curl -s "$API/api/admin/auditoria?usuarioId=$ADMIN_ID&entidad=Usuario&desde=$HOY" -H "Authorization: Bearer $ADMIN" | jq -c '.[] | [.accion, .entidadId]'
```

| Filtro | Resultado |
|---|---|
| `usuarioId` = Rosa | Lo que hizo Rosa: `RestablecerContrasena`, `EliminarDocumento`, `SubirDocumento` |
| `entidad=Documento` | Solo `EliminarDocumento` y `SubirDocumento` (los dos de `rosa@example.com`) |
| `desde` y `hasta` = hoy | `10`: todo lo de hoy, incluido lo de hace un momento |
| `hasta=2020-01-01` | `0` |
| Administrador + `Usuario` + desde hoy | `ForzarRestablecimientoContrasena`, `ReactivarUsuario`, `DesactivarUsuario`, `CambiarRol` |

**Rechazos (RF-AUD-07, RD-06, RD-07).** El historial es solo del Administrador; el rechazo lo hace el
servidor aunque la petición se arme a mano:

```bash
ROSA=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"rosa@example.com","contrasena":"nueva5678"}' | jq -r .token)
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria" -H "Authorization: Bearer $ROSA"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria?usuarioId=abc" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria?entidad=OrdenDeCompra" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria?desde=2026-13-01" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/auditoria?desde=2026-12-01&hasta=2026-11-01" -H "Authorization: Bearer $ADMIN"
```

| Caso | Respuesta |
|---|---|
| Rosa (Estándar) | `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403` |
| Sin sesión | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |
| `usuarioId` que no es un número (o `0`) | `{"mensaje":"El filtro «usuarioId» debe ser un número mayor que cero."} -> 400` |
| Entidad que no se audita | `{"mensaje":"El filtro «entidad» no es válido. Usa SolicitudPermiso, Documento o Usuario."} -> 400` |
| Fecha mal escrita | `{"mensaje":"La fecha «desde» no es válida. Usa el formato AAAA-MM-DD."} -> 400` |
| `desde` después de `hasta` | `{"mensaje":"La fecha «desde» no puede ser posterior a «hasta»."} -> 400` |

**No se puede editar ni borrar (RF-AUD-06).** La única ruta es el `GET`; no existe ninguna operación
de edición ni de borrado, ni en la API ni en el servicio (`ServicioAuditoria` solo tiene `Registrar` y
`ListarAsync`), y las propiedades de `RegistroAuditoria` solo se asignan al crearlo:

```bash
curl -s -o /dev/null -w '%{http_code}\n' -X DELETE "$API/api/admin/auditoria/1" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w '%{http_code}\n' -X PUT "$API/api/admin/auditoria/1" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{}'
curl -s -o /dev/null -w '%{http_code}\n' -X DELETE "$API/api/admin/auditoria" -H "Authorization: Bearer $ADMIN"
sqlite3 datos/savestock.db "select count(*) from RegistrosAuditoria;"
```

Responde `404`, `404` (esas rutas no existen), `405` (la ruta solo acepta `GET`) y `10`: el historial
sigue completo. Para ver que no hay contraseñas ni códigos guardados:

```bash
sqlite3 datos/savestock.db "select Id, UsuarioCorreo, Accion, ValorAnterior, ValorNuevo from RegistrosAuditoria where Accion like '%Contrasena%';"
```

```text
8|rosa@example.com|RestablecerContrasena|{}|{"IniciadoPor":"Usuario"}
9|admin@example.com|ForzarRestablecimientoContrasena|{}|{"IniciadoPor":"Administrador"}
10|beto@example.com|RestablecerContrasena|{}|{"IniciadoPor":"Administrador"}
```

**Dónde está:** `src/SaveStock.Core/Auditoria/` (`RegistroAuditoria`, `ServicioAuditoria`) y
`src/SaveStock.Web/Endpoints/AuditoriaEndpoints.cs`. Cada servicio auditado llama a
`ServicioAuditoria.Registrar` justo antes de su `SaveChanges`.

## Requisitos

- Con Docker (recomendado): solo Docker, ver [Contenedor](#contenedor).
- Sin Docker: [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (`dotnet --version` debe mostrar `10.x`).
- `curl`, para las verificaciones de abajo.
- Opcionales: `sqlite3`, para leer la base de datos (viene instalado en macOS y en casi todas las
  distribuciones de Linux), y `jq`, para sacar el token de las respuestas JSON (cada comando que lo usa
  trae también la versión sin `jq`).

Los comandos están escritos para bash o zsh (macOS, Linux, o Git Bash / WSL en Windows).

## Instalación

```bash
git clone https://github.com/TomasitoD/SaveStock.git
cd SaveStock
git checkout practica-4
dotnet restore
```

## Variables de entorno

La configuración se lee **solo** de variables de entorno (RD-10); en el repositorio no hay ninguna
credencial. Hay dos formas de darlas:

- **Archivo `.env` (recomendado):** copia la plantilla y completa los valores. El `.env` está en
  `.gitignore`, así que nunca se sube. La web y el enviador lo cargan solos al arrancar.

  ```bash
  cp .env.example .env
  ```

- **Variables exportadas** en la terminal (`export SMTP_HOST=...`). Si una variable está definida en el
  entorno y también en el `.env`, gana la del entorno. Eso sirve para cambiar una sola variable en un
  comando, por ejemplo `SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador`.

| Variable | Para qué sirve | Obligatoria |
|---|---|---|
| `SAVESTOCK_DB_RUTA` | Archivo SQLite del Core (usuarios, sesiones, tokens, cola de correos). La web y el enviador usan el mismo. Si está vacía: `datos/savestock.db`. | No |
| `SAVESTOCK_INVENTARIO_DB_RUTA` | Archivo SQLite del inventario (órdenes de compra). Si está vacía: `datos/inventario.db`. | No |
| `SAVESTOCK_DOCUMENTOS_RUTA` | Carpeta de los archivos de los documentos. Si está vacía: `datos/documentos`. | No |
| `SAVESTOCK_URL_BASE` | URL pública de la web, con la que se arman los enlaces de los correos. Si está vacía: `http://localhost:5080`. | No |
| `SAVESTOCK_ADMIN_CORREO` | Correo del administrador inicial. Se crea activado al iniciar la web si todavía no existe. | Sí, para tener un Administrador |
| `SAVESTOCK_ADMIN_CONTRASENA` | Contraseña del administrador inicial (al menos 8 caracteres, con letras y números). | Sí, para tener un Administrador |
| `SAVESTOCK_ADMIN_NOMBRE` | Nombre del administrador inicial. | Sí, para tener un Administrador |
| `SMTP_HOST` | Servidor SMTP con el que el enviador manda los correos. | Sí, para el enviador |
| `SMTP_PUERTO` | Puerto del servidor SMTP. Si está vacía: `587`. | No |
| `SMTP_USUARIO` | Usuario con el que el enviador se autentica en el servidor SMTP. | Sí, para el enviador |
| `SMTP_CONTRASENA` | Contraseña del usuario SMTP. | Sí, para el enviador |
| `SMTP_REMITENTE` | Dirección que aparece como remitente de los correos. | Sí, para el enviador |
| `EXCHANGE_API_KEY` | Clave de ExchangeRate-API para el total en dólares de una orden (ver [API externa](#api-externa)). | Solo para esa operación |

Si falta alguna de las tres `SAVESTOCK_ADMIN_*`, no se crea el administrador inicial. Las variables
`SMTP_*` solo las lee el enviador: la web nunca se conecta al servidor de correo.

**Correo real con Gmail.** Sirve cualquier servidor SMTP. Con una cuenta de Gmail:

1. Activa la verificación en dos pasos de la cuenta de Google.
2. Crea una contraseña de aplicación en <https://myaccount.google.com/apppasswords>.
3. En el `.env`: `SMTP_HOST=smtp.gmail.com`, `SMTP_PUERTO=587`, tu dirección de Gmail en
   `SMTP_USUARIO` y en `SMTP_REMITENTE`, y la contraseña de aplicación (16 letras, sin espacios) en
   `SMTP_CONTRASENA`. Nunca tu contraseña normal.

## Ejecutar

Son dos programas, cada uno en su terminal.

**1. La web** (API, páginas y documentación):

```bash
dotnet run --project src/SaveStock.Web
```

Queda en <http://localhost:5080>. La documentación interactiva de la API está en
<http://localhost:5080/scalar>. La primera vez crea `datos/savestock.db` y `datos/inventario.db`, y el
administrador inicial de las variables `SAVESTOCK_ADMIN_*`. Los datos se conservan entre ejecuciones.

**2. El enviador de correos:**

```bash
dotnet run --project src/SaveStock.Enviador
```

Toma los correos pendientes de la cola, los manda por SMTP, los marca como enviados y termina
imprimiendo `Enviados: N, fallidos: M, pendientes: K`. **Hay que ejecutarlo cada vez que quieras que
salgan los correos encolados** (activación, recuperación, restablecimiento forzado).

Funciona así a propósito (RF-NOT-08, RF-NOT-09): ninguna operación de negocio manda correos. El registro
o la recuperación solo guardan el correo en la tabla `CorreosEnCola` en estado `Pendiente` y responden
enseguida, aunque el servidor SMTP no esté disponible. El envío lo hace este proceso aparte, y
ejecutarlo dos veces no manda nada dos veces (RF-NOT-12). Si falta alguna variable `SMTP_*`, el enviador
lo dice y termina con código de salida 1.

Si un correo no sale (por ejemplo, el servidor SMTP no responde), queda `Pendiente` y se reintenta en la
próxima ejecución, **hasta un máximo de 3 intentos**. Después del 3.er fallo queda `Fallido` con el
motivo en `UltimoError` y ya no se vuelve a intentar (RF-NOT-10). Un Administrador ve la cola en
`GET /api/admin/correos` (RF-NOT-11). Si tu `datos/` es de una versión anterior, bórrala antes de correr:
la tabla `CorreosEnCola` ahora tiene la columna `FechaUltimoIntento` y `EnsureCreated` no altera una base
existente.

Mientras se envía, el correo está `Enviando`. Si el enviador se corta a mitad de camino (Ctrl+C, caída),
el correo quedaría ahí para siempre; por eso, al empezar cada ejecución, los que llevan **más de 10
minutos** en `Enviando` vuelven a `Pendiente` y se envían en esa misma ejecución. El intento cortado
cuenta como intento: si era el 3.º, el correo queda `Fallido` con `UltimoError` = `El envío se interrumpió antes de terminar.`

### Interfaz web

La interfaz principal está en **<http://localhost:5080/app/>**. Es una aplicación de una sola página hecha
con HTML, CSS y JavaScript, sin framework ni paso de compilación: el servidor la entrega como archivos
estáticos desde `src/SaveStock.Web/wwwroot/app/` y la página habla solo con la misma API JSON de este
README, con el token de `/api/sesion/iniciar` en el encabezado `Authorization`. Por eso **cada regla la
sigue decidiendo la API**: el menú oculta lo que tu rol no puede usar, pero si alguien llama a una
operación sin permiso igual recibe `403`.

Entra con el Administrador inicial (`admin@example.com` / `Admin12345` con el `.env.example`).

| Pantalla | Dirección | Quién | Qué se hace |
|---|---|---|---|
| Iniciar sesión, registro, recuperar y restablecer | `#/iniciar-sesion`, `#/registro`, `#/recuperar`, `#/restablecer` | Cualquiera | Control de acceso desde el navegador |
| Inicio | `#/inicio` | Con sesión | Resumen: notificaciones sin leer, órdenes por estado, productos con stock bajo y, para el Administrador, solicitudes pendientes y correos fallidos |
| Productos | `#/productos` | Con sesión (editar: Administrador) | Buscar, filtrar por stock bajo, crear, editar y eliminar |
| Órdenes de compra | `#/ordenes` | Con sesión | Elegir un proveedor y las cantidades de sus productos (sin precios), enviar, recibir indicando lo que llegó y cancelar según el estado; ver lo pedido contra lo recibido y el total en dólares |
| Ventas | `#/ventas` | Con sesión | Caja: elegir productos con stock y cantidades; el precio sale del catálogo y el stock se descuenta solo |
| Documentos | `#/documentos` | Con sesión | Subir (también arrastrando el archivo), descargar y eliminar |
| Permisos | `#/permisos` | Con sesión (resolver: Administrador) | Pedir un permiso, ver mis solicitudes, aprobar o rechazar con motivo |
| Notificaciones | `#/notificaciones` | Con sesión | Bandeja, marcar como leída y desactivar el correo |
| Reportes | `#/reportes` | Con sesión (General: Administrador) | Pestañas Compras, Ventas, General (ganancia o pérdida, exportable a Excel) y Permisos, con filtro de fechas |
| Usuarios | `#/admin/usuarios` | Administrador | Cambiar rol, desactivar, reactivar y forzar el restablecimiento de contraseña |
| Auditoría | `#/admin/auditoria` | Administrador | Historial filtrable por usuario, entidad y fechas, con el valor anterior y el nuevo |
| Proveedores | `#/admin/proveedores` | Administrador | Proveedores y los productos que ofrece cada uno con su costo |
| Cola de correos | `#/admin/correos` | Administrador | Correos por estado, intentos y último error |
| Perfil | `#/perfil` | Con sesión | Mis datos, cambiar contraseña y cerrar sesión |

| Archivo | Qué hace |
|---|---|
| `app/index.html` | Estructura: menú lateral, barra superior y zona de contenido |
| `app/css/app.css` | Diseño con variables CSS (colores, tipografías, espacios) y las clases que usan todas las pantallas |
| `app/js/api.js` | Única puerta hacia la API: agrega el token, nunca lanza por un error HTTP y ante un `401` vuelve a iniciar sesión |
| `app/js/sesion.js` | Token en `sessionStorage` y el usuario actual (`GET /api/sesion/yo`) |
| `app/js/ui.js` | Piezas comunes: `el()` arma el DOM con `textContent` (los datos de la API nunca se insertan como HTML), tablas, insignias, ventanas, avisos y formatos |
| `app/js/rutas.js` y `app/js/app.js` | Lista de pantallas y el enrutador por `#/ruta`, que pide sesión y oculta lo de Administrador |
| `app/js/vistas/*.js` | Una pantalla por archivo, cada una con `mostrar(contenedor, parametros)` |

Las páginas Razor anteriores siguen funcionando (`/`, `/registro`, `/iniciar-sesion`, `/perfil`,
`/contrasena/recuperar`, `/contrasena/restablecer`, `/reenviar-activacion` y `/admin/usuarios`): los
enlaces de los correos apuntan a ellas.

Las verificaciones de abajo usan la API con `curl`: así se ve el código HTTP exacto y la petición se
construye a mano, sin pasar por la interfaz (RD-06). Las páginas usan los mismos servicios del Core, con
las mismas reglas.

## Pruebas

Un solo comando, desde la raíz de un clon limpio, compila y ejecuta toda la suite:

```bash
dotnet test
```

Las pruebas de **Gestión de permisos** están en `tests/SaveStock.Tests/Unitarias/GestionPermisos/`:
`MaquinaEstadosSolicitudPermisoTests.cs` (transiciones válidas con el dato que registran y transiciones
prohibidas que dejan el estado igual) y `ServicioGestionPermisosTests.cs` (crear, listar, aprobar,
rechazar, RF-GP-07, la aplicación automática del permiso y la persistencia). No levantan la web: usan
una base SQLite en memoria y un reloj falso (RD-12), y cada prueba crea su propia base, así que pasan
en cualquier orden y por separado. Cada una tiene sus fases `// Preparar`, `// Actuar` y `// Verificar`,
y cita su requisito con `[Trait("Requisito", "RF-GP-..")]`. Para correr solo esas:

```bash
dotnet test --filter "FullyQualifiedName~GestionPermisos"
```

Además hay pruebas unitarias de los servicios del Core que no levantan la web (RD-12) y pruebas de integración
que levantan la API en memoria con una base SQLite temporal. Cubren también lo que no se puede provocar
a mano en pocos minutos: el vencimiento del bloqueo (15 minutos), del código de recuperación
(15 minutos) y del enlace de activación (24 horas).

Las pruebas de la **máquina de estados del inventario** están en
`tests/SaveStock.Tests/Unitarias/Inventario/MaquinaEstadosOrdenCompraTests.cs`: hay al menos una por cada
fila de las tablas de `docs/maquina-de-estados.md` y por los estados terminales. La **prueba de
integración con Gestión de permisos** es
`tests/SaveStock.Tests/Integracion/InventarioConGestionPermisosTests.cs`: usa los dos servicios reales,
sin dobles y sin levantar la aplicación. Las rutas de `/api/ordenes` se prueban por HTTP en
`tests/SaveStock.Tests/Integracion/OrdenesDeCompraTests.cs` (sin sesión, crear, listar, consultar, enviar,
recibir, cancelar y las transiciones rechazadas).

### Pruebas de la auditoría (Asignación 4)

Están en `tests/SaveStock.Tests/Unitarias/Auditoria/` (una prueba por cada tipo de evento auditado que
verifica todos los campos del registro, incluidos el valor anterior y el nuevo, y que ningún registro
guarda contraseñas ni códigos) y `tests/SaveStock.Tests/Integracion/AuditoriaTests.cs` (el Estándar
recibe 403, los filtros inválidos 400, y bajo `/api/admin/auditoria` solo existe `GET`). Se ejecutan con
el mismo `dotnet test`; para correr solo esas:

```bash
dotnet test --filter "FullyQualifiedName~Auditoria"
```

### Pruebas de regresión de la Asignación 3

Cada hallazgo de la auditoría (ver `docs/bitacora-asignacion-3.md`) tiene una prueba que falla sobre el
código anterior a su corrección y pasa en el actual. Todas se ejecutan con el mismo `dotnet test`; para
correr solo esas:

```bash
dotnet test --filter "FullyQualifiedName~UltimoDiaPosible|FullyQualifiedName~MismoProveedorConOtrasMayusculas|FullyQualifiedName~Desactivado_NoRecibe|FullyQualifiedName~NoLoNotificaASiMismo"
```

| Hallazgo | Prueba |
|---|---|
| H1 | `RangoFechasTests.Crear_HastaElUltimoDiaPosible_EsValidoYNoTieneLimiteSuperior` y `ReportesTests.Reporte_HastaElUltimoDiaPosible_Responde200` |
| H2 | `ServicioReportesInventarioTests.ComprasPorProveedor_MismoProveedorConOtrasMayusculas_SaleEnUnaSolaFilaConElNombreDeLaPrimeraOrden` |
| H3 | `NotificacionesDeGestionPermisosTests.Rechazar_SolicitanteDesactivado_NoRecibeNotificacionNiCorreo` y `NotificacionesDeOrdenesCompraTests.RecibirOrden_CreadorDesactivado_NoRecibeNotificacionNiCorreo` |
| H4 | `NotificacionesDeGestionPermisosTests.CrearSolicitud_DeUnAdministrador_NoLoNotificaASiMismo` |

### Qué prueba identifica cada requisito RF-GP

Cada prueba de Gestión de permisos lleva `[Trait("Requisito", "RF-GP-..")]` con su requisito. Algunas:

| Requisito | Prueba (en `tests/SaveStock.Tests/Unitarias/GestionPermisos/`) |
|---|---|
| RF-GP-01 | `ServicioGestionPermisosTests.CrearSolicitud_PermisoValido_NaceEnPendiente` |
| RF-GP-02 | `ServicioGestionPermisosTests.ListarMias_ConSolicitudesDeVariosUsuarios_SoloDevuelveLasDelPropioUsuario` |
| RF-GP-03 | `ServicioGestionPermisosTests.Aprobar_SolicitudPendiente_QuedaAplicadaYRegistraQuienAproboYCuando`, `ServicioGestionPermisosTests.Aprobar_PorUnUsuarioEstandar_SeRechazaYSiguePendiente` |
| RF-GP-04 | `ServicioGestionPermisosTests.Rechazar_ConMotivoVacioOAusente_NoSeCompletaYSiguePendiente`, `MaquinaEstadosSolicitudPermisoTests.Rechazar_SinMotivoEscrito_SeRechazaYLaSolicitudSigueEnPendiente` |
| RF-GP-05 | `ServicioGestionPermisosTests.Aprobar_SolicitudPendiente_OtorgaElPermisoAlSolicitanteSinOtroPaso`, `ServicioGestionPermisosTests.Autorizar_ListarUsuarios_EstandarConSolicitudAprobada_EstaPermitido` |
| RF-GP-06 | `ServicioGestionPermisosTests.Aprobar_DosVecesLaMismaSolicitud_LaSegundaSeRechazaYNadaCambia`, `MaquinaEstadosSolicitudPermisoTests.Aplicar_DeRechazadaAAplicada_SeRechazaYElEstadoSigueRechazada`, `MaquinaEstadosSolicitudPermisoTests.Rechazar_SolicitudAprobada_SeRechazaYSigueAprobada` |
| RF-GP-07 | `ServicioGestionPermisosTests.Aprobar_SolicitudCreadaPorElMismoAdministrador_SeRechazaYSiguePendiente`, `ServicioGestionPermisosTests.Rechazar_SolicitudCreadaPorElMismoAdministrador_SeRechazaYSiguePendiente` |

## Defectos

Los seis defectos de la **variante B** están plantados, uno por etiqueta, en `practica-2-defecto-1` a
`practica-2-defecto-6`. Cada commit de defecto tiene como padre el commit de `practica-2`, solo cambia
código de Gestión de permisos (`src/SaveStock.Core/GestionPermisos/`) y no toca ninguna prueba. Su
mensaje dice qué archivo y qué línea cambió.

| Defecto | Requisito | Qué se plantó | Prueba que lo detecta | Comportamiento que comprueba |
|---|---|---|---|---|
| 1 | RF-GP-04 | Al rechazar, solo se comprueba que el motivo fue enviado, no que tenga contenido | `MaquinaEstadosSolicitudPermisoTests.Rechazar_SinMotivoEscrito_SeRechazaYLaSolicitudSigueEnPendiente` (casos `""` y `"   "`) | Un rechazo con motivo vacío no se completa y la solicitud sigue Pendiente |
| 2 | RF-GP-06 | Se agrega la transición Aprobada → Rechazada | `MaquinaEstadosSolicitudPermisoTests.Rechazar_SolicitudAprobada_SeRechazaYSigueAprobada` | Una solicitud aprobada no puede rechazarse y su estado sigue Aprobada |
| 3 | RF-GP-03 | Se elimina la verificación de que quien aprueba es Administrador | `ServicioGestionPermisosTests.Aprobar_PorUnUsuarioEstandar_SeRechazaYSiguePendiente` | Un Estándar que intenta aprobar recibe un rechazo y la solicitud sigue Pendiente, sin aprobador |
| 4 | RF-GP-07 | Se invierte la condición de "nadie resuelve su propia solicitud" | `ServicioGestionPermisosTests.Aprobar_SolicitudCreadaPorElMismoAdministrador_SeRechazaYSiguePendiente` | Un Administrador no puede aprobar una solicitud creada por él mismo |
| 5 | RF-GP-06 | Se agrega la transición Aplicada → Rechazada | `ServicioGestionPermisosTests.Rechazar_SolicitudYaAplicada_SeRechazaYSigueAplicada` | Una solicitud ya aplicada no puede rechazarse y su estado sigue Aplicada |
| 6 | RF-GP-03 | Al aprobar, se deja de registrar quién aprobó y cuándo | `ServicioGestionPermisosTests.Aprobar_SolicitudPendiente_QuedaAplicadaYRegistraQuienAproboYCuando` | Al aprobar queda registrado el Administrador que aprobó y la fecha |

Para comprobar un defecto, por ejemplo el 3:

```bash
git checkout practica-2-defecto-3
git log -1 --format=%B
git diff practica-2 practica-2-defecto-3 --stat
dotnet test
```

`dotnet test` reporta al menos una prueba fallida, entre ellas la de la tabla. Para volver al estado
entregado, donde pasan todas: `git checkout practica-2`.

### Defectos de la Práctica 3

Los cuatro defectos están en `practica-3-defecto-1` a `practica-3-defecto-4`. Cada commit tiene como
padre el commit de `practica-3`, solo cambia código de producción y su mensaje dice qué archivo y qué
línea cambió.

| Defecto | Qué se plantó | Prueba que lo detecta | Comportamiento que comprueba |
|---|---|---|---|
| 1 | Se agrega a las permitidas Recibida → Borrador, la primera de la tabla de prohibidas | `MaquinaEstadosOrdenCompraTests.Aplicar_DeRecibidaABorrador_SeRechazaYSigueRecibida` | Pasar de Recibida a Borrador se rechaza y el estado sigue Recibida |
| 2 | Se agrega la transición Cancelada → Enviada, que parte de un estado terminal | `MaquinaEstadosOrdenCompraTests.Transiciones_NingunaParteDeUnEstadoTerminal` | Ninguna transición parte de un estado terminal |
| 3 | Se elimina la verificación de la condición de Borrador → Enviada (tener proveedor) | `MaquinaEstadosOrdenCompraTests.Enviar_OrdenSinProveedor_SeRechazaYSigueEnBorrador` | Una orden sin proveedor no se puede enviar y sigue en Borrador |
| 4 | En `RecibirAsync` se elimina la consulta a Gestión de permisos | `InventarioConGestionPermisosTests.RecibirOrden_SeRechazaAntesDeAprobarYSePermiteDespues` | Recibir se rechaza antes de aprobar el permiso y se permite después |

Para comprobar uno: `git checkout practica-3-defecto-N`, `git log -1 --format=%B`,
`git diff practica-3 practica-3-defecto-N --stat` y `dotnet test`. Para volver: `git checkout practica-3`.

## Cómo verificar cada criterio

Las secciones siguen el orden de la revisión de la Práctica 1 y se hacen una detrás de otra, con la web
corriendo en una terminal y los comandos en otra. Cada `curl` imprime el cuerpo de la respuesta y, al
final, `-> <código HTTP>`. Debajo de cada bloque está lo que tiene que responder.

Las mismas peticiones, en el mismo orden, están en [`pruebas/practica-1.http`](pruebas/practica-1.http)
para usarlas desde VS Code (extensión REST Client), Rider o Visual Studio.

### Preparación

1. Completa el `.env` con el administrador inicial (`SAVESTOCK_ADMIN_*`) y un servidor SMTP real
   (`SMTP_*`), y arranca la web: `dotnet run --project src/SaveStock.Web`.
2. En la terminal donde vas a probar, define estas variables. `CORREO` es **tu correo real, en
   minúsculas**: ahí llegan el enlace de activación y los códigos. Los `ADMIN_*` son los mismos valores
   que pusiste en `SAVESTOCK_ADMIN_CORREO` y `SAVESTOCK_ADMIN_CONTRASENA`.

   ```bash
   API=http://localhost:5080
   CORREO=tu-correo@gmail.com
   CONTRASENA=clave1234
   ADMIN_CORREO=admin@tu-negocio.com
   ADMIN_CONTRASENA=la-del-env-1
   ```

Los demás usuarios de las pruebas usan el dominio reservado `example.com`: sus correos no llegan a
nadie, así que sus enlaces y códigos se leen de la cola con `sqlite3`.

**Si un correo tarda en llegar**, puedes leerlo directamente de la cola (la tabla `CorreosEnCola`
guarda el cuerpo del correo):

```bash
sqlite3 datos/savestock.db "select Id, Destinatario, Asunto, Estado from CorreosEnCola;"
sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$CORREO' order by Id desc limit 1;"
```

**Sin `jq`:** donde diga `jq -r .token` usa `sed -E 's/.*"token":"([^"]+)".*/\1/'`, y donde diga
`jq .id` usa `sed -E 's/.*"id":([0-9]+).*/\1/'`.

### 1. Registro y activación (RF-CA-01, RF-CA-02, RF-CA-14, RF-CA-15, RF-CA-16, RF-CA-17)

**1.1 Registrarte con tu propio correo (RF-CA-15).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Tu nombre\",\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

`{"mensaje":"Te enviamos un correo para activar tu cuenta."} -> 201`. El usuario nace inactivo y el
correo queda `Pendiente` en la cola; todavía no salió.

**1.2 Iniciar sesión antes de activar (RF-CA-15).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

`{"mensaje":"La cuenta no está activa. Revisa tu correo para activarla."} -> 403`.

**1.3 Mandar el correo y abrir el enlace (RF-CA-16, RF-NOT-08).** En otra terminal, desde la raíz:

```bash
dotnet run --project src/SaveStock.Enviador
```

`Enviados: 1, fallidos: 0, pendientes: 0`. Llega a tu bandeja el correo «Activa tu cuenta de
SaveStock». Abre el enlace en el navegador: la página dice **«Tu cuenta fue activada. Ya puedes iniciar
sesión.»** (HTTP 200).

Para hacerlo desde la terminal, guarda el enlace en una variable (el mismo del correo, leído de la
cola) y ábrelo con `curl`:

```bash
ENLACE=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$CORREO' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
echo "$ENLACE"
curl -s -w ' -> %{http_code}\n' "$ENLACE"
```

**1.4 Abrir el enlace por segunda vez (RF-CA-16).** Recarga la página o:

```bash
curl -s -w ' -> %{http_code}\n' "$ENLACE"
```

La página dice **«El enlace no es válido, ya fue usado o venció.»** (HTTP 400) y la cuenta sigue
activada. Ahora el inicio de sesión de 1.2 responde `200` con `{"token":"...","expiraEn":"..."}`.

**1.5 Registrar el mismo correo otra vez (RF-CA-01).** También con otras mayúsculas: el correo se
guarda normalizado.

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Otra vez\",\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

`{"mensaje":"Ya existe una cuenta con ese correo."} -> 409`.

**1.6 Reenviar el enlace (RF-CA-17).** Se prueba con un segundo usuario, Luis, que todavía no activó su
cuenta. Luis usa **la misma contraseña que tú** (sirve para 1.9).

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Luis\",\"correo\":\"luis@example.com\",\"contrasena\":\"$CONTRASENA\"}"
ENLACE_VIEJO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='luis@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')

curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/reenviar-activacion" -H 'Content-Type: application/json' \
  -d '{"correo":"luis@example.com"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/reenviar-activacion" -H 'Content-Type: application/json' \
  -d '{"correo":"nadie@example.com"}'
```

Las dos respuestas son idénticas, exista o no el correo:
`{"mensaje":"Si el correo está registrado y la cuenta no está activa, te enviamos un nuevo enlace."} -> 200`.
Solo el de Luis encola un correo nuevo. El reenvío invalida el enlace anterior:

```bash
ENLACE_NUEVO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='luis@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
curl -s -w ' -> %{http_code}\n' "$ENLACE_VIEJO"
curl -s -w ' -> %{http_code}\n' "$ENLACE_NUEVO"
```

El viejo: «El enlace no es válido, ya fue usado o venció.» `-> 400`. El nuevo: «Tu cuenta fue
activada. Ya puedes iniciar sesión.» `-> 200`.

**1.7 Enlace vencido (RF-CA-16), opcional.** El enlace vence a las 24 horas. Para no esperar, se vence a
mano en la base:

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Marta\",\"correo\":\"marta@example.com\",\"contrasena\":\"$CONTRASENA\"}"
ENLACE_MARTA=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='marta@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
sqlite3 datos/savestock.db "update TokensActivacion set FechaVencimiento='2020-01-01 00:00:00' where UsuarioId=(select Id from Usuarios where Correo='marta@example.com');"
curl -s -w ' -> %{http_code}\n' "$ENLACE_MARTA"
sqlite3 datos/savestock.db "select Correo, Activo, FechaActivacion from Usuarios where Correo='marta@example.com';"
```

«El enlace no es válido, ya fue usado o venció.» `-> 400`, y Marta sigue con `Activo` en `0` y sin
`FechaActivacion`.

**1.8 Contraseña de 5 caracteres y correo mal formado (RF-CA-14, RD-07).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d '{"nombre":"Pedro","correo":"pedro@example.com","contrasena":"ab123"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d '{"nombre":"Pedro","correo":"pedro@","contrasena":"clave1234"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d '{"nombre":"Pedro","correo":"","contrasena":"clave1234"}'
```

| Caso | Respuesta |
|---|---|
| Contraseña de 5 caracteres | `{"mensaje":"La contraseña debe tener al menos 8 caracteres e incluir letras y números."} -> 400` |
| Correo mal formado | `{"mensaje":"El correo no tiene un formato válido."} -> 400` |
| Correo vacío | `{"mensaje":"El correo es obligatorio."} -> 400` |

Una contraseña de 8 letras sin números (`"solamenteletras"`) también da el mensaje de la política, y un
JSON roto da `{"mensaje":"La solicitud no es válida."} -> 400`. Nunca se ve una traza (RD-08).

**1.9 Leer el almacenamiento (RF-CA-02, RD-05).**

```bash
sqlite3 datos/savestock.db "select Correo, HashContrasena from Usuarios;"
```

Ninguna fila contiene la contraseña (`$CONTRASENA`). El valor guardado tiene la forma
`pbkdf2-sha256$100000$<sal>$<hash>`: PBKDF2-SHA256 con 100.000 iteraciones y una sal aleatoria de
16 bytes por usuario, que no se puede revertir a la contraseña. **Tu fila y la de Luis tienen la misma
contraseña y valores distintos**, porque cada una tiene su propia sal.

### 2. Sesión (RF-CA-03, RF-CA-07, RF-CA-18, RF-CA-19)

**2.1 Contraseña incorrecta y correo inexistente (RF-CA-03).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"incorrecta1\"}"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"nadie@example.com\",\"contrasena\":\"$CONTRASENA\"}"
```

Los dos rechazos son idénticos y no dicen cuál dato falló:
`{"mensaje":"Correo o contraseña incorrectos."} -> 401`.

**2.2 Iniciar sesión y consultar quién soy (RF-CA-03, RF-CA-07).** La credencial de sesión es un token
que viaja en el encabezado `Authorization: Bearer <token>`.

```bash
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
```

Sin `jq`:

```bash
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}" | sed -E 's/.*"token":"([^"]+)".*/\1/')
```

```bash
echo "$TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer inventado"
```

| Caso | Respuesta |
|---|---|
| Con el token | `{"id":2,"nombre":"Tu nombre","correo":"...","rol":"Estandar"} -> 200` |
| Sin token | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |
| Con un token inventado | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

**2.3 Cerrar sesión y volver a usar la credencial (RF-CA-18).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/cerrar" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
```

`{"mensaje":"Sesión cerrada."} -> 200`, y después `{"mensaje":"Necesitas iniciar sesión."} -> 401`.

**2.4 Cinco fallos seguidos y luego la contraseña correcta (RF-CA-19).** Se prueba con Luis, para que
tu cuenta no quede bloqueada durante el resto de la revisión.

```bash
for i in 1 2 3 4 5; do
  curl -s -o /dev/null -w '%{http_code} ' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
    -d '{"correo":"luis@example.com","contrasena":"incorrecta1"}'
done; echo
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"luis@example.com\",\"contrasena\":\"$CONTRASENA\"}"
```

`401 401 401 401 401`, y el sexto intento, aun con la contraseña correcta:
`{"mensaje":"La cuenta está bloqueada temporalmente por intentos fallidos. Intenta de nuevo más tarde."} -> 423`.
El bloqueo dura 15 minutos y se ve en la base:

```bash
sqlite3 datos/savestock.db "select Correo, IntentosFallidos, BloqueadoHasta from Usuarios where Correo='luis@example.com';"
```

**2.5 Un inicio de sesión correcto pone el contador en cero (RF-CA-19).** Con tu cuenta: cuatro fallos,
uno correcto y otro fallo. Si el contador no se reiniciara, ese sería el quinto fallo y bloquearía la
cuenta.

```bash
for i in 1 2 3 4; do
  curl -s -o /dev/null -w '%{http_code} ' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
    -d "{\"correo\":\"$CORREO\",\"contrasena\":\"incorrecta1\"}"
done; echo
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"incorrecta1\"}"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

`401 401 401 401`, `200`, `401`, `200`: la cuenta no se bloqueó.

### 3. Roles y administración (RF-CA-04, RF-CA-05, RF-CA-06, RF-CA-08, RF-CA-20, RF-CA-21, RD-06)

Todo usuario tiene exactamente un rol, `Estandar` o `Administrador` (RF-CA-04): es una columna
obligatoria de `Usuarios` y todo registro nace `Estandar`. La exigencia de rol de cada operación se lee
en un solo lugar, `src/SaveStock.Core/ControlAcceso/Autorizacion/Permisos.cs` (RF-CA-05), y la aplica
del lado del servidor el filtro `src/SaveStock.Web/Filtros/FiltroOperacion.cs` antes de ejecutar cada
endpoint.

**3.1 Como Estándar, invocar operaciones de Administrador construyendo la petición a mano (RF-CA-06,
RF-CA-08, RF-CA-21).**

```bash
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
MI_ID=$(curl -s "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN" | jq .id)
echo "$MI_ID"

curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/admin/usuarios/$MI_ID/rol" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"rol":"Administrador"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/1/desactivar" -H "Authorization: Bearer $TOKEN"
```

Las tres: `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403`. Incluido el cambio
de tu propio rol.

**3.2 Como Administrador, listar usuarios (RF-CA-21).** El administrador inicial lo crea la web con
las variables `SAVESTOCK_ADMIN_*`.

```bash
ADMIN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$ADMIN_CORREO\",\"contrasena\":\"$ADMIN_CONTRASENA\"}" | jq -r .token)
ADMIN_ID=$(curl -s "$API/api/sesion/yo" -H "Authorization: Bearer $ADMIN" | jq .id)
curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $ADMIN"
```

`-> 200` con una lista como
`[{"id":1,"nombre":"Admin","correo":"...","rol":"Administrador","activo":true,"cuentaActivada":true}, ...]`:
id, nombre, correo, rol y estado. Nunca hashes ni tokens.

**3.3 Cambiar un rol (RF-CA-08).**

```bash
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/admin/usuarios/$MI_ID/rol" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"rol":"Administrador"}'
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/admin/usuarios/$MI_ID/rol" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"rol":"Estandar"}'
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/admin/usuarios/$ADMIN_ID/rol" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"rol":"Estandar"}'
```

| Caso | Respuesta |
|---|---|
| Cambiar tu rol a Administrador | `{"mensaje":"El rol del usuario se actualizó."} -> 200` |
| Consultar tu usuario | `{..."rol":"Administrador"} -> 200` |
| Devolverlo a Estándar | `{"mensaje":"El rol del usuario se actualizó."} -> 200` |
| El Administrador cambia su propio rol | `{"mensaje":"No puedes cambiar tu propio rol."} -> 400` |

Un rol que no existe (`{"rol":"Jefe"}`) da `400` y un id inexistente, `404`.

**3.4 Desactivar un usuario con sesión abierta y probar esa sesión (RF-CA-20).** `$TOKEN` es tu
sesión, que sigue abierta:

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/$MI_ID/desactivar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

| Caso | Respuesta |
|---|---|
| Tu sesión antes | `{"id":...,"rol":"Estandar"} -> 200` |
| Desactivar | `{"mensaje":"El usuario fue desactivado y sus sesiones se cerraron."} -> 200` |
| Tu sesión después | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |
| Iniciar sesión desactivado | `{"mensaje":"La cuenta está desactivada. Contacta a un administrador."} -> 403` |

**3.5 Intentar desactivarte a ti mismo y reactivar (RF-CA-20).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/$ADMIN_ID/desactivar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/$MI_ID/reactivar" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
```

`{"mensaje":"No puedes desactivar tu propia cuenta."} -> 400`, después
`{"mensaje":"El usuario fue reactivado."} -> 200`, y tu inicio de sesión vuelve a dar `200`.

### 4. Contraseñas (RF-CA-09, RF-CA-10, RF-CA-11, RF-CA-12, RF-CA-13, RF-CA-22)

**4.1 Pedir recuperación con un correo inexistente y con el tuyo (RF-CA-09).** Antes, abre una sesión
para comprobar en 4.4 que deja de servir.

```bash
TOKEN_VIEJO=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)

curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/recuperar" -H 'Content-Type: application/json' \
  -d '{"correo":"nadie@example.com"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/recuperar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\"}"
```

Las dos respuestas son idénticas:
`{"mensaje":"Si el correo está registrado, te enviamos un código para restablecer tu contraseña."} -> 200`.
Solo la segunda encola un correo.

**4.2 Recibir el código (RF-CA-10, RF-NOT-08).**

```bash
dotnet run --project src/SaveStock.Enviador
```

Llega el correo «Código para restablecer tu contraseña de SaveStock» con un código de 8 caracteres que
sirve una sola vez y vence en 15 minutos. Guárdalo en una variable, copiándolo del correo
(`CODIGO=ABCD2345`) o leyéndolo de la cola:

```bash
CODIGO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$CORREO' order by Id desc limit 1;" | sed -n 's/^Código: //p')
echo "$CODIGO"
```

**4.3 Usar el código y volver a usarlo (RF-CA-10, RF-CA-11).**

```bash
NUEVA=nueva5678
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/restablecer" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"codigo\":\"$CODIGO\",\"contrasenaNueva\":\"$NUEVA\"}"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/restablecer" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"codigo\":\"$CODIGO\",\"contrasenaNueva\":\"otra9999\"}"
```

El primero: `{"mensaje":"Contraseña restablecida. Inicia sesión con tu contraseña nueva."} -> 200`. El
segundo: `{"mensaje":"El código no es válido o ya venció."} -> 400`, y la contraseña no cambia. Un
código vencido da el mismo `400`.

**4.4 Contraseña vieja, contraseña nueva y una credencial emitida antes del cambio (RF-CA-11,
RF-CA-12).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$CONTRASENA\"}"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$NUEVA\"}"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN_VIEJO"
```

| Caso | Respuesta |
|---|---|
| Contraseña vieja | `{"mensaje":"Correo o contraseña incorrectos."} -> 401` |
| Contraseña nueva | `{"token":"...","expiraEn":"..."} -> 200` |
| Sesión abierta antes del restablecimiento | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

**4.5 Forzar el restablecimiento como Administrador (RF-CA-13).** Se fuerza el tuyo, para que recibas
el correo. Antes abre una sesión con tu contraseña actual:

```bash
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$NUEVA\"}" | jq -r .token)

curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/$MI_ID/forzar-restablecimiento" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$NUEVA\"}"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
```

| Caso | Respuesta |
|---|---|
| Forzar | `{"mensaje":"Se restableció la contraseña y se le envió al usuario un código para definir una nueva."} -> 200` |
| Tu contraseña anterior | `{"mensaje":"Correo o contraseña incorrectos."} -> 401` |
| Tu sesión abierta | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

Un Estándar recibe `403` en esta operación y un id inexistente da `404`. El código llega por la cola:

```bash
dotnet run --project src/SaveStock.Enviador
```

Llega «Un administrador restableció tu contraseña de SaveStock». Con ese código defines la nueva:

```bash
CODIGO=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$CORREO' order by Id desc limit 1;" | sed -n 's/^Código: //p')
FINAL=final2468
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/restablecer" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"codigo\":\"$CODIGO\",\"contrasenaNueva\":\"$FINAL\"}"
```

`{"mensaje":"Contraseña restablecida. Inicia sesión con tu contraseña nueva."} -> 200`.

**4.6 Cambiar tu contraseña con sesión (RF-CA-22, RF-CA-14, RF-CA-12).**

```bash
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"$FINAL\"}" | jq -r .token)

curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/contrasena/cambiar" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"contrasenaActual":"equivocada1","contrasenaNueva":"otra9999"}'
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/contrasena/cambiar" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d "{\"contrasenaActual\":\"$FINAL\",\"contrasenaNueva\":\"12345678\"}"
curl -s -w ' -> %{http_code}\n' -X PUT "$API/api/contrasena/cambiar" -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d "{\"contrasenaActual\":\"$FINAL\",\"contrasenaNueva\":\"otra9999\"}"
curl -s -w ' -> %{http_code}\n' "$API/api/sesion/yo" -H "Authorization: Bearer $TOKEN"
```

| Caso | Respuesta |
|---|---|
| Contraseña actual incorrecta | `{"mensaje":"La contraseña actual no es correcta."} -> 400` |
| Nueva sin letras | `{"mensaje":"La contraseña debe tener al menos 8 caracteres e incluir letras y números."} -> 400` |
| Cambio correcto | `{"mensaje":"Contraseña actualizada. Inicia sesión de nuevo."} -> 200` |
| La sesión con la que cambiaste | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

Desde aquí tu contraseña es `otra9999`.

### 5. Correo por cola con el servidor SMTP apagado (RF-NOT-08, RF-NOT-09, RF-NOT-10, RF-NOT-11, RF-NOT-12, RF-NOT-13)

La web nunca se conecta al servidor SMTP: solo encola. Para simular que el servidor no responde, el
enviador se ejecuta con `SMTP_HOST` apuntando a un servidor que no existe. La variable del comando gana
sobre la del `.env`, así que tu configuración real no cambia.

Un correo que no se pudo enviar se reintenta en las siguientes ejecuciones del enviador, **hasta un
máximo de 3 intentos** (`ProcesadorColaCorreos.MaximoIntentos`). Si el 3.er intento también falla, el
correo queda `Fallido` con el motivo en `UltimoError` y el enviador ya no lo vuelve a tomar (RF-NOT-10).

**5.1 Registrar un usuario con el SMTP apagado.** También se pide una recuperación de tu correo, para
ver después que te llega una sola vez.

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Sin SMTP\",\"correo\":\"sinsmtp@example.com\",\"contrasena\":\"$CONTRASENA\"}"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/contrasena/recuperar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\"}"
sqlite3 datos/savestock.db "select Id, Destinatario, Estado, Intentos, FechaUltimoIntento, FechaEnvio, UltimoError from CorreosEnCola where Estado <> 'Enviado';"
```

El registro termina bien (`-> 201`) y los dos correos quedan en la cola como `Pendiente`, con
`Intentos` en `0` y `FechaUltimoIntento` vacía.

**5.2 Ejecutar el enviador dos veces sin servidor.**

```bash
SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador
SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador
sqlite3 datos/savestock.db "select Id, Destinatario, Estado, Intentos, FechaUltimoIntento, FechaEnvio, UltimoError from CorreosEnCola where Estado <> 'Enviado';"
```

Cada ejecución imprime, por cada correo,
`No se pudo enviar el correo N a sinsmtp@example.com: No se pudo conectar con el servidor SMTP smtp.invalido:587. Queda Pendiente.`
y termina con `Enviados: 0, fallidos: 2, pendientes: 2` (más, si quedaban otros pendientes de antes).
En la base siguen `Pendiente`, con `Intentos` en `2`, la hora del segundo intento en
`FechaUltimoIntento` y el error en `UltimoError`. Nada se perdió y no hubo traza. Todavía les queda un
intento: por eso siguen `Pendiente` y no `Fallido`.

**5.3 Volver a encender el servidor y ejecutar el enviador dos veces.**

```bash
dotnet run --project src/SaveStock.Enviador
dotnet run --project src/SaveStock.Enviador
sqlite3 datos/savestock.db "select Id, Destinatario, Estado, Intentos, FechaEnvio from CorreosEnCola;"
```

La primera ejecución: `Enviados: 2, fallidos: 0, pendientes: 0`. La segunda:
`Enviados: 0, fallidos: 0, pendientes: 0`, porque solo toma los `Pendiente` (RF-NOT-12). Todos los
correos quedan `Enviado` con su `FechaEnvio`, y el código de recuperación te llega **una sola vez**.

**5.4 Credenciales fuera del repositorio (RF-NOT-13, RD-10).**

```bash
SMTP_HOST= dotnet run --project src/SaveStock.Enviador; echo "código de salida: $?"
git ls-files | grep -i env
git log --all --oneline -- .env
```

Con `SMTP_HOST` vacía, el enviador responde
`Falta configurar SMTP_HOST. Agrégalas al archivo .env (mira .env.example) o como variables de entorno.`
y `código de salida: 1`: las credenciales solo salen del entorno o del `.env`. En el repositorio solo está `.env.example`, sin valores, y el `.env` nunca se
subió (el `git log` sale vacío).

**5.5 Agotar los 3 intentos con el servidor apagado (RF-NOT-10).** Se registra otro usuario y se
ejecuta el enviador tres veces sin servidor, y una cuarta con el servidor de vuelta.

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
  -d "{\"nombre\":\"Sin suerte\",\"correo\":\"fallido@example.com\",\"contrasena\":\"$CONTRASENA\"}"
SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador
SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador
SMTP_HOST=smtp.invalido dotnet run --project src/SaveStock.Enviador
sqlite3 datos/savestock.db "select Id, Destinatario, Estado, Intentos, FechaUltimoIntento, UltimoError from CorreosEnCola where Destinatario='fallido@example.com';"
dotnet run --project src/SaveStock.Enviador
```

| Ejecución | Lo que imprime el enviador |
|---|---|
| 1.ª | `No se pudo enviar el correo N a fallido@example.com: No se pudo conectar con el servidor SMTP smtp.invalido:587. Queda Pendiente.` |
| 2.ª | Lo mismo, `Queda Pendiente.` |
| 3.ª | `... Queda Fallido.` y `Enviados: 0, fallidos: 1, pendientes: 0` |
| 4.ª (servidor encendido) | `Enviados: 0, fallidos: 0, pendientes: 0`: ya no lo intenta |

En la base el correo queda `Fallido` con `Intentos` en `3`, la hora del tercer intento en
`FechaUltimoIntento` y el motivo en `UltimoError` (sin credenciales ni traza). La 4.ª ejecución no lo
toca: sigue `Fallido` con `Intentos` en `3`.

**5.6 Consultar la cola como Administrador (RF-NOT-11, RD-06).** La cola se puede ver por la API sin
abrir la base. Cada correo trae `id`, `destinatario`, `asunto`, `estado`, `intentos`, `fechaCreacion`,
`fechaUltimoIntento`, `fechaEnvio` y `ultimoError`, del más nuevo al más viejo. **Nunca trae el
cuerpo**, porque ahí van los enlaces de activación y los códigos de recuperación.

```bash
ADMIN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$ADMIN_CORREO\",\"contrasena\":\"$ADMIN_CONTRASENA\"}" | jq -r .token)
TOKEN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"otra9999\"}" | jq -r .token)

curl -s -w ' -> %{http_code}\n' "$API/api/admin/correos" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/correos?estado=Fallido" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/correos?estado=Perdido" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/correos" -H "Authorization: Bearer $TOKEN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/correos"
```

| Caso | Respuesta |
|---|---|
| Administrador, toda la cola | `[{"id":...,"destinatario":"fallido@example.com","asunto":"Activa tu cuenta de SaveStock","estado":"Fallido","intentos":3,...}, ...] -> 200` |
| Administrador, `?estado=Fallido` | Solo los correos `Fallido`, como el de 5.5 `-> 200` |
| Un estado que no existe | `{"mensaje":"El estado no es válido. Estados válidos: Pendiente, Enviando, Enviado, Fallido."} -> 400` |
| Un Estándar (tu cuenta) | `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403` |
| Sin token | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

### 6. Reiniciar la aplicación (RD-09)

En la terminal de la web, detenla con `Ctrl+C` y vuelve a arrancarla:

```bash
dotnet run --project src/SaveStock.Web
```

```bash
sqlite3 datos/savestock.db "select Id, Correo, Rol, Activo from Usuarios;"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$CORREO\",\"contrasena\":\"otra9999\"}"
```

Siguen todos los usuarios (el administrador inicial no se duplica) y tu inicio de sesión responde
`200`: los datos viven en `datos/savestock.db`, fuera del proceso.

### 7. Máquina de estados de la orden de compra (RF-NEG-03, RF-NEG-04, RF-NEG-05, RD-04)

La tabla de transiciones (desde, hacia, quién la ejecuta, condición) está en
[`docs/maquina-de-estados.md`](docs/maquina-de-estados.md). En el código:

| Qué | Dónde |
|---|---|
| Entidad central `OrdenDeCompra`, con su atributo `Estado` | `src/SaveStock.Inventario/OrdenesDeCompra/OrdenDeCompra.cs` |
| Los 4 estados (Borrador, Enviada, Recibida, Cancelada), en un solo lugar (RF-NEG-03) | `src/SaveStock.Inventario/OrdenesDeCompra/EstadoOrdenCompra.cs` |
| Transiciones permitidas, la prohibida explícita Recibida → Borrador (RF-NEG-04) y los estados terminales Recibida y Cancelada (RF-NEG-05), en un solo punto (RD-04) | `src/SaveStock.Inventario/OrdenesDeCompra/MaquinaEstadosOrdenCompra.cs` |
| Tabla `OrdenesDeCompra` en `datos/inventario.db` | `src/SaveStock.Inventario/Datos/InventarioDbContext.cs` |

```bash
sqlite3 datos/inventario.db ".schema OrdenesDeCompra"
```

### 8. Gestión de permisos (RF-GP-01 a RF-GP-07, RD-04, RD-06, RD-07, RD-09)

Un usuario Estándar pide el permiso `VerListadoUsuarios` (ver `GET /api/admin/usuarios`, que por rol
es solo de Administrador) y un Administrador lo aprueba o lo rechaza. La tabla de estados y
transiciones, los endpoints y todos los mensajes de error están en
[`docs/gestion-de-permisos.md`](docs/gestion-de-permisos.md):

| Desde | Hacia | Quién la ejecuta | Condición |
|---|---|---|---|
| Pendiente | Aprobada | Administrador | La solicitud está en Pendiente. |
| Aprobada | Aplicada | El sistema | Automática, inmediatamente después de aprobar. |
| Pendiente | Rechazada | Administrador | Exige un motivo escrito. |
| Cualquier otra combinación | — | — | Prohibida. El sistema la rechaza y el estado no cambia. |

Las transiciones se resuelven en un solo punto, `src/SaveStock.Core/GestionPermisos/MaquinaEstadosSolicitudPermiso.cs`
(RD-04): es el único código que cambia el estado de una solicitud.

> **Si ya habías ejecutado una versión anterior**, detén la web y borra la carpeta `datos/` antes de
> arrancarla (`rm -rf datos`). La base se crea con `EnsureCreated`, que no agrega tablas nuevas
> (`SolicitudesPermiso`, `PermisosOtorgados`) a un archivo que ya existe. En un clon limpio no hace falta.

Esta sección es independiente de las anteriores: solo necesita la web corriendo y las variables
`API`, `ADMIN_CORREO`, `ADMIN_CONTRASENA` y `CONTRASENA` de la [Preparación](#preparación).

**8.1 Preparar dos usuarios Estándar y el Administrador.** Sofía y Tito usan `example.com`, así que su
enlace de activación se lee de la cola:

```bash
for NOMBRE in sofia tito; do
  curl -s -o /dev/null -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
    -d "{\"nombre\":\"$NOMBRE\",\"correo\":\"$NOMBRE@example.com\",\"contrasena\":\"$CONTRASENA\"}"
  ENLACE=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$NOMBRE@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
  curl -s -o /dev/null "$ENLACE"
done
SOFIA=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"sofia@example.com\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
TITO=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"tito@example.com\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
ADMIN=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"$ADMIN_CORREO\",\"contrasena\":\"$ADMIN_CONTRASENA\"}" | jq -r .token)
echo "$SOFIA $TITO $ADMIN"
```

Se imprimen tres tokens. Los ids y nombres de las respuestas de abajo son los de una base recién
creada con el administrador `Admin` (id 1); en la tuya pueden ser otros.

**8.2 Crear una solicitud: nace en Pendiente (RF-GP-01, RD-07).** Antes, Sofía no puede listar usuarios:

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $SOFIA"
SOLICITUD=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}' | tee /dev/stderr | jq .id)
echo; echo "$SOLICITUD"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"permiso":"SerAdministrador"}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"permiso":'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}'
```

| Caso | Respuesta |
|---|---|
| Sofía lista usuarios antes de pedir el permiso | `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403` |
| Crear la solicitud | `{"id":1,"solicitante":{"id":2,"nombre":"sofia"},"permiso":"VerListadoUsuarios","estado":"Pendiente","aprobador":null,...}` y el id |
| Pedir lo mismo otra vez | `{"mensaje":"Ya tienes una solicitud pendiente para ese permiso."} -> 409` |
| Un permiso que no existe | `{"mensaje":"El permiso solicitado no existe. Permisos válidos: VerListadoUsuarios, RecibirOrdenesDeCompra."} -> 400` |
| JSON mal formado | `{"mensaje":"La solicitud no es válida."} -> 400` |
| Sin sesión | `{"mensaje":"Necesitas iniciar sesión."} -> 401` |

**8.3 Un Estándar no ve las solicitudes de otros (RF-GP-02, RD-06).**

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes/mias" -H "Authorization: Bearer $TITO"
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes/pendientes" -H "Authorization: Bearer $TITO"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD/aprobar" -H "Authorization: Bearer $TITO"
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes/mias" -H "Authorization: Bearer $SOFIA"
```

| Caso | Respuesta |
|---|---|
| Las solicitudes de Tito | `[] -> 200`: la de Sofía no aparece |
| Tito pide las pendientes de todos | `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403` |
| Tito intenta aprobar | `{"mensaje":"No tienes permiso para realizar esta operación."} -> 403` |
| Las solicitudes de Sofía | `[{"id":1,...,"estado":"Pendiente",...}] -> 200`: solo la suya |

**8.4 El Administrador consulta las pendientes (RF-GP-02).**

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes/pendientes" -H "Authorization: Bearer $ADMIN"
```

`[{"id":1,"solicitante":{"id":2,"nombre":"sofia"},"permiso":"VerListadoUsuarios","estado":"Pendiente",...}] -> 200`.

El historial completo, en cualquier estado y de la más reciente a la más antigua, es
`GET /api/permisos/solicitudes` (solo Administrador, RF-GP-08; un Estándar recibe `403`). Los permisos
que se pueden pedir los da `GET /api/permisos/catalogo` (cualquier usuario con sesión, RF-GP-09):

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/catalogo" -H "Authorization: Bearer $SOFIA"
```

`[...] -> 200` y `["VerListadoUsuarios","RecibirOrdenesDeCompra"] -> 200`.

**8.5 Aprobar: queda registrado quién y cuándo (RF-GP-03), y el permiso se aplica solo (RF-GP-05).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD/aprobar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $TITO"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/admin/usuarios/1/desactivar" -H "Authorization: Bearer $SOFIA"
sqlite3 datos/savestock.db "select Id, SolicitanteId, Permiso, Estado, AprobadorId, FechaResolucion, FechaAplicacion from SolicitudesPermiso;"
sqlite3 datos/savestock.db "select UsuarioId, Permiso, SolicitudId, FechaOtorgamiento from PermisosOtorgados;"
```

| Caso | Respuesta |
|---|---|
| Aprobar | `{"id":1,...,"estado":"Aplicada","aprobador":{"id":1,"nombre":"Admin"},...,"fechaResolucion":"2026-...Z",...,"fechaAplicacion":"2026-...Z"} -> 200` |
| Sofía lista usuarios **sin volver a iniciar sesión** | `[{"id":1,"nombre":"Admin",...}, ...] -> 200` (antes era `403`) |
| Tito, que no pidió nada, lista usuarios | `-> 403` |
| Sofía intenta otra operación de Administrador | `-> 403`: el permiso habilita solo el listado |
| La base | `1\|2\|VerListadoUsuarios\|Aplicada\|1\|<fecha>\|<fecha>` y `2\|VerListadoUsuarios\|1\|<fecha>` |

**8.6 Aprobar dos veces se rechaza y el estado no cambia (RF-GP-06).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD/aprobar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD/rechazar" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"motivo":"Ya no lo necesita."}'
sqlite3 datos/savestock.db "select Id, Estado, AprobadorId, FechaResolucion, MotivoRechazo from SolicitudesPermiso where Id=$SOLICITUD;"
```

`{"mensaje":"La solicitud está en estado Aplicada y no se puede aprobar."} -> 409`, después
`{"mensaje":"La solicitud está en estado Aplicada y no se puede rechazar."} -> 409`, y la base sigue
igual que en 8.5: `Aplicada`, el mismo aprobador, la misma fecha y sin motivo.

**8.7 Rechazar sin motivo no se completa; con motivo, sí (RF-GP-04).** Tito crea su solicitud:

```bash
SOLICITUD_TITO=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $TITO" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}' | jq .id)
echo "$SOLICITUD_TITO"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_TITO/rechazar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_TITO/rechazar" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"motivo":"   "}'
sqlite3 datos/savestock.db "select Id, Estado, AprobadorId, MotivoRechazo from SolicitudesPermiso where Id=$SOLICITUD_TITO;"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_TITO/rechazar" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"motivo":"Su puesto no necesita ver a los usuarios."}'
```

| Caso | Respuesta |
|---|---|
| Rechazar sin cuerpo | `{"mensaje":"El rechazo necesita un motivo escrito."} -> 400` |
| Rechazar con un motivo en blanco | `{"mensaje":"El rechazo necesita un motivo escrito."} -> 400` |
| La base | `2\|Pendiente\|\|`: sigue Pendiente, sin aprobador ni motivo |
| Rechazar con motivo | `{"id":2,...,"estado":"Rechazada","aprobador":{"id":1,"nombre":"Admin"},...,"motivoRechazo":"Su puesto no necesita ver a los usuarios.",...} -> 200` |

**8.8 De Rechazada no se puede aprobar ni aplicar (RF-GP-06).**

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_TITO/aprobar" -H "Authorization: Bearer $ADMIN"
sqlite3 datos/savestock.db "select Id, Estado, FechaAplicacion from SolicitudesPermiso where Id=$SOLICITUD_TITO;"
curl -s -w ' -> %{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $TITO"
```

`{"mensaje":"La solicitud está en estado Rechazada y no se puede aprobar."} -> 409`, la base sigue en
`2|Rechazada|` (nunca se aplicó) y Tito sigue recibiendo `403` en el listado.

**8.9 Nadie resuelve su propia solicitud (RF-GP-07).** El Administrador crea una solicitud propia e
intenta resolverla:

```bash
SOLICITUD_ADMIN=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"permiso":"VerListadoUsuarios"}' | jq .id)
echo "$SOLICITUD_ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_ADMIN/aprobar" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$SOLICITUD_ADMIN/rechazar" -H "Authorization: Bearer $ADMIN" \
  -H 'Content-Type: application/json' -d '{"motivo":"Me la rechazo yo."}'
sqlite3 datos/savestock.db "select Id, Estado, AprobadorId from SolicitudesPermiso where Id=$SOLICITUD_ADMIN;"
```

Las dos: `{"mensaje":"No puedes resolver tu propia solicitud."} -> 403`, y la solicitud sigue
`Pendiente` y sin aprobador (`3|Pendiente|`). Un id que no existe da
`{"mensaje":"No existe una solicitud de permiso con ese id."} -> 404`.

**8.10 Las solicitudes sobreviven a reiniciar (RD-09).** Detén la web con `Ctrl+C`, vuelve a arrancarla
con `dotnet run --project src/SaveStock.Web` y repite:

```bash
SOFIA=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d "{\"correo\":\"sofia@example.com\",\"contrasena\":\"$CONTRASENA\"}" | jq -r .token)
curl -s -w ' -> %{http_code}\n' "$API/api/permisos/solicitudes/mias" -H "Authorization: Bearer $SOFIA"
curl -s -o /dev/null -w '%{http_code}\n' "$API/api/admin/usuarios" -H "Authorization: Bearer $SOFIA"
sqlite3 datos/savestock.db "select Id, SolicitanteId, Permiso, Estado, AprobadorId, MotivoRechazo from SolicitudesPermiso;"
```

La solicitud de Sofía sigue `Aplicada` con su aprobador y sus fechas, Sofía sigue pudiendo listar
usuarios (`200`) y la base muestra las tres solicitudes: `Aplicada`, `Rechazada` con su motivo y
`Pendiente`. Viven en `datos/savestock.db`, fuera del proceso.

### 9. Órdenes de compra (RF-NEG-02 a RF-NEG-06, RF-NEG-09, RD-04, RD-07, RD-09)

Usa las variables `API`, `SOFIA`, `TITO` y `ADMIN` de la Preparación y del paso 8.1. Si la sesión venció,
repite el 8.1. Las seis funcionalidades son crear, listar, consultar, enviar, cancelar y recibir. Todas
exigen sesión (RF-NEG-06).

**9.1 Crear una orden: nace en Borrador.**

```bash
ORDEN=$(curl -s -X POST "$API/api/ordenes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"proveedor":"Distribuidora Central"}' | tee /dev/stderr | jq .id)
echo; echo "$ORDEN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"proveedor":"   "}'
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes" \
  -H 'Content-Type: application/json' -d '{"proveedor":"Sin sesión"}'
```

Resultado: la orden con `"estado":"Borrador"`, un `400` sin proveedor y un `401` sin sesión.

**9.2 Listar y 9.3 consultar: un Estándar solo ve sus órdenes.**

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes" -H "Authorization: Bearer $TITO"
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes" -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes/$ORDEN" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' "$API/api/ordenes/$ORDEN" -H "Authorization: Bearer $TITO"
```

Resultado: Sofía ve su orden, Tito una lista vacía, el Administrador todas. Al consultar, Sofía recibe
`200` y Tito `404`.

**9.4 Enviar: Borrador → Enviada.** Una segunda vez se rechaza y el estado no cambia (RF-NEG-04).

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/enviar" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/enviar" -H "Authorization: Bearer $SOFIA"
```

Resultado: `"estado":"Enviada"` con `200`, y después `{"mensaje":"No se puede pasar una orden de Enviada a Enviada."} -> 400`.

**9.5 Cancelar.** Un Estándar cancela sus borradores, pero una orden enviada solo la cancela un
Administrador. Cancelada es un estado terminal (RF-NEG-05).

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/cancelar" -H "Authorization: Bearer $SOFIA"
OTRA=$(curl -s -X POST "$API/api/ordenes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"proveedor":"Almacenes del Norte"}' | jq .id)
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$OTRA/cancelar" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$OTRA/enviar" -H "Authorization: Bearer $SOFIA"
```

Resultado: `403` al cancelar la enviada, `"estado":"Cancelada"` con `200` en el borrador, y
`{"mensaje":"La orden está Cancelada y ya no puede cambiar de estado."} -> 400` al intentar enviarla.

**9.6 Recibir: depende de Gestión de permisos.** Sofía la pide, un Administrador la aprueba y solo
entonces puede recibir.

```bash
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/recibir" -H "Authorization: Bearer $SOFIA"
PEDIDO=$(curl -s -X POST "$API/api/permisos/solicitudes" -H "Authorization: Bearer $SOFIA" \
  -H 'Content-Type: application/json' -d '{"permiso":"RecibirOrdenesDeCompra"}' | jq .id)
curl -s -o /dev/null -w 'Aprobar -> %{http_code}\n' -X POST "$API/api/permisos/solicitudes/$PEDIDO/aprobar" \
  -H "Authorization: Bearer $ADMIN"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/recibir" -H "Authorization: Bearer $SOFIA"
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/ordenes/$ORDEN/recibir" -H "Authorization: Bearer $SOFIA"
```

Resultado: primero `{"mensaje":"Necesitas el permiso RecibirOrdenesDeCompra aprobado para recibir órdenes."} -> 403`,
después `Aprobar -> 200`, `"estado":"Recibida"` con `200`, y por último un `400` porque Recibida es terminal.

Con el permiso, un Estándar solo recibe **sus propias** órdenes: si Tito tuviera el permiso aprobado e
intentara recibir la orden de Sofía, recibiría `404` (como al consultarla). El Administrador recibe
cualquier orden sin pedir el permiso.

Si dos peticiones cambian el estado de la misma orden a la vez (por ejemplo, una la recibe y otra la
cancela), gana la primera que guarda y la otra responde `{"mensaje":"La orden cambió mientras se procesaba la operación. Consúltala e inténtalo de nuevo."} -> 409`
sin cambiar nada (RD-04).

**9.7 Persistencia (RD-09).** Reinicia la web y consulta la orden: sigue en Recibida.

```bash
sqlite3 datos/inventario.db "select Id, Proveedor, Estado from OrdenesDeCompra;"
```

### 10. Documentos (RF-DOC-01 a RF-DOC-05, RD-06, RD-07)

Todas las operaciones exigen sesión. Se usan dos usuarios Estándar nuevos: `DUENA` (sube el documento)
y `OTRO` (no es el dueño). Si vienes de una práctica anterior **sin Docker**, borra antes `datos/`
(`rm -rf datos`): las bases se crean una sola vez y la vieja no tiene la tabla `Documentos`.

**Preparar los dos usuarios** (se registran y se activan con el enlace leído de la cola):

```bash
API=http://localhost:5080
for NOMBRE in duena otro; do
  curl -s -o /dev/null -X POST "$API/api/cuentas/registro" -H 'Content-Type: application/json' \
    -d "{\"nombre\":\"$NOMBRE\",\"correo\":\"$NOMBRE@example.com\",\"contrasena\":\"clave1234\"}"
  ENLACE=$(sqlite3 datos/savestock.db "select Cuerpo from CorreosEnCola where Destinatario='$NOMBRE@example.com' order by Id desc limit 1;" | grep -o 'http[^ ]*activar?token=[A-Za-z0-9_-]*')
  curl -s -o /dev/null "$ENLACE"
done
DUENA=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"duena@example.com","contrasena":"clave1234"}' | jq -r .token)
OTRO=$(curl -s -X POST "$API/api/sesion/iniciar" -H 'Content-Type: application/json' \
  -d '{"correo":"otro@example.com","contrasena":"clave1234"}' | jq -r .token)
```

**10.1 Subir un documento (RF-DOC-01).** El archivo va en el campo `archivo` (multipart):

```bash
echo "Factura 001 de Distribuidora Central" > factura.txt
DOC=$(curl -s -X POST "$API/api/documentos" -H "Authorization: Bearer $DUENA" -F "archivo=@factura.txt;type=text/plain" | tee /dev/stderr | jq .id)
```

`{"id":1,"nombre":"factura.txt","tipo":"text/plain","tamanoBytes":37,"fechaSubida":"...","subidoPorUsuarioId":2,"subidoPorCorreo":"..."}`
(201). El registro se consulta con todos esos datos:

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/documentos/$DOC" -H "Authorization: Bearer $DUENA"
```

**10.2 Sin sesión, o sin archivo (RD-07).**

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/documentos"
: > vacio.txt
curl -s -w ' -> %{http_code}\n' -X POST "$API/api/documentos" -H "Authorization: Bearer $DUENA" -F "archivo=@vacio.txt"
```

`{"mensaje":"Necesitas iniciar sesión."} -> 401` y
`{"mensaje":"Adjunta un archivo con contenido en el campo «archivo»."} -> 400`.

**10.3 Listar (RF-DOC-02).** El dueño lo ve; el otro Estándar recibe `[]`; el administrador ve los de
todos:

```bash
curl -s "$API/api/documentos" -H "Authorization: Bearer $DUENA"; echo
curl -s "$API/api/documentos" -H "Authorization: Bearer $OTRO"; echo
```

**10.4 Descargar (RF-DOC-03, RD-06).** El dueño recibe el contenido; el otro usuario, un rechazo,
aunque llame a la API directamente:

```bash
curl -s -w ' -> %{http_code}\n' "$API/api/documentos/$DOC/descargar" -H "Authorization: Bearer $DUENA"
curl -s -w ' -> %{http_code}\n' "$API/api/documentos/$DOC/descargar" -H "Authorization: Bearer $OTRO"
```

`Factura 001 de Distribuidora Central -> 200` y
`{"mensaje":"Solo quien subió el documento o un Administrador puede hacer esto."} -> 403`.

**10.5 Eliminar de forma lógica (RF-DOC-04).** El otro usuario es rechazado; el dueño lo elimina, deja
de listarse, pero el registro sigue en la base con `Eliminado = 1`:

```bash
curl -s -w ' -> %{http_code}\n' -X DELETE "$API/api/documentos/$DOC" -H "Authorization: Bearer $OTRO"
curl -s -w ' -> %{http_code}\n' -X DELETE "$API/api/documentos/$DOC" -H "Authorization: Bearer $DUENA"
curl -s "$API/api/documentos" -H "Authorization: Bearer $DUENA"; echo
sqlite3 datos/savestock.db "select Id, Nombre, Eliminado, FechaEliminacion from Documentos;"
```

`403`, luego `{"mensaje":"El documento fue eliminado."} -> 200`, el listado `[]` y la fila
`1|factura.txt|1|<fecha>`. El archivo tampoco se borra del volumen.

**10.6 Sobreviven a destruir el contenedor (RF-DOC-05).** Sube otro documento, ejecuta
`docker compose down` y `docker compose up -d` (ver [Contenedor](#contenedor)): sigue en el listado, se
descarga, y `duena@example.com` inicia sesión.

## Dónde está cada cosa

| Requisito | Archivo |
|---|---|
| RF-CA-01, RF-CA-15, RF-CA-16, RF-CA-17 (registro, activación, reenvío) | `src/SaveStock.Core/ControlAcceso/Registro/ServicioRegistro.cs` |
| RF-CA-02, RD-05 (hash con sal) | `src/SaveStock.Core/ControlAcceso/Seguridad/HasherContrasenas.cs` |
| RF-CA-14 (política de contraseña) | `src/SaveStock.Core/ControlAcceso/Seguridad/PoliticaContrasena.cs` |
| RD-07 (validación de entradas) | `src/SaveStock.Core/Comun/ValidadorEntrada.cs` |
| RF-CA-03, RF-CA-18, RF-CA-19 (inicio y cierre de sesión, bloqueo) | `src/SaveStock.Core/ControlAcceso/InicioSesion/ServicioInicioSesion.cs` |
| RF-CA-07, RF-CA-12 (validar y revocar sesiones) | `src/SaveStock.Core/ControlAcceso/Sesiones/GestorSesiones.cs` |
| RF-CA-04 (dos roles, uno por usuario) | `src/SaveStock.Core/ControlAcceso/Entidades/Rol.cs` y `Usuario.cs` |
| **RF-CA-05 (exigencia de rol de cada operación, en un solo lugar)** | **`src/SaveStock.Core/ControlAcceso/Autorizacion/Permisos.cs`** |
| RF-CA-06, RD-06 (rechazo del lado del servidor) | `src/SaveStock.Web/Filtros/FiltroOperacion.cs` y `src/SaveStock.Core/ControlAcceso/Autorizacion/Autorizador.cs` |
| RF-CA-08, RF-CA-20, RF-CA-21 (cambio de rol, desactivación, listado) | `src/SaveStock.Core/ControlAcceso/Administracion/ServicioAdministracionUsuarios.cs` |
| RF-CA-09 a RF-CA-13, RF-CA-22 (recuperación, restablecimiento, cambio) | `src/SaveStock.Core/ControlAcceso/Contrasenas/ServicioContrasenas.cs` |
| RF-NOT-08 (encolar el correo) | `src/SaveStock.Core/Correo/CorreoCola.cs` y `CorreoEnCola.cs` |
| RF-NOT-09, RF-NOT-12 (enviador independiente, sin duplicados) | `src/SaveStock.Core/Correo/ProcesadorColaCorreos.cs` y `src/SaveStock.Enviador/` |
| RF-NOT-10 (máximo de 3 intentos y estado Fallido) | `MaximoIntentos` en `src/SaveStock.Core/Correo/ProcesadorColaCorreos.cs` |
| RF-NOT-11 (consulta de la cola, solo Administrador) | `src/SaveStock.Core/Correo/ServicioConsultaCorreos.cs` y `src/SaveStock.Web/Endpoints/ColaCorreosEndpoints.cs` |
| RF-NOT-13, RD-10 (configuración por variables de entorno) | `src/SaveStock.Core/Comun/ConfiguracionSaveStock.cs` y `.env.example` |
| RD-08 (errores sin detalles internos) | `src/SaveStock.Web/Errores/ManejoErrores.cs` |
| RD-09 (persistencia en SQLite) | `src/SaveStock.Core/Datos/CoreDbContext.cs` |
| RD-11 (fechas en UTC con un solo reloj) | `src/SaveStock.Core/Comun/IReloj.cs` |
| RF-GP-01 a RF-GP-04, RF-GP-07 (crear, consultar, aprobar, rechazar, nadie resuelve la suya) | `src/SaveStock.Core/GestionPermisos/ServicioGestionPermisos.cs` |
| **RF-GP-06, RD-04 (transiciones de la solicitud, en un solo punto)** | **`src/SaveStock.Core/GestionPermisos/MaquinaEstadosSolicitudPermiso.cs`** |
| RF-GP-05 (el permiso aprobado habilita la operación) | `Permisos.OperacionesPorPermiso` en `Permisos.cs` y `Autorizador.cs` |
| Endpoints de gestión de permisos | `src/SaveStock.Web/Endpoints/GestionPermisosEndpoints.cs` |
| RD-12 (pruebas sin levantar la aplicación) | `tests/SaveStock.Tests/Unitarias/` (Gestión de permisos en `Unitarias/GestionPermisos/`) |
| RF-DOC-01 a RF-DOC-04 (subir, listar, descargar, eliminación lógica) | `src/SaveStock.Core/Documentos/ServicioDocumentos.cs` |
| Endpoints de documentos | `src/SaveStock.Web/Endpoints/DocumentosEndpoints.cs` |
| Órdenes de compra (RF-NEG-02 a RF-NEG-06) | `src/SaveStock.Inventario/OrdenesDeCompra/ServicioOrdenesCompra.cs` |
| Catálogo de productos (RF-NEG-10 a RF-NEG-14) | `src/SaveStock.Inventario/Productos/ServicioProductos.cs` y `src/SaveStock.Web/Endpoints/ProductosEndpoints.cs` |
| API externa (tasa de cambio, RD-10) | `src/SaveStock.Inventario/TasaDeCambio/ClienteExchangeRateApi.cs` |
| RF-DOC-05, RD-09 (contenedor y volúmenes) | `Dockerfile`, `docker-compose.yml`, `.dockerignore` |
| Endpoints (solo traducen HTTP, RD-02) | `src/SaveStock.Web/Endpoints/` |
| RF-NOT-01 a RF-NOT-07 (bandeja interna, correo y preferencia) | `src/SaveStock.Core/Notificaciones/ServicioNotificaciones.cs` |
| Endpoints de notificaciones | `src/SaveStock.Web/Endpoints/NotificacionesEndpoints.cs` |

## Estructura del proyecto

Una sola solución (`SaveStock.slnx`) con cuatro proyectos y uno de pruebas. Cada uno tiene una
responsabilidad (RD-01) y la dependencia va en un solo sentido: el Core no referencia al inventario
(RD-03), así que se construye y funciona sin él.

| Proyecto | Qué hace | Depende de |
|---|---|---|
| `src/SaveStock.Core` | Biblioteca del Core: control de acceso (registro, sesión, roles, contraseñas), cola de correos, seguridad y datos (`datos/savestock.db`). Toda la lógica de negocio vive aquí (RD-02). | — |
| `src/SaveStock.Inventario` | Módulo de negocio: la orden de compra con su máquina de estados y el catálogo de productos, con su propia base (`datos/inventario.db`). | — |
| `src/SaveStock.Web` | Aplicación ASP.NET Core: la API en `/api`, las páginas y la documentación en `/scalar`. Solo traduce HTTP a llamadas a los servicios y aplica los permisos. | Core, Inventario |
| `src/SaveStock.Enviador` | Consola aparte que manda por SMTP los correos pendientes de la cola y termina (RF-NOT-09). | Core |
| `tests/SaveStock.Tests` | Pruebas xUnit: unitarias de los servicios del Core e integración de la API. | Core, Web |

```text
SaveStock.slnx
Directory.Build.props      configuración común (net10.0, versión)
Dockerfile                 imagen de la web y el enviador
docker-compose.yml         servicios y volúmenes
.env.example               variables de entorno con valores de ejemplo
docs/                      maquina-de-estados.md, gestion-de-permisos.md
src/SaveStock.Core/        Comun/, ControlAcceso/, Correo/, Datos/, Documentos/, GestionPermisos/
src/SaveStock.Inventario/  OrdenesDeCompra/, Productos/, TasaDeCambio/, Datos/
src/SaveStock.Web/         Endpoints/, Filtros/, Errores/, Pages/, wwwroot/app/ (interfaz web)
src/SaveStock.Enviador/
tests/SaveStock.Tests/     Unitarias/, Integracion/, Apoyo/
```

## Entrega

El proyecto final se entrega en la etiqueta `proyecto-final` (versión `7.0.0`). Se arranca como dice
[Contenedor](#contenedor) y se usa desde <http://localhost:5080/app/>:

```bash
git checkout proyecto-final
```

La Asignación 4 (historial de auditoría, pieza 6 del Core) se entrega en la etiqueta `asignacion-4`
(versión `6.0.0`). Cómo provocar cada evento y consultar el historial está en [Auditoría](#auditoría), y la
bitácora con el paralelo con git en `docs/bitacora-asignacion-4.md`:

```bash
git checkout asignacion-4
```

La Asignación 3 (auditoría de lo delegado en la Práctica 5) se entrega en la etiqueta `asignacion-3`
(versión `5.0.1`). La bitácora está en `docs/bitacora-asignacion-3.md` y las pruebas de regresión de
cada hallazgo en [Pruebas](#pruebas):

```bash
git checkout asignacion-3
```

La Práctica 5 se entrega en la etiqueta `practica-5` (versión `5.0.0`). El archivo de contexto es
`AGENTS.md` y los criterios de aceptación están en `docs/criterios-notificaciones-reportes.md`; los dos
se agregaron antes del primer commit de notificaciones. Se arranca como dice [Contenedor](#contenedor):

```bash
git checkout practica-5
```

La Práctica 4 se entrega en la etiqueta `practica-4` (versión `4.0.0`). Se arranca como dice
[Contenedor](#contenedor):

```bash
git checkout practica-4
```

La Práctica 3 se entrega en la etiqueta `practica-3` (versión `3.0.0`). Los cuatro defectos plantados
están en `practica-3-defecto-1` a `practica-3-defecto-4`:

```bash
git checkout practica-3
```

La Práctica 2 se entrega en la etiqueta `practica-2` (versión `2.0.0`). Los seis defectos plantados están
en las etiquetas `practica-2-defecto-1` a `practica-2-defecto-6` (ver [Defectos](#defectos)):

```bash
git checkout practica-2
```

La Asignación 2 (Gestión de permisos) se entrega en la etiqueta `asignacion-2` (versión `1.1.0`), y
su bitácora está en `docs/bitacora-asignacion-2.md`:

```bash
git checkout asignacion-2
```

La Práctica 1 sigue en la etiqueta `practica-1` (versión `1.0.0`):

```bash
git checkout practica-1
```
