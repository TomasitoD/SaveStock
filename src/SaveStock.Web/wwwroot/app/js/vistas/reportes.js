// Reportes (RF-REP-01 a RF-REP-08), en pestañas.
//
// - Compras: GET /api/reportes/compras → { filas: [{ proveedor, producto, cantidadSolicitada, cantidadRecibida, montoPagadoDop }], totales }
//            y debajo GET /api/reportes/compras-por-proveedor (órdenes no canceladas por proveedor).
// - Ventas:  GET /api/reportes/ventas → { filas: [{ productoId, producto, unidades, ingresosDop }], totales }
// - General (solo Administrador): GET /api/reportes/general → ganancia o pérdida por producto,
//            y el botón "Exportar a Excel" descarga GET /api/reportes/general.csv con el mismo rango.
// - Permisos: GET /api/reportes/solicitudes-permiso → { porEstado: [{ estado, cantidad }], total }
// Todos aceptan ?desde=AAAA-MM-DD&hasta=AAAA-MM-DD (opcionales e inclusivos). Un Estándar solo
// recibe sus propios datos: eso lo decide la API, la vista muestra lo que llega.
//
// La pestaña y las fechas van en la dirección (#/reportes?pestana=ventas&desde=...&hasta=...), así el
// filtro se puede compartir. Las barras son <div> con un ancho en %: no hace falta ninguna librería.

import { api, descargar } from '../api.js';
import { esAdministrador } from '../sesion.js';
import { el, cabecera, tabla, campo, alerta, cargando, formatearDop, icono, kpi, mientras, toast } from '../ui.js';

// Color de la barra de cada estado de solicitud (mismos colores que sus insignias).
const COLOR_ESTADO = { Pendiente: 'aviso', Aprobada: 'info', Aplicada: 'exito', Rechazada: 'peligro' };

function pestanasVisibles() {
    const pestanas = [
        { valor: 'compras', texto: 'Compras' },
        { valor: 'ventas', texto: 'Ventas' },
    ];
    if (esAdministrador()) {
        pestanas.push({ valor: 'general', texto: 'General' });
    }
    pestanas.push({ valor: 'permisos', texto: 'Permisos' });
    return pestanas;
}

export async function mostrar(contenedor, parametros) {
    const desde = parametros.desde ?? '';
    const hasta = parametros.hasta ?? '';
    const pestanas = pestanasVisibles();
    const pestana = pestanas.some(p => p.valor === parametros.pestana) ? parametros.pestana : 'compras';

    // El rango de fechas se conserva al cambiar de pestaña.
    const rango = new URLSearchParams();
    if (desde) {
        rango.set('desde', desde);
    }
    if (hasta) {
        rango.set('hasta', hasta);
    }
    const sufijo = rango.size ? `?${rango}` : '';
    const enlace = valor => `#/reportes?pestana=${valor}${rango.size ? `&${rango}` : ''}`;

    contenedor.append(
        cabecera('Reportes',
            esAdministrador()
                ? 'Compras, ventas, ganancia y solicitudes de todos los usuarios.'
                : 'Tus compras, tus ventas y tus solicitudes de permiso.'),
        formularioFechas(pestana, desde, hasta),
        el('nav', { class: 'pestanas', 'aria-label': 'Reportes' },
            pestanas.map(p => el('a', { href: enlace(p.valor), 'aria-selected': pestana === p.valor ? 'true' : 'false' }, p.texto))));

    const zona = el('div', { class: 'vista' }, cargando());
    contenedor.append(zona);

    if (pestana === 'ventas') {
        await mostrarVentas(zona, sufijo);
    } else if (pestana === 'general') {
        await mostrarGeneral(zona, sufijo, desde, hasta);
    } else if (pestana === 'permisos') {
        await mostrarSolicitudes(zona, sufijo);
    } else {
        await mostrarCompras(zona, sufijo);
    }
}

function formularioFechas(pestana, desde, hasta) {
    const entradaDesde = el('input', { type: 'date', name: 'desde', value: desde });
    const entradaHasta = el('input', { type: 'date', name: 'hasta', value: hasta });

    const formulario = el('form', { class: 'filtros', 'aria-label': 'Rango de fechas' },
        campo('Desde', entradaDesde),
        campo('Hasta', entradaHasta),
        el('button', { class: 'boton boton-primario', type: 'submit' }, icono('buscar'), 'Aplicar'),
        (desde || hasta) ? el('a', { class: 'boton boton-enlace', href: `#/reportes?pestana=${pestana}` }, 'Quitar fechas') : null);

    formulario.addEventListener('submit', evento => {
        evento.preventDefault();
        const consulta = new URLSearchParams({ pestana });
        if (entradaDesde.value) {
            consulta.set('desde', entradaDesde.value);
        }
        if (entradaHasta.value) {
            consulta.set('hasta', entradaHasta.value);
        }
        location.hash = `#/reportes?${consulta}`;
    });

    return formulario;
}

