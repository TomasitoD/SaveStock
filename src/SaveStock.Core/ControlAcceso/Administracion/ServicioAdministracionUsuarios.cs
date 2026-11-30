using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.ControlAcceso.Sesiones;
using SaveStock.Core.Datos;

namespace SaveStock.Core.ControlAcceso.Administracion;

/// <summary>
/// Operaciones del administrador sobre los usuarios (RF-CA-08, RF-CA-20, RF-CA-21).
/// Quién puede llamarlas no se decide aquí: lo declara Permisos y lo aplica la Web (RF-CA-05).
/// </summary>
public class ServicioAdministracionUsuarios
{
    public const string MensajeUsuarioNoExiste = "No existe un usuario con ese id.";
    public const string MensajeRolInvalido = "El rol no es válido. Usa \"Administrador\" o \"Estandar\".";
    public const string MensajePropioRol = "No puedes cambiar tu propio rol.";
    public const string MensajeRolCambiado = "El rol del usuario se actualizó.";
    public const string MensajePropiaDesactivacion = "No puedes desactivar tu propia cuenta.";
    public const string MensajeDesactivado = "El usuario fue desactivado y sus sesiones se cerraron.";
    public const string MensajeReactivado = "El usuario fue reactivado.";
    public const string MensajeAdministradorNoExiste = "No existe el usuario que hace el cambio.";

    private readonly CoreDbContext _db;
    private readonly GestorSesiones _gestorSesiones;
    private readonly ServicioAuditoria _auditoria; // Auditoría (#76)

    public ServicioAdministracionUsuarios(CoreDbContext db, GestorSesiones gestorSesiones, ServicioAuditoria auditoria)
    {
        _db = db;
        _gestorSesiones = gestorSesiones;
        _auditoria = auditoria;
    }

