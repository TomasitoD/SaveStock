using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.Productos;
using SaveStock.Inventario.Reportes;
using SaveStock.Inventario.Ventas;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Reportes;

/// <summary>
/// Reportes de compras recibidas, ventas y general (RF-REP-06 a RF-REP-08) contra una base SQLite en
/// memoria del inventario. Cada prueba crea su base y fija a mano las fechas.
/// </summary>
public sealed class ReportesComprasVentasTests : IDisposable
{
    private const string Caribe = "Distribuidora Caribe";
    private const string Cibao = "Agro Cibao";

    private static readonly DateTime QuinceDeNoviembre = new(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime FinDeNoviembre = new(2026, 11, 30, 23, 59, 0, DateTimeKind.Utc);
    private static readonly DateTime QuinceDeOctubre = new(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc);

    private static readonly Usuario Admin = new() { Id = 1, Correo = "admin@example.com", Rol = Rol.Administrador };
    private static readonly Usuario Luis = new() { Id = 4, Correo = "luis@example.com", Rol = Rol.Estandar };
    private static readonly Usuario Marta = new() { Id = 5, Correo = "marta@example.com", Rol = Rol.Estandar };

    private readonly SqliteConnection _conexion = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly List<InventarioDbContext> _contextos = [];

    public ReportesComprasVentasTests()
    {
        _conexion.Open();
        using var db = CrearContexto();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _conexion.Dispose();
    }

    private InventarioDbContext CrearContexto() =>
        new(new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexion).Options);

    private ServicioReportesInventario NuevoServicio()
    {
        var contexto = CrearContexto();
        _contextos.Add(contexto);
        return new ServicioReportesInventario(contexto);
    }

    private static RangoFechas Rango(string? desde, string? hasta)
    {
        var rango = RangoFechas.Crear(desde, hasta);
        Assert.True(rango.Exito, rango.Mensaje);
        return rango.Valor!;
    }

    private async Task<Producto> CrearProductoAsync(string nombre, string sku, int stock = 0)
    {
        var producto = new Producto { Nombre = nombre, Sku = sku, PrecioDop = 100m, Stock = stock, FechaCreacion = QuinceDeOctubre };
        using var db = CrearContexto();
        db.Productos.Add(producto);
        await db.SaveChangesAsync();
        return producto;
    }

