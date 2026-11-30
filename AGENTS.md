# AGENTS.md — contexto para el agente de código

## Propósito

SaveStock es un inventario para negocios pequeños (proyecto de Programación III, ITLA). Tiene un **Core**
reutilizable (control de acceso, gestión de permisos, documentos, cola de correos, notificaciones y
reportes) y un **módulo de negocio** de inventario cuya entidad central es la orden de compra.

## Lenguaje y framework

- C# con **.NET 10** (`net10.0`). Solución: `SaveStock.slnx`.
- `src/SaveStock.Core`: el Core. Base SQLite `datos/savestock.db` con EF Core (`EnsureCreated`, sin migraciones).
- `src/SaveStock.Inventario`: módulo de negocio (órdenes de compra). Base propia `datos/inventario.db`.
- `src/SaveStock.Web`: ASP.NET Core Minimal API + Razor Pages. Documentación de la API en `/scalar`.
- `src/SaveStock.Enviador`: consola aparte que envía los correos de la cola por SMTP (MailKit).
- `tests/SaveStock.Tests`: xUnit (unitarias e integración).

## Cómo correrlo

```bash
cp .env.example .env
docker compose up --build              # web en http://localhost:5080
docker compose run --rm enviador       # procesa la cola de correos una vez y termina
```

Sin Docker: `dotnet run --project src/SaveStock.Web` y `dotnet run --project src/SaveStock.Enviador`.
Si cambias el modelo de datos, borra `datos/` antes de correr: `EnsureCreated` no altera una base existente.

## Cómo probarlo

```bash
dotnet build
dotnet test                            # toda la suite, desde un clon limpio
dotnet format --verify-no-changes      # lo mismo que revisa CI
```

Antes de dar un trabajo por terminado, los tres comandos pasan sin errores.

## Convenciones de código

- **Nombres del dominio en español**: `Notificacion`, `ServicioReportes`, `CorreoEnCola`. Código claro y
  explícito antes que ingenioso: el dueño del proyecto tiene que poder explicarlo.
- **Las reglas viven en los servicios** (`Servicio*` en Core o Inventario) y devuelven `Resultado<T>`
  con un `TipoError` (`Validacion` 400, `NoAutenticado` 401, `Prohibido` 403, `NoEncontrado` 404,
  `Conflicto` 409, `Bloqueado` 423, `ServicioExterno` 503). Los endpoints de `src/SaveStock.Web/Endpoints` solo leen la petición, llaman al
  servicio y traducen el resultado a HTTP (RD-02).
- **Acceso**: cada operación nueva se agrega a `Operacion.cs` y se declara su nivel en `Permisos.cs`
  (`Publico`, `Autenticado` o `Administrador`). El endpoint lleva `.RequiereOperacion(...)` (RD-06). Lo que
  depende del dueño del dato (por ejemplo "solo las propias") lo verifica el servicio.
- **Fechas**: siempre en UTC y siempre desde `IReloj.AhoraUtc`; nunca `DateTime.Now` ni `DateTime.UtcNow`
  directo (RD-11).
- **Mensajes de error** en español, cortos y sin trazas, rutas, consultas ni datos internos (RD-08).
- **Correos**: solo se encolan con `ICorreoCola.EncolarAsync`; ninguna operación habla con el servidor
  SMTP (RF-NOT-08).
- **Dependencias**: `SaveStock.Inventario` puede usar el Core; **el Core nunca referencia a Inventario**
  (RD-03).
- **Pruebas**: una prueba por comportamiento, con las fases `// Preparar`, `// Actuar` y `// Verificar`,
  independientes entre sí (cada una crea su base), sin levantar la aplicación completa cuando prueba un
  servicio (RD-12), con nombre que dice el comportamiento y `[Trait("Requisito", "RF-...")]`.
- **Commits**: Conventional Commits en español, atómicos, en imperativo y con el ID del requisito:
  `feat: notifica a los Administradores al crear una solicitud (RF-NOT-01)`.

## Reglas aprendidas de la auditoría (Asignación 3)

Cada regla viene de un defecto real que pasó la primera revisión (ver `docs/bitacora-asignacion-3.md`).

- **Una regla general vive en un solo lugar por el que pasan todos los caminos** (hallazgo H3). Si "un
  usuario desactivado no recibe nada" vale para un evento, vale para todos: se pone en el método común
  (`ServicioNotificaciones.NotificarAUsuarioAsync`), no en cada llamador ni en una sola consulta.
- **Quien provoca un evento no se notifica a sí mismo** (hallazgo H4), salvo que el criterio lo pida.
- **Ninguna entrada produce un 500** (hallazgo H1, RD-07). Para cada parámetro que llega de la petición,
  prueba los extremos: vacío, formato inválido, valores fuera de rango y los límites del tipo
  (`0001-01-01`, `9999-12-31`, `int.MaxValue`, textos muy largos).
- **Los textos libres que se agrupan o se comparan** (nombres de proveedor y similares) **no distinguen
  mayúsculas** (hallazgo H2). Prueba siempre con dos escrituras del mismo valor.
- **Para cada criterio, agrega las pruebas de sus casos límite** aunque el criterio no los nombre: un
  usuario desactivado, quien actúa es también destinatario, sin datos en el rango, el último día del
  rango, ningún Administrador activo.

## Reglas aprendidas del historial de auditoría (Asignación 4)

Ver `docs/bitacora-asignacion-4.md`.

- **Se audita lo que cambia, no lo que se llama.** Una operación sin efecto (mismo rol, reactivar a un
  activo) responde igual, pero no deja registro: el valor anterior y el nuevo de un registro nunca son
  iguales.
- **Cada commit compila por sí solo** (`dotnet build` en cada uno antes de abrir el PR), no solo el último.

## Restricciones

- **Nunca leas, muestres ni modifiques el archivo `.env`.** Tiene credenciales reales. Si necesitas un
  valor de ejemplo, usa `.env.example`.
- **Nunca escribas credenciales** (contraseñas SMTP, claves de API, tokens) en el código, en las pruebas,
  en la documentación ni en mensajes de commit. Se leen de variables de entorno (RD-10).
- **No toques** sin que se te pida explícitamente:
  - las máquinas de estados (`MaquinaEstadosSolicitudPermiso`, `MaquinaEstadosOrdenCompra`) y sus tablas
    en `docs/maquina-de-estados.md`;
  - el hash de contraseñas, la sesión y el bloqueo por intentos (`ControlAcceso/Seguridad`,
    `ControlAcceso/Sesiones`, `ServicioInicioSesion`);
  - `Dockerfile`, `docker-compose.yml`, `.github/` y `Directory.Build.props`;
  - las pruebas existentes: no se borran ni se debilitan para que algo pase. Si una prueba vieja falla,
    se reporta.
- **No rompas lo anterior**: registro con activación, sesión, rechazo por rol, recuperación de
  contraseña, gestión de permisos, órdenes de compra y documentos siguen funcionando.
- **No hagas `git push` a `main`, no muevas etiquetas (`practica-*`, `asignacion-*`, `v*`) ni reescribas
  el historial publicado.** Trabaja en la rama que se te indique.
- **Criterios de aceptación**: lo que se te delega se acepta contra los documentos de `docs/criterios-*.md`.
  Si un criterio es ambiguo o contradice el código, pregunta en lugar de suponer.
