# Bitácora — Asignación 4: historial de auditoría

## Tarea delegada al agente

Construir la pieza 6 del Core, el historial de auditoría (RF-AUD-01 a RF-AUD-07), con sus pruebas y la
sección `## Auditoría` del README. Issue #76, PR #81.

## Qué le pedí

Le di los requisitos RF-AUD tal como vienen en la consigna y un diseño cerrado, con las decisiones que
tengo que defender en el proyecto final:

- **Dónde se escribe el registro:** "`ServicioAuditoria.Registrar(...)` **solo agrega** el registro al
  `CoreDbContext` (sin `SaveChanges`): el servicio que hace el cambio lo guarda en **su mismo
  `SaveChanges`**, así no puede quedar un cambio sin su registro ni un registro sin su cambio".
- **Cómo se representan los valores:** "JSON con solo los campos que cambian (p. ej. `{"Rol":"Estandar"}`
  → `{"Rol":"Administrador"}`) … **nunca null**: `{}` cuando el dato no existía antes o deja de existir".
- **RD-03:** "Solo se auditan entidades del Core. El Core no referencia a Inventario".
- **Contraseñas:** "**Nunca** se guarda la contraseña, su hash ni el código", con `{"IniciadoPor":"Usuario"}`
  o `{"IniciadoPor":"Administrador"}` según el origen del código.
- **Inmutabilidad:** setters `init` y **solo** `GET /api/admin/auditoria`, sin ninguna operación de edición
  ni de borrado.
- **Pruebas:** una por tipo de evento que verifique **todos** los campos, una del Estándar rechazado y una
  que recorra los endpoints y compruebe que bajo `/api/admin/auditoria` solo hay `GET`.

## Qué me devolvió

El PR #81: 9 commits atómicos con su RF, la suite pasó de 374 a 419 pruebas y la sección del README
con respuestas reales.

| Commit | Qué hace |
|---|---|
| `e97537b` | Entidad `RegistroAuditoria` con setters `init`, `ServicioAuditoria` (solo `Registrar` y `ListarAsync`) y filtros (RF-AUD-01, 06, 07) |
| `299f5a0` | Audita aprobar y rechazar solicitudes, con el estado anterior leído antes de la transición (RF-AUD-02) |
| `0087dca` | Audita subir y eliminar documentos (RF-AUD-03) |
| `d9cd5da` | Audita cambio de rol, desactivación y reactivación (RF-AUD-04) |
| `e1783d1` | Audita restablecer contraseña y forzar el restablecimiento, sin secretos (RF-AUD-05) |
| `d214d16` | Pruebas de todos los campos de cada evento |
| `5b98363` | `GET /api/admin/auditoria` solo para el Administrador (RF-AUD-06, 07) |
| `b056fdc` | Sección Auditoría del README |

Decisiones que tomó por su cuenta y que acepté porque las explicó:

- **Subir un documento usa dos `SaveChanges` dentro de una transacción explícita.** El id del documento
  lo da la base al guardarlo y el registro lo necesita. O quedan los dos, o ninguno.
- **`usuarioId` se valida en el endpoint después del filtro de permisos.** Así un Estándar con
  `?usuarioId=abc` recibe 403 y no 400.

## Dónde se equivocó, cómo lo detecté y cómo lo corregí

### Error 1: registra "cambios" que no cambian nada

**Cómo lo detecté.** Las pruebas del agente pasaban. Levanté la rama con una base vacía y provoqué cada
evento con `curl`. Después repetí operaciones que no tienen efecto: cambiar a un rol que ya tenía,
reactivar a una usuaria activa y desactivar dos veces. Las tres responden 200, como siempre, pero en la
base:

```
$ sqlite3 core.db "select Id, Accion, ValorAnterior, ValorNuevo from RegistrosAuditoria where Id > 10;"
11|CambiarRol|{"Rol":"Administrador"}|{"Rol":"Administrador"}
12|ReactivarUsuario|{"Activo":true}|{"Activo":true}
13|DesactivarUsuario|{"Activo":true}|{"Activo":false}
14|DesactivarUsuario|{"Activo":false}|{"Activo":false}
```

Los registros 11, 12 y 14 dicen que el Administrador "cambió" algo que quedó igual. Un historial que
responde "quién cambió qué" no puede afirmar un cambio que no ocurrió. Además, cualquiera puede llenarlo
de ruido con clics repetidos.

**Por qué pasó.** Mi instrucción decía "se audita todo cambio de rol" y el agente registró **toda
llamada** a la operación. Ni la consigna ni mi instrucción distinguían una llamada de un cambio, y las
pruebas del agente siempre partían de un valor distinto al nuevo.

**Cómo lo corregí.** Lo hice yo, en el commit `bd96030`:

1. Primero escribí tres pruebas: `CambiarAlMismoRol_NoDejaRegistro`,
   `ReactivarAUnUsuarioActivo_NoDejaRegistro` y `DesactivarDosVeces_DejaUnSoloRegistro`.
2. Comprobé que fallaban sobre el código del agente:

   ```
   Failed EventosAuditadosTests.DesactivarDosVeces_DejaUnSoloRegistro
      Assert.Single() Failure: The collection contained 2 items
   Failed EventosAuditadosTests.ReactivarAUnUsuarioActivo_NoDejaRegistro
      Assert.Empty() Failure: Collection was not empty
   Failed EventosAuditadosTests.CambiarAlMismoRol_NoDejaRegistro
      Assert.Empty() Failure: Collection was not empty
   Failed!  - Failed: 3, Passed: 3, Total: 6
   ```

