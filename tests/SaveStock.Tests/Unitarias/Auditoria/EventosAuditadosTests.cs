using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Administracion;
using SaveStock.Core.ControlAcceso.Contrasenas;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.ControlAcceso.Sesiones;
using SaveStock.Core.Correo;
using SaveStock.Core.Documentos;
using SaveStock.Core.GestionPermisos;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Auditoria;

/// <summary>
/// Cada cambio auditado deja un registro con todos sus datos (RF-AUD-01 a RF-AUD-05). Los servicios se
/// arman como en una petición real (todo sobre el mismo contexto), sin levantar la web (RD-12).
/// </summary>
public sealed partial class EventosAuditadosTests : IDisposable
{
    private const string ContrasenaNueva = "nueva5678";

    private readonly BaseDatosEnMemoria _bd = new();
    private readonly RelojFalso _reloj = new();
    private readonly ConfiguracionSaveStock _configuracion = new()
    {
        UrlBase = "http://localhost:5080",
        RutaDocumentos = Path.Combine(Path.GetTempPath(), "savestock-documentos", Guid.NewGuid().ToString("N")),
    };

    public void Dispose()
    {
        _bd.Dispose();
        if (Directory.Exists(_configuracion.RutaDocumentos))
        {
            Directory.Delete(_configuracion.RutaDocumentos, recursive: true);
        }
    }

    private ServicioGestionPermisos GestionPermisos()
    {
        var db = _bd.CrearContexto();
        return new ServicioGestionPermisos(db, _reloj, NotificacionesDePrueba.Crear(db, _reloj), new ServicioAuditoria(db, _reloj));
    }

    private ServicioDocumentos Documentos()
    {
        var db = _bd.CrearContexto();
        return new ServicioDocumentos(db, _configuracion, _reloj, new ServicioAuditoria(db, _reloj));
    }

    private ServicioAdministracionUsuarios Administracion()
    {
        var db = _bd.CrearContexto();
        return new ServicioAdministracionUsuarios(db, new GestorSesiones(db, _reloj), new ServicioAuditoria(db, _reloj));
    }

    private ServicioContrasenas Contrasenas()
    {
        var db = _bd.CrearContexto();
        return new ServicioContrasenas(
            db, _reloj, new GestorSesiones(db, _reloj), new CorreoCola(db, _reloj), _configuracion, new ServicioAuditoria(db, _reloj));
    }

