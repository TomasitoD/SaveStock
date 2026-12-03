namespace SaveStock.Core.ControlAcceso.Autorizacion;

/// <summary>
/// Operaciones del sistema. Qué nivel de acceso exige cada una se declara en <see cref="Permisos"/>.
/// </summary>
public enum Operacion
{
    // Sistema
    Salud,

    // Registro y activación (#15)
    Registrar,
    ActivarCuenta,
    ReenviarActivacion,

    // Sesión (#16)
    IniciarSesion,
    ConsultarUsuarioActual,
    CerrarSesion,

    // Administración de usuarios (#17)
    ListarUsuarios,
    CambiarRol,
    DesactivarUsuario,
    ReactivarUsuario,

    // Contraseñas (#18)
    IniciarRecuperacion,
    RestablecerContrasena,
    CambiarContrasena,
    ForzarRestablecimiento,

    // Gestión de permisos (#40)
    CrearSolicitudPermiso,
    ConsultarMisSolicitudesPermiso,
    ConsultarSolicitudesPendientes,
    AprobarSolicitudPermiso,
    RechazarSolicitudPermiso,
    ConsultarTodasLasSolicitudesPermiso,
    ConsultarCatalogoPermisos,

    // Inventario (#50)
    CrearOrdenDeCompra,
    ListarOrdenesDeCompra,
    ConsultarOrdenDeCompra,
    EnviarOrdenDeCompra,
    RecibirOrdenDeCompra,
    CancelarOrdenDeCompra,
    ConsultarTotalEnDolares,

    // Catálogo de productos (#99)
    ListarProductos,
    ConsultarProducto,
    CrearProducto,
    EditarProducto,
    EliminarProducto,

    // Proveedores (#121)
    ListarProveedores,
    ConsultarProveedor,
    CrearProveedor,
    EditarProveedor,
    EliminarProveedor,
    GuardarProductoDeProveedor,
    QuitarProductoDeProveedor,
    ConsultarOpcionesProveedores,

    // Documentos (#52)
    SubirDocumento,
    ListarDocumentos,
    ConsultarDocumento,
    DescargarDocumento,
    EliminarDocumento,

    // Cola de correos (#71)
    ConsultarColaCorreos,

    // Reportes (#72)
    ConsultarReporteSolicitudesPermiso,
    ConsultarReporteComprasPorProveedor,

    // Reportes de compras, ventas y general (#123)
    ConsultarReporteCompras,
    ConsultarReporteVentas,
    ConsultarReporteGeneral,

    // Notificaciones (#70)
    ConsultarNotificaciones,
    MarcarNotificacionLeida,
    ConsultarPreferenciaNotificaciones,
    CambiarPreferenciaNotificaciones,

    // Auditoría (#76)
    ConsultarHistorialAuditoria,

    // Órdenes de venta (#122)
    RegistrarVenta,
    ListarVentas,
    ConsultarVenta,
}
