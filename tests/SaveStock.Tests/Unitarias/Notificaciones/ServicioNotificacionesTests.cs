using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Correo;
using SaveStock.Core.Datos;
using SaveStock.Core.Notificaciones;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Notificaciones;

/// <summary>
/// Servicio de notificaciones sin levantar la web (RD-12): base SQLite en memoria y reloj falso.
/// xUnit crea una instancia por prueba, así que cada una tiene su propia base.
/// </summary>
public sealed class ServicioNotificacionesTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly RelojFalso _reloj = new();
    private readonly List<CoreDbContext> _contextos = [];

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _bd.Dispose();
    }

    /// <summary>Un servicio con un contexto nuevo, como si fuera otra petición.</summary>
    private ServicioNotificaciones Servicio()
    {
        var contexto = _bd.CrearContexto();
        _contextos.Add(contexto);
        return new ServicioNotificaciones(contexto, new CorreoCola(contexto, _reloj), _reloj);
    }

    private async Task<List<Notificacion>> NotificacionesDeAsync(Usuario usuario)
    {
        using var db = _bd.CrearContexto();
        return await db.Notificaciones.AsNoTracking().Where(n => n.UsuarioId == usuario.Id).ToListAsync();
    }

    private async Task<List<CorreoEnCola>> CorreosParaAsync(string destinatario)
    {
        using var db = _bd.CrearContexto();
        return await db.CorreosEnCola.AsNoTracking().Where(c => c.Destinatario == destinatario).ToListAsync();
    }

    private async Task DesactivarCorreoAsync(Usuario usuario)
    {
        await Servicio().CambiarPreferenciaAsync(usuario, recibirPorCorreo: false);
    }

    // RF-NOT-01: a cada Administrador activo.

    [Fact]
    [Trait("Requisito", "RF-NOT-01")]
    public async Task NotificarAdministradores_SoloLosActivos_RecibenUnaNotificacionSinLeer()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@example.com", rol: Rol.Administrador);
        var pedro = await _bd.CrearUsuarioAsync("pedro@example.com", rol: Rol.Administrador, activo: false);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        await Servicio().NotificarAdministradoresAsync("Aviso", "Mensaje para administradores");

        // Verificar
        foreach (var activo in new[] { admin, ana })
        {
            var notificacion = Assert.Single(await NotificacionesDeAsync(activo));
            Assert.Equal("Aviso", notificacion.Titulo);
            Assert.False(notificacion.Leida);
            Assert.Null(notificacion.FechaLectura);
            Assert.Equal(_reloj.AhoraUtc, notificacion.FechaCreacion);
        }

        Assert.Empty(await NotificacionesDeAsync(pedro));
        Assert.Empty(await NotificacionesDeAsync(luis));
    }

    // RF-NOT-06: los dos canales.

    [Fact]
    [Trait("Requisito", "RF-NOT-06")]
    public async Task Notificar_ConCorreoActivado_EncolaUnCorreoPendienteConElTituloYElMensaje()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        await Servicio().NotificarAsync(luis.Id, "Orden de compra recibida", "La orden número 7 llegó.");

        // Verificar: queda en la bandeja y en la cola, sin intentar enviarlo (RF-NOT-08).
        Assert.Single(await NotificacionesDeAsync(luis));
        var correo = Assert.Single(await CorreosParaAsync("luis@example.com"));
        Assert.Equal("Orden de compra recibida", correo.Asunto);
        Assert.Contains("La orden número 7 llegó.", correo.Cuerpo);
        Assert.Equal(EstadoCorreo.Pendiente, correo.Estado);
        Assert.Equal(0, correo.Intentos);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task Notificar_ConCorreoDesactivado_SoloQuedaEnLaBandeja()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await DesactivarCorreoAsync(luis);

        // Actuar
        await Servicio().NotificarAsync(luis.Id, "Aviso", "Solo en la bandeja.");

        // Verificar
        Assert.Single(await NotificacionesDeAsync(luis));
        Assert.Empty(await CorreosParaAsync("luis@example.com"));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task Notificar_UsuarioQueNoExiste_NoCreaNadaNiFalla()
    {
        // Preparar
        using var db = _bd.CrearContexto();

        // Actuar
        await Servicio().NotificarAsync(999, "Aviso", "Nadie lo recibe.");

        // Verificar
        Assert.Equal(0, await db.Notificaciones.CountAsync());
        Assert.Equal(0, await db.CorreosEnCola.CountAsync());
    }

    // RF-NOT-04: consultar las propias.

    [Fact]
    [Trait("Requisito", "RF-NOT-04")]
    public async Task Listar_DevuelveSoloLasDelUsuario_DeLaMasNuevaALaMasVieja()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var marta = await _bd.CrearUsuarioAsync("marta@example.com");
        await Servicio().NotificarAsync(luis.Id, "Primera", "Uno");
        _reloj.Avanzar(TimeSpan.FromMinutes(5));
        await Servicio().NotificarAsync(luis.Id, "Segunda", "Dos");
        await Servicio().NotificarAsync(marta.Id, "De Marta", "Tres");

        // Actuar
        var deLuis = await Servicio().ListarAsync(luis, soloNoLeidas: false);

        // Verificar
        Assert.Equal(["Segunda", "Primera"], deLuis.Select(n => n.Titulo));
        Assert.All(deLuis, n => Assert.False(n.Leida));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-04")]
    public async Task Listar_SoloNoLeidas_NoIncluyeLasYaLeidas()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await Servicio().NotificarAsync(luis.Id, "Leída", "Uno");
        await Servicio().NotificarAsync(luis.Id, "Sin leer", "Dos");
        var leida = (await Servicio().ListarAsync(luis, soloNoLeidas: false)).Single(n => n.Titulo == "Leída");
        await Servicio().MarcarLeidaAsync(luis, leida.Id);

        // Actuar
        var todas = await Servicio().ListarAsync(luis, soloNoLeidas: false);
        var noLeidas = await Servicio().ListarAsync(luis, soloNoLeidas: true);

        // Verificar
        Assert.Equal(2, todas.Count);
        Assert.Equal("Sin leer", Assert.Single(noLeidas).Titulo);
    }

    // RF-NOT-05: marcar como leída solo la propia.

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_LaPropia_QuedaLeidaConFechaDeLectura()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await Servicio().NotificarAsync(luis.Id, "Aviso", "Uno");
        var id = (await NotificacionesDeAsync(luis)).Single().Id;
        _reloj.Avanzar(TimeSpan.FromHours(1));

        // Actuar
        var resultado = await Servicio().MarcarLeidaAsync(luis, id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.Leida);
        var guardada = (await NotificacionesDeAsync(luis)).Single();
        Assert.True(guardada.Leida);
        Assert.Equal(_reloj.AhoraUtc, guardada.FechaLectura);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_DosVeces_RespondeBienYNoCambiaLaFechaDeLectura()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await Servicio().NotificarAsync(luis.Id, "Aviso", "Uno");
        var id = (await NotificacionesDeAsync(luis)).Single().Id;
        await Servicio().MarcarLeidaAsync(luis, id);
        var primeraLectura = (await NotificacionesDeAsync(luis)).Single().FechaLectura;
        _reloj.Avanzar(TimeSpan.FromHours(1));

        // Actuar
        var resultado = await Servicio().MarcarLeidaAsync(luis, id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(primeraLectura, (await NotificacionesDeAsync(luis)).Single().FechaLectura);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_LaDeOtroUsuario_NoEncontradoYNoCambia()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var marta = await _bd.CrearUsuarioAsync("marta@example.com");
        await Servicio().NotificarAsync(luis.Id, "Aviso", "Uno");
        var id = (await NotificacionesDeAsync(luis)).Single().Id;

        // Actuar
        var resultado = await Servicio().MarcarLeidaAsync(marta, id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal("No existe una notificación con ese id.", resultado.Mensaje);
        Assert.False((await NotificacionesDeAsync(luis)).Single().Leida);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_IdQueNoExiste_NoEncontrado()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        var resultado = await Servicio().MarcarLeidaAsync(luis, 999);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(ServicioNotificaciones.MensajeNoExiste, resultado.Mensaje);
    }

    // RF-NOT-07: preferencia de correo.

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task ConsultarPreferencia_UsuarioNuevo_RecibePorCorreo()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        var resultado = await Servicio().ConsultarPreferenciaAsync(luis);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.RecibirPorCorreo);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task CambiarPreferencia_AFalse_SeGuardaYSeConsulta()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        var cambio = await Servicio().CambiarPreferenciaAsync(luis, recibirPorCorreo: false);

        // Verificar
        Assert.True(cambio.Exito);
        Assert.False(cambio.Valor!.RecibirPorCorreo);
        Assert.False((await Servicio().ConsultarPreferenciaAsync(luis)).Valor!.RecibirPorCorreo);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task CambiarPreferencia_SinValor_ValidacionYNoCambia()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        var resultado = await Servicio().CambiarPreferenciaAsync(luis, recibirPorCorreo: null);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.True((await Servicio().ConsultarPreferenciaAsync(luis)).Valor!.RecibirPorCorreo);
    }
}
