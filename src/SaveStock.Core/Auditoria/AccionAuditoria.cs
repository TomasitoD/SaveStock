namespace SaveStock.Core.Auditoria;

/// <summary>Las acciones que quedan en el historial (RF-AUD-02 a RF-AUD-05).</summary>
public static class AccionAuditoria
{
    // Gestión de permisos (RF-AUD-02)
    public const string AprobarSolicitudPermiso = nameof(AprobarSolicitudPermiso);
    public const string RechazarSolicitudPermiso = nameof(RechazarSolicitudPermiso);

    // Documentos (RF-AUD-03)
    public const string SubirDocumento = nameof(SubirDocumento);
    public const string EliminarDocumento = nameof(EliminarDocumento);

    // Usuarios (RF-AUD-04)
    public const string CambiarRol = nameof(CambiarRol);
    public const string DesactivarUsuario = nameof(DesactivarUsuario);
    public const string ReactivarUsuario = nameof(ReactivarUsuario);

    // Contraseñas (RF-AUD-05)
    public const string ForzarRestablecimientoContrasena = nameof(ForzarRestablecimientoContrasena);
    public const string RestablecerContrasena = nameof(RestablecerContrasena);
}
