using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.Ventas;

namespace SaveStock.Inventario.Reportes;

/// <summary>Una fila del reporte: lo que se le compró a un proveedor en el período (RF-REP-02).</summary>
public record ComprasPorProveedor(string Proveedor, int CantidadOrdenes, decimal TotalDop, decimal PromedioDop);

/// <summary>
/// Reportes del módulo de inventario (RF-REP-02 a RF-REP-05). Responde: ¿a qué proveedores le estamos
/// comprando más, y cuánto dinero en pesos le hemos comprometido a cada uno en el período?
/// </summary>
public class ServicioReportesInventario
{
    private readonly InventarioDbContext _db;

    public ServicioReportesInventario(InventarioDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Agrupa las órdenes por proveedor, sin distinguir mayúsculas, con su cantidad, total y promedio en
    /// DOP, de mayor a menor total. Las órdenes Canceladas no cuentan. Filtra por fecha de creación
    /// (RF-REP-05). Un Administrador ve todas las órdenes; un Estándar, solo las que creó (RF-REP-04).
    /// </summary>
    public async Task<IReadOnlyList<ComprasPorProveedor>> ComprasPorProveedorAsync(Usuario usuario, RangoFechas rango)
    {
        var ordenes = _db.OrdenesDeCompra
            .AsNoTracking()
            .Where(o => o.Estado != EstadoOrdenCompra.Cancelada);

        if (usuario.Rol != Rol.Administrador)
        {
            ordenes = ordenes.Where(o => o.CreadaPorUsuarioId == usuario.Id);
        }

        if (rango.DesdeUtc is { } desde)
        {
            ordenes = ordenes.Where(o => o.FechaCreacion >= desde);
        }

        if (rango.HastaExclusivoUtc is { } hastaExclusivo)
        {
            ordenes = ordenes.Where(o => o.FechaCreacion < hastaExclusivo);
        }

        // RF-REP-03: la base agrupa (GROUP BY) y calcula COUNT, SUM y AVG; solo vuelve una fila por
        // proveedor. SQLite no tiene un tipo decimal (EF Core guarda MontoDop como texto), pero EF Core
        // registra en la conexión sus propias funciones ef_sum y ef_avg, que suman en decimal exacto,
        // y ordena el total con la intercalación EF_DECIMAL. Así no hace falta pasar por double ni
        // traer las órdenes a memoria.
        //
        // Hallazgo H2: "Agro Cibao" y "agro cibao" son el mismo proveedor. Se agrupa por el nombre en
        // minúsculas (ToLower se traduce a lower() de SQL) y se muestra el nombre tal como se escribió
        // en la primera orden del grupo (la de menor Id), que la base busca con una subconsulta.
        // Los datos guardados no cambian.
        var grupos = await ordenes
            .GroupBy(o => o.Proveedor.ToLower())
            .Select(grupo => new
            {
                Clave = grupo.Key,
                Proveedor = grupo.OrderBy(o => o.Id).Select(o => o.Proveedor).First(),
                Cantidad = grupo.Count(),
                Total = grupo.Sum(o => o.MontoDop),
                Promedio = grupo.Average(o => o.MontoDop),
            })
            .OrderByDescending(grupo => grupo.Total)
            .ThenBy(grupo => grupo.Clave) // El desempate tampoco distingue mayúsculas.
            .ToListAsync();

        return grupos
            .Select(grupo => new ComprasPorProveedor(grupo.Proveedor, grupo.Cantidad, grupo.Total, ACentavos(grupo.Promedio)))
            .ToList();
    }

    /// <summary>
    /// RF-REP-06: lo que realmente llegó, por proveedor y producto. Solo cuentan las órdenes Recibidas,
    /// filtradas por la fecha en que se recibieron (FechaActualizacion: Recibida es un estado terminal,
    /// así que esa fecha ya no cambia). El monto pagado es cantidad recibida × costo unitario de la línea.
    /// Un Administrador ve todas las órdenes; un Estándar, solo las que creó (RF-REP-04).
    /// </summary>
    public async Task<ReporteCompras> ComprasRecibidasAsync(Usuario usuario, RangoFechas rango)
    {
        var ordenes = OrdenesRecibidas(rango);
        if (usuario.Rol != Rol.Administrador)
        {
            ordenes = ordenes.Where(o => o.CreadaPorUsuarioId == usuario.Id);
        }

        // La base une cada línea con su orden y agrupa (GROUP BY proveedor, producto).
        var filas = await _db.LineasOrdenCompra
            .AsNoTracking()
            .Join(ordenes, linea => linea.OrdenDeCompraId, orden => orden.Id, (linea, orden) => new { orden.Proveedor, linea })
            .GroupBy(x => new { x.Proveedor, x.linea.NombreProducto })
            .Select(grupo => new FilaReporteCompras(
                grupo.Key.Proveedor,
                grupo.Key.NombreProducto,
                grupo.Sum(x => x.linea.CantidadSolicitada),
                grupo.Sum(x => x.linea.CantidadRecibida ?? 0),
                grupo.Sum(x => (x.linea.CantidadRecibida ?? 0) * x.linea.CostoUnitarioDop)))
            .ToListAsync();

        // El orden se aplica aquí: son pocas filas ya agrupadas.
        filas = filas.OrderBy(f => f.Proveedor).ThenBy(f => f.Producto).ToList();

        var totales = new TotalesReporteCompras(
            await ordenes.CountAsync(),
            filas.Sum(f => f.CantidadSolicitada),
            filas.Sum(f => f.CantidadRecibida),
            filas.Sum(f => f.MontoPagadoDop));

        return new ReporteCompras(filas, totales);
    }

    /// <summary>
    /// RF-REP-07: unidades e ingresos por producto, de mayor a menor ingreso. Filtra por la fecha de la
    /// venta. Un Administrador ve todas las ventas; un Estándar, solo las que registró él (RF-REP-04).
    /// </summary>
    public async Task<ReporteVentas> VentasAsync(Usuario usuario, RangoFechas rango)
    {
        var ventas = VentasEnRango(rango);
        if (usuario.Rol != Rol.Administrador)
        {
            ventas = ventas.Where(v => v.UsuarioId == usuario.Id);
        }

        // GROUP BY producto. El nombre que se muestra es el de la última venta (la línea de mayor Id),
        // por si el producto cambió de nombre en el catálogo.
        var filas = await _db.LineasVenta
            .AsNoTracking()
            .Join(ventas, linea => linea.OrdenVentaId, venta => venta.Id, (linea, venta) => linea)
            .GroupBy(linea => linea.ProductoId)
            .Select(grupo => new FilaReporteVentas(
                grupo.Key,
                grupo.OrderByDescending(l => l.Id).Select(l => l.NombreProducto).First(),
                grupo.Sum(l => l.Cantidad),
                grupo.Sum(l => l.Cantidad * l.PrecioUnitarioDop)))
            .ToListAsync();

        filas = filas.OrderByDescending(f => f.IngresosDop).ThenBy(f => f.Producto).ToList();

        var totales = new TotalesReporteVentas(
            await ventas.CountAsync(),
            filas.Sum(f => f.Unidades),
            filas.Sum(f => f.IngresosDop));

        return new ReporteVentas(filas, totales);
    }

    /// <summary>
    /// RF-REP-08: el reporte general por producto (solo Administrador, lo exige el endpoint).
    /// <para>
    /// Fórmula: <b>ganancia bruta = ingresos por ventas − costo de lo vendido</b>, y el costo de lo
    /// vendido es <b>unidades vendidas × costo promedio de compra</b>. Se usa el costo promedio porque
    /// las mismas unidades se compran a precios distintos y en el stock no se sabe de qué compra salió
    /// cada una: comprar 10 a 50 y 10 a 70 da un promedio de 60, y vender 5 cuesta 5 × 60 = 300.
    /// </para>
    /// <para>
    /// El promedio es el de las compras recibidas en el período. Si en el período no hubo compras de
    /// ese producto (se vendió stock comprado antes) se usa el promedio de todas sus compras; si nunca
    /// se compró, el costo es 0 y toda la venta cuenta como ganancia.
    /// </para>
    /// </summary>
    public async Task<ReporteGeneral> GeneralAsync(RangoFechas rango)
    {
        var lineasRecibidasEnRango = _db.LineasOrdenCompra.AsNoTracking()
            .Join(OrdenesRecibidas(rango), linea => linea.OrdenDeCompraId, orden => orden.Id, (linea, orden) => new { orden.Proveedor, linea });
        // Las mismas cuentas para el período y para todo el historial (el promedio histórico se usa
        // cuando un producto no se compró en el período).
        var comprasEnRango = await ComprasPorProductoAsync(lineasRecibidasEnRango.Select(x => x.linea));
        var comprasSiempre = await ComprasPorProductoAsync(_db.LineasOrdenCompra.AsNoTracking()
            .Join(OrdenesRecibidas(RangoFechas.Todo), linea => linea.OrdenDeCompraId, orden => orden.Id, (linea, orden) => linea));

        // Pares (producto, proveedor) sin repetir (SELECT DISTINCT); se juntan con coma más abajo.
        var proveedores = (await lineasRecibidasEnRango
                .Select(x => new { x.linea.ProductoId, x.Proveedor })
                .Distinct()
                .ToListAsync())
            .GroupBy(x => x.ProductoId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Proveedor).Order()));

