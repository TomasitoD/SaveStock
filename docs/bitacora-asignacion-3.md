# Bitácora — Asignación 3: auditoría de lo que entregó el agente

## Qué audité y cómo

En la Práctica 5 le delegué al agente tres piezas, cada una en su issue y con su instrucción:

| Pieza | Issue | PR | Criterios |
|---|---|---|---|
| Notificaciones | #70 | #80 | CN-01 a CN-08 |
| Cola de correos completa | #71 | #78 | CC-01 a CC-06 |
| Reportes | #72 | #79 | CR-01 a CR-06 |

Cuando las acepté (Práctica 5) solo comprobé mis criterios, y todos pasaban. Para esta auditoría hice
otra cosa:

1. **Levanté el proyecto desde un clon limpio** de `practica-5`, con `cp .env.example .env` y
   `docker compose up --build`.
2. **Provoqué con `curl`** los casos que mis criterios no cubrían: valores fuera de rango en las fechas,
   usuarios desactivados, quien crea la solicitud siendo también destinatario, el mismo proveedor
   escrito de dos formas, rango sin datos, ningún Administrador activo y correo a un destinatario
   inválido.
3. **Comparé el resultado** con los requisitos RF-NOT y RF-REP y con RD-02, RD-03, RD-06, RD-07, RD-08,
   RD-10 y RD-11.

Encontré cuatro hallazgos que se reproducen. Dos son de reportes (H1 y H2) y dos de notificaciones
(H3 y H4). Los cuatro están corregidos, cada uno en su propio commit y con su prueba de regresión.

Revisé además estos casos y **no** son defectos:

- Un rango sin datos devuelve `{"porEstado":[],"total":0}`.
- La consulta de la cola nunca devuelve el cuerpo del correo.
- La notificación de otro usuario responde 404.
- Con el correo desactivado no se encola nada.
- El 4.º intento de un correo `Fallido` no se ejecuta.
- No hay credenciales en el historial.
- El Core no referencia a Inventario (RD-03).
- Todas las fechas salen de `IReloj` (RD-11).

---

## Hallazgo H1 — Una fecha extrema en el filtro de reportes responde 500

**Gravedad: media.** Requisito incumplido: RF-REP-05, RD-07 y RD-08. Issue #83, PR #88.

| Campo | Detalle |
|---|---|
| **Qué se pidió** | Criterio CR-06: "una fecha con otro formato o `desde` posterior a `hasta` responde **400**". El filtro lo implementa `RangoFechas`, que escribí yo y le di al agente con la instrucción "Copia **sin cambios** … `RangoFechas.cs` … Úsalo para validar `desde`/`hasta`". |
| **Qué entregó el agente** | Copió el archivo tal cual (commit `40fbd28`) y escribió `RangoFechasTests` con formato inválido, rango invertido, vacío y mismo día, pero **sin valores extremos**.<br>**Ejecuté** `curl "$API/api/reportes/solicitudes-permiso?hasta=9999-12-31" -H "Authorization: Bearer $ADMIN"`.<br>**Obtuve** `500 {"mensaje":"Ocurrió un error inesperado. Intenta de nuevo."}`. Al día 9999-12-31 se le suma un día para volverlo exclusivo, y eso se sale del rango de `DateTime` (`ArgumentOutOfRangeException`). |
| **Por qué pasó** | **Criterio ausente.** CR-06 solo nombraba el formato y el rango invertido; ningún criterio decía "ninguna fecha produce un 500". El agente probó exactamente lo que el criterio nombraba. Yo tampoco lo vi al escribir `RangoFechas`, así que el defecto viene de mi código y lo dejó pasar la revisión de los dos. |
| **Corrección** | **La hice yo**, en el commit `8bf7874`. Primero escribí las pruebas y comprobé que fallaban: `ArgumentOutOfRangeException` en la unitaria y `Expected: OK  Actual: InternalServerError` en las dos HTTP. Después corregí la causa en `RangoFechas`: el último día representable, incluido completo, equivale a "sin límite superior". Como la corrección está en el tipo compartido, sirve para los dos reportes y para el historial de auditoría de la Asignación 4, que usa el mismo filtro. |
| **Qué cambias** | En `AGENTS.md`, la regla "Ninguna entrada produce un 500: prueba los extremos (vacío, formato inválido, fuera de rango, `0001-01-01`, `9999-12-31`…)". En los criterios, **CR-07** (fechas extremas → 200). |

## Hallazgo H2 — El reporte de compras separa un proveedor escrito con otras mayúsculas

**Gravedad: media.** Requisito incumplido: RF-REP-02 y RF-REP-03. Issue #84, PR #91.

