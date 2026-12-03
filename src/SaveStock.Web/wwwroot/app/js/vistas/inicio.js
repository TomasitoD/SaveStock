// Inicio: resumen del negocio armado en el navegador con los endpoints que ya existen.
//
// - GET /api/notificaciones?soloNoLeidas=true  → notificaciones sin leer
// - GET /api/ordenes                            → órdenes por estado y las más recientes
// - GET /api/productos                          → productos con stock bajo
// - Solo Administrador: GET /api/permisos/solicitudes/pendientes y GET /api/admin/correos?estado=Fallido
//
// La API ya filtra por usuario: un Estándar solo recibe sus órdenes y sus notificaciones.
// Si una petición falla, su indicador muestra "—" y el resto del resumen se ve igual.

import { api } from '../api.js';
import { usuarioActual, esAdministrador } from '../sesion.js';
import { el, cabecera, kpi, icono, insigniaEstado, formatearDop, formatearFecha, cargando } from '../ui.js';

const ESTADOS_ORDEN = ['Borrador', 'Enviada', 'Recibida', 'Cancelada'];

export async function mostrar(contenedor) {
    const usuario = usuarioActual();
    const admin = esAdministrador();

    contenedor.append(
        cabecera(`Hola, ${primerNombre(usuario.nombre)}`, fechaDeHoy(),
            el('a', { class: 'boton boton-secundario', href: '#/documentos' }, icono('subir'), 'Subir documento'),
            el('a', { class: 'boton boton-primario', href: '#/ordenes?nueva=1' }, icono('mas'), 'Nueva orden')),
        cargando('Preparando el resumen…'));

    // Las peticiones salen al mismo tiempo; cada una puede fallar sin afectar a las otras.
    const [notificaciones, ordenes, productos, solicitudes, correosFallidos] = await Promise.all([
        api('GET', '/api/notificaciones?soloNoLeidas=true'),
        api('GET', '/api/ordenes'),
        api('GET', '/api/productos'),
        admin ? api('GET', '/api/permisos/solicitudes/pendientes') : null,
        admin ? api('GET', '/api/admin/correos?estado=Fallido') : null,
    ]);

    const listaOrdenes = ordenes.ok ? ordenes.datos : [];
    const stockBajo = productos.ok ? productos.datos.filter(p => p.stockBajo) : [];
    const porEstado = contarPorEstado(listaOrdenes);

    const indicadores = [
        kpi('Notificaciones', cantidad(notificaciones), { href: '#/notificaciones', detalle: 'sin leer en tu bandeja' }),
        kpi('Borradores', ordenes.ok ? porEstado.Borrador : null, { href: '#/ordenes?estado=Borrador', detalle: 'órdenes por enviar al proveedor' }),
        kpi('Enviadas', ordenes.ok ? porEstado.Enviada : null, { href: '#/ordenes?estado=Enviada', detalle: 'órdenes esperando mercancía' }),
        kpi('Stock bajo', productos.ok ? stockBajo.length : null, {
            href: '#/productos?filtro=stock-bajo',
            alerta: stockBajo.length > 0,
            detalle: stockBajo.length === 1 ? 'producto por reponer' : 'productos por reponer',
        }),
    ];
    if (admin) {
        indicadores.push(
            kpi('Solicitudes', cantidad(solicitudes), { href: '#/permisos', alerta: cantidad(solicitudes) > 0, detalle: 'de permiso por resolver' }),
            kpi('Correos fallidos', cantidad(correosFallidos), { href: '#/admin/correos', alerta: cantidad(correosFallidos) > 0, detalle: 'en la cola de correos' }));
    }

    contenedor.querySelector('.cargando').replaceWith(
        el('div', { class: 'rejilla rejilla-indicadores' }, indicadores),
        el('div', { class: 'rejilla-inicio' },
            tarjetaOrdenes(ordenes, listaOrdenes, porEstado),
            tarjetaStockBajo(productos, stockBajo)));
}