        var ventas = await _db.LineasVenta.AsNoTracking()
            .Join(VentasEnRango(rango), linea => linea.OrdenVentaId, venta => venta.Id, (linea, venta) => linea)
            .GroupBy(linea => linea.ProductoId)
            .Select(grupo => new
            {
                ProductoId = grupo.Key,
                Nombre = grupo.OrderByDescending(l => l.Id).Select(l => l.NombreProducto).First(),
                Unidades = grupo.Sum(l => l.Cantidad),
                Ingresos = grupo.Sum(l => l.Cantidad * l.PrecioUnitarioDop),
            })
            .ToDictionaryAsync(v => v.ProductoId);

        var productos = await _db.Productos.AsNoTracking().ToDictionaryAsync(p => p.Id);

        // Una fila por cada producto del catálogo y por cada producto con compras o ventas en el
        // período aunque ya no esté en el catálogo (así los totales no pierden dinero).
        var ids = productos.Keys.Union(comprasEnRango.Keys).Union(ventas.Keys).Order();

        var filas = new List<FilaReporteGeneral>();
        foreach (var id in ids)
        {
            productos.TryGetValue(id, out var producto);
            comprasEnRango.TryGetValue(id, out var compra);
            comprasSiempre.TryGetValue(id, out var compraHistorica);
            ventas.TryGetValue(id, out var venta);

            var unidadesCompradas = compra?.Unidades ?? 0;
            var costoCompras = compra?.Costo ?? 0m;

            // Costo promedio de compra: el del período; si no hubo compras, el histórico; si nunca, 0.
            var costoPromedio = unidadesCompradas > 0 ? costoCompras / unidadesCompradas
                : compraHistorica is { Unidades: > 0 } ? compraHistorica.Costo / compraHistorica.Unidades
                : 0m;

            var unidadesVendidas = venta?.Unidades ?? 0;
            var ingresos = venta?.Ingresos ?? 0m;

            // Ganancia bruta = ingresos − costo de lo vendido (unidades vendidas × costo promedio).
            var costoDeLoVendido = ACentavos(unidadesVendidas * costoPromedio);
            var ganancia = ingresos - costoDeLoVendido;

            filas.Add(new FilaReporteGeneral(
                id,
                producto?.Nombre ?? venta?.Nombre ?? $"Producto {id}",
                producto?.Sku ?? string.Empty,
                proveedores.GetValueOrDefault(id, string.Empty),
                unidadesCompradas,
                costoCompras,
                ACentavos(costoPromedio),
                unidadesVendidas,
                ingresos,
                costoDeLoVendido,
                ganancia,
                producto?.Stock ?? 0));
        }