3. Corregí `ServicioAdministracionUsuarios`: el registro se escribe solo si el valor anterior y el nuevo
   son distintos. La operación sigue respondiendo 200.
4. Revisé los demás eventos. Resolver dos veces una solicitud responde 409 y eliminar un documento ya
   eliminado responde 404, así que ahí no se puede repetir. Suite completa: 526 pruebas en verde.

### Error 2: los commits intermedios no se compilaron

El agente me lo dijo en su informe: "De los commits intermedios solo compilé por separado el 2 y el 5".
La rama final compila y pasa, pero un commit intermedio que no compila rompe `git bisect` y el historial
atómico. **Cómo lo manejé:** no arreglé los commits intermedios uno por uno; verifiqué que compilara y pasara el
resultado integrado con `main`. Al integrarlo compilé y agregué el commit `e2c88b5`,
que adapta las pruebas a los constructores nuevos de notificaciones y auditoría. **Qué cambio:** desde ahora
la instrucción exige `dotnet build` en **cada** commit antes de abrir el PR.

---

## Paralelo: un registro de auditoría y un commit de git

El historial de auditoría hace con los datos de la aplicación lo mismo que `git log` hace con el código.
Comparo un registro real con el commit real que corrigió el error 1.

**El registro** (`GET /api/admin/auditoria?entidad=Usuario`):

```json
{"id":5,"usuarioId":1,"usuarioCorreo":"admin@example.com","accion":"CambiarRol","entidad":"Usuario",
 "entidadId":3,"fecha":"2026-11-30T02:13:52.886509Z",
 "valorAnterior":"{\"Rol\":\"Estandar\"}","valorNuevo":"{\"Rol\":\"Administrador\"}"}
```

**El commit** (`git show --stat bd96030`):

```
commit bd960305e077ff19662796508674bcdefe8969ee
Author: TomasitoD
Date:   Sun Nov 29 22:15:04 2026 -0400
    fix: no registra en el historial los cambios de rol o de estado sin efecto (RF-AUD-01, RF-AUD-04)
 .../ServicioAdministracionUsuarios.cs | 39 +++++++++++-----
 .../EventosAuditadosTests.cs          | 54 ++++++++++++++++++++++
```

| Commit de git | Campo del registro de auditoría | Cómo se corresponden |
|---|---|---|
| **Autor** (`Author: TomasitoD`) | `usuarioId` + `usuarioCorreo` (`1`, `admin@example.com`) | Quién hizo el cambio. En git el autor lo escribe quien hace el commit y se puede poner cualquier nombre. En la auditoría sale de la **sesión validada** y no se puede inventar. |
| **Mensaje** (`fix: no registra…`) | `accion` (`CambiarRol`) + `entidad` (`Usuario`) | Qué se hizo. El mensaje es texto libre que explica **por qué**. La acción es un valor fijo de una lista cerrada que dice **qué** pasó, pero no por qué (salvo el `MotivoRechazo` de una solicitud). |
| **Fecha** (`Sun Nov 29 22:15:04 2026 -0400`) | `fecha` (`2026-11-30T02:13:52Z`) | Cuándo. Git guarda la hora local con su desfase (-0400). La auditoría guarda siempre UTC desde `IReloj` (RD-11), igual que el resto del sistema. |
| **Identificador** (`bd96030…`, SHA-1) | `id` (`5`) y, para el objeto afectado, `entidadId` (`3`) | El hash de git se calcula **del contenido**: si algo cambia, cambia el hash, y eso protege la integridad. El `id` del registro es solo un número consecutivo. Lo que dice **sobre qué** objeto fue el cambio es `entidad` + `entidadId`, que se parece más a la ruta del archivo en git. |
| **Diff** (líneas `-` y `+`) | `valorAnterior` / `valorNuevo` | Qué había antes y qué hay después. El diff muestra las líneas que cambiaron; el registro guarda solo los campos que cambiaron, como JSON. |

**Qué guarda git que la auditoría no:**
- El **padre** de cada commit. Cada uno apunta al anterior y forma una cadena, así que se puede
  reconstruir cualquier versión. Un registro no apunta al registro anterior de la misma entidad.
- El **por qué** del cambio, en el mensaje.
- La **foto completa** del proyecto en cada commit, no solo lo que cambió.
- La **integridad por hash**: alterar un commit viejo cambia todos los hashes siguientes y se nota.

**Qué guarda la auditoría que git no:**
- La **identidad verificada** de quien actuó, tomada de la sesión.
- El **tipo de entidad y su id** como datos estructurados, que se **filtran** por usuario, entidad y
  rango de fechas (RF-AUD-07). En git eso se aproxima con `git log --author` y `-- ruta`.
- **Cambios que ocurren en la aplicación y no en el código**, como un rol o un documento.
- La regla de que **nadie lo edita desde la aplicación** (RF-AUD-06). En git, en cambio, el historial
  local se puede reescribir (`rebase`, `--amend`); en este repositorio lo impide la protección de `main`
  (sin force-push).

## Cómo comprobarlo

```bash
git checkout asignacion-4
dotnet test                                              # toda la suite
dotnet test --filter "FullyQualifiedName~Auditoria"      # solo las pruebas de la auditoría
```

Cómo provocar cada evento y consultar con cada filtro: sección [Auditoría](../README.md#auditoría) del
README.
