# Criterios de aceptación: notificaciones, cola de correos y reportes

Estos criterios se escribieron **antes** de delegar la construcción. Cada uno se puede comprobar sin
preguntarle a nadie: dice el punto de partida, la acción y el resultado observable (respuesta HTTP,
contenido de la bandeja o filas de la base). Todos citan el requisito que cubren.

## Datos de partida

Salvo que el criterio diga otra cosa, se parte de una base nueva con estos usuarios activos:

| Usuario | Rol | Notas |
|---|---|---|
| `admin@example.com` | Administrador | El administrador inicial del `.env` |
| `ana@example.com` | Administrador | Se registró como Estándar y el administrador inicial le cambió el rol |
| `pedro@example.com` | Administrador | Desactivado (`POST /api/admin/usuarios/{id}/desactivar`) |
| `luis@example.com` | Estándar | |
| `marta@example.com` | Estándar | |

"Inicia sesión" significa `POST /api/sesion/iniciar` y usar el token devuelto en `Authorization: Bearer`.
Las fechas se guardan y se comparan en UTC (RD-11).

## Contrato de la API

| Operación | Ruta | Acceso |
|---|---|---|
| Consultar mis notificaciones | `GET /api/notificaciones` (opcional `?soloNoLeidas=true`) | Sesión válida |
| Marcar una como leída | `POST /api/notificaciones/{id}/leer` | Sesión válida, solo las propias |
| Ver mi preferencia de correo | `GET /api/notificaciones/preferencias` | Sesión válida |
| Cambiar mi preferencia de correo | `PUT /api/notificaciones/preferencias` con `{"recibirPorCorreo": false}` | Sesión válida |
| Consultar la cola de correos | `GET /api/admin/correos` (opcional `?estado=Fallido`) | Administrador |
| Reporte de solicitudes por estado | `GET /api/reportes/solicitudes-permiso?desde=AAAA-MM-DD&hasta=AAAA-MM-DD` | Sesión válida |
| Reporte de compras por proveedor | `GET /api/reportes/compras-por-proveedor?desde=AAAA-MM-DD&hasta=AAAA-MM-DD` | Sesión válida |

Cada notificación se devuelve con `id`, `titulo`, `mensaje`, `leida` y `fechaCreacion`, de la más nueva a
la más vieja.

---

## Notificaciones (pieza 4)

**CN-01 — Crear una solicitud notifica solo a los Administradores activos (RF-NOT-01)**
- **Dado** los usuarios de partida, ninguno con notificaciones.
- **Cuando** `luis` crea una solicitud del permiso `VerListadoUsuarios` (`POST /api/permisos/solicitudes`).
- **Entonces** `admin` y `ana` tienen cada uno exactamente **1** notificación nueva, sin leer, con título
  `Nueva solicitud de permiso` y un mensaje que nombra a `luis@example.com` y al permiso; `pedro`
  (desactivado), `luis` y `marta` tienen **0** notificaciones.

**CN-02 — Aprobar notifica al solicitante (RF-NOT-02)**
- **Dado** la solicitud de CN-01.
- **Cuando** `admin` la aprueba (`POST /api/permisos/solicitudes/{id}/aprobar`).
- **Entonces** `luis` tiene 1 notificación sin leer con título `Solicitud de permiso aprobada` y un
  mensaje que nombra el permiso; ningún otro usuario recibe una notificación nueva por la aprobación.

**CN-03 — Rechazar notifica al solicitante con el motivo (RF-NOT-02)**
- **Dado** una solicitud de `marta` del permiso `RecibirOrdenesDeCompra`.
- **Cuando** `ana` la rechaza con el motivo `"Todavía no recibes mercancía"`.
- **Entonces** `marta` tiene 1 notificación sin leer con título `Solicitud de permiso rechazada` cuyo
  mensaje contiene el permiso y el texto exacto `Todavía no recibes mercancía`.

**CN-04 — Recibir una orden de compra notifica a quien la creó (RF-NOT-03)**
- **Dado** una orden que creó `luis` (`POST /api/ordenes` con `{"proveedor":"Distribuidora Caribe","montoDop":15000}`)
  y que se envió (`POST /api/ordenes/{id}/enviar`).
