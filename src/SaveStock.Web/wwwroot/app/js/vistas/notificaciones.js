// Notificaciones (RF-NOT-04, RF-NOT-05, RF-NOT-07).
//
// - GET /api/notificaciones[?soloNoLeidas=true]: las del usuario, de la más nueva a la más vieja.
// - POST /api/notificaciones/{id}/leer: marca una como leída. Después se avisa a la barra superior
//   con avisarCambioNotificaciones() para que la campana actualice el número.
// - GET y PUT /api/notificaciones/preferencias { recibirPorCorreo }: si además llegan por correo.
//
// El filtro va en la dirección (#/notificaciones?filtro=sin-leer).

import { api } from '../api.js';
import {
    el, cabecera, vacio, cargando, alerta, mientras, toast, icono,
    formatearFecha, avisarCambioNotificaciones,
} from '../ui.js';

export async function mostrar(contenedor, parametros) {
    const soloSinLeer = parametros.filtro === 'sin-leer';
    const botonTodas = el('button', { class: 'boton boton-secundario', type: 'button', hidden: true }, icono('exito'), 'Marcar todas como leídas');
    const zonaLista = el('div', {}, cargando());

    contenedor.append(
        cabecera('Notificaciones', 'Avisos sobre tus solicitudes de permiso, órdenes y documentos.', botonTodas),
        tarjetaPreferencia(),
        el('nav', { class: 'pestanas', 'aria-label': 'Filtro de notificaciones' },
            el('a', { href: '#/notificaciones', 'aria-selected': soloSinLeer ? 'false' : 'true' }, 'Todas'),
            el('a', { href: '#/notificaciones?filtro=sin-leer', 'aria-selected': soloSinLeer ? 'true' : 'false' }, 'Sin leer')),
        zonaLista);

    const cargar = async () => {
        const respuesta = await api('GET', `/api/notificaciones${soloSinLeer ? '?soloNoLeidas=true' : ''}`);
        if (!respuesta.ok) {
            zonaLista.replaceChildren(alerta(respuesta.mensaje));
            return;
        }

        const sinLeer = respuesta.datos.filter(n => !n.leida);
        botonTodas.hidden = sinLeer.length === 0;
        botonTodas.onclick = () => marcarTodas(botonTodas, sinLeer, cargar);

        if (respuesta.datos.length === 0) {
            zonaLista.replaceChildren(vacio(soloSinLeer
                ? 'No tienes notificaciones sin leer.'
                : 'Todavía no tienes notificaciones. Aquí verás, por ejemplo, cuando se resuelva una solicitud de permiso.'));
            return;
        }
        zonaLista.replaceChildren(el('ul', { class: 'lista-avisos' },
            respuesta.datos.map(n => filaNotificacion(n, cargar))));
    };

    await cargar();
}

function filaNotificacion(notificacion, recargar) {
    const boton = notificacion.leida
        ? null
        : el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button' }, 'Marcar como leída');

    boton?.addEventListener('click', async () => {
        const respuesta = await mientras(boton, () => api('POST', `/api/notificaciones/${notificacion.id}/leer`));
        if (!respuesta.ok) {
            toast(respuesta.mensaje, 'error');
            return;
        }
        avisarCambioNotificaciones();
        await recargar();
    });

    return el('li', { class: `aviso${notificacion.leida ? '' : ' aviso-sin-leer'}` },
        el('div', { class: 'aviso-texto' },
            el('h3', {},
                notificacion.leida ? null : el('span', { class: 'solo-lector' }, 'Sin leer: '),
                notificacion.titulo),
            el('p', {}, notificacion.mensaje),
            el('time', { class: 'rotulo', datetime: notificacion.fechaCreacion }, formatearFecha(notificacion.fechaCreacion))),
        boton);
}

/** Marca una por una las que faltan (la API no tiene una operación para todas a la vez). */
async function marcarTodas(boton, sinLeer, recargar) {
    await mientras(boton, async () => {
        for (const notificacion of sinLeer) {
            const respuesta = await api('POST', `/api/notificaciones/${notificacion.id}/leer`);
            if (!respuesta.ok) {
                toast(respuesta.mensaje, 'error');
                break;
            }
        }
    });
    avisarCambioNotificaciones();
    toast('Marcaste todas como leídas.', 'exito');
    await recargar();
}

/** Interruptor "Recibir también por correo". Cada cambio se guarda enseguida. */
function tarjetaPreferencia() {
    const casilla = el('input', { type: 'checkbox', name: 'recibirPorCorreo', disabled: true });
    const estado = el('small', {}, 'Cargando tu preferencia…');
    const tarjeta = el('section', { class: 'tarjeta preferencia' },
        el('label', { class: 'preferencia-control' },
            casilla,
            el('span', {},
                el('strong', {}, 'Recibir también por correo'),
                estado)));

    const describir = activo => {
        estado.textContent = activo
            ? 'Cada notificación también te llega a tu correo.'
            : 'Solo las ves aquí, en la aplicación.';
    };

    api('GET', '/api/notificaciones/preferencias').then(respuesta => {
        if (!respuesta.ok) {
            estado.textContent = respuesta.mensaje;
            return;
        }
        casilla.checked = respuesta.datos.recibirPorCorreo;
        casilla.disabled = false;
        describir(casilla.checked);
    });

    casilla.addEventListener('change', async () => {
        const deseado = casilla.checked;
        casilla.disabled = true;
        const respuesta = await api('PUT', '/api/notificaciones/preferencias', { recibirPorCorreo: deseado });
        casilla.disabled = false;
        if (!respuesta.ok) {
            casilla.checked = !deseado;
            toast(respuesta.mensaje, 'error');
            return;
        }
        describir(respuesta.datos.recibirPorCorreo);
        toast(deseado ? 'Las notificaciones también te llegarán por correo.' : 'Ya no recibirás las notificaciones por correo.', 'exito');
    });

    return tarjeta;
}
