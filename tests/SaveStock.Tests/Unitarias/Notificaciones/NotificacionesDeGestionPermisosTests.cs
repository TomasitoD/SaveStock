using SaveStock.Core.Auditoria;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.ControlAcceso.Administracion;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.ControlAcceso.Sesiones;
using SaveStock.Core.Correo;
using SaveStock.Core.Datos;
using SaveStock.Core.GestionPermisos;
using SaveStock.Core.Notificaciones;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Notificaciones;

/// <summary>
/// Los avisos que genera la gestión de permisos (CN-01, CN-02, CN-03, CN-07, CN-08), con los
/// usuarios de partida de docs/criterios-notificaciones-reportes.md. Sin levantar la web (RD-12).
/// </summary>
public sealed class NotificacionesDeGestionPermisosTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly RelojFalso _reloj = new();
    private readonly List<CoreDbContext> _contextos = [];

    private Usuario _admin = null!;
    private Usuario _ana = null!;
    private Usuario _pedro = null!;
    private Usuario _luis = null!;
    private Usuario _marta = null!;

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _bd.Dispose();
    }

    /// <summary>Los usuarios de partida: dos Administradores activos, uno desactivado y dos Estándar.</summary>
    private async Task CrearUsuariosDePartidaAsync()
    {
        _admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        _ana = await _bd.CrearUsuarioAsync("ana@example.com", rol: Rol.Administrador);
        _pedro = await _bd.CrearUsuarioAsync("pedro@example.com", rol: Rol.Administrador, activo: false);
        _luis = await _bd.CrearUsuarioAsync("luis@example.com");
        _marta = await _bd.CrearUsuarioAsync("marta@example.com");
    }

    private CoreDbContext NuevoContexto()
    {
        var contexto = _bd.CrearContexto();
        _contextos.Add(contexto);
        return contexto;
    }

    /// <summary>Gestión de permisos real con un contexto nuevo, como si fuera otra petición.</summary>
    private ServicioGestionPermisos GestionPermisos()
    {
        var contexto = NuevoContexto();
        return new ServicioGestionPermisos(contexto, _reloj, NotificacionesDePrueba.Crear(contexto, _reloj), new ServicioAuditoria(contexto, _reloj));
    }

    /// <summary>La administración de usuarios real con un contexto nuevo, como si fuera otra petición.</summary>
    private ServicioAdministracionUsuarios Administracion()
    {
        var contexto = NuevoContexto();
        return new ServicioAdministracionUsuarios(contexto, new GestorSesiones(contexto, _reloj), new ServicioAuditoria(contexto, _reloj));
    }

    private ServicioNotificaciones Notificaciones() => NotificacionesDePrueba.Crear(NuevoContexto(), _reloj);

    private async Task<List<Notificacion>> NotificacionesDeAsync(Usuario usuario)
    {
        using var db = _bd.CrearContexto();
        return await db.Notificaciones.AsNoTracking().Where(n => n.UsuarioId == usuario.Id).ToListAsync();
    }

    private async Task<int> TotalNotificacionesAsync()
    {
        using var db = _bd.CrearContexto();
        return await db.Notificaciones.CountAsync();
    }

    private async Task<List<CorreoEnCola>> CorreosParaAsync(string destinatario)
    {
        using var db = _bd.CrearContexto();
        return await db.CorreosEnCola.AsNoTracking().Where(c => c.Destinatario == destinatario).ToListAsync();
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-01")]
    public async Task CrearSolicitud_NotificaSoloALosAdministradoresActivos()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();

        // Actuar
        var creada = await GestionPermisos().CrearSolicitudAsync(_luis, "VerListadoUsuarios");

        // Verificar
        Assert.True(creada.Exito);
        foreach (var administrador in new[] { _admin, _ana })
        {
            var notificacion = Assert.Single(await NotificacionesDeAsync(administrador));
            Assert.Equal("Nueva solicitud de permiso", notificacion.Titulo);
            Assert.Contains("luis@example.com", notificacion.Mensaje);
            Assert.Contains("VerListadoUsuarios", notificacion.Mensaje);
            Assert.False(notificacion.Leida);
        }

        Assert.Empty(await NotificacionesDeAsync(_pedro));
        Assert.Empty(await NotificacionesDeAsync(_luis));
        Assert.Empty(await NotificacionesDeAsync(_marta));
    }

    // Hallazgo H4
    [Fact]
    [Trait("Requisito", "RF-NOT-01")]
    public async Task CrearSolicitud_DeUnAdministrador_NoLoNotificaASiMismo()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();

        // Actuar: Admin pide un permiso que todavía no tiene.
        var creada = await GestionPermisos().CrearSolicitudAsync(_admin, "RecibirOrdenesDeCompra");

        // Verificar: Ana, el otro Administrador activo, recibe el aviso; Admin no recibe nada.
        Assert.True(creada.Exito);
        var notificacion = Assert.Single(await NotificacionesDeAsync(_ana));
        Assert.Equal("Nueva solicitud de permiso", notificacion.Titulo);
        Assert.Contains("admin@example.com", notificacion.Mensaje);
        Assert.Single(await CorreosParaAsync("ana@example.com"));
        Assert.Empty(await NotificacionesDeAsync(_admin));
        Assert.Empty(await CorreosParaAsync("admin@example.com"));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-01")]
    public async Task CrearSolicitud_Rechazada_NoNotificaANadie()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();

        // Actuar: un permiso que no está en el catálogo.
        var creada = await GestionPermisos().CrearSolicitudAsync(_luis, "PermisoInventado");

        // Verificar
        Assert.False(creada.Exito);
        Assert.Equal(0, await TotalNotificacionesAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-02")]
    public async Task Aprobar_NotificaSoloAlSolicitanteConElPermiso()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();
        var creada = await GestionPermisos().CrearSolicitudAsync(_luis, "VerListadoUsuarios");
        var antes = await TotalNotificacionesAsync();

        // Actuar
        var aprobada = await GestionPermisos().AprobarAsync(_admin, creada.Valor!.Id);

        // Verificar: una sola notificación nueva, la de Luis.
        Assert.True(aprobada.Exito);
        Assert.Equal(antes + 1, await TotalNotificacionesAsync());
        var notificacion = Assert.Single(await NotificacionesDeAsync(_luis));
        Assert.Equal("Solicitud de permiso aprobada", notificacion.Titulo);
        Assert.Contains("VerListadoUsuarios", notificacion.Mensaje);
        Assert.False(notificacion.Leida);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-02")]
    public async Task Rechazar_NotificaAlSolicitanteConElPermisoYElMotivoExacto()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();
        var creada = await GestionPermisos().CrearSolicitudAsync(_marta, "RecibirOrdenesDeCompra");

        // Actuar
        var rechazada = await GestionPermisos().RechazarAsync(_ana, creada.Valor!.Id, "Todavía no recibes mercancía");

        // Verificar
        Assert.True(rechazada.Exito);
        var notificacion = Assert.Single(await NotificacionesDeAsync(_marta));
        Assert.Equal("Solicitud de permiso rechazada", notificacion.Titulo);
        Assert.Contains("RecibirOrdenesDeCompra", notificacion.Mensaje);
        Assert.Contains("Todavía no recibes mercancía", notificacion.Mensaje);
        Assert.False(notificacion.Leida);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-02")]
    public async Task Rechazar_SinMotivo_NoNotificaAlSolicitante()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();
        var creada = await GestionPermisos().CrearSolicitudAsync(_marta, "RecibirOrdenesDeCompra");

        // Actuar
        var rechazada = await GestionPermisos().RechazarAsync(_ana, creada.Valor!.Id, "   ");

        // Verificar
        Assert.False(rechazada.Exito);
        Assert.Empty(await NotificacionesDeAsync(_marta));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-06")]
    public async Task CrearSolicitud_EncolaUnCorreoPendientePorCadaAdministradorActivo()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();

        // Actuar
        await GestionPermisos().CrearSolicitudAsync(_luis, "VerListadoUsuarios");

        // Verificar: el asunto es el título y el cuerpo contiene el mensaje; nada para Pedro.
        foreach (var administrador in new[] { _admin, _ana })
        {
            var notificacion = (await NotificacionesDeAsync(administrador)).Single();
            var correo = Assert.Single(await CorreosParaAsync(administrador.Correo));
            Assert.Equal(EstadoCorreo.Pendiente, correo.Estado);
            Assert.Equal(notificacion.Titulo, correo.Asunto);
            Assert.Contains(notificacion.Mensaje, correo.Cuerpo);
        }

        Assert.Empty(await CorreosParaAsync("pedro@example.com"));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task CrearSolicitud_AdministradorConCorreoDesactivado_SoloRecibeLaNotificacionInterna()
    {
        // Preparar
        await CrearUsuariosDePartidaAsync();
        await Notificaciones().CambiarPreferenciaAsync(_ana, recibirPorCorreo: false);

        // Actuar
        await GestionPermisos().CrearSolicitudAsync(_luis, "VerListadoUsuarios");

        // Verificar: Ana tiene la notificación y ningún correo; Admin, las dos cosas.
        Assert.Single(await NotificacionesDeAsync(_ana));
        Assert.Empty(await CorreosParaAsync("ana@example.com"));
        Assert.Single(await NotificacionesDeAsync(_admin));
        Assert.Single(await CorreosParaAsync("admin@example.com"));
    }

    // Hallazgo H3
    [Fact]
    [Trait("Requisito", "RF-NOT-02")]
    public async Task Rechazar_SolicitanteDesactivado_NoRecibeNotificacionNiCorreo()
    {
        // Preparar: Luis crea la solicitud y después el Administrador lo desactiva.
        await CrearUsuariosDePartidaAsync();
        var creada = await GestionPermisos().CrearSolicitudAsync(_luis, "VerListadoUsuarios");
        var desactivado = await Administracion().DesactivarAsync(_admin.Id, _luis.Id);

        // Actuar
        var rechazada = await GestionPermisos().RechazarAsync(_admin, creada.Valor!.Id, "Ya no trabaja aquí");

        // Verificar: la solicitud se rechaza, pero Luis no recibe nada por ningún canal.
        Assert.True(desactivado.Exito);
        Assert.True(rechazada.Exito);
        Assert.Empty(await NotificacionesDeAsync(_luis));
        Assert.Empty(await CorreosParaAsync("luis@example.com"));
    }
}
