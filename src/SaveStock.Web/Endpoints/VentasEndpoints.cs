using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Inventario.Ventas;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

/// <summary>
/// Rutas /api/ventas (#122). Solo leen la petición, llaman a ServicioVentas y traducen el resultado a HTTP.
/// </summary>
public static class VentasEndpoints
{
    /// <summary>
    /// Órdenes de venta (#122, RF-NEG-20 a RF-NEG-22). Cada endpoint declara .RequiereOperacion(...)
    /// y exige sesión (RD-06). La lógica, incluido el descuento de stock, vive en ServicioVentas (RD-02).
    /// </summary>
    public static IEndpointRouteBuilder MapVentasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ventas", async (DatosVenta? datos, HttpContext http, ServicioVentas servicio) =>
                Responder(await servicio.RegistrarAsync(http.ObtenerUsuarioActual(), datos), StatusCodes.Status201Created))
            .RequiereOperacion(Operacion.RegistrarVenta);

        app.MapGet("/api/ventas", async (HttpContext http, ServicioVentas servicio) =>
                Results.Ok(await servicio.ListarAsync(http.ObtenerUsuarioActual())))
            .RequiereOperacion(Operacion.ListarVentas);

        app.MapGet("/api/ventas/{id:int}", async (int id, HttpContext http, ServicioVentas servicio) =>
                Responder(await servicio.ConsultarAsync(http.ObtenerUsuarioActual(), id)))
            .RequiereOperacion(Operacion.ConsultarVenta);

        return app;
    }

    private static IResult Responder(Resultado<VentaRespuesta> resultado, int codigoExito = StatusCodes.Status200OK) =>
        resultado.Exito ? Results.Json(resultado.Valor, statusCode: codigoExito) : ResultadoHttp.Error(resultado);
}