    /// <summary>Todos los usuarios con su rol y estado, ordenados por id (RF-CA-21).</summary>
    public async Task<IReadOnlyList<UsuarioResumen>> ListarAsync()
    {
        // La proyección a UsuarioResumen se hace en la consulta: el hash ni siquiera se lee de la base.
        return await _db.Usuarios
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UsuarioResumen(u.Id, u.Nombre, u.Correo, u.Rol, u.Activo, u.FechaActivacion != null))
            .ToListAsync();
    }

    /// <summary>
    /// Cambia el rol de otro usuario (RF-CA-08). Nadie cambia su propio rol: así el sistema
    /// siempre conserva al menos un Administrador (el que hace el cambio).
    /// </summary>
    /// <param name="idAdministrador">Quién hace el cambio (el usuario de la sesión).</param>
    /// <param name="idUsuario">A quién se le cambia el rol.</param>
    /// <param name="rolTexto">"Administrador" o "Estandar", tal como llega en el JSON.</param>
    public async Task<Resultado> CambiarRolAsync(int idAdministrador, int idUsuario, string? rolTexto)
    {
        var rolNuevo = LeerRol(rolTexto);
        if (rolNuevo is null)
        {
            return Resultado.Error(TipoError.Validacion, MensajeRolInvalido);
        }

        if (idUsuario == idAdministrador)
        {
            return Resultado.Error(TipoError.Validacion, MensajePropioRol);
        }

        var usuario = await _db.Usuarios.FindAsync(idUsuario);
        if (usuario is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeUsuarioNoExiste);
        }

        // Auditoría (#76): el registro necesita el correo de quien hace el cambio.
        var administrador = await _db.Usuarios.FindAsync(idAdministrador);
        if (administrador is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeAdministradorNoExiste);
        }

        var rolAnterior = usuario.Rol;
        usuario.Rol = rolNuevo.Value;

        // Auditoría (#76, RF-AUD-04): se guarda en el mismo SaveChanges que el cambio de rol.
        // Solo si el rol cambió: el historial registra cambios, no operaciones sin efecto.
        if (rolAnterior != usuario.Rol)
        {
            _auditoria.Registrar(
                administrador, AccionAuditoria.CambiarRol, EntidadAuditada.Usuario, usuario.Id,
                anterior: new { Rol = rolAnterior.ToString() },
                nuevo: new { Rol = usuario.Rol.ToString() });
        }

        await _db.SaveChangesAsync();
        return Resultado.Ok(MensajeRolCambiado);
    }

    /// <summary>
    /// Desactiva a otro usuario (RF-CA-20): ya no puede iniciar sesión y se revocan todas sus sesiones
    /// abiertas. Un administrador no puede desactivarse a sí mismo.
    /// </summary>
    public async Task<Resultado> DesactivarAsync(int idAdministrador, int idUsuario)
    {
        if (idUsuario == idAdministrador)
        {
            return Resultado.Error(TipoError.Validacion, MensajePropiaDesactivacion);
        }

        var usuario = await _db.Usuarios.FindAsync(idUsuario);
        if (usuario is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeUsuarioNoExiste);
        }

        // Auditoría (#76): el registro necesita el correo de quien hace el cambio.
        var administrador = await _db.Usuarios.FindAsync(idAdministrador);
        if (administrador is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeAdministradorNoExiste);
        }

        var activoAnterior = usuario.Activo;
        usuario.Activo = false;

        // Auditoría (#76, RF-AUD-04): se guarda en el mismo SaveChanges que la desactivación.
        // Solo si el estado cambió: el historial registra cambios, no operaciones sin efecto.
        if (activoAnterior != usuario.Activo)
        {
            _auditoria.Registrar(
                administrador, AccionAuditoria.DesactivarUsuario, EntidadAuditada.Usuario, usuario.Id,
                anterior: new { Activo = activoAnterior },
                nuevo: new { Activo = usuario.Activo });
        }

        await _db.SaveChangesAsync();

        // Con Activo=false GestorSesiones ya rechaza sus tokens; además las marcamos revocadas
        // para que no vuelvan a servir aunque el usuario se reactive.
        await _gestorSesiones.RevocarTodasAsync(usuario.Id);
        return Resultado.Ok(MensajeDesactivado);
    }

    /// <summary>Vuelve a activar a un usuario desactivado (RF-CA-20). Tiene que iniciar sesión de nuevo.</summary>
    /// <param name="idAdministrador">Quién hace el cambio (el usuario de la sesión), para la auditoría.</param>
    /// <param name="idUsuario">A quién se reactiva.</param>
    public async Task<Resultado> ReactivarAsync(int idAdministrador, int idUsuario)
    {
        var usuario = await _db.Usuarios.FindAsync(idUsuario);
        if (usuario is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeUsuarioNoExiste);
        }

        // Auditoría (#76): el registro necesita el correo de quien hace el cambio.
        var administrador = await _db.Usuarios.FindAsync(idAdministrador);
        if (administrador is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeAdministradorNoExiste);
        }

        var activoAnterior = usuario.Activo;
        usuario.Activo = true;

        // Auditoría (#76, RF-AUD-04): se guarda en el mismo SaveChanges que la reactivación.
        // Solo si el estado cambió: el historial registra cambios, no operaciones sin efecto.
        if (activoAnterior != usuario.Activo)
        {
            _auditoria.Registrar(
                administrador, AccionAuditoria.ReactivarUsuario, EntidadAuditada.Usuario, usuario.Id,
                anterior: new { Activo = activoAnterior },
                nuevo: new { Activo = usuario.Activo });
        }

        await _db.SaveChangesAsync();
        return Resultado.Ok(MensajeReactivado);
    }

    /// <summary>
    /// Convierte el texto en un <see cref="Rol"/>. Solo acepta los dos nombres (sin importar mayúsculas);
    /// un número como "1" o cualquier otro texto da null.
    /// </summary>
    private static Rol? LeerRol(string? rolTexto) => rolTexto?.Trim().ToLowerInvariant() switch
    {
        "administrador" => Rol.Administrador,
        "estandar" or "estándar" => Rol.Estandar,
        _ => null,
    };
}
