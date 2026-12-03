// Cola de correos (solo Administrador, RF-NOT-11).
//
// GET /api/admin/correos[?estado=Pendiente|Enviando|Enviado|Fallido] →
//   [{ id, destinatario, asunto, estado, intentos, fechaCreacion, fechaUltimoIntento, fechaEnvio, ultimoError }]
// La API nunca devuelve el cuerpo del correo (puede llevar códigos de activación o de contraseña).
// El enviador lo intenta hasta 3 veces; después queda Fallido.
//
// El estado va en la dirección (#/admin/correos?estado=Fallido).

import { api } from '../api.js';
import { el, cabecera, tabla, alerta, cargando, formatearFecha, insigniaEstado } from '../ui.js';

const ESTADOS = ['Pendiente', 'Enviando', 'Enviado', 'Fallido'];
const MAXIMO_INTENTOS = 3;

export async function mostrar(contenedor, parametros) {
    const estado = ESTADOS.includes(parametros.estado) ? parametros.estado : '';
    const zonaTabla = el('div', { class: 'seccion' }, cargando());

    contenedor.append(
        cabecera('Cola de correos', 'Los correos que la aplicación dejó para enviar y cómo les fue. El contenido no se muestra.'),
        el('nav', { class: 'pestanas', 'aria-label': 'Filtrar por estado' },
            el('a', { href: '#/admin/correos', 'aria-selected': estado === '' ? 'true' : 'false' }, 'Todos'),
            ESTADOS.map(e => el('a', { href: `#/admin/correos?estado=${e}`, 'aria-selected': estado === e ? 'true' : 'false' }, e))),
        zonaTabla);

    const respuesta = await api('GET', `/api/admin/correos${estado ? `?estado=${estado}` : ''}`);
    if (!respuesta.ok) {
        zonaTabla.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const correos = respuesta.datos;
    // replaceChildren no ignora null (lo escribiría como texto), por eso el resumen se agrega aparte.
    zonaTabla.replaceChildren();
    if (estado === '' && correos.length > 0) {
        zonaTabla.append(resumen(correos));
    }
    zonaTabla.append(
        tabla([
            { titulo: 'N.º', valor: c => el('span', { class: 'mono' }, c.id) },
            { titulo: 'Para', valor: c => el('div', { class: 'celda-doble' }, c.destinatario, el('small', {}, c.asunto)) },
            { titulo: 'Estado', valor: c => insigniaCorreo(c.estado) },
            { titulo: 'Intentos', valor: c => `${c.intentos} / ${MAXIMO_INTENTOS}`, clase: 'numero' },
            { titulo: 'Creado', valor: c => formatearFecha(c.fechaCreacion) },
            { titulo: 'Último intento', valor: c => formatearFecha(c.fechaUltimoIntento) },
            { titulo: 'Enviado', valor: c => formatearFecha(c.fechaEnvio) },
            { titulo: 'Último error', valor: c => c.ultimoError ? el('p', { class: 'texto-error' }, c.ultimoError) : el('span', { class: 'texto-suave' }, '—') },
        ], correos, estado ? `No hay correos en estado ${estado}.` : 'La cola está vacía.'));
}

/** "Enviando" no tiene color en insigniaEstado; aquí sale en azul porque está en curso. */
function insigniaCorreo(estado) {
    return estado === 'Enviando'
        ? el('span', { class: 'insignia insignia-info' }, 'Enviando')
        : insigniaEstado(estado);
}

/** Una etiqueta por estado con cuántos correos hay; cada una lleva a su filtro. */
function resumen(correos) {
    return el('div', { class: 'rejilla' }, ESTADOS.map(e => {
        const cantidad = correos.filter(c => c.estado === e).length;
        return el('a', { class: `kpi${e === 'Fallido' && cantidad > 0 ? ' kpi-alerta' : ''}`, href: `#/admin/correos?estado=${e}` },
            el('span', { class: 'kpi-etiqueta' }, e),
            el('span', { class: 'kpi-valor' }, cantidad));
    }));
}