- **Cuando** `admin` la recibe (`POST /api/ordenes/{id}/recibir`).
- **Entonces** `luis` tiene 1 notificación sin leer con título `Orden de compra recibida` y un mensaje con
  el número de la orden y `Distribuidora Caribe`. Crear, enviar o cancelar una orden no notifica a nadie.

**CN-05 — Cada usuario ve solo sus notificaciones (RF-NOT-04, RD-06)**
- **Dado** CN-01 a CN-04 ejecutados.
- **Cuando** cada usuario consulta `GET /api/notificaciones`.
- **Entonces** cada uno recibe solo las suyas (`luis` 2, `marta` 1, `admin` 1, `ana` 1, `pedro` 0), cada
  una con `leida` en `false`; con `?soloNoLeidas=true` la lista es la misma. Sin token la respuesta es
  **401**.

**CN-06 — Marcar como leída solo la propia (RF-NOT-05, RD-06)**
- **Dado** una notificación de `luis` con id `N`.
- **Cuando** `luis` llama `POST /api/notificaciones/N/leer`.
- **Entonces** responde **200** con `leida: true`; en `GET /api/notificaciones` aparece con `leida: true` y
  ya no aparece con `?soloNoLeidas=true`. Marcarla otra vez también responde 200 y no cambia nada.
- **Y cuando** `marta` llama `POST /api/notificaciones/N/leer` (la de `luis`), responde **404**
  `No existe una notificación con ese id.` y la notificación de `luis` no cambia. Lo mismo con un id que
  no existe.

**CN-07 — Toda notificación sale por los dos canales (RF-NOT-06, RF-NOT-08)**
- **Dado** CN-01.
- **Cuando** se consulta `CorreosEnCola`.
- **Entonces** hay un correo `Pendiente` para `admin@example.com` y otro para `ana@example.com`, cuyo
  asunto es el título de la notificación y cuyo cuerpo contiene su mensaje; no hay ninguno para `pedro`.
  La creación de la solicitud respondió **201** aunque el servidor SMTP no esté disponible: el correo solo
  se encola, lo envía `SaveStock.Enviador`.

**CN-08 — Con el correo desactivado queda solo el canal interno (RF-NOT-07)**
- **Dado** `ana` desactivó el correo (`PUT /api/notificaciones/preferencias` con `{"recibirPorCorreo": false}`,
  respuesta 200 con `recibirPorCorreo: false`) y se cuentan las filas de `CorreosEnCola`.
- **Cuando** `luis` crea una solicitud nueva.
- **Entonces** `ana` tiene la notificación en su bandeja, **no** se encola ningún correo para
  `ana@example.com`, y `admin` (que no cambió nada) sí recibe notificación y correo.
- La preferencia arranca en `true` para todo usuario y solo afecta a las notificaciones: los correos de
  activación y recuperación de contraseña se encolan siempre.

**CN-09 — Un usuario desactivado no recibe nada en ningún evento (RF-NOT-02, RF-NOT-03, RF-NOT-06)**
*Agregado tras la auditoría de la Asignación 3 (hallazgo H3).*
- **Dado** `luis` creó una solicitud y una orden (enviada), y después un Administrador lo desactivó.
- **Cuando** el Administrador rechaza la solicitud y recibe la orden.
- **Entonces** las dos operaciones responden 200, `luis` no tiene ninguna notificación nueva y no se
  encola ningún correo para `luis@example.com`.

**CN-10 — Quien crea la solicitud no se notifica a sí mismo (RF-NOT-01)**
*Agregado tras la auditoría de la Asignación 3 (hallazgo H4).*
- **Dado** `admin` y `ana` (Administradores activos).
- **Cuando** `admin` crea una solicitud de `RecibirOrdenesDeCompra`.
- **Entonces** `ana` tiene la notificación y su correo; `admin` no tiene ninguna notificación ni correo
  por esa solicitud.

## Cola de correos

**CC-01 — La operación no depende del servidor de correo (RF-NOT-08, RF-NOT-09)**
- **Dado** `SMTP_HOST` apuntando a un servidor que no existe.
- **Cuando** se registra un usuario, se crea una solicitud de permiso o se recibe una orden.
- **Entonces** cada operación responde su código de éxito (201 o 200) y sus correos quedan `Pendiente`
  con `Intentos = 0`. Solo `docker compose run --rm enviador` (o `dotnet run --project src/SaveStock.Enviador`)
  intenta enviarlos, sin repetir la operación que los creó.

