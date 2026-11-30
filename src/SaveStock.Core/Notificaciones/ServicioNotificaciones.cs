using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Correo;
using SaveStock.Core.Datos;

namespace SaveStock.Core.Notificaciones;

/// <summary>Lo que se muestra de una notificación en la bandeja (RF-NOT-04).</summary>
public record NotificacionRespuesta(int Id, string Titulo, string Mensaje, bool Leida, DateTime FechaCreacion);

/// <summary>La preferencia de correo del usuario (RF-NOT-07).</summary>
public record PreferenciaNotificacionesRespuesta(bool RecibirPorCorreo);

/// <summary>
/// Notificaciones, pieza 4 del Core (RF-NOT-01 a RF-NOT-07). Cada aviso sale por dos canales: queda
/// en la bandeja interna del usuario y, si no desactivó el correo, se encola un correo con el mismo
/// título y mensaje (RF-NOT-06). El correo solo se encola: lo envía SaveStock.Enviador (RF-NOT-08).
/// Cada usuario ve y marca solo sus notificaciones; eso se verifica aquí (RD-06).
/// </summary>
public class ServicioNotificaciones
{
    public const string MensajeNoExiste = "No existe una notificación con ese id.";
    public const string MensajeUsuarioNoExiste = "No existe el usuario.";
    public const string MensajePreferenciaObligatoria = "Indica «recibirPorCorreo» con true o false.";

    private readonly CoreDbContext _db;
    private readonly ICorreoCola _correoCola;
    private readonly IReloj _reloj;

    public ServicioNotificaciones(CoreDbContext db, ICorreoCola correoCola, IReloj reloj)
    {
        _db = db;
        _correoCola = correoCola;
        _reloj = reloj;
    }

    /// <summary>
    /// Notifica a un usuario (RF-NOT-02, RF-NOT-03). Si el usuario no existe no hace nada: el aviso
    /// es una consecuencia de otra operación, que ya terminó bien, y no debe hacerla fallar. Si está
    /// desactivado tampoco recibe nada (lo decide <see cref="NotificarAUsuarioAsync"/>).
    /// </summary>
    public async Task NotificarAsync(int usuarioId, string titulo, string mensaje)
    {
        var usuario = await _db.Usuarios.FindAsync(usuarioId);
        if (usuario is null)
        {
            return;
        }

        await NotificarAUsuarioAsync(usuario, titulo, mensaje);
    }

    /// <summary>
    /// Notifica a cada Administrador activo (RF-NOT-01). Uno desactivado no recibe nada: la consulta
    /// los trae a todos y <see cref="NotificarAUsuarioAsync"/> descarta a los desactivados.
    /// </summary>
    /// <param name="excepto">
    /// El id de un usuario que no debe recibir el aviso, o null para avisar a todos. Se usa para no
    /// avisarle a un Administrador de la solicitud que él mismo creó (hallazgo H4).
    /// </param>
    public async Task NotificarAdministradoresAsync(string titulo, string mensaje, int? excepto = null)
    {
        var administradores = await _db.Usuarios
            .Where(u => u.Rol == Rol.Administrador && u.Id != excepto)
            .OrderBy(u => u.Id)
            .ToListAsync();

        foreach (var administrador in administradores)
        {
            await NotificarAUsuarioAsync(administrador, titulo, mensaje);
        }
    }

    /// <summary>
    /// Las notificaciones del usuario, de la más nueva a la más vieja (RF-NOT-04). Nunca las de otro.
    /// </summary>
    /// <param name="soloNoLeidas">true: solo las que todavía no marcó como leídas.</param>
    public async Task<IReadOnlyList<NotificacionRespuesta>> ListarAsync(Usuario usuario, bool soloNoLeidas)
    {
        var consulta = _db.Notificaciones
            .AsNoTracking()
            .Where(n => n.UsuarioId == usuario.Id);

        if (soloNoLeidas)
        {
            consulta = consulta.Where(n => !n.Leida);
        }

        var notificaciones = await consulta
            .OrderByDescending(n => n.FechaCreacion)
            .ThenByDescending(n => n.Id)
            .ToListAsync();

        return notificaciones.Select(ARespuesta).ToList();
    }

