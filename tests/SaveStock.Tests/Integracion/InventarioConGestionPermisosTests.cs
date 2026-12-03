using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.GestionPermisos;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.TasaDeCambio;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Inventario y Gestión de permisos reales, sin dobles y sin levantar la aplicación: cada servicio
/// usa su propia base SQLite en memoria. Prueban que recibir una orden depende del permiso aprobado.
/// </summary>
public sealed class InventarioConGestionPermisosTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly SqliteConnection _conexionInventario = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly TasaDeCambioFalsa _tasa = new();

    public InventarioConGestionPermisosTests()
    {
        _conexionInventario.Open();
        using var db = CrearInventario();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _conexionInventario.Dispose();
        _bd.Dispose();
    }

    private InventarioDbContext CrearInventario() => new(
        new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexionInventario).Options);

    private ServicioGestionPermisos GestionPermisos()
    {
        var contexto = _bd.CrearContexto();
        return new(contexto, _reloj, NotificacionesDePrueba.Crear(contexto, _reloj), new ServicioAuditoria(contexto, _reloj));
    }

    private ServicioOrdenesCompra Ordenes() => OrdenesCon(CrearInventario());

    /// <summary>El servicio de órdenes sobre un contexto dado, para simular una petición que ya leyó la orden.</summary>
    private ServicioOrdenesCompra OrdenesCon(InventarioDbContext inventario) =>
        new(inventario, GestionPermisos(), _reloj, _tasa, NotificacionesDePrueba.Crear(_bd.CrearContexto(), _reloj));

    private async Task<int> CrearOrdenEnviadaAsync(Usuario usuario)
    {
        var creada = await Ordenes().CrearAsync(usuario, "Distribuidora Central");
        await Ordenes().EnviarAsync(usuario, creada.Valor!.Id);
        return creada.Valor.Id;
    }

    private async Task<EstadoOrdenCompra> EstadoDeAsync(int idOrden)
    {
        using var db = CrearInventario();
        return (await db.OrdenesDeCompra.SingleAsync(o => o.Id == idOrden)).Estado;
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_SeRechazaAntesDeAprobarYSePermiteDespues()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var idOrden = await CrearOrdenEnviadaAsync(estandar);
        var solicitud = await GestionPermisos().CrearSolicitudAsync(estandar, nameof(PermisoSolicitable.RecibirOrdenesDeCompra));

        // Actuar: intenta recibir con la solicitud sin aprobar, un Administrador la aprueba y lo intenta otra vez.
        var antes = await Ordenes().RecibirAsync(estandar, idOrden);
        var estadoAntes = await EstadoDeAsync(idOrden);
        await GestionPermisos().AprobarAsync(admin, solicitud.Valor!.Id);
        var despues = await Ordenes().RecibirAsync(estandar, idOrden);

        // Verificar: antes de aprobar se rechaza y el estado no cambia; después, la misma operación se permite.
        Assert.Equal(TipoError.Prohibido, antes.TipoError);
        Assert.Equal(EstadoOrdenCompra.Enviada, estadoAntes);
        Assert.True(despues.Exito);
        Assert.Equal(EstadoOrdenCompra.Recibida, await EstadoDeAsync(idOrden));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_ConLaSolicitudRechazada_SigueProhibido()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var idOrden = await CrearOrdenEnviadaAsync(estandar);
        var solicitud = await GestionPermisos().CrearSolicitudAsync(estandar, nameof(PermisoSolicitable.RecibirOrdenesDeCompra));
        await GestionPermisos().RechazarAsync(admin, solicitud.Valor!.Id, "No trabaja en el almacén.");

        // Actuar
        var resultado = await Ordenes().RecibirAsync(estandar, idOrden);

        // Verificar
        Assert.Equal(TipoError.Prohibido, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Enviada, await EstadoDeAsync(idOrden));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_ConElPermisoDeOtroUsuario_SigueProhibido()
    {
        // Preparar
        var conPermiso = await _bd.CrearUsuarioAsync("con@negocio.com");
        var sinPermiso = await _bd.CrearUsuarioAsync("sin@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var idOrden = await CrearOrdenEnviadaAsync(sinPermiso);
        var solicitud = await GestionPermisos().CrearSolicitudAsync(conPermiso, nameof(PermisoSolicitable.RecibirOrdenesDeCompra));
        await GestionPermisos().AprobarAsync(admin, solicitud.Valor!.Id);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(sinPermiso, idOrden);

        // Verificar
        Assert.Equal(TipoError.Prohibido, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Enviada, await EstadoDeAsync(idOrden));
    }

    private async Task AprobarPermisoDeRecibirAsync(Usuario estandar, Usuario admin)
    {
        var solicitud = await GestionPermisos().CrearSolicitudAsync(estandar, nameof(PermisoSolicitable.RecibirOrdenesDeCompra));
        await GestionPermisos().AprobarAsync(admin, solicitud.Valor!.Id);
    }

    // #61
    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_DeOtroEstandarConElPermiso_DevuelveNoEncontradoYNoCambia()
    {
        // Preparar: Ana tiene el permiso aprobado, pero la orden es de Luis.
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await AprobarPermisoDeRecibirAsync(ana, admin);
        var idOrden = await CrearOrdenEnviadaAsync(luis);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(ana, idOrden);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(ServicioOrdenesCompra.MensajeOrdenNoExiste, resultado.Mensaje);
        Assert.Equal(EstadoOrdenCompra.Enviada, await EstadoDeAsync(idOrden));
    }

    // #61
    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_DeOtroEstandarSinElPermiso_DevuelveProhibido()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var idOrden = await CrearOrdenEnviadaAsync(luis);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(ana, idOrden);

        // Verificar
        Assert.Equal(TipoError.Prohibido, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Enviada, await EstadoDeAsync(idOrden));
    }

    // #61
    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_PorElAdministrador_RecibeLaOrdenDeCualquierEstandar()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var idOrden = await CrearOrdenEnviadaAsync(luis);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(admin, idOrden);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(EstadoOrdenCompra.Recibida, await EstadoDeAsync(idOrden));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task CrearOrden_NaceEnBorradorYSeGuardaConSuCreador()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");

        // Actuar
        var resultado = await Ordenes().CrearAsync(estandar, "Distribuidora Central");

        // Verificar
        Assert.Equal(EstadoOrdenCompra.Borrador, await EstadoDeAsync(resultado.Valor!.Id));
        Assert.Equal(estandar.Id, resultado.Valor.CreadaPorUsuarioId);
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-02")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CrearOrden_SinProveedor_SeRechaza(string? proveedor)
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");

        // Actuar
        var resultado = await Ordenes().CrearAsync(estandar, proveedor);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task CrearOrden_ConMontoNegativo_SeRechaza()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");

        // Actuar
        var resultado = await Ordenes().CrearAsync(estandar, "Distribuidora Central", -1m);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task TotalEnDolares_ConLaTasaDelDia_DivideElMontoYRedondeaADosDecimales()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");
        var creada = await Ordenes().CrearAsync(estandar, "Distribuidora Central", 10000m);
        _tasa.Respuesta = Resultado<TasaUsdDop>.Ok(new TasaUsdDop(59.1234m, "Tue, 10 Nov 2026 00:00:01 +0000"));

        // Actuar
        var resultado = await Ordenes().TotalEnDolaresAsync(estandar, creada.Valor!.Id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(169.14m, resultado.Valor!.MontoUsd);
        Assert.Equal(10000m, resultado.Valor.MontoDop);
        Assert.Equal(59.1234m, resultado.Valor.PesosPorDolar);
    }

    [Fact]
    [Trait("Requisito", "RD-07")]
    public async Task TotalEnDolares_SiLaTasaFalla_DevuelveElRechazoYLaOrdenNoCambia()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");
        var creada = await Ordenes().CrearAsync(estandar, "Distribuidora Central", 5000m);
        _tasa.Respuesta = Resultado<TasaUsdDop>.Error(TipoError.ServicioExterno, ClienteExchangeRateApi.MensajeNoResponde);

        // Actuar
        var resultado = await Ordenes().TotalEnDolaresAsync(estandar, creada.Valor!.Id);

        // Verificar
        Assert.Equal(TipoError.ServicioExterno, resultado.TipoError);
        Assert.Equal(ClienteExchangeRateApi.MensajeNoResponde, resultado.Mensaje);
        var despues = await Ordenes().ConsultarAsync(estandar, creada.Valor.Id);
        Assert.Equal(creada.Valor, despues.Valor);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task TotalEnDolares_DeUnaOrdenDeOtroEstandar_DevuelveNoEncontrado()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var deLuis = await Ordenes().CrearAsync(luis, "Proveedor de Luis", 1000m);

        // Actuar
        var resultado = await Ordenes().TotalEnDolaresAsync(ana, deLuis.Valor!.Id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ListarOrdenes_DeUnEstandar_SoloMuestraLasSuyas()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var deAna = await Ordenes().CrearAsync(ana, "Proveedor de Ana");
        await Ordenes().CrearAsync(luis, "Proveedor de Luis");

        // Actuar
        var ordenes = await Ordenes().ListarAsync(ana);

        // Verificar
        Assert.Equal(deAna.Valor!.Id, Assert.Single(ordenes).Id);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ConsultarOrden_DeOtroEstandar_DevuelveNoEncontrado()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var deLuis = await Ordenes().CrearAsync(luis, "Proveedor de Luis");

        // Actuar
        var resultado = await Ordenes().ConsultarAsync(ana, deLuis.Valor!.Id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task CancelarOrdenEnviada_PorUnEstandar_SeRechazaYSigueEnviada()
    {
        // Preparar
        var estandar = await _bd.CrearUsuarioAsync("estandar@negocio.com");
        var idOrden = await CrearOrdenEnviadaAsync(estandar);

        // Actuar
        var resultado = await Ordenes().CancelarAsync(estandar, idOrden);

        // Verificar
        Assert.Equal(TipoError.Prohibido, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Enviada, await EstadoDeAsync(idOrden));
    }

    // #62
    [Fact]
    [Trait("Requisito", "RD-04")]
    public async Task CambiarEstado_SiOtraPeticionLoCambioDespuesDeLeerla_DevuelveConflictoYGanaElPrimero()
    {
        // Preparar: la primera petición ya leyó la orden Enviada (queda en su contexto) y, antes de que
        // guarde, otra petición con su propio contexto la cancela.
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var idOrden = await CrearOrdenEnviadaAsync(luis);
        using var contextoPrimera = CrearInventario();
        await contextoPrimera.OrdenesDeCompra.FindAsync(idOrden);
        var cancelada = await Ordenes().CancelarAsync(admin, idOrden);

        // Actuar: la primera petición intenta recibir con el estado que leyó (Enviada).
        var resultado = await OrdenesCon(contextoPrimera).RecibirAsync(admin, idOrden);

        // Verificar
        Assert.True(cancelada.Exito);
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
        Assert.Equal(ServicioOrdenesCompra.MensajeOrdenCambio, resultado.Mensaje);
        Assert.Equal(EstadoOrdenCompra.Cancelada, await EstadoDeAsync(idOrden));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ListarOrdenes_DelAdministrador_MuestraLasDeTodos()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await Ordenes().CrearAsync(ana, "Proveedor de Ana");
        await Ordenes().CrearAsync(luis, "Proveedor de Luis");

        // Actuar
        var ordenes = await Ordenes().ListarAsync(admin);

        // Verificar
        Assert.Equal(2, ordenes.Count);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-04")]
    public async Task EnviarOrden_DeOtroEstandar_DevuelveNoEncontradoYSigueEnBorrador()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var deLuis = await Ordenes().CrearAsync(luis, "Proveedor de Luis");

        // Actuar
        var resultado = await Ordenes().EnviarAsync(ana, deLuis.Valor!.Id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Borrador, await EstadoDeAsync(deLuis.Valor.Id));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-05")]
    public async Task CancelarOrden_DeOtroEstandar_DevuelveNoEncontradoYSigueEnBorrador()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        var luis = await _bd.CrearUsuarioAsync("luis@negocio.com");
        var deLuis = await Ordenes().CrearAsync(luis, "Proveedor de Luis");

        // Actuar
        var resultado = await Ordenes().CancelarAsync(ana, deLuis.Valor!.Id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(EstadoOrdenCompra.Borrador, await EstadoDeAsync(deLuis.Valor.Id));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ConsultarOrden_QueNoExiste_DevuelveNoEncontrado()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);

        // Actuar
        var resultado = await Ordenes().ConsultarAsync(admin, 999);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }
}