**CC-02 — Reintentos limitados y estado Fallido (RF-NOT-10)**
- **Dado** un correo `Pendiente` y el servidor SMTP apagado. El máximo de intentos es **3** y está escrito
  en el README.
- **Cuando** se ejecuta el enviador 1, 2 y 3 veces.
- **Entonces** después de la 1.ª y la 2.ª ejecución el correo sigue `Pendiente` con `Intentos` en 1 y 2;
  después de la 3.ª queda **`Fallido`** con `Intentos = 3`, `UltimoError` con el motivo (sin credenciales
  ni traza) y `FechaUltimoIntento` con la hora del intento. Una 4.ª ejecución ya no lo intenta: sigue
  `Fallido` con `Intentos = 3`. El enviador imprime `Queda Pendiente.` o `Queda Fallido.` según el caso.

**CC-03 — Cada correo registra su historia (RF-NOT-11)**
- **Dado** correos en distintos estados.
- **Cuando** se lee cada fila de `CorreosEnCola`.
- **Entonces** cada una tiene `Estado` (`Pendiente`, `Enviando`, `Enviado` o `Fallido`), `Intentos`,
  `FechaCreacion`, `FechaUltimoIntento` (vacía si nunca se intentó), `FechaEnvio` (solo si se envió) y
  `UltimoError` (vacío si se envió).

**CC-04 — Solo un Administrador consulta la cola (RF-NOT-11, RD-06)**
- **Dado** el correo `Fallido` de CC-02 y otros enviados o pendientes.
- **Cuando** `admin` llama `GET /api/admin/correos`.
- **Entonces** responde **200** con todos los correos, cada uno con `id`, `destinatario`, `asunto`,
  `estado`, `intentos`, `fechaCreacion`, `fechaUltimoIntento`, `fechaEnvio` y `ultimoError`, y **sin el
  cuerpo** (lleva enlaces de activación y códigos de recuperación). Con `?estado=Fallido` solo vienen los
  fallidos; con un estado que no existe responde **400**.
- **Y cuando** `luis` llama a la misma ruta, responde **403**; sin token, **401**.

**CC-05 — Ejecutar el procesador dos veces no duplica (RF-NOT-12)**
- **Dado** 2 correos `Pendiente` y el servidor SMTP disponible.
- **Cuando** se ejecuta el enviador dos veces seguidas.
- **Entonces** la 1.ª imprime `Enviados: 2` y la 2.ª `Enviados: 0`; cada correo queda `Enviado` con
  `FechaEnvio` y llega una sola vez.

**CC-06 — Credenciales fuera del repositorio (RF-NOT-13, RD-10)**
- **Dado** el repositorio clonado.
- **Cuando** se ejecutan `git ls-files | grep -i env` y `git log --all -p | grep -i SMTP_CONTRASENA=`.
- **Entonces** el único archivo versionado es `.env.example` con valores de ejemplo, y el historial no
  tiene ninguna contraseña real. Con `SMTP_HOST` vacía el enviador termina con código 1 y un mensaje que
  dice qué variable falta.

## Reportes (pieza 5)

Reglas comunes a los dos reportes:
- `desde` y `hasta` son fechas `AAAA-MM-DD` en UTC, **las dos inclusivas**: `hasta=2026-11-30` incluye
  todo el 30 de noviembre hasta las 23:59:59. Las dos son opcionales; sin ellas el reporte abarca todo.
- `desde` posterior a `hasta`, o una fecha con otro formato, responde **400** con un mensaje que dice
  cuál está mal.
- La agregación la hace el servicio (consulta agrupada), no el cliente: la respuesta trae **un elemento por
  grupo**, nunca la lista de registros.

**CR-01 — Solicitudes de permiso por estado (RF-REP-01, RF-REP-03)**
- **Dado** 5 solicitudes creadas en noviembre de 2026: 2 `Pendiente`, 2 `Aplicada` (aprobadas) y 1
  `Rechazada`.