    /// <summary>
    /// Marca como leída una notificación propia (RF-NOT-05). Marcarla otra vez no cambia nada. La de
    /// otro usuario responde lo mismo que una que no existe, para no revelar que existe (RD-06).
    /// </summary>
    public async Task<Resultado<NotificacionRespuesta>> MarcarLeidaAsync(Usuario usuario, int idNotificacion)
    {
        var notificacion = await _db.Notificaciones
            .SingleOrDefaultAsync(n => n.Id == idNotificacion && n.UsuarioId == usuario.Id);

        if (notificacion is null)
        {
            return Resultado<NotificacionRespuesta>.Error(TipoError.NoEncontrado, MensajeNoExiste);
        }

        if (!notificacion.Leida)
        {
            notificacion.Leida = true;
            notificacion.FechaLectura = _reloj.AhoraUtc;
            await _db.SaveChangesAsync();
        }

        return Resultado<NotificacionRespuesta>.Ok(ARespuesta(notificacion));
    }

    /// <summary>Si el usuario recibe sus notificaciones también por correo (RF-NOT-07).</summary>
    public async Task<Resultado<PreferenciaNotificacionesRespuesta>> ConsultarPreferenciaAsync(Usuario usuario)
    {
        var guardado = await _db.Usuarios.FindAsync(usuario.Id);
        if (guardado is null)
        {
            return Resultado<PreferenciaNotificacionesRespuesta>.Error(TipoError.NoEncontrado, MensajeUsuarioNoExiste);
        }

        return Resultado<PreferenciaNotificacionesRespuesta>.Ok(new PreferenciaNotificacionesRespuesta(guardado.RecibirNotificacionesPorCorreo));
    }

    /// <summary>
    /// Activa o desactiva el correo de las notificaciones (RF-NOT-07). Sin valor se rechaza (RD-07).
    /// Solo afecta a las notificaciones: los correos de activación y recuperación se encolan siempre.
    /// </summary>
    public async Task<Resultado<PreferenciaNotificacionesRespuesta>> CambiarPreferenciaAsync(Usuario usuario, bool? recibirPorCorreo)
    {
        if (recibirPorCorreo is null)
        {
            return Resultado<PreferenciaNotificacionesRespuesta>.Error(TipoError.Validacion, MensajePreferenciaObligatoria);
        }

        var guardado = await _db.Usuarios.FindAsync(usuario.Id);
        if (guardado is null)
        {
            return Resultado<PreferenciaNotificacionesRespuesta>.Error(TipoError.NoEncontrado, MensajeUsuarioNoExiste);
        }

        guardado.RecibirNotificacionesPorCorreo = recibirPorCorreo.Value;
        await _db.SaveChangesAsync();
        return Resultado<PreferenciaNotificacionesRespuesta>.Ok(new PreferenciaNotificacionesRespuesta(guardado.RecibirNotificacionesPorCorreo));
    }

    /// <summary>
    /// Crea la notificación y, si el usuario no desactivó el correo, encola uno con el mismo título y
    /// mensaje (RF-NOT-06, RF-NOT-07). EncolarAsync usa este mismo CoreDbContext y llama a
    /// SaveChanges, así que la notificación y su correo se guardan juntos.
    /// Todos los avisos pasan por aquí, así que la regla "un usuario desactivado no recibe
    /// notificaciones ni correos" vive solo en este lugar y la cumplen todos los eventos.
    /// </summary>
    private async Task NotificarAUsuarioAsync(Usuario usuario, string titulo, string mensaje)
    {
        if (!usuario.Activo)
        {
            return;
        }

        _db.Notificaciones.Add(new Notificacion
        {
            UsuarioId = usuario.Id,
            Titulo = titulo,
            Mensaje = mensaje,
            Leida = false,
            FechaCreacion = _reloj.AhoraUtc,
        });

        if (usuario.RecibirNotificacionesPorCorreo)
        {
            await _correoCola.EncolarAsync(usuario.Correo, titulo, mensaje);
        }
        else
        {
            await _db.SaveChangesAsync();
        }
    }

    private static NotificacionRespuesta ARespuesta(Notificacion notificacion) => new(
        notificacion.Id,
        notificacion.Titulo,
        notificacion.Mensaje,
        notificacion.Leida,
        notificacion.FechaCreacion);
}
