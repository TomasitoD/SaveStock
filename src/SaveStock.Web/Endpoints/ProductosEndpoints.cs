using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Inventario.Productos;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

public static class ProductosEndpoints
{
    /// <summary>
    /// Catálogo de productos (#99, RF-NEG-10 a RF-NEG-14). Cada endpoint declara .RequiereOperacion(...):
    /// consultar exige sesión y crear, editar o eliminar exige ser Administrador (RD-06).
    /// La lógica vive en ServicioProductos (RD-02).
    /// </summary>
    public static IEndpointRouteBuilder MapProductosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/productos", async (string? buscar, ServicioProductos servicio) =>
                Results.Ok(await servicio.ListarAsync(buscar)))
            .RequiereOperacion(Operacion.ListarProductos);

        app.MapGet("/api/productos/{id:int}", async (int id, ServicioProductos servicio) =>
                Responder(await servicio.ConsultarAsync(id)))
            .RequiereOperacion(Operacion.ConsultarProducto);

        app.MapPost("/api/productos", async (DatosProducto? datos, ServicioProductos servicio) =>
                Responder(await servicio.CrearAsync(datos), StatusCodes.Status201Created))
            .RequiereOperacion(Operacion.CrearProducto);

        app.MapPut("/api/productos/{id:int}", async (int id, DatosProducto? datos, ServicioProductos servicio) =>
                Responder(await servicio.EditarAsync(id, datos)))
            .RequiereOperacion(Operacion.EditarProducto);

        // Si se elimina responde 204 sin cuerpo.
        app.MapDelete("/api/productos/{id:int}", async (int id, ServicioProductos servicio) =>
            {
                var resultado = await servicio.EliminarAsync(id);
                return resultado.Exito ? Results.NoContent() : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.EliminarProducto);

        return app;
    }

    private static IResult Responder(Resultado<ProductoRespuesta> resultado, int codigoExito = StatusCodes.Status200OK) =>
        resultado.Exito ? Results.Json(resultado.Valor, statusCode: codigoExito) : ResultadoHttp.Error(resultado);
}
