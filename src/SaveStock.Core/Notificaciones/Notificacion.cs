using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Core.Notificaciones;

/// <summary>
/// Un aviso en la bandeja interna de un usuario (RF-NOT-04). Se crea por un evento del sistema
/// (una solicitud de permiso, su resolución o una orden recibida) y el usuario la marca como leída.
/// </summary>
public class Notificacion
{
    public const int LargoMaximoTitulo = 200;
    public const int LargoMaximoMensaje = 1000;

    public int Id { get; set; }

    /// <summary>A quién va dirigida: solo ese usuario la ve y la marca (RD-06).</summary>
    public int UsuarioId { get; set; }

    public Usuario? Usuario { get; set; }

    /// <summary>Título corto; también es el asunto del correo (RF-NOT-06).</summary>
    public string Titulo { get; set; } = string.Empty;

    /// <summary>Texto del aviso; también es el cuerpo del correo (RF-NOT-06).</summary>
    public string Mensaje { get; set; } = string.Empty;

    public bool Leida { get; set; }

    /// <summary>Cuándo se creó, en UTC (RD-11).</summary>
    public DateTime FechaCreacion { get; set; }

    /// <summary>Cuándo se marcó como leída, en UTC. null mientras no se lea (RF-NOT-05).</summary>
    public DateTime? FechaLectura { get; set; }
}