- **Cuando** `admin` consulta `GET /api/reportes/solicitudes-permiso?desde=2026-11-01&hasta=2026-11-30`.
- **Entonces** responde 200 con un elemento por estado que tenga solicitudes, cada uno con `estado` y
  `cantidad` (`Pendiente` 2, `Aplicada` 2, `Rechazada` 1), y un `total` de 5. Son 3 filas para 5
  registros.

**CR-02 — Compras por proveedor (RF-REP-02, RF-REP-03)**
- **Pregunta que responde:** *¿A qué proveedores le estamos comprando más, y cuánto dinero en pesos le
  hemos comprometido a cada uno en el período?*
- **Dado** en el período 3 órdenes a `Distribuidora Caribe` (10 000, 20 000 y 30 000 DOP), 1 a
  `Agro Cibao` (5 000 DOP) y 1 a `Agro Cibao` cancelada (99 000 DOP).
- **Cuando** `admin` consulta `GET /api/reportes/compras-por-proveedor` con ese rango.
- **Entonces** responde 200 con un elemento por proveedor, ordenados de mayor a menor `totalDop`, cada
  uno con `proveedor`, `cantidadOrdenes`, `totalDop` y `promedioDop`: `Distribuidora Caribe` 3 órdenes,
  60 000 total, 20 000 promedio; `Agro Cibao` 1 orden, 5 000 total, 5 000 promedio. Las órdenes
  `Cancelada` no cuentan.

**CR-03 — Un Estándar solo ve lo suyo en los reportes (RF-REP-04)**
- **Dado** los datos de CR-01 y CR-02, donde `luis` creó 2 de las solicitudes y 1 de las órdenes de
  `Distribuidora Caribe` (10 000 DOP).
- **Cuando** `luis` consulta los dos reportes con el mismo rango.
- **Entonces** el de solicitudes cuenta solo sus 2 solicitudes y el de compras devuelve solo
  `Distribuidora Caribe` con 1 orden y 10 000 DOP. No aparece ningún dato de otro usuario. El
  Administrador sigue viendo todo (CR-01 y CR-02).

**CR-04 — Dos rangos distintos dan resultados distintos (RF-REP-05)**
- **Dado** 2 solicitudes y 2 órdenes creadas el 2026-10-15, y las de CR-01 y CR-02 creadas en noviembre.
- **Cuando** `admin` consulta cada reporte con `desde=2026-10-01&hasta=2026-10-31` y con
  `desde=2026-11-01&hasta=2026-11-30`.
- **Entonces** octubre cuenta solo los registros de octubre y noviembre solo los de noviembre; los dos
  resultados son distintos sobre los mismos datos.

**CR-05 — El último día del rango cuenta (RF-REP-05)**
- **Dado** una solicitud creada el 2026-11-30 a las 23:30 UTC.
- **Cuando** se consulta con `hasta=2026-11-30`.
- **Entonces** la solicitud se cuenta. Con `hasta=2026-11-29` no se cuenta.

**CR-06 — Entradas inválidas en el filtro (RF-REP-05, RD-07)**
- **Cuando** se consulta con `desde=2026-12-01&hasta=2026-11-01`, o con `desde=30-11-2026`.
- **Entonces** responde **400** con un mensaje en español que dice qué fecha está mal, sin traza.
- **Y cuando** se consulta sin token, responde **401**.

**CR-07 — Fechas extremas sin error (RF-REP-05, RD-07)**
*Agregado tras la auditoría de la Asignación 3 (hallazgo H1).*
- **Cuando** se consulta cada reporte con `desde=0001-01-01&hasta=9999-12-31`.
- **Entonces** responde **200** con todos los datos (el último día representable incluido completo
  equivale a no tener límite). Ninguna fecha de la petición produce un 500.

**CR-08 — El mismo proveedor con otras mayúsculas es un solo grupo (RF-REP-02, RF-REP-03)**
*Agregado tras la auditoría de la Asignación 3 (hallazgo H2).*
- **Dado** una orden a `Agro Cibao` (5 000 DOP) y luego otra a `agro cibao` (7 000 DOP).
- **Cuando** `admin` consulta `GET /api/reportes/compras-por-proveedor`.
- **Entonces** aparece **una** fila `Agro Cibao` (el nombre de la primera orden) con 2 órdenes, 12 000
  total y 6 000 promedio.