/** Barra con el ancho proporcional: parte / total (0 a 100 %). */
function barra(parte, total, color) {
    const porcentaje = total > 0 ? Math.round((parte / total) * 100) : 0;
    return el('div', { class: `barra-dato${color ? ` barra-dato-${color}` : ''}`, role: 'img', 'aria-label': `${porcentaje} %` },
        el('span', { style: { width: `${porcentaje}%` } }));
}

function seccion(titulo, explicacion, ...contenido) {
    return el('section', { class: 'seccion' },
        el('div', { class: 'seccion-cabecera' },
            el('h2', {}, titulo),
            el('p', { class: 'texto-suave' }, explicacion)),
        ...contenido);
}

async function mostrarCompras(zona, sufijo) {
    const [recibidas, porProveedor] = await Promise.all([
        api('GET', `/api/reportes/compras${sufijo}`),
        api('GET', `/api/reportes/compras-por-proveedor${sufijo}`),
    ]);

    // 400 si una fecha no es válida o "desde" es posterior a "hasta": el mensaje se muestra una vez.
    if (!recibidas.ok) {
        zona.replaceChildren(alerta(recibidas.mensaje));
        return;
    }

    const { filas, totales } = recibidas.datos;
    const mayor = Math.max(0, ...filas.map(f => f.montoPagadoDop));

    zona.replaceChildren(
        seccion('Compras recibidas', 'Por proveedor y producto, según la fecha en que se recibió la orden.',
            el('div', { class: 'rejilla' },
                kpi('Órdenes recibidas', totales.ordenes),
                kpi('Unidades pedidas', totales.cantidadSolicitada),
                kpi('Unidades recibidas', totales.cantidadRecibida),
                kpi('Monto pagado', formatearDop(totales.montoPagadoDop))),
            tabla([
                { titulo: 'Proveedor', valor: f => f.proveedor },
                { titulo: 'Producto', valor: f => f.producto },
                { titulo: 'Pedidas', valor: f => f.cantidadSolicitada, clase: 'numero' },
                { titulo: 'Recibidas', valor: f => f.cantidadRecibida, clase: 'numero' },
                { titulo: 'Monto pagado', valor: f => formatearDop(f.montoPagadoDop), clase: 'numero' },
                { titulo: 'Frente al mayor', valor: f => barra(f.montoPagadoDop, mayor) },
            ], filas, 'No hay compras recibidas en este rango de fechas.')),
        seccion('Compras por proveedor', 'Órdenes no canceladas, según su fecha de creación, de mayor a menor total.',
            contenidoComprasPorProveedor(porProveedor)));
}

function contenidoComprasPorProveedor(respuesta) {
    if (!respuesta.ok) {
        return alerta(respuesta.mensaje);
    }

    const filas = respuesta.datos;
    const mayor = Math.max(0, ...filas.map(f => f.totalDop));
    const totalOrdenes = filas.reduce((suma, f) => suma + f.cantidadOrdenes, 0);
    const totalDop = filas.reduce((suma, f) => suma + f.totalDop, 0);

    return el('div', { class: 'vista' },
        el('div', { class: 'rejilla' },
            kpi('Proveedores', filas.length),
            kpi('Órdenes', totalOrdenes),
            kpi('Total comprometido', formatearDop(totalDop))),
        tabla([
            { titulo: 'Proveedor', valor: f => f.proveedor },
            { titulo: 'Órdenes', valor: f => f.cantidadOrdenes, clase: 'numero' },
            { titulo: 'Total', valor: f => formatearDop(f.totalDop), clase: 'numero' },
            { titulo: 'Promedio por orden', valor: f => formatearDop(f.promedioDop), clase: 'numero' },
            { titulo: 'Frente al mayor', valor: f => barra(f.totalDop, mayor) },
        ], filas, 'No hay compras en este rango de fechas.'));
}

