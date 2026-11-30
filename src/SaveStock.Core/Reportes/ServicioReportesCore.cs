using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Datos;
using SaveStock.Core.GestionPermisos;

namespace SaveStock.Core.Reportes;

/// <summary>Una fila del reporte: cuántas solicitudes hay en un estado.</summary>
public record CantidadPorEstado(EstadoSolicitudPermiso Estado, int Cantidad);

/// <summary>Reporte de solicitudes de permiso agrupadas por estado (RF-REP-01).</summary>
/// <param name="PorEstado">Un elemento por estado que tiene solicitudes; los estados sin solicitudes no aparecen.</param>
/// <param name="Total">La suma de las cantidades: cuántas solicitudes entraron en el reporte.</param>
public record ReporteSolicitudesPorEstado(IReadOnlyList<CantidadPorEstado> PorEstado, int Total);

/// <summary>
/// Reportes del Core (RF-REP-01, RF-REP-03 a RF-REP-05). La agregación la hace la base con una
/// consulta agrupada (GROUP BY): la respuesta trae un elemento por grupo, nunca la lista de registros.
/// </summary>
public class ServicioReportesCore
{
    private readonly CoreDbContext _db;

    public ServicioReportesCore(CoreDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Cuenta las solicitudes de permiso por estado, filtradas por su fecha de creación (RF-REP-05).
    /// Un Administrador ve las de todos; un Estándar, solo las suyas (RF-REP-04).
    /// </summary>
    public async Task<ReporteSolicitudesPorEstado> SolicitudesPorEstadoAsync(Usuario usuario, RangoFechas rango)
    {
        var solicitudes = _db.SolicitudesPermiso.AsNoTracking();

        // RF-REP-04: el filtro por dueño va en la consulta, así los datos de otros nunca salen de la base.
        if (usuario.Rol != Rol.Administrador)
        {
            solicitudes = solicitudes.Where(s => s.SolicitanteId == usuario.Id);
        }

        // RF-REP-05: "hasta" es inclusivo porque se compara con el día siguiente (ver RangoFechas).
        if (rango.DesdeUtc is { } desde)
        {
            solicitudes = solicitudes.Where(s => s.FechaCreacion >= desde);
        }

        if (rango.HastaExclusivoUtc is { } hastaExclusivo)
        {
            solicitudes = solicitudes.Where(s => s.FechaCreacion < hastaExclusivo);
        }

        // RF-REP-03: EF Core traduce el GroupBy a "GROUP BY Estado" con COUNT(*). Solo vuelven
        // los estados que tienen al menos una solicitud.
        var grupos = await solicitudes
            .GroupBy(s => s.Estado)
            .Select(grupo => new CantidadPorEstado(grupo.Key, grupo.Count()))
            .ToListAsync();

        // Son a lo sumo 4 filas ya agrupadas: se ordenan aquí en el orden del ciclo de vida
        // (Pendiente, Aprobada, Aplicada, Rechazada), porque en la base el estado es texto y
        // ORDER BY lo ordenaría alfabéticamente.
        var porEstado = grupos.OrderBy(fila => fila.Estado).ToList();

        return new ReporteSolicitudesPorEstado(porEstado, porEstado.Sum(fila => fila.Cantidad));
    }
}
