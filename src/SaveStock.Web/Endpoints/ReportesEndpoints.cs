using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Core.Reportes;
using SaveStock.Inventario.Reportes;
using SaveStock.Web.Comun;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

public static class ReportesEndpoints
{
    /// <summary>
    /// Reportes (#72, RF-REP-01 a RF-REP-05). Los dos exigen sesión (.RequiereOperacion). Reciben
    /// <c>?desde=AAAA-MM-DD&amp;hasta=AAAA-MM-DD</c>, ambas opcionales e inclusivas, en UTC.
    /// El endpoint solo convierte los textos en un <see cref="RangoFechas"/> (si están mal responde 400)
    /// y llama al servicio, que agrupa y aplica "un Estándar solo ve lo suyo" (RD-02).
    /// </summary>
    public static IEndpointRouteBuilder MapReportesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reportes/solicitudes-permiso", async (string? desde, string? hasta, HttpContext http, ServicioReportesCore servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                return Results.Ok(await servicio.SolicitudesPorEstadoAsync(http.ObtenerUsuarioActual(), rango.Valor!));
            })
            .RequiereOperacion(Operacion.ConsultarReporteSolicitudesPermiso);

        app.MapGet("/api/reportes/compras-por-proveedor", async (string? desde, string? hasta, HttpContext http, ServicioReportesInventario servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                return Results.Ok(await servicio.ComprasPorProveedorAsync(http.ObtenerUsuarioActual(), rango.Valor!));
            })
            .RequiereOperacion(Operacion.ConsultarReporteComprasPorProveedor);

        // RF-REP-06: lo recibido por proveedor y producto.
        app.MapGet("/api/reportes/compras", async (string? desde, string? hasta, HttpContext http, ServicioReportesInventario servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                return Results.Ok(await servicio.ComprasRecibidasAsync(http.ObtenerUsuarioActual(), rango.Valor!));
            })
            .RequiereOperacion(Operacion.ConsultarReporteCompras);

        // RF-REP-07: unidades e ingresos por producto.
        app.MapGet("/api/reportes/ventas", async (string? desde, string? hasta, HttpContext http, ServicioReportesInventario servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                return Results.Ok(await servicio.VentasAsync(http.ObtenerUsuarioActual(), rango.Valor!));
            })
            .RequiereOperacion(Operacion.ConsultarReporteVentas);

        // RF-REP-08: ganancia o pérdida por producto. Solo Administrador: un Estándar recibe 403 (RD-06).
        app.MapGet("/api/reportes/general", async (string? desde, string? hasta, ServicioReportesInventario servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                return Results.Ok(await servicio.GeneralAsync(rango.Valor!));
            })
            .RequiereOperacion(Operacion.ConsultarReporteGeneral);

        // RF-REP-08: el mismo reporte general como archivo CSV que abre Excel (ver ExportadorCsv).
        app.MapGet("/api/reportes/general.csv", async (string? desde, string? hasta, ServicioReportesInventario servicio) =>
            {
                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                var reporte = await servicio.GeneralAsync(rango.Valor!);
                var nombre = $"reporte-general-{(string.IsNullOrWhiteSpace(desde) ? "inicio" : desde.Trim())}-{(string.IsNullOrWhiteSpace(hasta) ? "hoy" : hasta.Trim())}.csv";

                // Results.File con nombre agrega Content-Disposition: attachment; filename="...".
                return Results.File(GenerarCsvGeneral(reporte), "text/csv; charset=utf-8", nombre);
            })
            .RequiereOperacion(Operacion.ConsultarReporteGeneral);

        return app;
    }

    /// <summary>
    /// Convierte el reporte general en las filas del CSV: encabezados en español, una fila por
    /// producto y al final la fila TOTAL con los mismos totales que muestra la pantalla.
    /// </summary>
    private static byte[] GenerarCsvGeneral(ReporteGeneral reporte)
    {
        string[] encabezados =
        [
            "Producto", "SKU", "Proveedores", "Unidades compradas", "Costo de compras (DOP)", "Costo promedio (DOP)",
            "Unidades vendidas", "Ingresos (DOP)", "Costo de lo vendido (DOP)", "Ganancia (DOP)", "Stock actual",
        ];

        var filas = reporte.Filas
            .Select(f => (IReadOnlyList<string>)
            [
                f.Producto, f.Sku, f.Proveedores,
                ExportadorCsv.Numero(f.UnidadesCompradas), ExportadorCsv.Numero(f.CostoComprasDop), ExportadorCsv.Numero(f.CostoPromedioDop),
                ExportadorCsv.Numero(f.UnidadesVendidas), ExportadorCsv.Numero(f.IngresosDop), ExportadorCsv.Numero(f.CostoDeLoVendidoDop),
                ExportadorCsv.Numero(f.GananciaDop), ExportadorCsv.Numero(f.StockActual),
            ])
            .ToList();

        var t = reporte.Totales;
        filas.Add(
        [
            "TOTAL", "", "", "", ExportadorCsv.Numero(t.ComprasDop), "",
            "", ExportadorCsv.Numero(t.IngresosDop), ExportadorCsv.Numero(t.CostoDeLoVendidoDop), ExportadorCsv.Numero(t.GananciaDop), "",
        ]);

        return ExportadorCsv.Generar(encabezados, filas);
    }
}
