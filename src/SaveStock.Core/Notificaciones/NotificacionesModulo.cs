using Microsoft.Extensions.DependencyInjection;

namespace SaveStock.Core.Notificaciones;

/// <summary>
/// Servicios de notificaciones (#70: RF-NOT-01 a RF-NOT-07).
/// </summary>
public static class NotificacionesModulo
{
    public static IServiceCollection AddNotificaciones(this IServiceCollection services)
    {
        services.AddScoped<ServicioNotificaciones>();
        return services;
    }
}