    /// <summary>Todo el historial tal como quedó guardado, leído desde un contexto nuevo.</summary>
    private async Task<List<RegistroAuditoria>> LeerRegistrosAsync()
    {
        using var db = _bd.CrearContexto();
        return await db.RegistrosAuditoria.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    private async Task<string> UltimoCodigoEnviadoAsync()
    {
        using var db = _bd.CrearContexto();
        var correo = await db.CorreosEnCola.AsNoTracking().OrderBy(c => c.Id).LastAsync();
        return PatronCodigo().Match(correo.Cuerpo).Groups[1].Value;
    }

    [GeneratedRegex(@"Código: ([A-Z2-9]{8})")]
    private static partial Regex PatronCodigo();

    /// <summary>Verifica todos los campos que exige RF-AUD-01.</summary>
    private void VerificarRegistro(
        RegistroAuditoria registro, Usuario actor, string accion, string entidad, int entidadId, string anterior, string nuevo)
    {
        Assert.True(registro.Id > 0);
        Assert.Equal(actor.Id, registro.UsuarioId);
        Assert.Equal(actor.Correo, registro.UsuarioCorreo);
        Assert.Equal(accion, registro.Accion);
        Assert.Equal(entidad, registro.Entidad);
        Assert.Equal(entidadId, registro.EntidadId);
        Assert.Equal(_reloj.AhoraUtc, registro.Fecha);
        Assert.Equal(DateTimeKind.Utc, registro.Fecha.Kind);
        Assert.Equal(anterior, registro.ValorAnterior);
        Assert.Equal(nuevo, registro.ValorNuevo);
    }

    // RF-AUD-02: resolución de solicitudes de permiso.

    [Fact]
    [Trait("Requisito", "RF-AUD-02")]
    public async Task AprobarSolicitud_RegistraQuienLaAproboYElCambioDeEstado()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var solicitud = await GestionPermisos().CrearSolicitudAsync(ana, "VerListadoUsuarios");
        _reloj.Avanzar(TimeSpan.FromHours(1));

        // Actuar
        var resultado = await GestionPermisos().AprobarAsync(admin, solicitud.Valor!.Id);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.AprobarSolicitudPermiso, EntidadAuditada.SolicitudPermiso, solicitud.Valor.Id,
            anterior: """{"Estado":"Pendiente"}""",
            nuevo: """{"Estado":"Aplicada"}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-02")]
    public async Task RechazarSolicitud_RegistraQuienLaRechazoElEstadoYElMotivo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var solicitud = await GestionPermisos().CrearSolicitudAsync(ana, "VerListadoUsuarios");
        _reloj.Avanzar(TimeSpan.FromHours(1));

        // Actuar
        var resultado = await GestionPermisos().RechazarAsync(admin, solicitud.Valor!.Id, "No lo necesitas para tu función.");

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.RechazarSolicitudPermiso, EntidadAuditada.SolicitudPermiso, solicitud.Valor.Id,
            anterior: """{"Estado":"Pendiente"}""",
            nuevo: """{"Estado":"Rechazada","MotivoRechazo":"No lo necesitas para tu función."}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-02")]
    public async Task ResolucionRechazada_NoDejaRegistro()
    {
        // Preparar: un rechazo sin motivo no se completa (RF-GP-04), así que no hay cambio que auditar.
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var solicitud = await GestionPermisos().CrearSolicitudAsync(ana, "VerListadoUsuarios");

        // Actuar
        var resultado = await GestionPermisos().RechazarAsync(admin, solicitud.Valor!.Id, motivo: null);

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Empty(await LeerRegistrosAsync());
    }

    // RF-AUD-03: subida y eliminación de documentos.

    [Fact]
    [Trait("Requisito", "RF-AUD-03")]
    public async Task SubirDocumento_RegistraQuienLoSubioYSusDatos()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        using var contenido = new MemoryStream(Encoding.UTF8.GetBytes("Factura 001"));

        // Actuar
        var resultado = await Documentos().SubirAsync(ana, "factura.txt", "text/plain", contenido.Length, contenido);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, ana, AccionAuditoria.SubirDocumento, EntidadAuditada.Documento, resultado.Valor!.Id,
            anterior: "{}",
            nuevo: """{"Nombre":"factura.txt","Tipo":"text/plain","TamanoBytes":11}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-03")]
    public async Task EliminarDocumento_RegistraQuienLoEliminoYElCambio()
    {
        // Preparar: lo sube Ana y lo elimina un Administrador.
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        using var contenido = new MemoryStream(Encoding.UTF8.GetBytes("Factura 001"));
        var subido = await Documentos().SubirAsync(ana, "factura.txt", "text/plain", contenido.Length, contenido);
        _reloj.Avanzar(TimeSpan.FromHours(1));

        // Actuar
        var resultado = await Documentos().EliminarAsync(admin, subido.Valor!.Id);

        // Verificar
        Assert.True(resultado.Exito);
        var registros = await LeerRegistrosAsync();
        Assert.Equal(2, registros.Count);
        VerificarRegistro(registros[1], admin, AccionAuditoria.EliminarDocumento, EntidadAuditada.Documento, subido.Valor.Id,
            anterior: """{"Eliminado":false}""",
            nuevo: """{"Eliminado":true}""");
    }

    // RF-AUD-04: cambio de rol, desactivación y reactivación.

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task CambiarRol_RegistraElRolAnteriorYElNuevo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Administracion().CambiarRolAsync(admin.Id, ana.Id, "Administrador");

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.CambiarRol, EntidadAuditada.Usuario, ana.Id,
            anterior: """{"Rol":"Estandar"}""",
            nuevo: """{"Rol":"Administrador"}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task DesactivarUsuario_RegistraActivoAnteriorYNuevo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Administracion().DesactivarAsync(admin.Id, ana.Id);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.DesactivarUsuario, EntidadAuditada.Usuario, ana.Id,
            anterior: """{"Activo":true}""",
            nuevo: """{"Activo":false}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task ReactivarUsuario_RegistraActivoAnteriorYNuevo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com", activo: false);

        // Actuar
        var resultado = await Administracion().ReactivarAsync(admin.Id, ana.Id);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.ReactivarUsuario, EntidadAuditada.Usuario, ana.Id,
            anterior: """{"Activo":false}""",
            nuevo: """{"Activo":true}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task CambioDeRolRechazado_NoDejaRegistro()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);

