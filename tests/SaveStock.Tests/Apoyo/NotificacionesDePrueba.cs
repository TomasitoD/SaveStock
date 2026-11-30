using SaveStock.Core.Comun;
using SaveStock.Core.Correo;
using SaveStock.Core.Datos;
using SaveStock.Core.Notificaciones;

namespace SaveStock.Tests.Apoyo;

/// <summary>
/// Arma un <see cref="ServicioNotificaciones"/> real para las pruebas que construyen servicios a mano.
/// Usa el mismo contexto para las notificaciones y la cola de correos, igual que en una petición web.
/// </summary>
public static class NotificacionesDePrueba
{
    public static ServicioNotificaciones Crear(CoreDbContext contexto, IReloj reloj) =>
        new(contexto, new CorreoCola(contexto, reloj), reloj);
}
