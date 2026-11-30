using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Datos;

namespace SaveStock.Core.Auditoria;

/// <summary>Lo que devuelve la consulta del historial: todos los campos del registro (RF-AUD-01).</summary>
public record RegistroAuditoriaRespuesta(
    int Id,
    int UsuarioId,
    string UsuarioCorreo,
    string Accion,
    string Entidad,
    int EntidadId,
    DateTime Fecha,
    string ValorAnterior,
    string ValorNuevo);

/// <summary>
/// Historial de auditoría, pieza 6 del Core (RF-AUD-01 a RF-AUD-07). Solo tiene dos operaciones:
/// agregar un registro y consultarlos. No hay ninguna para editarlos ni borrarlos (RF-AUD-06).
/// </summary>
public class ServicioAuditoria
{
    public const string MensajeUsuarioInvalido = "El filtro «usuarioId» debe ser un número mayor que cero.";

    public const string MensajeEntidadInvalida = "El filtro «entidad» no es válido. Usa SolicitudPermiso, Documento o Usuario.";

    /// <summary>JSON compacto y con tildes legibles (sin esto "Aprobación" quedaría "Aprobación").</summary>
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private readonly CoreDbContext _db;
    private readonly IReloj _reloj;

    public ServicioAuditoria(CoreDbContext db, IReloj reloj)
    {
        _db = db;
        _reloj = reloj;
    }

    /// <summary>
    /// Agrega el registro al contexto, <b>sin guardarlo</b>. Lo guarda el servicio que hace el cambio,
    /// en su mismo SaveChanges: así no puede quedar un cambio sin su registro ni un registro sin su cambio.
    /// </summary>
    /// <param name="actor">Quién hizo el cambio.</param>
    /// <param name="accion">Una de <see cref="AccionAuditoria"/>.</param>
    /// <param name="entidad">Una de <see cref="EntidadAuditada"/>.</param>
    /// <param name="entidadId">El id del dato afectado.</param>
    /// <param name="anterior">Solo los campos que cambian, como estaban (por ejemplo <c>new { Rol = "Estandar" }</c>). null = no existía.</param>
    /// <param name="nuevo">Solo los campos que cambian, como quedan. null = deja de existir.</param>
    public void Registrar(Usuario actor, string accion, string entidad, int entidadId, object? anterior, object? nuevo)
    {
        _db.RegistrosAuditoria.Add(new RegistroAuditoria
        {
            UsuarioId = actor.Id,
            UsuarioCorreo = actor.Correo,
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId,
            Fecha = _reloj.AhoraUtc,
            ValorAnterior = AJson(anterior),
            ValorNuevo = AJson(nuevo),
        });
    }

    /// <summary>
    /// El historial, del más nuevo al más viejo (RF-AUD-07). Cada filtro en null no filtra.
    /// Un usuarioId menor o igual a cero, o una entidad que no se audita, es un error de validación (RD-07).
    /// </summary>
    public async Task<Resultado<IReadOnlyList<RegistroAuditoriaRespuesta>>> ListarAsync(int? usuarioId, string? entidad, RangoFechas rango)
    {
        if (usuarioId is <= 0)
        {
            return Resultado<IReadOnlyList<RegistroAuditoriaRespuesta>>.Error(TipoError.Validacion, MensajeUsuarioInvalido);
        }

        string? entidadFiltro = null;
        if (!string.IsNullOrWhiteSpace(entidad))
        {
            // Se acepta sin importar mayúsculas ("documento"), pero se filtra con el nombre exacto.
            entidadFiltro = EntidadAuditada.Todas.FirstOrDefault(e => string.Equals(e, entidad.Trim(), StringComparison.OrdinalIgnoreCase));
            if (entidadFiltro is null)
            {
                return Resultado<IReadOnlyList<RegistroAuditoriaRespuesta>>.Error(TipoError.Validacion, MensajeEntidadInvalida);
            }
        }

        var consulta = _db.RegistrosAuditoria.AsNoTracking();
        if (usuarioId is not null)
        {
            consulta = consulta.Where(r => r.UsuarioId == usuarioId.Value);
        }

        if (entidadFiltro is not null)
        {
            consulta = consulta.Where(r => r.Entidad == entidadFiltro);
        }

        // "desde" y "hasta" son inclusivos: hasta=2026-11-30 abarca todo ese día (ver RangoFechas).
        if (rango.DesdeUtc is not null)
        {
            var desde = rango.DesdeUtc.Value;
            consulta = consulta.Where(r => r.Fecha >= desde);
        }

        if (rango.HastaExclusivoUtc is not null)
        {
            var hastaExclusivo = rango.HastaExclusivoUtc.Value;
            consulta = consulta.Where(r => r.Fecha < hastaExclusivo);
        }

        var registros = await consulta
            .OrderByDescending(r => r.Fecha)
            .ThenByDescending(r => r.Id)
            .Select(r => new RegistroAuditoriaRespuesta(
                r.Id, r.UsuarioId, r.UsuarioCorreo, r.Accion, r.Entidad, r.EntidadId, r.Fecha, r.ValorAnterior, r.ValorNuevo))
            .ToListAsync();

        return Resultado<IReadOnlyList<RegistroAuditoriaRespuesta>>.Ok(registros);
    }

    /// <summary>null se guarda como "{}": así ValorAnterior y ValorNuevo nunca quedan vacíos (RF-AUD-01).</summary>
    private static string AJson(object? valor) => valor is null ? "{}" : JsonSerializer.Serialize(valor, OpcionesJson);
}
