using System.Globalization;

namespace SaveStock.Core.Comun;

/// <summary>
/// Rango de fechas de un filtro (reportes e historial). "desde" y "hasta" son días AAAA-MM-DD en UTC
/// y los dos son inclusivos: hasta=2026-11-30 abarca todo el 30 de noviembre (RD-11).
/// Para filtrar se usa Fecha &gt;= DesdeUtc y Fecha &lt; HastaExclusivoUtc (el día siguiente a "hasta").
/// Un extremo en null significa "sin límite" de ese lado.
/// </summary>
public record RangoFechas(DateTime? DesdeUtc, DateTime? HastaExclusivoUtc)
{
    public const string Formato = "yyyy-MM-dd";

    public const string MensajeDesdeInvalida = "La fecha «desde» no es válida. Usa el formato AAAA-MM-DD.";
    public const string MensajeHastaInvalida = "La fecha «hasta» no es válida. Usa el formato AAAA-MM-DD.";
    public const string MensajeRangoInvertido = "La fecha «desde» no puede ser posterior a «hasta».";

    /// <summary>Rango sin límites: abarca todo.</summary>
    public static readonly RangoFechas Todo = new(null, null);

    /// <summary>
    /// Convierte los textos de la petición en un rango. Vacío o null = sin límite de ese lado.
    /// Responde un error de validación (400) si una fecha no tiene el formato o si desde &gt; hasta (RD-07).
    /// </summary>
    public static Resultado<RangoFechas> Crear(string? desde, string? hasta)
    {
        DateTime? desdeUtc = null;
        DateTime? hastaExclusivoUtc = null;

        if (!string.IsNullOrWhiteSpace(desde))
        {
            if (!DateTime.TryParseExact(desde.Trim(), Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            {
                return Resultado<RangoFechas>.Error(TipoError.Validacion, MensajeDesdeInvalida);
            }

            desdeUtc = DateTime.SpecifyKind(dia, DateTimeKind.Utc);
        }

        if (!string.IsNullOrWhiteSpace(hasta))
        {
            if (!DateTime.TryParseExact(hasta.Trim(), Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            {
                return Resultado<RangoFechas>.Error(TipoError.Validacion, MensajeHastaInvalida);
            }

            // El 9999-12-31 no tiene "día siguiente" en DateTime: incluirlo completo es lo mismo que
            // no poner límite superior (hallazgo H1).
            hastaExclusivoUtc = dia.Date == DateTime.MaxValue.Date
                ? null
                : DateTime.SpecifyKind(dia, DateTimeKind.Utc).AddDays(1);
        }

        if (desdeUtc is not null && hastaExclusivoUtc is not null && desdeUtc >= hastaExclusivoUtc)
        {
            return Resultado<RangoFechas>.Error(TipoError.Validacion, MensajeRangoInvertido);
        }

        return Resultado<RangoFechas>.Ok(new RangoFechas(desdeUtc, hastaExclusivoUtc));
    }
}
