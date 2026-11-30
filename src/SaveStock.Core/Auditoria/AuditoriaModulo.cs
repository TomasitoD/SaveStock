using Microsoft.Extensions.DependencyInjection;

namespace SaveStock.Core.Auditoria;

/// <summary>
/// Servicios del historial de auditoría (#76: RF-AUD-01 a RF-AUD-07).
/// </summary>
public static class AuditoriaModulo
{
    public static IServiceCollection AddAuditoria(this IServiceCollection services)
    {
        // Scoped, como los demás: comparte el CoreDbContext de la petición con el servicio que hace el cambio.
        services.AddScoped<ServicioAuditoria>();
        return services;
    }
}
