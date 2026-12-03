namespace SaveStock.Inventario.Reportes;

/// <summary>RF-REP-06: lo recibido de un producto a un proveedor en el período.</summary>
public record FilaReporteCompras(string Proveedor, string Producto, int CantidadSolicitada, int CantidadRecibida, decimal MontoPagadoDop);

/// <summary>Totales del reporte de compras: órdenes recibidas, unidades y lo pagado.</summary>
public record TotalesReporteCompras(int Ordenes, int CantidadSolicitada, int CantidadRecibida, decimal MontoPagadoDop);

public record ReporteCompras(IReadOnlyList<FilaReporteCompras> Filas, TotalesReporteCompras Totales);

/// <summary>RF-REP-07: lo vendido de un producto en el período.</summary>
public record FilaReporteVentas(int ProductoId, string Producto, int Unidades, decimal IngresosDop);

/// <summary>Totales del reporte de ventas: cantidad de ventas, unidades e ingresos.</summary>
public record TotalesReporteVentas(int Ventas, int Unidades, decimal IngresosDop);

public record ReporteVentas(IReadOnlyList<FilaReporteVentas> Filas, TotalesReporteVentas Totales);

/// <summary>
/// RF-REP-08: compras, ventas y ganancia o pérdida de un producto en el período.
/// <c>Proveedores</c> son los nombres de los proveedores que lo entregaron en el período, separados por coma.
/// </summary>
public record FilaReporteGeneral(
    int ProductoId,
    string Producto,
    string Sku,
    string Proveedores,
    int UnidadesCompradas,
    decimal CostoComprasDop,
    decimal CostoPromedioDop,
    int UnidadesVendidas,
    decimal IngresosDop,
    decimal CostoDeLoVendidoDop,
    decimal GananciaDop,
    int StockActual);

/// <summary>Totales del reporte general. <c>GananciaDop</c> negativa es una pérdida.</summary>
public record TotalesReporteGeneral(decimal ComprasDop, decimal IngresosDop, decimal CostoDeLoVendidoDop, decimal GananciaDop);

public record ReporteGeneral(IReadOnlyList<FilaReporteGeneral> Filas, TotalesReporteGeneral Totales);
