namespace SaveStock.Core.Auditoria;

/// <summary>
/// Un cambio del historial de auditoría (RF-AUD-01): quién actuó, qué hizo, sobre qué entidad, cuándo,
/// y qué había antes y después. Todos los setters son <c>init</c>: una vez creado, el código no puede
/// cambiarlo, y no existe ninguna operación que lo edite o lo borre (RF-AUD-06).
/// </summary>
public class RegistroAuditoria
{
    public const int LargoMaximoAccion = 50;
    public const int LargoMaximoEntidad = 30;

    public int Id { get; init; }

    /// <summary>El usuario que hizo el cambio.</summary>
    public int UsuarioId { get; init; }

    /// <summary>Copia del correo de quien actuó en ese momento: se puede leer aunque después cambie.</summary>
    public string UsuarioCorreo { get; init; } = string.Empty;

    /// <summary>Qué se hizo, por ejemplo "CambiarRol". Los valores posibles están en <see cref="AccionAuditoria"/>.</summary>
    public string Accion { get; init; } = string.Empty;

    /// <summary>Sobre qué tipo de dato: "SolicitudPermiso", "Documento" o "Usuario" (<see cref="EntidadAuditada"/>).</summary>
    public string Entidad { get; init; } = string.Empty;

    /// <summary>El id del dato afectado dentro de su entidad.</summary>
    public int EntidadId { get; init; }

    /// <summary>Cuándo pasó, en UTC (RD-11).</summary>
    public DateTime Fecha { get; init; }

    /// <summary>JSON con los campos que cambian, como estaban antes. "{}" si el dato no existía.</summary>
    public string ValorAnterior { get; init; } = "{}";

    /// <summary>JSON con los campos que cambian, como quedaron. "{}" si el dato deja de existir.</summary>
    public string ValorNuevo { get; init; } = "{}";
}
