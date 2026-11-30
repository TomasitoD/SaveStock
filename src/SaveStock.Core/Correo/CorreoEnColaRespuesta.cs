namespace SaveStock.Core.Correo;

/// <summary>
/// Lo que ve el Administrador de cada correo de la cola (RF-NOT-11). Es un DTO aparte de la entidad a
/// propósito: nunca lleva el cuerpo, porque ahí van los enlaces de activación y los códigos de recuperación.
/// </summary>
/// <param name="FechaUltimoIntento">Vacía si el enviador todavía no lo intentó.</param>
/// <param name="FechaEnvio">Solo tiene valor si el correo se envió.</param>
/// <param name="UltimoError">Motivo del último fallo, sin credenciales; vacío si se envió.</param>
public record CorreoEnColaRespuesta(
    int Id,
    string Destinatario,
    string Asunto,
    EstadoCorreo Estado,
    int Intentos,
    DateTime FechaCreacion,
    DateTime? FechaUltimoIntento,
    DateTime? FechaEnvio,
    string? UltimoError);
