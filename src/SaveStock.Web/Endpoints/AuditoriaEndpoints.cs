using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

public static class AuditoriaEndpoints
{
    /// <summary>
    /// Historial de auditoría (#76, RF-AUD-07): solo GET /api/admin/auditoria?usuarioId=&amp;entidad=&amp;desde=&amp;hasta=.
    /// Es solo de Administrador (401 sin sesión, 403 a un Estándar, RD-06). No hay ninguna ruta para editar
    /// ni borrar registros (RF-AUD-06).
    /// </summary>
    public static IEndpointRouteBuilder MapAuditoriaEndpoints(this IEndpointRouteBuilder app)
    {
        // Los filtros llegan como texto y se convierten aquí, después del filtro de permisos: así un Estándar
        // recibe 403 aunque mande un filtro mal escrito, y un filtro inválido da 400 con un mensaje claro (RD-07).
        app.MapGet("/api/admin/auditoria", async (string? usuarioId, string? entidad, string? desde, string? hasta, ServicioAuditoria servicio) =>
            {
                int? idUsuario = null;
                if (!string.IsNullOrWhiteSpace(usuarioId))
                {
                    if (!int.TryParse(usuarioId.Trim(), out var id))
                    {
                        return ResultadoHttp.Error(Resultado.Error(TipoError.Validacion, ServicioAuditoria.MensajeUsuarioInvalido));
                    }

                    idUsuario = id;
                }

                var rango = RangoFechas.Crear(desde, hasta);
                if (!rango.Exito)
                {
                    return ResultadoHttp.Error(rango);
                }

                var resultado = await servicio.ListarAsync(idUsuario, entidad, rango.Valor!);
                return resultado.Exito ? Results.Ok(resultado.Valor) : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.ConsultarHistorialAuditoria);

        return app;
    }
}
