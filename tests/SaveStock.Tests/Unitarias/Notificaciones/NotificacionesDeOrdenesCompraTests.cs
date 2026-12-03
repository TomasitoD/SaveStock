using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.ControlAcceso.Administracion;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.ControlAcceso.Sesiones;
using SaveStock.Core.Correo;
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
    private ServicioOrdenesCompra Ordenes() => OrdenesCon(CrearInventario());

    /// <summary>El servicio de órdenes sobre un contexto del inventario dado (una petición que ya leyó la orden).</summary>
    private ServicioOrdenesCompra OrdenesCon(InventarioDbContext inventario)
    {
        var core = _bd.CrearContexto();
        _contextos.Add(core);
        _contextos.Add(inventario);
        var notificaciones = NotificacionesDePrueba.Crear(core, _reloj);
        var gestionPermisos = new ServicioGestionPermisos(core, _reloj, notificaciones, new ServicioAuditoria(core, _reloj));
        return new ServicioOrdenesCompra(inventario, gestionPermisos, _reloj, _tasa, notificaciones);
    }

    /// <summary>La administración de usuarios real con un contexto nuevo, como si fuera otra petición.</summary>
    private ServicioAdministracionUsuarios Administracion()
    {
        var core = _bd.CrearContexto();
        _contextos.Add(core);
        return new ServicioAdministracionUsuarios(core, new GestorSesiones(core, _reloj), new ServicioAuditoria(core, _reloj));
    }

    private async Task<List<CorreoEnCola>> CorreosParaAsync(string destinatario)
    {
        using var db = _bd.CrearContexto();
        return await db.CorreosEnCola.AsNoTracking().Where(c => c.Destinatario == destinatario).ToListAsync();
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

    // Hallazgo H3
    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task RecibirOrden_CreadorDesactivado_NoRecibeNotificacionNiCorreo()
    {
        // Preparar: Luis crea y envía la orden, y después el Administrador lo desactiva.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var creada = await Ordenes().CrearAsync(luis, "Distribuidora Caribe", 15000m);
        var id = creada.Valor!.Id;
        await Ordenes().EnviarAsync(luis, id);
        var desactivado = await Administracion().DesactivarAsync(admin.Id, luis.Id);

        // Actuar
        var recibida = await Ordenes().RecibirAsync(admin, id);

        // Verificar: la orden se recibe, pero Luis no recibe nada por ningún canal.
        Assert.True(desactivado.Exito);
        Assert.True(recibida.Exito);
        Assert.Empty(await NotificacionesDeAsync(luis));
        Assert.Empty(await CorreosParaAsync("luis@example.com"));
    }

    // #62
    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task RecibirOrden_ConConflictoDeConcurrencia_NoNotifica()
    {
        // Preparar: una petición ya leyó la orden Enviada y otra la cancela antes de que la primera guarde.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var creada = await Ordenes().CrearAsync(luis, "Distribuidora Caribe", 15000m);
        var id = creada.Valor!.Id;
        await Ordenes().EnviarAsync(luis, id);
        var contextoPrimera = CrearInventario();
        await contextoPrimera.OrdenesDeCompra.FindAsync(id);
        await Ordenes().CancelarAsync(admin, id);

        // Actuar
        var recibida = await OrdenesCon(contextoPrimera).RecibirAsync(admin, id);

        // Verificar
        Assert.Equal(TipoError.Conflicto, recibida.TipoError);
        Assert.Equal(0, await TotalNotificacionesAsync());
    }
}
