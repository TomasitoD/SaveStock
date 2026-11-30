using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Datos;
using SaveStock.Core.GestionPermisos;
using SaveStock.Core.Notificaciones;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Notificaciones;

/// <summary>
/// El aviso de orden recibida (CN-04). Cada base vive en su propia conexión SQLite en memoria, como
/// en la aplicación, donde el Core y el inventario usan archivos distintos. Sin levantar la web (RD-12).
/// </summary>
public sealed class NotificacionesDeOrdenesCompraTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly SqliteConnection _conexionInventario = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly TasaDeCambioFalsa _tasa = new();
    private readonly List<IDisposable> _contextos = [];

    public NotificacionesDeOrdenesCompraTests()
    {
        _conexionInventario.Open();
        using var db = CrearInventario();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _conexionInventario.Dispose();
        _bd.Dispose();
    }

    private InventarioDbContext CrearInventario() => new(
        new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexionInventario).Options);

    /// <summary>El servicio de órdenes con sus dependencias reales, como en una petición nueva.</summary>
    private ServicioOrdenesCompra Ordenes()
    {
        var core = _bd.CrearContexto();
        var inventario = CrearInventario();
        _contextos.Add(core);
        _contextos.Add(inventario);
        var notificaciones = NotificacionesDePrueba.Crear(core, _reloj);
        var gestionPermisos = new ServicioGestionPermisos(core, _reloj, notificaciones);
        return new ServicioOrdenesCompra(inventario, gestionPermisos, _reloj, _tasa, notificaciones);
    }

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

    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task RecibirOrden_NotificaAQuienLaCreoConElNumeroYElProveedor()
    {
        // Preparar: Luis crea y envía la orden.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var creada = await Ordenes().CrearAsync(luis, "Distribuidora Caribe", 15000m);
        var id = creada.Valor!.Id;
        await Ordenes().EnviarAsync(luis, id);

        // Actuar
        var recibida = await Ordenes().RecibirAsync(admin, id);

        // Verificar
        Assert.True(recibida.Exito);
        var notificacion = Assert.Single(await NotificacionesDeAsync(luis));
        Assert.Equal("Orden de compra recibida", notificacion.Titulo);
        Assert.Contains(id.ToString(), notificacion.Mensaje);
        Assert.Contains("Distribuidora Caribe", notificacion.Mensaje);
        Assert.False(notificacion.Leida);
        Assert.Empty(await NotificacionesDeAsync(admin));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task CrearEnviarYCancelarOrden_NoNotificanANadie()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");

        // Actuar
        var enviada = await Ordenes().CrearAsync(luis, "Distribuidora Caribe", 15000m);
        await Ordenes().EnviarAsync(luis, enviada.Valor!.Id);
        var cancelada = await Ordenes().CrearAsync(luis, "Agro Cibao", 5000m);
        await Ordenes().CancelarAsync(luis, cancelada.Valor!.Id);

        // Verificar
        Assert.Equal(0, await TotalNotificacionesAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task RecibirOrden_Rechazada_NoNotifica()
    {
        // Preparar: la orden sigue en Borrador, así que no se puede recibir.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var creada = await Ordenes().CrearAsync(luis, "Distribuidora Caribe", 15000m);

        // Actuar
        var recibida = await Ordenes().RecibirAsync(admin, creada.Valor!.Id);

        // Verificar
        Assert.False(recibida.Exito);
        Assert.Equal(0, await TotalNotificacionesAsync());
    }
}