| Campo | Detalle |
|---|---|
| **Qué se pidió** | Criterio CR-02: "un elemento por proveedor … ¿A qué proveedores le estamos comprando más?". Instrucción: "`ComprasPorProveedorAsync` → lista de `ComprasPorProveedor(...)` … La agrupación se hace en la consulta". |
| **Qué entregó el agente** | Agrupó con `GroupBy(o => o.Proveedor)`, distinguiendo mayúsculas (commit `99a818c`).<br>**Ejecuté** crear una orden a `Agro Cibao` (5 000 DOP), otra a `agro cibao` (7 000 DOP), y consultar `GET /api/reportes/compras-por-proveedor`.<br>**Obtuve** dos filas para el mismo proveedor: `{"proveedor":"agro cibao","cantidadOrdenes":1,"totalDop":7000.0,...}` y `{"proveedor":"Agro Cibao","cantidadOrdenes":1,"totalDop":5000.0,...}`. El reporte responde mal su pregunta: Agro Cibao suma 12 000 y debería ir primero. |
| **Por qué pasó** | **Criterio ambiguo e instrucción incompleta.** En los datos de CR-02 todas las órdenes del mismo proveedor estaban escritas igual, y yo no dije qué cuenta como "el mismo proveedor". El agente agrupó por el texto exacto, que es lo literal. |
| **Corrección** | **La hizo el agente**, en el commit `dae4611`, con esta instrucción: "Primero la prueba … Ejecútala **antes** de corregir y guarda la salida: tiene que fallar. Corrige la causa: agrupa por el nombre normalizado en la consulta (`GroupBy(o => o.Proveedor.ToLower())` …), sin traer las órdenes a memoria. El nombre que se muestra es el de la orden más antigua del grupo … Revisa si el mismo problema está en otro lugar del reporte (orden, desempate) y corrígelo ahí también."<br>Lo verifiqué así:<br>• La prueba falló antes: `Assert.Single() Failure: The collection contained 2 items`.<br>• La consulta sigue siendo un solo `GROUP BY lower("Proveedor")` en SQL.<br>• El agente encontró el mismo defecto en el desempate del orden y también lo corrigió.<br>Limitación declarada: el `lower()` de SQLite solo pasa a minúscula letras sin tilde (`ÁNGEL` y `ángel` seguirían separados). Queda anotada en el PR como mejora posible. |
| **Qué cambias** | En `AGENTS.md`, la regla "Los textos libres que se agrupan o se comparan no distinguen mayúsculas; prueba siempre con dos escrituras del mismo valor". En los criterios, **CR-08**. |

## Hallazgo H3 — Un usuario desactivado recibe notificaciones y correos

**Gravedad: media.** Requisito incumplido: RF-NOT-02, RF-NOT-03 y RF-NOT-06. Issue #85, PR #90.

| Campo | Detalle |
|---|---|
| **Qué se pidió** | Instrucción de la Práctica 5: "`NotificarAdministradoresAsync`: a cada usuario con rol Administrador **y** `Activo`" y "`NotificarAsync(int usuarioId, ...)`: crea la notificación y … encola un correo". Criterio CN-01: "`pedro` (desactivado) … 0 notificaciones". |
| **Qué entregó el agente** | Filtró por `Activo` solo en la consulta de los Administradores; `NotificarAsync` no lo revisa (commit `15a05e2`).<br>**Ejecuté** luis crea una solicitud, el Administrador desactiva a luis (`POST /api/admin/usuarios/{id}/desactivar`) y después rechaza la solicitud.<br>**Obtuve**, con `sqlite3 ... "select count(*) from Notificaciones ...; select count(*) from CorreosEnCola ..."` → `1\|1`: una notificación y un correo para un usuario desactivado. Pasa lo mismo al recibir una orden cuyo creador fue desactivado. |
| **Por qué pasó** | **Instrucción incompleta.** Yo mismo escribí la regla "solo activos" únicamente para los Administradores, y el criterio CN-01 solo la comprobaba ahí. El agente hizo lo pedido al pie de la letra y no generalizó. La regla quedó en una consulta y no en el camino por el que pasan todos los avisos. |
| **Corrección** | **La hizo el agente**, en el commit `c3605d9`, con esta instrucción: "Primero la prueba … tiene que fallar. Corrige **la causa, no el síntoma**: la regla 'un usuario desactivado no recibe notificaciones ni correos' tiene que vivir en un solo lugar de `ServicioNotificaciones`, de modo que la cumplan todos los caminos … No la pongas en `ServicioGestionPermisos` ni en `ServicioOrdenesCompra`. Agrega también una segunda prueba que cubra el otro camino … recibir una orden de compra cuyo creador está desactivado".<br>Lo verifiqué así:<br>• Las dos pruebas fallaron antes (`Assert.Empty() Failure: Collection was not empty`).<br>• La regla quedó en `NotificarAUsuarioAsync`, por donde pasan todos los avisos.<br>• Se quitó el filtro duplicado de la consulta de Administradores. |
| **Qué cambias** | En `AGENTS.md`, la regla "Una regla general vive en un solo lugar por el que pasan todos los caminos". En los criterios, **CN-09** (desactivado no recibe nada en ningún evento). |

