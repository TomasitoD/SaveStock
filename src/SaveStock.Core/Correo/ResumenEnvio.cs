namespace SaveStock.Core.Correo;

/// <summary>
/// Lo que pasó en una pasada del procesador de la cola.
/// </summary>
/// <param name="Enviados">Correos que salieron en esta pasada.</param>
/// <param name="Fallidos">Correos que no se pudieron enviar en esta pasada (cada uno quedó Pendiente o Fallido).</param>
/// <param name="Pendientes">Correos que quedan en Pendiente al terminar (incluye los que fallaron y todavía tienen intentos).</param>
/// <param name="Fallos">Detalle de cada fallo, para mostrarlo en la consola.</param>
public record ResumenEnvio(int Enviados, int Fallidos, int Pendientes, IReadOnlyList<FalloEnvio> Fallos);

/// <summary>Un correo que no se pudo enviar, el motivo (sin credenciales) y cómo quedó.</summary>
/// <param name="Intentos">Intentos que lleva el correo contando este.</param>
/// <param name="Estado">
/// Pendiente si todavía le quedan intentos (se reintenta en la próxima ejecución);
/// Fallido si llegó a <see cref="ProcesadorColaCorreos.MaximoIntentos"/> y ya no se vuelve a tomar (RF-NOT-10).
/// </param>
public record FalloEnvio(int CorreoId, string Destinatario, string Error, int Intentos, EstadoCorreo Estado);
