// Reportes (RF-REP-01 a RF-REP-05).
//
// - GET /api/reportes/solicitudes-permiso → { porEstado: [{ estado, cantidad }], total }
// - GET /api/reportes/compras-por-proveedor → [{ proveedor, cantidadOrdenes, totalDop, promedioDop }]
// Los dos aceptan ?desde=AAAA-MM-DD&hasta=AAAA-MM-DD (opcionales e inclusivos). Un Estándar solo
// recibe sus propios datos: eso lo decide la API, la vista muestra lo que llega.
//
// Las fechas van en la dirección (#/reportes?desde=...&hasta=...), así el filtro se puede compartir.
// Las barras son <div> con un ancho en %: no hace falta ninguna librería de gráficos.

import { api } from '../api.js';
import { esAdministrador } from '../sesion.js';
import { el, cabecera, tabla, campo, alerta, cargando, formatearDop, icono, kpi } from '../ui.js';

// Color de la barra de cada estado de solicitud (mismos colores que sus insignias).
const COLOR_ESTADO = { Pendiente: 'aviso', Aprobada: 'info', Aplicada: 'exito', Rechazada: 'peligro' };

export async function mostrar(contenedor, parametros) {
    const desde = parametros.desde ?? '';
    const hasta = parametros.hasta ?? '';

    contenedor.append(
        cabecera('Reportes',
            esAdministrador()
                ? 'Solicitudes de permiso y compras de todos los usuarios.'
                : 'Tus solicitudes de permiso y tus compras.'),
        formularioFechas(desde, hasta));

    const consulta = new URLSearchParams();
    if (desde) {
        consulta.set('desde', desde);
    }
    if (hasta) {
        consulta.set('hasta', hasta);
    }
    const sufijo = consulta.size ? `?${consulta}` : '';

    const zonaSolicitudes = el('div', { class: 'seccion' }, cargando());
    const zonaCompras = el('div', { class: 'seccion' }, cargando());
    const zonaReportes = el('div', { class: 'vista' },
        el('section', { class: 'seccion' },
            el('div', { class: 'seccion-cabecera' },
                el('h2', {}, 'Solicitudes de permiso por estado'),
                el('p', { class: 'texto-suave' }, 'Según la fecha en que se pidieron.')),
            zonaSolicitudes),
        el('section', { class: 'seccion' },
            el('div', { class: 'seccion-cabecera' },
                el('h2', {}, 'Compras por proveedor'),
                el('p', { class: 'texto-suave' }, 'Órdenes no canceladas, según su fecha de creación, de mayor a menor total.')),
            zonaCompras));
    contenedor.append(zonaReportes);

    // Se piden los dos a la vez.
    const [solicitudes, compras] = await Promise.all([
        api('GET', `/api/reportes/solicitudes-permiso${sufijo}`),
        api('GET', `/api/reportes/compras-por-proveedor${sufijo}`),
    ]);

    // Si los dos fallan por lo mismo (por ejemplo, "desde" es posterior a "hasta"), el mensaje se
    // muestra una sola vez en lugar de repetirlo en cada reporte.
    if (!solicitudes.ok && !compras.ok && solicitudes.mensaje === compras.mensaje) {
        zonaReportes.replaceChildren(alerta(solicitudes.mensaje));
        return;
    }

    mostrarSolicitudes(zonaSolicitudes, solicitudes);
    mostrarCompras(zonaCompras, compras);
}

function formularioFechas(desde, hasta) {
    const entradaDesde = el('input', { type: 'date', name: 'desde', value: desde });
    const entradaHasta = el('input', { type: 'date', name: 'hasta', value: hasta });

    const formulario = el('form', { class: 'filtros', 'aria-label': 'Rango de fechas' },
        campo('Desde', entradaDesde),
        campo('Hasta', entradaHasta),
        el('button', { class: 'boton boton-primario', type: 'submit' }, icono('buscar'), 'Aplicar'),
        (desde || hasta) ? el('a', { class: 'boton boton-enlace', href: '#/reportes' }, 'Quitar fechas') : null);

    formulario.addEventListener('submit', evento => {
        evento.preventDefault();
        const consulta = new URLSearchParams();
        if (entradaDesde.value) {
            consulta.set('desde', entradaDesde.value);
        }
        if (entradaHasta.value) {
            consulta.set('hasta', entradaHasta.value);
        }
        location.hash = consulta.size ? `#/reportes?${consulta}` : '#/reportes';
    });

    return formulario;
}

/** Barra con el ancho proporcional: parte / total (0 a 100 %). */
function barra(parte, total, color) {
    const porcentaje = total > 0 ? Math.round((parte / total) * 100) : 0;
    return el('div', { class: `barra-dato${color ? ` barra-dato-${color}` : ''}`, role: 'img', 'aria-label': `${porcentaje} %` },
        el('span', { style: { width: `${porcentaje}%` } }));
}

function mostrarSolicitudes(zona, respuesta) {
    if (!respuesta.ok) {
        // 400 si una fecha no es válida o "desde" es posterior a "hasta".
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const { porEstado, total } = respuesta.datos;
    const conDatos = porEstado.filter(f => f.cantidad > 0);

    zona.replaceChildren(
        el('div', { class: 'rejilla' },
            kpi('Total de solicitudes', total),
            porEstado.map(f => kpi(f.estado, f.cantidad))),
        tabla([
            { titulo: 'Estado', valor: f => f.estado },
            { titulo: 'Cantidad', valor: f => f.cantidad, clase: 'numero' },
            { titulo: 'Proporción', valor: f => barra(f.cantidad, total, COLOR_ESTADO[f.estado]) },
            { titulo: '%', valor: f => `${total > 0 ? Math.round((f.cantidad / total) * 100) : 0} %`, clase: 'numero' },
        ], conDatos, 'No hay solicitudes de permiso en este rango de fechas.'));
}

function mostrarCompras(zona, respuesta) {
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const filas = respuesta.datos;
    const mayor = Math.max(0, ...filas.map(f => f.totalDop));
    const totalOrdenes = filas.reduce((suma, f) => suma + f.cantidadOrdenes, 0);
    const totalDop = filas.reduce((suma, f) => suma + f.totalDop, 0);

    zona.replaceChildren(
        el('div', { class: 'rejilla' },
            kpi('Proveedores', filas.length),
            kpi('Órdenes', totalOrdenes),
            kpi('Total comprado', formatearDop(totalDop))),
        tabla([
            { titulo: 'Proveedor', valor: f => f.proveedor },
            { titulo: 'Órdenes', valor: f => f.cantidadOrdenes, clase: 'numero' },
            { titulo: 'Total', valor: f => formatearDop(f.totalDop), clase: 'numero' },
            { titulo: 'Promedio por orden', valor: f => formatearDop(f.promedioDop), clase: 'numero' },
            { titulo: 'Frente al mayor', valor: f => barra(f.totalDop, mayor) },
        ], filas, 'No hay compras en este rango de fechas.'));
}
