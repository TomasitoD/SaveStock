using SaveStock.Core.ControlAcceso.Autorizacion;
using SaveStock.Core.Notificaciones;
using SaveStock.Web.Errores;
using SaveStock.Web.Filtros;

namespace SaveStock.Web.Endpoints;

/// <summary>Cuerpo de PUT /api/notificaciones/preferencias. Si falta el valor, el servicio responde 400.</summary>
public record CuerpoPreferenciaNotificaciones(bool? RecibirPorCorreo);

public static class NotificacionesEndpoints
{
    /// <summary>
    /// Bandeja de notificaciones (#70, RF-NOT-04, RF-NOT-05, RF-NOT-07). Todas exigen sesión; que cada
    /// usuario vea y marque solo las suyas lo aplica ServicioNotificaciones (RD-06). Los endpoints solo
    /// leen la petición y traducen el resultado a HTTP (RD-02).
    /// </summary>
    public static IEndpointRouteBuilder MapNotificacionesEndpoints(this IEndpointRouteBuilder app)
    {
        // ?soloNoLeidas=true deja solo las que no se han leído. Un valor que no es true/false responde 400.
        app.MapGet("/api/notificaciones", async (bool? soloNoLeidas, HttpContext http, ServicioNotificaciones servicio) =>
                Results.Ok(await servicio.ListarAsync(http.ObtenerUsuarioActual(), soloNoLeidas ?? false)))
            .RequiereOperacion(Operacion.ConsultarNotificaciones);

        app.MapPost("/api/notificaciones/{id:int}/leer", async (int id, HttpContext http, ServicioNotificaciones servicio) =>
            {
                var resultado = await servicio.MarcarLeidaAsync(http.ObtenerUsuarioActual(), id);
                return resultado.Exito ? Results.Ok(resultado.Valor) : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.MarcarNotificacionLeida);

        app.MapGet("/api/notificaciones/preferencias", async (HttpContext http, ServicioNotificaciones servicio) =>
            {
                var resultado = await servicio.ConsultarPreferenciaAsync(http.ObtenerUsuarioActual());
                return resultado.Exito ? Results.Ok(resultado.Valor) : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.ConsultarPreferenciaNotificaciones);

        // El cuerpo es opcional para que una petición sin cuerpo llegue al filtro (401) y, si pasa,
        // el servicio la rechace con 400.
        app.MapPut("/api/notificaciones/preferencias", async (CuerpoPreferenciaNotificaciones? cuerpo, HttpContext http, ServicioNotificaciones servicio) =>
            {
                var resultado = await servicio.CambiarPreferenciaAsync(http.ObtenerUsuarioActual(), cuerpo?.RecibirPorCorreo);
                return resultado.Exito ? Results.Ok(resultado.Valor) : ResultadoHttp.Error(resultado);
            })
            .RequiereOperacion(Operacion.CambiarPreferenciaNotificaciones);

        return app;
    }
}
