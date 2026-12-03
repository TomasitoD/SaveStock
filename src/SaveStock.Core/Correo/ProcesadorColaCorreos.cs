using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.Datos;

namespace SaveStock.Core.Correo;

/// <summary>
/// Envía los correos Pendientes de la cola (RF-NOT-09). Cada correo se reclama de forma atómica
/// antes de enviarlo, así que ejecutar el procesador dos veces, o dos procesadores a la vez,
/// no manda el mismo correo dos veces (RF-NOT-12). Un correo que falla se reintenta en las
/// próximas ejecuciones hasta <see cref="MaximoIntentos"/> veces; después queda Fallido (RF-NOT-10).
/// Un correo que quedó en Enviando porque el enviador se cortó vuelve a la cola pasado
/// <see cref="TiempoLimiteEnviando"/> (#34).
/// </summary>
public class ProcesadorColaCorreos
{
    /// <summary>Largo máximo del mensaje que se guarda en UltimoError.</summary>
    public const int LargoMaximoError = 200;

    /// <summary>
    /// Cuántas veces se intenta enviar un correo antes de darlo por Fallido (RF-NOT-10).
    /// Cada ejecución del enviador hace como máximo un intento por correo.
    /// </summary>
    public const int MaximoIntentos = 3;

    /// <summary>
    /// Cuánto puede estar un correo en Enviando antes de darlo por interrumpido (#34). Un envío por
    /// SMTP tarda segundos; si pasó este tiempo, el enviador que lo reclamó se cortó (Ctrl+C, caída).
    /// </summary>
    public static readonly TimeSpan TiempoLimiteEnviando = TimeSpan.FromMinutes(10);

    /// <summary>Lo que queda en UltimoError de un correo que se recuperó de Enviando.</summary>
    public const string MensajeEnvioInterrumpido = "El envío se interrumpió antes de terminar.";

    private readonly CoreDbContext _db;
    private readonly IEnviadorCorreo _enviador;
    private readonly IReloj _reloj;

    public ProcesadorColaCorreos(CoreDbContext db, IEnviadorCorreo enviador, IReloj reloj)
    {
        _db = db;
        _enviador = enviador;
        _reloj = reloj;
    }

    /// <summary>
    /// Hace una pasada por la cola: intenta enviar cada correo que estaba Pendiente al empezar.
    /// Un correo que falla vuelve a Pendiente y se reintenta en la próxima ejecución, no en esta;
    /// si con ese fallo llegó a <see cref="MaximoIntentos"/>, queda Fallido y no se vuelve a tomar.
    /// </summary>
    public async Task<ResumenEnvio> ProcesarAsync(CancellationToken cancelacion = default)
    {
        await RecuperarInterrumpidosAsync(cancelacion);

        var idsPendientes = await _db.CorreosEnCola
            .Where(c => c.Estado == EstadoCorreo.Pendiente)
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .ToListAsync(cancelacion);

        var enviados = 0;
        var fallos = new List<FalloEnvio>();

        foreach (var id in idsPendientes)
        {
            if (!await ReclamarAsync(id, cancelacion))
            {
                // Otro enviador ya lo tomó (o ya se envió): no se toca.
                continue;
            }

            var correo = await _db.CorreosEnCola.AsNoTracking().SingleAsync(c => c.Id == id, cancelacion);

            try
            {
                await _enviador.EnviarAsync(correo.Destinatario, correo.Asunto, correo.Cuerpo, cancelacion);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
            {
                var error = ResumirError(ex);
                var intentos = correo.Intentos + 1;
                var estado = intentos >= MaximoIntentos ? EstadoCorreo.Fallido : EstadoCorreo.Pendiente;
                await RegistrarFalloAsync(id, intentos, estado, error);
                fallos.Add(new FalloEnvio(id, correo.Destinatario, error, intentos, estado));
                continue;
            }

            await MarcarEnviadoAsync(id);
            enviados++;
        }

        var pendientes = await _db.CorreosEnCola.CountAsync(c => c.Estado == EstadoCorreo.Pendiente, cancelacion);

        return new ResumenEnvio(enviados, fallos.Count, pendientes, fallos);
    }

    /// <summary>
    /// Devuelve a la cola los correos que quedaron en Enviando porque el enviador que los reclamó se
    /// interrumpió (#34). Solo toma los que llevan más de <see cref="TiempoLimiteEnviando"/> desde que se
    /// reclamaron, así no le quita un correo a otro enviador que lo está mandando ahora mismo.
    /// El intento cortado cuenta como intento: si con él llega a <see cref="MaximoIntentos"/>, queda
    /// Fallido; si no, vuelve a Pendiente y se envía en esta misma ejecución.
    /// </summary>
    private async Task RecuperarInterrumpidosAsync(CancellationToken cancelacion)
    {
        var limite = _reloj.AhoraUtc - TiempoLimiteEnviando;

        // La hora del reclamo está en FechaUltimoIntento. Un correo reclamado antes de este cambio puede
        // no tenerla; en ese caso se usa la fecha en que se encoló.
        var interrumpidos = _db.CorreosEnCola
            .Where(c => c.Estado == EstadoCorreo.Enviando && (c.FechaUltimoIntento ?? c.FechaCreacion) < limite);

        // Primero los que ya no tienen intentos: quedan Fallido.
        await interrumpidos
            .Where(c => c.Intentos + 1 >= MaximoIntentos)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Estado, EstadoCorreo.Fallido)
                .SetProperty(c => c.Intentos, c => c.Intentos + 1)
                .SetProperty(c => c.UltimoError, MensajeEnvioInterrumpido), cancelacion);