## Hallazgo H4 — Un Administrador que crea una solicitud se notifica a sí mismo

**Gravedad: baja.** Requisito incumplido: RF-NOT-01. Issue #86, PR #89.

| Campo | Detalle |
|---|---|
| **Qué se pidió** | Instrucción: "`ServicioGestionPermisos.CrearSolicitudAsync` → `NotificarAdministradoresAsync`". Criterio CN-01, donde la solicitud la crea `luis`, un Estándar. |
| **Qué entregó el agente** | Notifica a todos los Administradores activos, incluido el que creó la solicitud (commit `0b60988`). El agente lo advirtió en su informe ("si un Administrador crea una solicitud … también se notifica a sí mismo. Los criterios no cubren el caso"), pero no lo resolvió.<br>**Ejecuté** `admin@example.com` crea una solicitud de `RecibirOrdenesDeCompra`.<br>**Obtuve** que sus notificaciones pasaron de 3 a 4: se avisa a sí mismo de algo que no puede resolver (`No puedes resolver tu propia solicitud.`). |
| **Por qué pasó** | **Criterio ausente y revisión insuficiente.** CN-01 solo probaba con un Estándar como solicitante. El agente me avisó del caso y yo lo acepté sin decidirlo. |
| **Corrección** | **La hizo el agente**, en el commit `765bf80`, con esta instrucción: "Primero la prueba: con dos Administradores activos, uno crea una solicitud → el otro tiene la notificación y el que la creó no tiene ninguna (ni notificación ni correo encolado para él). Ejecútala **antes** de corregir … Corrige: `NotificarAdministradoresAsync` recibe el id del usuario que no debe recibir el aviso … y lo excluye en la misma consulta".<br>Lo verifiqué así:<br>• La prueba falló antes (`Assert.Empty() Failure`).<br>• Integré yo la corrección con H3, porque tocaban la misma consulta: quedaron las dos reglas. |
| **Qué cambias** | En `AGENTS.md`, la regla "Quien provoca un evento no se notifica a sí mismo". En los criterios, **CN-10**. Y en mi forma de revisar: **cuando el agente me avisa de un caso que los criterios no cubren, lo decido antes de aceptar el PR**, no lo dejo pasar. |

---

## Qué cambio para la próxima vez

1. **Los criterios no bastan si solo cubren el camino feliz.** Mis criterios de la Práctica 5 pasaron
   todos y aun así había cuatro defectos. Ahora `AGENTS.md` obliga a probar los casos límite de cada
   criterio, aunque el criterio no los nombre.
2. **Las reglas generales se piden como reglas, no como un caso.** "Solo activos" lo escribí para los
   Administradores; tenía que ser "nadie desactivado recibe nada".
3. **Lo que el agente reporta como duda se decide antes de mergear** (H4).
4. **Una corrección delegada se acepta con evidencia.** Cada instrucción de corrección exigía la prueba
   fallando antes del arreglo. Yo volví a ejecutar cada prueba sobre el commit anterior a su corrección
   (falla) y sobre el actual (pasa).

## Cómo comprobarlo

```bash
git checkout asignacion-3
dotnet test     # toda la suite
dotnet test --filter "FullyQualifiedName~UltimoDiaPosible|FullyQualifiedName~MismoProveedorConOtrasMayusculas|FullyQualifiedName~Desactivado_NoRecibe|FullyQualifiedName~NoLoNotificaASiMismo"
```

Resultado que obtuve al hacerlo (cada prueba de regresión, sobre el padre de su commit y sobre `main`):

| Hallazgo | Sobre el commit anterior a la corrección | Sobre la versión corregida |
|---|---|---|
| H1 (`8bf7874`) | `Failed! - Failed: 3, Passed: 0` | `Passed! - Failed: 0, Passed: 3` |
| H2 (`dae4611`) | `Failed! - Failed: 1, Passed: 0` | `Passed! - Failed: 0, Passed: 1` |
| H3 (`c3605d9`) | `Failed! - Failed: 2, Passed: 0` | `Passed! - Failed: 0, Passed: 2` |
| H4 (`765bf80`) | `Failed! - Failed: 1, Passed: 0` | `Passed! - Failed: 0, Passed: 1` |

Para ver que cada prueba detecta su defecto: ve al padre del commit de la corrección
(`git checkout 8bf7874~1`, `dae4611~1`, `c3605d9~1` o `765bf80~1`), copia ahí el archivo de prueba de
ese commit (`git show <commit>:<ruta>`) y ejecútalo: falla. En `asignacion-3`, pasa.