        filas = filas.OrderBy(f => f.Producto).ToList();

        var totales = new TotalesReporteGeneral(
            filas.Sum(f => f.CostoComprasDop),
            filas.Sum(f => f.IngresosDop),
            filas.Sum(f => f.CostoDeLoVendidoDop),
            filas.Sum(f => f.GananciaDop));

        return new ReporteGeneral(filas, totales);
    }

    /// <summary>Lo comprado de un producto: unidades recibidas y su costo (recibido × costo copiado en la línea).</summary>
    private sealed record CompraDeProducto(int ProductoId, int Unidades, decimal Costo);

    /// <summary>
    /// Agrupa en la base (GROUP BY producto) las líneas recibidas y suma unidades y costo. Una sola
    /// consulta que el reporte general usa para el período y para el historial completo.
    /// </summary>
    private static Task<Dictionary<int, CompraDeProducto>> ComprasPorProductoAsync(IQueryable<LineaOrdenCompra> lineas) =>
        lineas
            .GroupBy(linea => linea.ProductoId)
            .Select(grupo => new CompraDeProducto(
                grupo.Key,
                grupo.Sum(l => l.CantidadRecibida ?? 0),
                grupo.Sum(l => (l.CantidadRecibida ?? 0) * l.CostoUnitarioDop)))
            .ToDictionaryAsync(c => c.ProductoId);

    /// <summary>Órdenes Recibidas cuya fecha de recepción (FechaActualizacion) cae en el rango.</summary>
    private IQueryable<OrdenDeCompra> OrdenesRecibidas(RangoFechas rango)
    {
        var ordenes = _db.OrdenesDeCompra.AsNoTracking().Where(o => o.Estado == EstadoOrdenCompra.Recibida);

        if (rango.DesdeUtc is { } desde)
        {
            ordenes = ordenes.Where(o => o.FechaActualizacion >= desde);
        }

        if (rango.HastaExclusivoUtc is { } hastaExclusivo)
        {
            ordenes = ordenes.Where(o => o.FechaActualizacion < hastaExclusivo);
        }

        return ordenes;
    }

    /// <summary>Ventas cuya fecha cae en el rango.</summary>
    private IQueryable<OrdenVenta> VentasEnRango(RangoFechas rango)
    {
        var ventas = _db.OrdenesVenta.AsNoTracking();

        if (rango.DesdeUtc is { } desde)
        {
            ventas = ventas.Where(v => v.Fecha >= desde);
        }

        if (rango.HastaExclusivoUtc is { } hastaExclusivo)
        {
            ventas = ventas.Where(v => v.Fecha < hastaExclusivo);
        }

        return ventas;
    }

    /// <summary>
    /// El promedio puede tener más de 2 decimales (20 000 / 3 = 6 666.666...). Se redondea a centavos
    /// "hacia afuera" (667.285 → 667.29), como se redondea el dinero a mano; Math.Round por defecto
    /// redondearía al par (667.28). El total no se redondea: es una suma exacta de montos con centavos.
    /// </summary>
    private static decimal ACentavos(decimal monto) => Math.Round(monto, 2, MidpointRounding.AwayFromZero);
}
