using SaveStock.Core.GestionPermisos;

namespace SaveStock.Core.ControlAcceso.Autorizacion;

/// <summary>
/// EL único lugar donde se lee qué rol exige cada operación (RF-CA-05).
/// La Web lo aplica del lado del servidor en cada endpoint (RD-06).
/// </summary>
public static class Permisos
{
    public static readonly IReadOnlyDictionary<Operacion, NivelAcceso> PorOperacion = new Dictionary<Operacion, NivelAcceso>
    {
        [Operacion.Salud] = NivelAcceso.Publico,

        [Operacion.Registrar] = NivelAcceso.Publico,
        [Operacion.ActivarCuenta] = NivelAcceso.Publico,
        [Operacion.ReenviarActivacion] = NivelAcceso.Publico,
        [Operacion.IniciarSesion] = NivelAcceso.Publico,
        [Operacion.IniciarRecuperacion] = NivelAcceso.Publico,
        [Operacion.RestablecerContrasena] = NivelAcceso.Publico,

        [Operacion.ConsultarUsuarioActual] = NivelAcceso.Autenticado,
        [Operacion.CerrarSesion] = NivelAcceso.Autenticado,
        [Operacion.CambiarContrasena] = NivelAcceso.Autenticado,
        [Operacion.CrearSolicitudPermiso] = NivelAcceso.Autenticado,
        [Operacion.ConsultarCatalogoPermisos] = NivelAcceso.Autenticado,
        [Operacion.ConsultarMisSolicitudesPermiso] = NivelAcceso.Autenticado,

        // Inventario: exigen sesión; el rol de cada cambio de estado lo decide su máquina de estados,
        // y recibir una orden también exige el permiso (RF-NEG-06).
        [Operacion.CrearOrdenDeCompra] = NivelAcceso.Autenticado,
        [Operacion.ListarOrdenesDeCompra] = NivelAcceso.Autenticado,
        [Operacion.ConsultarOrdenDeCompra] = NivelAcceso.Autenticado,
        [Operacion.EnviarOrdenDeCompra] = NivelAcceso.Autenticado,
        [Operacion.RecibirOrdenDeCompra] = NivelAcceso.Autenticado,
        [Operacion.CancelarOrdenDeCompra] = NivelAcceso.Autenticado,
        [Operacion.ConsultarTotalEnDolares] = NivelAcceso.Autenticado,

        // Catálogo de productos (#99): cualquier usuario con sesión lo consulta (RF-NEG-10);
        // solo un Administrador crea, edita o elimina productos (RF-NEG-11 a RF-NEG-13).
        [Operacion.ListarProductos] = NivelAcceso.Autenticado,
        [Operacion.ConsultarProducto] = NivelAcceso.Autenticado,
        [Operacion.CrearProducto] = NivelAcceso.Administrador,
        [Operacion.EditarProducto] = NivelAcceso.Administrador,
        [Operacion.EliminarProducto] = NivelAcceso.Administrador,

        // Proveedores (#121): sus datos y costos son solo del Administrador (RF-NEG-15, RF-NEG-16).
        // Las opciones sin costos las usa cualquier usuario con sesión al crear una orden (RF-NEG-17).
        [Operacion.ListarProveedores] = NivelAcceso.Administrador,
        [Operacion.ConsultarProveedor] = NivelAcceso.Administrador,
        [Operacion.CrearProveedor] = NivelAcceso.Administrador,
        [Operacion.EditarProveedor] = NivelAcceso.Administrador,
        [Operacion.EliminarProveedor] = NivelAcceso.Administrador,
        [Operacion.GuardarProductoDeProveedor] = NivelAcceso.Administrador,
        [Operacion.QuitarProductoDeProveedor] = NivelAcceso.Administrador,
        [Operacion.ConsultarOpcionesProveedores] = NivelAcceso.Autenticado,

        // Documentos: exigen sesión; que sea el dueño o un Administrador lo verifica ServicioDocumentos (RF-DOC-03).
        [Operacion.SubirDocumento] = NivelAcceso.Autenticado,
        [Operacion.ListarDocumentos] = NivelAcceso.Autenticado,
        [Operacion.ConsultarDocumento] = NivelAcceso.Autenticado,
        [Operacion.DescargarDocumento] = NivelAcceso.Autenticado,
        [Operacion.EliminarDocumento] = NivelAcceso.Autenticado,

        // Reportes (#72): exigen sesión; que un Estándar vea solo lo suyo lo aplica cada servicio de reportes (RF-REP-04).
        [Operacion.ConsultarReporteSolicitudesPermiso] = NivelAcceso.Autenticado,
        [Operacion.ConsultarReporteComprasPorProveedor] = NivelAcceso.Autenticado,

        // #123: compras y ventas las ve cualquiera con sesión (un Estándar solo lo suyo, lo filtra el
        // servicio); el reporte general con la ganancia del negocio es solo para el Administrador (RF-REP-08).
        [Operacion.ConsultarReporteCompras] = NivelAcceso.Autenticado,
        [Operacion.ConsultarReporteVentas] = NivelAcceso.Autenticado,
        [Operacion.ConsultarReporteGeneral] = NivelAcceso.Administrador,

        // Notificaciones (#70): exigen sesión; que cada uno vea y marque solo las suyas lo verifica
        // ServicioNotificaciones (RF-NOT-04, RF-NOT-05).
        [Operacion.ConsultarNotificaciones] = NivelAcceso.Autenticado,
        [Operacion.MarcarNotificacionLeida] = NivelAcceso.Autenticado,
        [Operacion.ConsultarPreferenciaNotificaciones] = NivelAcceso.Autenticado,
        [Operacion.CambiarPreferenciaNotificaciones] = NivelAcceso.Autenticado,

        [Operacion.ListarUsuarios] = NivelAcceso.Administrador,
        [Operacion.CambiarRol] = NivelAcceso.Administrador,
        [Operacion.DesactivarUsuario] = NivelAcceso.Administrador,
        [Operacion.ReactivarUsuario] = NivelAcceso.Administrador,
        [Operacion.ForzarRestablecimiento] = NivelAcceso.Administrador,
        [Operacion.ConsultarSolicitudesPendientes] = NivelAcceso.Administrador,
        [Operacion.AprobarSolicitudPermiso] = NivelAcceso.Administrador,
        [Operacion.RechazarSolicitudPermiso] = NivelAcceso.Administrador,
        [Operacion.ConsultarTodasLasSolicitudesPermiso] = NivelAcceso.Administrador,

        // Cola de correos (#71): solo el Administrador la consulta (RF-NOT-11).
        [Operacion.ConsultarColaCorreos] = NivelAcceso.Administrador,

        // Auditoría (#76): el historial solo lo consulta un Administrador (RF-AUD-07).
        [Operacion.ConsultarHistorialAuditoria] = NivelAcceso.Administrador,

        // Órdenes de venta (#122): cualquier usuario con sesión vende (el Estándar es el cajero).
        // Que el Estándar vea solo sus ventas lo verifica ServicioVentas (RF-NEG-22).
        [Operacion.RegistrarVenta] = NivelAcceso.Autenticado,
        [Operacion.ListarVentas] = NivelAcceso.Autenticado,
        [Operacion.ConsultarVenta] = NivelAcceso.Autenticado,
    };

