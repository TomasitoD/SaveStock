using Microsoft.Extensions.DependencyInjection;

namespace SaveStock.Core.Reportes;

/// <summary>
/// Servicios de reportes del Core (#72: RF-REP-01, RF-REP-03 a RF-REP-05).
/// </summary>
public static class ReportesModulo
{
    public static IServiceCollection AddReportes(this IServiceCollection services)
    {
        services.AddScoped<ServicioReportesCore>();
        return services;
    }
}