async function mostrarVentas(zona, sufijo) {
    const respuesta = await api('GET', `/api/reportes/ventas${sufijo}`);
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const { filas, totales } = respuesta.datos;
    const mayor = Math.max(0, ...filas.map(f => f.ingresosDop));

    zona.replaceChildren(
        seccion('Ventas por producto', 'Según la fecha de la venta, de mayor a menor ingreso.',
            el('div', { class: 'rejilla' },
                kpi('Ventas', totales.ventas),
                kpi('Unidades vendidas', totales.unidades),
                kpi('Ingresos', formatearDop(totales.ingresosDop))),
            tabla([
                { titulo: 'Producto', valor: f => f.producto },
                { titulo: 'Unidades', valor: f => f.unidades, clase: 'numero' },
                { titulo: 'Ingresos', valor: f => formatearDop(f.ingresosDop), clase: 'numero' },
                { titulo: 'Frente al mayor', valor: f => barra(f.ingresosDop, mayor, 'exito') },
            ], filas, 'No hay ventas en este rango de fechas.')));
}

async function mostrarGeneral(zona, sufijo, desde, hasta) {
    const respuesta = await api('GET', `/api/reportes/general${sufijo}`);
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const { filas, totales } = respuesta.datos;
    const gana = totales.gananciaDop >= 0;

    const botonExportar = el('button', { class: 'boton boton-secundario', type: 'button' }, icono('descargar'), 'Exportar a Excel');
    botonExportar.addEventListener('click', () => mientras(botonExportar, async () => {
        const nombre = `reporte-general-${desde || 'inicio'}-${hasta || 'hoy'}.csv`;
        const resultado = await descargar(`/api/reportes/general.csv${sufijo}`, nombre);
        if (!resultado.ok) {
            toast(resultado.mensaje, 'error');
        }
    }));

    zona.replaceChildren(
        seccion('Ganancia o pérdida', 'Ganancia bruta = ingresos por ventas − costo de lo vendido (unidades vendidas × costo promedio de compra).',
            el('div', { class: 'acciones-reporte' }, botonExportar),
            el('div', { class: 'rejilla' },
                kpi('Compras recibidas', formatearDop(totales.comprasDop)),
                kpi('Ingresos por ventas', formatearDop(totales.ingresosDop)),
                kpi('Costo de lo vendido', formatearDop(totales.costoDeLoVendidoDop)),
                el('div', { class: `kpi kpi-resultado ${gana ? 'kpi-ganancia' : 'kpi-perdida'}` },
                    el('span', { class: 'kpi-etiqueta' }, gana ? 'Ganancia' : 'Pérdida'),
                    el('span', { class: 'kpi-valor' }, formatearDop(totales.gananciaDop)))),
            tabla([
                { titulo: 'Producto', valor: f => el('span', {}, f.producto, el('span', { class: 'texto-suave sku-reporte' }, f.sku)) },
                { titulo: 'Proveedores', valor: f => f.proveedores || '—' },
                { titulo: 'Compradas', valor: f => f.unidadesCompradas, clase: 'numero' },
                { titulo: 'Costo promedio', valor: f => formatearDop(f.costoPromedioDop), clase: 'numero' },
                { titulo: 'Vendidas', valor: f => f.unidadesVendidas, clase: 'numero' },
                { titulo: 'Ingresos', valor: f => formatearDop(f.ingresosDop), clase: 'numero' },
                { titulo: 'Costo vendido', valor: f => formatearDop(f.costoDeLoVendidoDop), clase: 'numero' },
                {
                    titulo: 'Ganancia',
                    valor: f => el('span', { class: f.gananciaDop < 0 ? 'cifra-perdida' : 'cifra-ganancia' }, formatearDop(f.gananciaDop)),
                    clase: 'numero',
                },
                { titulo: 'Stock', valor: f => f.stockActual, clase: 'numero' },
            ], filas, 'No hay compras ni ventas en este rango de fechas.')));
}

async function mostrarSolicitudes(zona, sufijo) {
    const respuesta = await api('GET', `/api/reportes/solicitudes-permiso${sufijo}`);
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const { porEstado, total } = respuesta.datos;
    const conDatos = porEstado.filter(f => f.cantidad > 0);

    zona.replaceChildren(
        seccion('Solicitudes de permiso por estado', 'Según la fecha en que se pidieron.',
            el('div', { class: 'rejilla' },
                kpi('Total de solicitudes', total),
                porEstado.map(f => kpi(f.estado, f.cantidad))),
            tabla([
                { titulo: 'Estado', valor: f => f.estado },
                { titulo: 'Cantidad', valor: f => f.cantidad, clase: 'numero' },
                { titulo: 'Proporción', valor: f => barra(f.cantidad, total, COLOR_ESTADO[f.estado]) },
                { titulo: '%', valor: f => `${total > 0 ? Math.round((f.cantidad / total) * 100) : 0} %`, clase: 'numero' },
            ], conDatos, 'No hay solicitudes de permiso en este rango de fechas.')));
}
