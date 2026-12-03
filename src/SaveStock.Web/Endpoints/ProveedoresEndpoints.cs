using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Inventario.Proveedores;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

/// <summary>Cuerpo de PUT /api/proveedores/{id}/productos/{productoId}.</summary>
public record CuerpoCostoProducto(decimal? CostoDop);

public static class ProveedoresEndpoints
{
    /// <summary>
    /// Proveedores (#121, RF-NEG-15 a RF-NEG-17). Cada endpoint declara .RequiereOperacion(...):
    /// todo es del Administrador menos /opciones, que no trae costos (RD-06).
    /// La lógica vive en ServicioProveedores (RD-02).
    /// </summary>
    public static IEndpointRouteBuilder MapProveedoresEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/proveedores", async (ServicioProveedores servicio) =>
                Results.Ok(await servicio.ListarAsync()))
            .RequiereOperacion(Operacion.ListarProveedores);

        app.MapGet("/api/proveedores/opciones", async (ServicioProveedores servicio) =>
                Results.Ok(await servicio.ListarOpcionesAsync()))
            .RequiereOperacion(Operacion.ConsultarOpcionesProveedores);

        app.MapGet("/api/proveedores/{id:int}", async (int id, ServicioProveedores servicio) =>
                Responder(await servicio.ConsultarAsync(id)))
            .RequiereOperacion(Operacion.ConsultarProveedor);

        app.MapPost("/api/proveedores", async (DatosProveedor? datos, ServicioProveedores servicio) =>
                Responder(await servicio.CrearAsync(datos), StatusCodes.Status201Created))
            .RequiereOperacion(Operacion.CrearProveedor);

        app.MapPut("/api/proveedores/{id:int}", async (int id, DatosProveedor? datos, ServicioProveedores servicio) =>
                Responder(await servicio.EditarAsync(id, datos)))
            .RequiereOperacion(Operacion.EditarProveedor);

        // Si se elimina responde 204 sin cuerpo; si tiene órdenes, 409.
        app.MapDelete("/api/proveedores/{id:int}", async (int id, ServicioProveedores servicio) =>
            {
                var resultado = await servicio.EliminarAsync(id);
                return resultado.Exito ? Results.NoContent() : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.EliminarProveedor);

        // Agrega el producto a lo que ofrece el proveedor o actualiza su costo.
        app.MapPut("/api/proveedores/{id:int}/productos/{productoId:int}",
                async (int id, int productoId, CuerpoCostoProducto? cuerpo, ServicioProveedores servicio) =>
                    Responder(await servicio.GuardarProductoAsync(id, productoId, cuerpo?.CostoDop)))
            .RequiereOperacion(Operacion.GuardarProductoDeProveedor);

        app.MapDelete("/api/proveedores/{id:int}/productos/{productoId:int}",
                async (int id, int productoId, ServicioProveedores servicio) =>
                    Responder(await servicio.QuitarProductoAsync(id, productoId)))
            .RequiereOperacion(Operacion.QuitarProductoDeProveedor);

        return app;
    }

    private static IResult Responder(Resultado<ProveedorRespuesta> resultado, int codigoExito = StatusCodes.Status200OK) =>
        resultado.Exito ? Results.Json(resultado.Valor, statusCode: codigoExito) : ResultadoHttp.Error(resultado);
}