    /// <summary>
    /// Qué operación de Administrador habilita cada permiso que se puede solicitar (RF-GP-05).
    /// Un usuario que tiene el permiso otorgado puede ejecutar esa operación aunque su rol no alcance.
    /// Es la única operación que se puede conceder así; las demás siguen dependiendo solo del rol.
    /// </summary>
    public static readonly IReadOnlyDictionary<PermisoSolicitable, Operacion> OperacionesPorPermiso = new Dictionary<PermisoSolicitable, Operacion>
    {
        [PermisoSolicitable.VerListadoUsuarios] = Operacion.ListarUsuarios,
        [PermisoSolicitable.RecibirOrdenesDeCompra] = Operacion.RecibirOrdenDeCompra,
    };

    /// <summary>true si alguno de los permisos otorgados habilita la operación.</summary>
    public static bool AlgunPermisoHabilita(IEnumerable<PermisoSolicitable> permisosOtorgados, Operacion operacion) =>
        permisosOtorgados.Any(permiso => OperacionesPorPermiso.TryGetValue(permiso, out var habilitada) && habilitada == operacion);

    /// <summary>
    /// Nivel que exige la operación. Si alguien agrega una operación y olvida declararla aquí,
    /// falla de forma explícita (y lo detecta la prueba de permisos).
    /// </summary>
    public static NivelAcceso NivelDe(Operacion operacion)
    {
        if (!PorOperacion.TryGetValue(operacion, out var nivel))
        {
            throw new InvalidOperationException($"La operación {operacion} no tiene un nivel de acceso declarado en Permisos.");
        }

        return nivel;
    }
}
