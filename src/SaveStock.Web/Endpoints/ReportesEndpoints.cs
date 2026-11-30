using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Core.Reportes;
using SaveStock.Inventario.Reportes;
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

        return app;
    }
}