        // Los demás vuelven a Pendiente.
        await interrumpidos
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Estado, EstadoCorreo.Pendiente)
                .SetProperty(c => c.Intentos, c => c.Intentos + 1)
                .SetProperty(c => c.UltimoError, MensajeEnvioInterrumpido), cancelacion);
    }

    /// <summary>
    /// Pasa el correo de Pendiente a Enviando en un solo UPDATE con la condición Estado = Pendiente,
    /// y anota la hora en FechaUltimoIntento (con ella se detecta un envío interrumpido, #34).
    /// Si otro proceso lo reclamó primero, el UPDATE no afecta ninguna fila y devuelve false.
    /// </summary>
    private async Task<bool> ReclamarAsync(int id, CancellationToken cancelacion)
    {
        var ahora = _reloj.AhoraUtc;
        var filas = await _db.CorreosEnCola
            .Where(c => c.Id == id && c.Estado == EstadoCorreo.Pendiente)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Estado, EstadoCorreo.Enviando)
                .SetProperty(c => c.FechaUltimoIntento, ahora), cancelacion);

        return filas == 1;
    }

    private async Task MarcarEnviadoAsync(int id)
    {
        var ahora = _reloj.AhoraUtc;

        // Sin token de cancelación: el correo ya salió, así que hay que registrarlo sí o sí.
        await _db.CorreosEnCola
            .Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Estado, EstadoCorreo.Enviado)
                .SetProperty(c => c.FechaEnvio, ahora)
                .SetProperty(c => c.FechaUltimoIntento, ahora)
                .SetProperty(c => c.UltimoError, (string?)null));
    }

    /// <summary>
    /// Guarda el intento fallido: suma el intento, la hora y el motivo, y deja el correo Pendiente
    /// (se reintenta en la próxima ejecución) o Fallido (ya no se vuelve a tomar).
    /// Los intentos y el estado nuevo ya vienen calculados: este proceso reclamó el correo (está
    /// Enviando), así que nadie más lo cambió desde que se leyó. La condición Estado = Enviando lo
    /// asegura: solo se actualiza el correo que este proceso tiene reclamado.
    /// </summary>
    private async Task RegistrarFalloAsync(int id, int intentos, EstadoCorreo estado, string error)
    {
        var ahora = _reloj.AhoraUtc;

        await _db.CorreosEnCola
            .Where(c => c.Id == id && c.Estado == EstadoCorreo.Enviando)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Estado, estado)
                .SetProperty(c => c.Intentos, intentos)
                .SetProperty(c => c.FechaUltimoIntento, ahora)
                .SetProperty(c => c.UltimoError, error));
    }

    /// <summary>
    /// Mensaje corto para UltimoError. Solo se confía en el texto de ErrorEnvioCorreoException
    /// (lo arma el enviador sin credenciales); de cualquier otra excepción se guarda solo su tipo.
    /// </summary>
    private static string ResumirError(Exception ex)
    {
        var mensaje = ex is ErrorEnvioCorreoException
            ? ex.Message
            : $"Error inesperado al enviar el correo ({ex.GetType().Name}).";

        return mensaje.Length <= LargoMaximoError ? mensaje : mensaje[..LargoMaximoError];
    }
}
