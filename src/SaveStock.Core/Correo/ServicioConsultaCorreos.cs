using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.Datos;

namespace SaveStock.Core.Correo;

/// <summary>
/// Consulta de la cola de correos para el Administrador (RF-NOT-11). Solo lee: no envía ni cambia nada.
/// Quién puede llamarla no se decide aquí: lo declara Permisos y lo aplica la Web (RD-06).
/// </summary>
public class ServicioConsultaCorreos
{
    public static readonly string MensajeEstadoInvalido =
        $"El estado no es válido. Estados válidos: {string.Join(", ", Enum.GetNames<EstadoCorreo>())}.";

    private readonly CoreDbContext _db;

    public ServicioConsultaCorreos(CoreDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Los correos de la cola, del más nuevo al más viejo. Si <paramref name="estadoTexto"/> viene vacío
    /// devuelve todos; si no, solo los de ese estado (por ejemplo "Fallido").
    /// </summary>
    public async Task<Resultado<IReadOnlyList<CorreoEnColaRespuesta>>> ListarAsync(string? estadoTexto)
    {
        var consulta = _db.CorreosEnCola.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(estadoTexto))
        {
            var estado = LeerEstado(estadoTexto);
            if (estado is null)
            {
                return Resultado<IReadOnlyList<CorreoEnColaRespuesta>>.Error(TipoError.Validacion, MensajeEstadoInvalido);
            }

            consulta = consulta.Where(c => c.Estado == estado.Value);
        }

        // La proyección se hace en la consulta: el cuerpo ni siquiera se lee de la base.
        // Los ids crecen con cada correo encolado, así que desempatan dos correos de la misma fecha.
        var correos = await consulta
            .OrderByDescending(c => c.FechaCreacion)
            .ThenByDescending(c => c.Id)
            .Select(c => new CorreoEnColaRespuesta(
                c.Id,
                c.Destinatario,
                c.Asunto,
                c.Estado,
                c.Intentos,
                c.FechaCreacion,
                c.FechaUltimoIntento,
                c.FechaEnvio,
                c.UltimoError))
            .ToListAsync();

        return Resultado<IReadOnlyList<CorreoEnColaRespuesta>>.Ok(correos);
    }

    /// <summary>
    /// Convierte el texto en un <see cref="EstadoCorreo"/> sin importar mayúsculas. Solo acepta los
    /// nombres; un número como "3" o cualquier otro texto da null.
    /// </summary>
    private static EstadoCorreo? LeerEstado(string estadoTexto)
    {
        var texto = estadoTexto.Trim();
        foreach (var estado in Enum.GetValues<EstadoCorreo>())
        {
            if (string.Equals(estado.ToString(), texto, StringComparison.OrdinalIgnoreCase))
            {
                return estado;
            }
        }

        return null;
    }
}