        // Actuar: nadie cambia su propio rol.
        var resultado = await Administracion().CambiarRolAsync(admin.Id, admin.Id, "Estandar");

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Empty(await LeerRegistrosAsync());
    }

    // Error detectado en la revisión: un cambio que no cambia nada (mismo rol, reactivar a un activo,
    // desactivar a un desactivado) dejaba un registro con el valor anterior igual al nuevo.

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task CambiarAlMismoRol_NoDejaRegistro()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Administracion().CambiarRolAsync(admin.Id, ana.Id, "Estandar");

        // Verificar: la operación sigue respondiendo bien, pero no hubo cambio que registrar.
        Assert.True(resultado.Exito);
        Assert.Empty(await LeerRegistrosAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task ReactivarAUnUsuarioActivo_NoDejaRegistro()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Administracion().ReactivarAsync(admin.Id, ana.Id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Empty(await LeerRegistrosAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task DesactivarDosVeces_DejaUnSoloRegistro()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await Administracion().DesactivarAsync(admin.Id, ana.Id);

        // Actuar
        var resultado = await Administracion().DesactivarAsync(admin.Id, ana.Id);

        // Verificar: solo queda el registro de la primera desactivación (true -> false).
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        Assert.Equal("""{"Activo":true}""", registro.ValorAnterior);
        Assert.Equal("""{"Activo":false}""", registro.ValorNuevo);
    }

    // RF-AUD-05: restablecimiento de contraseña.

    [Fact]
    [Trait("Requisito", "RF-AUD-05")]
    public async Task RestablecerConCodigoPropio_RegistraAlUsuarioComoQuienLoInicio()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await Contrasenas().IniciarRecuperacionAsync(new SolicitudRecuperacion(ana.Correo));
        var codigo = await UltimoCodigoEnviadoAsync();

        // Actuar
        var resultado = await Contrasenas().RestablecerAsync(new SolicitudRestablecimiento(ana.Correo, codigo, ContrasenaNueva));

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, ana, AccionAuditoria.RestablecerContrasena, EntidadAuditada.Usuario, ana.Id,
            anterior: "{}",
            nuevo: """{"IniciadoPor":"Usuario"}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-05")]
    public async Task ForzarRestablecimiento_RegistraAlAdministradorComoQuienActuo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Contrasenas().ForzarRestablecimientoAsync(admin.Id, ana.Id);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(await LeerRegistrosAsync());
        VerificarRegistro(registro, admin, AccionAuditoria.ForzarRestablecimientoContrasena, EntidadAuditada.Usuario, ana.Id,
            anterior: "{}",
            nuevo: """{"IniciadoPor":"Administrador"}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-05")]
    public async Task RestablecerConCodigoForzado_RegistraQueLoInicioUnAdministrador()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await Contrasenas().ForzarRestablecimientoAsync(admin.Id, ana.Id);
        var codigo = await UltimoCodigoEnviadoAsync();
        _reloj.Avanzar(TimeSpan.FromMinutes(5));

        // Actuar
        var resultado = await Contrasenas().RestablecerAsync(new SolicitudRestablecimiento(ana.Correo, codigo, ContrasenaNueva));

        // Verificar
        Assert.True(resultado.Exito);
        var registros = await LeerRegistrosAsync();
        Assert.Equal(2, registros.Count);
        VerificarRegistro(registros[1], ana, AccionAuditoria.RestablecerContrasena, EntidadAuditada.Usuario, ana.Id,
            anterior: "{}",
            nuevo: """{"IniciadoPor":"Administrador"}""");
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-05")]
    public async Task RegistrosDeContrasena_NoGuardanLaContrasenaNiSuHashNiElCodigo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await Contrasenas().ForzarRestablecimientoAsync(admin.Id, ana.Id);
        var codigoForzado = await UltimoCodigoEnviadoAsync();
        await Contrasenas().IniciarRecuperacionAsync(new SolicitudRecuperacion(ana.Correo));
        var codigoPropio = await UltimoCodigoEnviadoAsync();

        // Actuar
        await Contrasenas().RestablecerAsync(new SolicitudRestablecimiento(ana.Correo, codigoPropio, ContrasenaNueva));

        // Verificar
        using var db = _bd.CrearContexto();
        var hashFinal = (await db.Usuarios.AsNoTracking().SingleAsync(u => u.Id == ana.Id)).HashContrasena;
        var registros = await LeerRegistrosAsync();
        Assert.Equal(2, registros.Count);
        foreach (var registro in registros)
        {
            var texto = registro.ValorAnterior + registro.ValorNuevo;
            Assert.DoesNotContain(ContrasenaNueva, texto);
            Assert.DoesNotContain(codigoForzado, texto);
            Assert.DoesNotContain(codigoPropio, texto);
            Assert.DoesNotContain(hashFinal, texto);
            Assert.DoesNotContain("Contrasena", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Codigo", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Hash", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-05")]
    public async Task RestablecerConCodigoInvalido_NoDejaRegistro()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");

        // Actuar
        var resultado = await Contrasenas().RestablecerAsync(new SolicitudRestablecimiento(ana.Correo, "ZZZZZZZZ", ContrasenaNueva));

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Empty(await LeerRegistrosAsync());
    }
}
