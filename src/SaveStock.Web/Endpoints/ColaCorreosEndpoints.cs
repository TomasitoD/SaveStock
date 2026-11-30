using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Core.Correo;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

public static class ColaCorreosEndpoints
{
    /// <summary>
    /// Consulta de la cola de correos (#71, RF-NOT-11): GET /api/admin/correos, con ?estado=Fallido opcional.
    /// El filtro rechaza con 401 sin sesión y con 403 a un Estándar antes de llegar al servicio (RD-06);
    /// un estado que no existe lo rechaza el servicio con 400.
    /// </summary>
    public static IEndpointRouteBuilder MapColaCorreosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/correos", async (string? estado, ServicioConsultaCorreos servicio) =>
            {
                var resultado = await servicio.ListarAsync(estado);
                return resultado.Exito ? Results.Ok(resultado.Valor) : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.ConsultarColaCorreos);

        return app;
    }
}
