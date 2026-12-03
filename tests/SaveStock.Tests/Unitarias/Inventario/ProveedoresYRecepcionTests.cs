using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.GestionPermisos;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.Productos;
using SaveStock.Inventario.Proveedores;
using SaveStock.Inventario.Ventas;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Inventario;

/// <summary>
/// Proveedores con costos, órdenes por productos y recepción real (#121). El Core y el inventario
/// viven en conexiones SQLite en memoria distintas, como en la aplicación. Sin levantar la web (RD-12).
/// </summary>
public sealed class ProveedoresYRecepcionTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly SqliteConnection _conexionInventario = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly List<IDisposable> _contextos = [];

    public ProveedoresYRecepcionTests()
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

    private InventarioDbContext CrearInventario()
    {
        var db = new InventarioDbContext(new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexionInventario).Options);
        _contextos.Add(db);
        return db;
    }

    private ServicioProveedores Proveedores() => new(CrearInventario(), _reloj);

    private ServicioProductos Productos() => new(CrearInventario(), _reloj);

    private ServicioOrdenesCompra Ordenes() => OrdenesCon(CrearInventario());

    /// <summary>El servicio de órdenes sobre un contexto dado (una petición que ya leyó datos antes).</summary>
    private ServicioOrdenesCompra OrdenesCon(InventarioDbContext inventario)
    {
        var core = _bd.CrearContexto();
        _contextos.Add(core);
        var notificaciones = NotificacionesDePrueba.Crear(core, _reloj);
        var gestionPermisos = new ServicioGestionPermisos(core, _reloj, notificaciones, new ServicioAuditoria(core, _reloj));
        return new ServicioOrdenesCompra(inventario, gestionPermisos, _reloj, new TasaDeCambioFalsa(), notificaciones);
    }

    private async Task<int> StockDeAsync(int idProducto) => (await Productos().ConsultarAsync(idProducto)).Valor!.Stock;

    /// <summary>Un proveedor que ofrece arroz a 50 y aceite a 120, ambos con stock 10.</summary>
    private async Task<(int Proveedor, int Arroz, int Aceite)> PrepararCatalogoAsync()
    {
        var arroz = (await Productos().CrearAsync(new DatosProducto("Arroz", "ARR-01", null, 80m, 10, 2))).Valor!.Id;
        var aceite = (await Productos().CrearAsync(new DatosProducto("Aceite", "ACE-01", null, 200m, 10, 2))).Valor!.Id;
        var proveedor = (await Proveedores().CrearAsync(new DatosProveedor("Distribuidora Caribe", "809-555-0101"))).Valor!.Id;
        await Proveedores().GuardarProductoAsync(proveedor, arroz, 50m);
        await Proveedores().GuardarProductoAsync(proveedor, aceite, 120m);
        return (proveedor, arroz, aceite);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-15")]
    public async Task CrearProveedor_ConNombreRepetidoSinDistinguirMayusculas_Responde409()
    {
        // Preparar
        await Proveedores().CrearAsync(new DatosProveedor("Distribuidora Caribe", null));

        // Actuar
        var repetido = await Proveedores().CrearAsync(new DatosProveedor("  DISTRIBUIDORA caribe ", null));

        // Verificar
        Assert.False(repetido.Exito);
        Assert.Equal(TipoError.Conflicto, repetido.TipoError);
        Assert.Single(await Proveedores().ListarAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-16")]
    public async Task GuardarProducto_DosVeces_ActualizaElCostoSinDuplicar()
    {
        // Preparar
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();

        // Actuar
        var actualizado = await Proveedores().GuardarProductoAsync(proveedor, arroz, 55m);

        // Verificar
        Assert.True(actualizado.Exito);
        var ofertas = actualizado.Valor!.Productos.Where(p => p.ProductoId == arroz).ToList();
        Assert.Equal(55m, Assert.Single(ofertas).CostoDop);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-16")]
    public async Task GuardarProducto_Inexistente_Responde404()
    {
        // Preparar
        var (proveedor, _, _) = await PrepararCatalogoAsync();

        // Actuar
        var resultado = await Proveedores().GuardarProductoAsync(proveedor, 999, 10m);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-15")]
    public async Task EliminarProveedor_ConOrdenes_Responde409()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(arroz, 1)]);

        // Actuar
        var resultado = await Proveedores().EliminarAsync(proveedor);

        // Verificar
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-17")]
    public async Task CrearOrden_CopiaElCostoYCalculaElMonto()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var (proveedor, arroz, aceite) = await PrepararCatalogoAsync();

        // Actuar
        var creada = await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(arroz, 10), new LineaPedida(aceite, 2)]);

        // Verificar: 10 × 50 + 2 × 120 = 740. Cambiar el costo después no cambia la orden.
        Assert.True(creada.Exito);
        var orden = creada.Valor!;
        Assert.Equal(740m, orden.MontoDop);
        Assert.Equal("Distribuidora Caribe", orden.Proveedor);
        Assert.Equal(proveedor, orden.ProveedorId);
        Assert.Equal(EstadoOrdenCompra.Borrador, orden.Estado);
        Assert.Equal(50m, orden.Lineas.Single(l => l.ProductoId == arroz).CostoUnitarioDop);
        Assert.Equal("Arroz", orden.Lineas.Single(l => l.ProductoId == arroz).NombreProducto);

        await Proveedores().GuardarProductoAsync(proveedor, arroz, 99m);
        var consultada = await Ordenes().ConsultarAsync(luis, orden.Id);
        Assert.Equal(740m, consultada.Valor!.MontoDop);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-17")]
    public async Task CrearOrden_ConProductoQueElProveedorNoOfrece_Responde400()
    {
        // Preparar: el azúcar existe pero este proveedor no lo vende.
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var (proveedor, _, _) = await PrepararCatalogoAsync();
        var azucar = (await Productos().CrearAsync(new DatosProducto("Azúcar", "AZU-01", null, 60m, 0, 0))).Valor!.Id;

        // Actuar
        var resultado = await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(azucar, 3)]);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioOrdenesCompra.MensajeProductoNoOfrecido, resultado.Mensaje);
        Assert.Empty(await Ordenes().ListarAsync(luis));
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-17")]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task CrearOrden_ConCantidadNoPositiva_Responde400(int cantidad)
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();

        // Actuar
        var resultado = await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(arroz, cantidad)]);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-17")]
    public async Task CrearOrden_SinLineasOConProductoRepetido_Responde400()
    {
        // Preparar
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();

        // Actuar
        var sinLineas = await Ordenes().CrearConLineasAsync(luis, proveedor, []);
        var repetido = await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(arroz, 1), new LineaPedida(arroz, 2)]);

        // Verificar
        Assert.Equal(ServicioOrdenesCompra.MensajeSinLineas, sinLineas.Mensaje);
        Assert.Equal(ServicioOrdenesCompra.MensajeProductoRepetido, repetido.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task RecibirParcial_SumaAlStockSoloLoRecibidoYCalculaElMontoRecibido()
    {
        // Preparar: se piden 10 de arroz y 2 de aceite; llegan 6 de arroz y el aceite completo.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, aceite) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10), new LineaPedida(aceite, 2)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);

        // Actuar
        var recibida = await Ordenes().RecibirAsync(admin, id, [new LineaRecibida(arroz, 6)]);

        // Verificar: stock 10 + 6 y 10 + 2; a pagar 6 × 50 + 2 × 120 = 540; pedido sigue en 740.
        Assert.True(recibida.Exito);
        var orden = recibida.Valor!;
        Assert.Equal(EstadoOrdenCompra.Recibida, orden.Estado);
        Assert.Equal(740m, orden.MontoDop);
        Assert.Equal(540m, orden.MontoRecibidoDop);
        Assert.Equal(6, orden.Lineas.Single(l => l.ProductoId == arroz).CantidadRecibida);
        Assert.Equal(300m, orden.Lineas.Single(l => l.ProductoId == arroz).SubtotalRecibidoDop);
        Assert.Equal(2, orden.Lineas.Single(l => l.ProductoId == aceite).CantidadRecibida);
        Assert.Equal(16, await StockDeAsync(arroz));
        Assert.Equal(12, await StockDeAsync(aceite));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-19")]
    public async Task TotalEnDolares_DeUnaOrdenRecibida_ConvierteLoPagadoYNoLoPedido()
    {
        // Preparar: pedido 10 × 50 + 2 × 120 = 740; llegan 6 de arroz → a pagar 540. Tasa falsa: 60.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, aceite) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10), new LineaPedida(aceite, 2)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);
        await Ordenes().RecibirAsync(admin, id, [new LineaRecibida(arroz, 6)]);

        // Actuar
        var total = await Ordenes().TotalEnDolaresAsync(admin, id);

        // Verificar: 540 / 60 = 9.00
        Assert.True(total.Exito);
        Assert.Equal(540m, total.Valor!.MontoDop);
        Assert.Equal(9m, total.Valor.MontoUsd);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-19")]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task RecibirSinCuerpo_RecibeTodoLoPedido()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 4)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);

        // Actuar
        var recibida = await Ordenes().RecibirAsync(admin, id);

        // Verificar
        Assert.Equal(200m, recibida.Valor!.MontoRecibidoDop);
        Assert.Equal(14, await StockDeAsync(arroz));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task RecibirDespuesDeUnaVentaConcurrente_ConservaLosDosEfectos()
    {
        // Preparar: la petición de recibir ya leyó el producto (stock 10) cuando una venta descuenta 2.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);

        var inventarioDeLaRecepcion = CrearInventario();
        await inventarioDeLaRecepcion.Productos.FindAsync(arroz);
        var venta = await new ServicioVentas(CrearInventario(), _reloj)
            .RegistrarAsync(admin, new DatosVenta(null, [new DatosLineaVenta(arroz, 2)]));

        // Actuar
        var recibida = await OrdenesCon(inventarioDeLaRecepcion).RecibirAsync(admin, id);

        // Verificar: 10 − 2 de la venta + 10 recibidos = 18. Con un valor leído antes quedaría en 20.
        Assert.True(venta.Exito);
        Assert.True(recibida.Exito);
        Assert.Equal(18, await StockDeAsync(arroz));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task RecibirDosVecesALaVez_ElSegundoResponde409YNoSumaStock()
    {
        // Preparar: dos peticiones leen la orden Enviada antes de que cualquiera la reciba.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);
        var segunda = CrearInventario();
        await segunda.OrdenesDeCompra.Include(o => o.Lineas).FirstAsync(o => o.Id == id);

        // Actuar
        var primera = await Ordenes().RecibirAsync(admin, id);
        var repetida = await OrdenesCon(segunda).RecibirAsync(admin, id);

        // Verificar: la transacción deshace la suma al stock del intento rechazado.
        Assert.True(primera.Exito);
        Assert.Equal(TipoError.Conflicto, repetida.TipoError);
        Assert.Equal(20, await StockDeAsync(arroz));
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-18")]
    [InlineData(11)]
    [InlineData(-1)]
    public async Task RecibirFueraDeRango_Responde400YNoCambiaNada(int recibido)
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(admin, id, [new LineaRecibida(arroz, recibido)]);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioOrdenesCompra.MensajeRecibidaInvalida, resultado.Mensaje);
        var orden = (await Ordenes().ConsultarAsync(admin, id)).Valor!;
        Assert.Equal(EstadoOrdenCompra.Enviada, orden.Estado);
        Assert.Null(orden.MontoRecibidoDop);
        Assert.Null(orden.Lineas.Single().CantidadRecibida);
        Assert.Equal(10, await StockDeAsync(arroz));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task RecibirConProductoQueNoEstaEnLaOrden_Responde400()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var (proveedor, arroz, aceite) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(admin, proveedor, [new LineaPedida(arroz, 10)])).Valor!.Id;
        await Ordenes().EnviarAsync(admin, id);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(admin, id, [new LineaRecibida(aceite, 1)]);

        // Verificar
        Assert.Equal(ServicioOrdenesCompra.MensajeProductoNoEstaEnOrden, resultado.Mensaje);
        Assert.Equal(10, await StockDeAsync(aceite));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task EstandarRecibeOrdenAjenaConPermiso_Responde404YNoCambiaElStock()
    {
        // Preparar: Ana tiene el permiso aprobado, pero la orden es de Luis.
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var ana = await _bd.CrearUsuarioAsync("ana@example.com");
        var core = _bd.CrearContexto();
        _contextos.Add(core);
        var gestion = new ServicioGestionPermisos(core, _reloj, NotificacionesDePrueba.Crear(core, _reloj), new ServicioAuditoria(core, _reloj));
        var solicitud = await gestion.CrearSolicitudAsync(ana, nameof(PermisoSolicitable.RecibirOrdenesDeCompra));
        await gestion.AprobarAsync(admin, solicitud.Valor!.Id);
        var (proveedor, arroz, _) = await PrepararCatalogoAsync();
        var id = (await Ordenes().CrearConLineasAsync(luis, proveedor, [new LineaPedida(arroz, 5)])).Valor!.Id;
        await Ordenes().EnviarAsync(luis, id);

        // Actuar
        var resultado = await Ordenes().RecibirAsync(ana, id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(10, await StockDeAsync(arroz));
    }
}
