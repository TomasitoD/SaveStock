namespace SaveStock.Core.Auditoria;

/// <summary>
/// Las entidades del Core que se auditan. Solo del Core: el Core no conoce las de Inventario (RD-03).
/// </summary>
public static class EntidadAuditada
{
    public const string SolicitudPermiso = nameof(SolicitudPermiso);
    public const string Documento = nameof(Documento);
    public const string Usuario = nameof(Usuario);

    /// <summary>Los valores que acepta el filtro "entidad" de la consulta (RF-AUD-07).</summary>
    public static readonly IReadOnlyList<string> Todas = [SolicitudPermiso, Documento, Usuario];
}
