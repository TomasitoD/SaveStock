# Gestión de permisos

Un usuario Estándar puede pedir un permiso que su rol no le da. Un Administrador aprueba o rechaza
la solicitud, y al aprobarla el sistema aplica el permiso sin ningún paso manual.

## Permisos que se pueden pedir

El catálogo está en `src/SaveStock.Core/GestionPermisos/PermisoSolicitable.cs`, y qué operación habilita
cada uno, en `Permisos.OperacionesPorPermiso`.

| Permiso | Operación que habilita | Sin el permiso |
|---|---|---|
| **`VerListadoUsuarios`** | `ListarUsuarios` (`GET /api/admin/usuarios`) | Solo el Administrador, por rol. |
| **`RecibirOrdenesDeCompra`** | `RecibirOrdenDeCompra` (`POST /api/ordenes/{id}/recibir`) | Solo el Administrador. |

### Cómo usa el inventario `RecibirOrdenesDeCompra`

El inventario es un módulo aparte que usa el Core (RD-03): no tiene su propio sistema de permisos, sino
que le pregunta a Gestión de permisos. `ServicioOrdenesCompra.RecibirAsync` sigue estos pasos:

1. El filtro web solo exige sesión (`RecibirOrdenDeCompra` es de nivel `Autenticado`).
2. Si quien recibe es **Administrador**, puede recibir cualquier orden: no necesita el permiso.
3. Si es **Estándar**, el servicio consulta `ServicioGestionPermisos.ListarPermisosOtorgadosAsync`. Si
   `RecibirOrdenesDeCompra` no está otorgado (la solicitud no existe, está `Pendiente` o fue
   `Rechazada`), responde `403` con `Necesitas el permiso RecibirOrdenesDeCompra aprobado para recibir órdenes.`
   y no lee la orden.
4. Con el permiso, un Estándar **solo recibe sus propias órdenes**: la orden de otro usuario responde
   `404` (`No existe una orden de compra con ese id.`), igual que al consultarla, enviarla o cancelarla,
   así no se revela que existe.
5. La máquina de estados de la orden decide si el cambio a `Recibida` es válido (solo desde `Enviada`).

El permiso es de quien lo pidió: que otro usuario lo tenga no le sirve a nadie más. En cuanto el
Administrador aprueba la solicitud (pasa a `Aplicada`), la siguiente petición de recibir ya se permite.

## Estados

| Estado | Qué significa |
|---|---|
| **Pendiente** | Estado inicial. Espera que un Administrador la resuelva (RF-GP-01). |
| **Aprobada** | Un Administrador la aprobó. Queda registrado quién y cuándo (RF-GP-03). |
| **Aplicada** | El sistema otorgó el permiso al solicitante (RF-GP-05). Estado terminal. |
| **Rechazada** | Un Administrador la rechazó con un motivo escrito (RF-GP-04). Estado terminal. |

## Transiciones permitidas (RF-GP-06, RD-04)

| Desde | Hacia | Quién la ejecuta | Condición | Qué deja registrado |
|---|---|---|---|---|
| Pendiente | Aprobada | Administrador | La solicitud está en Pendiente. | `AprobadorId` y `FechaResolucion` |
| Aprobada | Aplicada | El sistema | Automática, inmediatamente después de aprobar. | `FechaAplicacion` y una fila en `PermisosOtorgados` |
| Pendiente | Rechazada | Administrador | Exige un motivo escrito. | `AprobadorId`, `FechaResolucion` y `MotivoRechazo` |
| Cualquier otra combinación | — | — | Prohibida. El sistema la rechaza y el estado no cambia. | Nada |

Además, nadie resuelve su propia solicitud (RF-GP-07): un Administrador que intenta aprobar o
rechazar una solicitud creada por él mismo recibe `403` y la solicitud no cambia.

Aprobar hace las dos primeras transiciones juntas y las guarda con un solo `SaveChanges` (una
transacción): la respuesta de aprobar ya trae el estado `Aplicada`.

## Dónde está en el código

| Qué | Dónde |
|---|---|
| Estados, en un solo lugar | `src/SaveStock.Core/GestionPermisos/EstadoSolicitudPermiso.cs` |
| **Tabla de transiciones y único código que cambia el estado (RD-04)** | **`src/SaveStock.Core/GestionPermisos/MaquinaEstadosSolicitudPermiso.cs`** |
| Entidades `SolicitudPermiso` y `PermisoOtorgado` | `src/SaveStock.Core/GestionPermisos/` |
| Crear, listar, aprobar y rechazar, y la regla RF-GP-07 | `src/SaveStock.Core/GestionPermisos/ServicioGestionPermisos.cs` |
| Qué operación habilita cada permiso | `Permisos.OperacionesPorPermiso` en `src/SaveStock.Core/ControlAcceso/Autorizacion/Permisos.cs` |
| Uso de `RecibirOrdenesDeCompra` al recibir una orden | `RecibirAsync` en `src/SaveStock.Inventario/OrdenesDeCompra/ServicioOrdenesCompra.cs` |
| La decisión de autorización (rol o permiso otorgado) | `src/SaveStock.Core/ControlAcceso/Autorizacion/Autorizador.cs` |
| Endpoints | `src/SaveStock.Web/Endpoints/GestionPermisosEndpoints.cs` |

Esta máquina es independiente de la de la orden de compra (`docs/maquina-de-estados.md`): no
comparte estados, tabla ni código con ella.

## Endpoints

| Método y ruta | Quién | Respuesta |
|---|---|---|
| `POST /api/permisos/solicitudes` `{"permiso":"VerListadoUsuarios"}` o `{"permiso":"RecibirOrdenesDeCompra"}` | Cualquier usuario con sesión | `201` con la solicitud en `Pendiente` |
| `GET /api/permisos/solicitudes/mias` | Cualquier usuario con sesión | `200` con solo sus propias solicitudes |
| `GET /api/permisos/solicitudes/pendientes` | Administrador | `200` con las pendientes de todos |
| `GET /api/permisos/solicitudes` | Administrador | `200` con todas, en cualquier estado, de la más reciente a la más antigua (RF-GP-08) |
| `GET /api/permisos/catalogo` | Cualquier usuario con sesión | `200` con los permisos que se pueden solicitar (RF-GP-09) |
| `POST /api/permisos/solicitudes/{id}/aprobar` | Administrador | `200` con la solicitud en `Aplicada` |
| `POST /api/permisos/solicitudes/{id}/rechazar` `{"motivo":"..."}` | Administrador | `200` con la solicitud en `Rechazada` |

| Error | Código | Mensaje |
|---|---|---|
| Permiso que no está en el catálogo | `400` | `El permiso solicitado no existe. Permisos válidos: VerListadoUsuarios, RecibirOrdenesDeCompra.` |
| JSON mal formado | `400` | `La solicitud no es válida.` |
| Rechazo sin motivo | `400` | `El rechazo necesita un motivo escrito.` |
| Resolver la propia solicitud | `403` | `No puedes resolver tu propia solicitud.` |
| Id que no existe | `404` | `No existe una solicitud de permiso con ese id.` |
| Transición fuera de la tabla | `409` | `La solicitud está en estado <Estado> y no se puede aprobar.` (o `rechazar`) |
| Ya hay una solicitud pendiente del mismo permiso | `409` | `Ya tienes una solicitud pendiente para ese permiso.` |
| El permiso ya está otorgado | `409` | `Ya tienes ese permiso.` |
