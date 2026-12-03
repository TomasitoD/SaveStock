// Registro de rutas de la interfaz. Cada ruta es una vista (un archivo en js/vistas/).
//
// - ruta: lo que va después del # en la dirección (por ejemplo /app/#/productos).
// - titulo: lo que se ve en el menú y en la pestaña del navegador.
// - icono: nombre de un ícono de iconos.js.
// - grupo: sección del menú lateral donde aparece.
// - soloAdmin: si es true, el menú no la muestra a un usuario Estándar y el router no la abre.
//   (La API vuelve a verificar el rol en cada petición: esto solo ordena la interfaz.)
// - modulo: carga la vista solo cuando se abre la ruta (import dinámico).

export const rutas = [
    { ruta: '#/inicio', titulo: 'Inicio', icono: 'inicio', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/inicio.js') },
    { ruta: '#/productos', titulo: 'Productos', icono: 'productos', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/productos.js') },
    { ruta: '#/ordenes', titulo: 'Órdenes de compra', icono: 'ordenes', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/ordenes.js') },
    { ruta: '#/ventas', titulo: 'Ventas', icono: 'ventas', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/ventas.js') },
    { ruta: '#/documentos', titulo: 'Documentos', icono: 'documentos', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/documentos.js') },
    { ruta: '#/reportes', titulo: 'Reportes', icono: 'reportes', grupo: 'Operación', soloAdmin: false, modulo: () => import('./vistas/reportes.js') },

    { ruta: '#/notificaciones', titulo: 'Notificaciones', icono: 'notificaciones', grupo: 'Cuenta', soloAdmin: false, modulo: () => import('./vistas/notificaciones.js') },
    { ruta: '#/permisos', titulo: 'Permisos', icono: 'permisos', grupo: 'Cuenta', soloAdmin: false, modulo: () => import('./vistas/permisos.js') },
    { ruta: '#/perfil', titulo: 'Mi perfil', icono: 'perfil', grupo: 'Cuenta', soloAdmin: false, modulo: () => import('./vistas/perfil.js') },

    { ruta: '#/admin/usuarios', titulo: 'Usuarios', icono: 'usuarios', grupo: 'Administración', soloAdmin: true, modulo: () => import('./vistas/admin-usuarios.js') },
    { ruta: '#/admin/proveedores', titulo: 'Proveedores', icono: 'caja', grupo: 'Administración', soloAdmin: true, modulo: () => import('./vistas/admin-proveedores.js') },
    { ruta: '#/admin/auditoria', titulo: 'Auditoría', icono: 'auditoria', grupo: 'Administración', soloAdmin: true, modulo: () => import('./vistas/admin-auditoria.js') },
    { ruta: '#/admin/correos', titulo: 'Cola de correos', icono: 'correos', grupo: 'Administración', soloAdmin: true, modulo: () => import('./vistas/admin-correos.js') },
];

// Pantallas de acceso: no piden sesión y se muestran sin barra lateral.
export const rutasAcceso = [
    { ruta: '#/iniciar-sesion', titulo: 'Iniciar sesión', modulo: () => import('./vistas/iniciar-sesion.js') },
    { ruta: '#/registro', titulo: 'Crear cuenta', modulo: () => import('./vistas/registro.js') },
    { ruta: '#/recuperar', titulo: 'Recuperar contraseña', modulo: () => import('./vistas/recuperar.js') },
    { ruta: '#/restablecer', titulo: 'Restablecer contraseña', modulo: () => import('./vistas/restablecer.js') },
];

export const RUTA_INICIAL = '#/inicio';
export const RUTA_ACCESO = '#/iniciar-sesion';