function tarjetaOrdenes(respuesta, ordenes, porEstado) {
    const tarjeta = el('section', { class: 'tarjeta' },
        el('div', { class: 'tarjeta-cabecera' },
            el('h2', {}, 'Órdenes de compra'),
            el('a', { href: '#/ordenes' }, 'Ver todas')));

    if (!respuesta.ok) {
        tarjeta.append(el('p', { class: 'texto-suave' }, respuesta.mensaje));
        return tarjeta;
    }
    if (ordenes.length === 0) {
        tarjeta.append(el('p', { class: 'texto-suave' }, 'Todavía no hay órdenes. Crea la primera para pedir mercancía a un proveedor.'));
        return tarjeta;
    }

    // Barra repartida por estado: el ancho de cada tramo es la proporción de órdenes en ese estado.
    tarjeta.append(
        el('div', { class: 'barra-estados', role: 'img', 'aria-label': ESTADOS_ORDEN.map(e => `${e}: ${porEstado[e]}`).join(', ') },
            ESTADOS_ORDEN.filter(e => porEstado[e] > 0).map(e =>
                el('span', { class: `color-${e.toLowerCase()}`, style: { flexGrow: porEstado[e] } }))),
        el('ul', { class: 'leyenda' },
            ESTADOS_ORDEN.map(e => el('li', {}, el('i', { class: `color-${e.toLowerCase()}` }), e, el('strong', {}, porEstado[e])))));

    // Las 5 que cambiaron más recientemente.
    const recientes = [...ordenes]
        .sort((a, b) => new Date(b.fechaActualizacion) - new Date(a.fechaActualizacion))
        .slice(0, 5);

    tarjeta.append(el('ul', { class: 'lista' }, recientes.map(orden =>
        el('li', {},
            el('span', {},
                el('a', { href: `#/ordenes/${orden.id}` }, `#${orden.id} · ${orden.proveedor}`),
                el('small', { class: 'texto-suave', style: { display: 'block' } }, formatearFecha(orden.fechaActualizacion))),
            el('span', { class: 'acciones' },
                el('span', { class: 'mono' }, formatearDop(orden.montoDop)),
                insigniaEstado(orden.estado))))));
    return tarjeta;
}

function tarjetaStockBajo(respuesta, stockBajo) {
    const tarjeta = el('section', { class: 'tarjeta' },
        el('div', { class: 'tarjeta-cabecera' },
            el('h2', {}, 'Stock bajo'),
            el('a', { href: '#/productos?filtro=stock-bajo' }, 'Ver productos')));

    if (!respuesta.ok) {
        tarjeta.append(el('p', { class: 'texto-suave' }, respuesta.mensaje));
    } else if (stockBajo.length === 0) {
        tarjeta.append(el('p', { class: 'texto-suave' }, 'Todos los productos están por encima de su stock mínimo.'));
    } else {
        // Primero los que están más lejos de su mínimo.
        const ordenados = [...stockBajo].sort((a, b) => (a.stock - a.stockMinimo) - (b.stock - b.stockMinimo)).slice(0, 6);
        tarjeta.append(el('ul', { class: 'lista' }, ordenados.map(producto =>
            el('li', {},
                el('span', {},
                    el('a', { href: `#/productos?buscar=${encodeURIComponent(producto.sku)}` }, producto.nombre),
                    el('small', { class: 'texto-suave', style: { display: 'block' } }, producto.sku)),
                el('span', { class: 'mono' }, `${producto.stock} / ${producto.stockMinimo}`)))));
    }
    return tarjeta;
}

function contarPorEstado(ordenes) {
    const conteo = Object.fromEntries(ESTADOS_ORDEN.map(estado => [estado, 0]));
    for (const orden of ordenes) {
        conteo[orden.estado] = (conteo[orden.estado] ?? 0) + 1;
    }
    return conteo;
}

/** Cuántos elementos trajo una respuesta, o null si no hubo respuesta o falló. */
function cantidad(respuesta) {
    return respuesta?.ok ? respuesta.datos.length : null;
}

function primerNombre(nombre) {
    return nombre.split(/\s+/)[0];
}

function fechaDeHoy() {
    const texto = new Intl.DateTimeFormat('es-DO', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date());
    return texto.charAt(0).toUpperCase() + texto.slice(1);
}