    /// <summary>
    /// Guarda una orden que pasó por Borrador → Enviada → Recibida (máquina de estados, RD-04) y la
    /// marca recibida en la fecha indicada, con una línea por producto: (producto, pedidas, recibidas, costo).
    /// </summary>
    private async Task CrearOrdenRecibidaAsync(Usuario creador, string proveedor, DateTime fechaRecepcion, params (Producto Producto, int Pedidas, int Recibidas, decimal Costo)[] lineas)
    {
        var orden = new OrdenDeCompra
        {
            Proveedor = proveedor,
            CreadaPorUsuarioId = creador.Id,
            FechaCreacion = fechaRecepcion.AddDays(-2),
        };
        Assert.True(MaquinaEstadosOrdenCompra.Aplicar(orden, EstadoOrdenCompra.Enviada, Rol.Administrador, _reloj).Exito);
        Assert.True(MaquinaEstadosOrdenCompra.Aplicar(orden, EstadoOrdenCompra.Recibida, Rol.Administrador, _reloj).Exito);
        orden.FechaActualizacion = fechaRecepcion;

        using var db = CrearContexto();
        db.OrdenesDeCompra.Add(orden);
        await db.SaveChangesAsync();

        foreach (var (producto, pedidas, recibidas, costo) in lineas)
        {
            db.LineasOrdenCompra.Add(new LineaOrdenCompra
            {
                OrdenDeCompraId = orden.Id,
                ProductoId = producto.Id,
                NombreProducto = producto.Nombre,
                CostoUnitarioDop = costo,
                CantidadSolicitada = pedidas,
                CantidadRecibida = recibidas,
            });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Guarda una venta en la fecha indicada con una línea por producto: (producto, cantidad, precio).</summary>
    private async Task CrearVentaAsync(Usuario vendedor, DateTime fecha, params (Producto Producto, int Cantidad, decimal Precio)[] lineas)
    {
        var venta = new OrdenVenta
        {
            UsuarioId = vendedor.Id,
            Fecha = fecha,
            TotalDop = lineas.Sum(l => l.Cantidad * l.Precio),
            Lineas = lineas.Select(l => new LineaVenta
            {
                ProductoId = l.Producto.Id,
                NombreProducto = l.Producto.Nombre,
                Cantidad = l.Cantidad,
                PrecioUnitarioDop = l.Precio,
            }).ToList(),
        };

        using var db = CrearContexto();
        db.OrdenesVenta.Add(venta);
        await db.SaveChangesAsync();
    }

    [Fact]
    [Trait("Requisito", "RF-REP-06")]
    public async Task ComprasRecibidas_AgrupaPorProveedorYProducto_ConPedidoRecibidoYPagado()
    {
        // Preparar: dos órdenes de Caribe con arroz (una incompleta) y una de Cibao con arroz y café.
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        var cafe = await CrearProductoAsync("Café", "CAF-01");
        await CrearOrdenRecibidaAsync(Luis, Caribe, QuinceDeNoviembre, (arroz, 10, 10, 50m));
        await CrearOrdenRecibidaAsync(Marta, Caribe, QuinceDeNoviembre, (arroz, 10, 8, 70m));
        await CrearOrdenRecibidaAsync(Marta, Cibao, QuinceDeNoviembre, (arroz, 5, 5, 60m), (cafe, 2, 2, 300m));

        // Actuar
        var reporte = await NuevoServicio().ComprasRecibidasAsync(Admin, RangoFechas.Todo);

        // Verificar: Caribe/Arroz = 10×50 + 8×70 = 1 060.
        Assert.Equal(
            [
                new FilaReporteCompras(Cibao, "Arroz", 5, 5, 300m),
                new FilaReporteCompras(Cibao, "Café", 2, 2, 600m),
                new FilaReporteCompras(Caribe, "Arroz", 20, 18, 1_060m),
            ],
            reporte.Filas);
        Assert.Equal(new TotalesReporteCompras(3, 27, 25, 1_960m), reporte.Totales);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-06")]
    public async Task ComprasRecibidas_Estandar_SoloVeLasOrdenesQueCreo()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        await CrearOrdenRecibidaAsync(Luis, Caribe, QuinceDeNoviembre, (arroz, 10, 10, 50m));
        await CrearOrdenRecibidaAsync(Marta, Caribe, QuinceDeNoviembre, (arroz, 10, 10, 70m));

        // Actuar
        var reporte = await NuevoServicio().ComprasRecibidasAsync(Luis, RangoFechas.Todo);

        // Verificar
        Assert.Equal([new FilaReporteCompras(Caribe, "Arroz", 10, 10, 500m)], reporte.Filas);
        Assert.Equal(1, reporte.Totales.Ordenes);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-06")]
    public async Task ComprasRecibidas_FiltraPorFechaDeRecepcion_IncluyendoElUltimoDia()
    {
        // Preparar: una recibida en octubre, una el 30 de noviembre a las 23:59.
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        await CrearOrdenRecibidaAsync(Admin, Caribe, QuinceDeOctubre, (arroz, 10, 10, 50m));
        await CrearOrdenRecibidaAsync(Admin, Caribe, FinDeNoviembre, (arroz, 4, 4, 50m));

        // Actuar
        var reporte = await NuevoServicio().ComprasRecibidasAsync(Admin, Rango("2026-11-01", "2026-11-30"));

        // Verificar
        Assert.Equal([new FilaReporteCompras(Caribe, "Arroz", 4, 4, 200m)], reporte.Filas);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-07")]
    public async Task Ventas_AgrupaPorProducto_DeMayorAMenorIngreso()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        var cafe = await CrearProductoAsync("Café", "CAF-01");
        await CrearVentaAsync(Luis, QuinceDeNoviembre, (arroz, 3, 100m), (cafe, 1, 400m));
        await CrearVentaAsync(Marta, QuinceDeNoviembre, (arroz, 2, 100m));

        // Actuar
        var reporte = await NuevoServicio().VentasAsync(Admin, RangoFechas.Todo);

        // Verificar
        Assert.Equal(
            [
                new FilaReporteVentas(arroz.Id, "Arroz", 5, 500m),
                new FilaReporteVentas(cafe.Id, "Café", 1, 400m),
            ],
            reporte.Filas);
        Assert.Equal(new TotalesReporteVentas(2, 6, 900m), reporte.Totales);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-07")]
    public async Task Ventas_Estandar_SoloVeSusVentas_YSeFiltraPorFecha()
    {
        // Preparar: luis vende en octubre y el último día de noviembre; marta en noviembre.
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        await CrearVentaAsync(Luis, QuinceDeOctubre, (arroz, 9, 100m));
        await CrearVentaAsync(Luis, FinDeNoviembre, (arroz, 2, 100m));
        await CrearVentaAsync(Marta, QuinceDeNoviembre, (arroz, 5, 100m));

        // Actuar
        var reporte = await NuevoServicio().VentasAsync(Luis, Rango("2026-11-01", "2026-11-30"));

        // Verificar
        Assert.Equal([new FilaReporteVentas(arroz.Id, "Arroz", 2, 200m)], reporte.Filas);
        Assert.Equal(new TotalesReporteVentas(1, 2, 200m), reporte.Totales);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-08")]
    public async Task General_CalculaCostoPromedioYGanancia()
    {
        // Preparar: 10 a 50 (Caribe) + 10 a 70 (Cibao) → promedio 60. Se venden 5 a 100.
        var arroz = await CrearProductoAsync("Arroz", "ARR-01", stock: 15);
        await CrearOrdenRecibidaAsync(Admin, Caribe, QuinceDeNoviembre, (arroz, 10, 10, 50m));
        await CrearOrdenRecibidaAsync(Luis, Cibao, QuinceDeNoviembre, (arroz, 10, 10, 70m));
        await CrearVentaAsync(Marta, QuinceDeNoviembre, (arroz, 5, 100m));

        // Actuar
        var reporte = await NuevoServicio().GeneralAsync(RangoFechas.Todo);

        // Verificar: ingresos 500, costo de lo vendido 5 × 60 = 300, ganancia 200.
        var fila = Assert.Single(reporte.Filas);
        Assert.Equal(
            new FilaReporteGeneral(arroz.Id, "Arroz", "ARR-01", $"{Cibao}, {Caribe}", 20, 1_200m, 60m, 5, 500m, 300m, 200m, 15),
            fila);
        Assert.Equal(new TotalesReporteGeneral(1_200m, 500m, 300m, 200m), reporte.Totales);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-08")]
    public async Task General_SinComprasEnElRango_UsaElCostoPromedioHistorico_YMuestraLaPerdida()
    {
        // Preparar: se compró en octubre a 120 y en noviembre se vende a 100: es una pérdida.
        var arroz = await CrearProductoAsync("Arroz", "ARR-01");
        var cafe = await CrearProductoAsync("Café", "CAF-01");
        await CrearOrdenRecibidaAsync(Admin, Caribe, QuinceDeOctubre, (arroz, 10, 10, 120m));
        await CrearVentaAsync(Admin, QuinceDeNoviembre, (arroz, 2, 100m));
        await CrearVentaAsync(Admin, QuinceDeNoviembre, (cafe, 1, 400m)); // Nunca se compró: costo 0.

        // Actuar
        var reporte = await NuevoServicio().GeneralAsync(Rango("2026-11-01", "2026-11-30"));

        // Verificar
        var filaArroz = reporte.Filas.Single(f => f.ProductoId == arroz.Id);
        Assert.Equal(0, filaArroz.UnidadesCompradas);
        Assert.Equal("", filaArroz.Proveedores);
        Assert.Equal(120m, filaArroz.CostoPromedioDop);
        Assert.Equal(240m, filaArroz.CostoDeLoVendidoDop);
        Assert.Equal(-40m, filaArroz.GananciaDop);

        var filaCafe = reporte.Filas.Single(f => f.ProductoId == cafe.Id);
        Assert.Equal(0m, filaCafe.CostoPromedioDop);
        Assert.Equal(400m, filaCafe.GananciaDop);

        Assert.Equal(new TotalesReporteGeneral(0m, 600m, 240m, 360m), reporte.Totales);
    }
}
