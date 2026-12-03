// Órdenes de compra.
//
// - GET /api/ordenes                     lista (un Estándar solo recibe las suyas)
// - POST /api/ordenes                    crear { proveedor, montoDop } → 201 con la orden
// - GET /api/ordenes/{id}                detalle
// - GET /api/ordenes/{id}/total-usd      total en dólares con la tasa del día (503 si la API externa falla)
// - POST /api/ordenes/{id}/enviar | recibir | cancelar
//
// Direcciones: #/ordenes (lista), #/ordenes?estado=Enviada (filtrada), #/ordenes?nueva=1 (abre el
// formulario), #/ordenes/12 (detalle). Qué botones se ven depende del estado (docs/maquina-de-estados.md);
// la API decide al final y, si rechaza, se muestra su mensaje.

import { api } from '../api.js';
import { esAdministrador, usuarioActual } from '../sesion.js';
import {
    el, cabecera, tabla, campo, alerta, modal, confirmar, toast, mientras, icono, cargando, vacio,
    insigniaEstado, formatearDop, formatearUsd, formatearFecha, datosFormulario, numeroOVacio,
} from '../ui.js';

const ESTADOS = ['Borrador', 'Enviada', 'Recibida', 'Cancelada'];
const PLURAL = { Borrador: 'Borradores', Enviada: 'Enviadas', Recibida: 'Recibidas', Cancelada: 'Canceladas' };

export async function mostrar(contenedor, parametros) {
    if (parametros.id) {
        await mostrarDetalle(contenedor, parametros.id);
    } else {
        await mostrarLista(contenedor, parametros);
    }
}

// ---------- Lista ----------

async function mostrarLista(contenedor, parametros) {
    const filtro = ESTADOS.includes(parametros.estado) ? parametros.estado : null;

    contenedor.append(
        cabecera('Órdenes de compra', 'Pedidos a proveedores, de borrador a recibidos.',
            el('button', { class: 'boton boton-primario', type: 'button', onclick: abrirFormulario }, icono('mas'), 'Nueva orden')),
        cargando());

    if (parametros.nueva) {
        // Se quita ?nueva=1 de la dirección (sin recargar) para que al actualizar no se abra otra vez.
        history.replaceState(null, '', '#/ordenes');
        abrirFormulario();
    }

    const respuesta = await api('GET', '/api/ordenes');
    if (!respuesta.ok) {
        contenedor.querySelector('.cargando').replaceWith(alerta(respuesta.mensaje));
        return;
    }

    const ordenes = [...respuesta.datos].sort((a, b) => b.id - a.id);
    const visibles = filtro ? ordenes.filter(o => o.estado === filtro) : ordenes;

    // Pestañas por estado: son enlaces, así el filtro queda en la dirección y se puede compartir.
    const pestanas = el('nav', { class: 'pestanas', 'aria-label': 'Filtrar por estado' },
        [null, ...ESTADOS].map(estado => {
            const cuenta = estado ? ordenes.filter(o => o.estado === estado).length : ordenes.length;
            return el('a', {
                href: estado ? `#/ordenes?estado=${estado}` : '#/ordenes',
                class: estado === filtro ? 'activa' : null,
                'aria-current': estado === filtro ? 'page' : null,
            }, estado ? PLURAL[estado] : 'Todas', el('span', { class: 'cuenta' }, cuenta));
        }));

    const columnas = [
        { titulo: 'Orden', valor: o => el('a', { class: 'mono', href: `#/ordenes/${o.id}` }, `#${o.id}`) },
        { titulo: 'Proveedor', valor: o => o.proveedor },
        { titulo: 'Estado', valor: o => insigniaEstado(o.estado) },
        { titulo: 'Monto', clase: 'numero', valor: o => formatearDop(o.montoDop) },
        { titulo: 'Último cambio', valor: o => formatearFecha(o.fechaActualizacion) },
        { titulo: el('span', { class: 'solo-lector' }, 'Acciones'), clase: 'columna-acciones', valor: o => el('div', { class: 'acciones' }, el('a', { class: 'boton boton-pequeno', href: `#/ordenes/${o.id}` }, 'Ver')) },
    ];

    const textoVacio = filtro
        ? `No hay órdenes en estado ${filtro}.`
        : 'Todavía no hay órdenes. Crea la primera para pedir mercancía a un proveedor.';
    contenedor.querySelector('.cargando').replaceWith(pestanas, tabla(columnas, visibles, textoVacio));
}

/** Modal para crear una orden. Al crearla se abre su detalle. */
function abrirFormulario() {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, 'Crear orden');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Proveedor', el('input', { name: 'proveedor', required: true, autocomplete: 'organization' })),
        campo('Monto (RD$)', el('input', { name: 'montoDop', type: 'number', min: 0, step: '0.01', inputmode: 'decimal', required: true }),
            'Total de la orden en pesos dominicanos.'),
        el('p', { class: 'texto-suave' }, 'La orden se crea como Borrador. Después la puedes enviar al proveedor.'),
        el('div', { class: 'modal-pie' },
            el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
            boton));

    const ventana = modal('Nueva orden de compra', formulario);
    formulario.querySelector('input').focus();

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);
        const respuesta = await mientras(boton, () =>
            api('POST', '/api/ordenes', { proveedor: datos.proveedor, montoDop: numeroOVacio(datos.montoDop) }));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        ventana.cerrar();
        toast(`Orden #${respuesta.datos.id} creada como Borrador.`, 'exito');
        location.hash = `#/ordenes/${respuesta.datos.id}`;
    });
}

// ---------- Detalle ----------

async function mostrarDetalle(contenedor, id) {
    contenedor.append(cargando());
    const respuesta = await api('GET', `/api/ordenes/${encodeURIComponent(id)}`);

    if (!respuesta.ok) {
        contenedor.replaceChildren(
            volverALista(),
            cabecera(`Orden #${id}`),
            vacio(respuesta.mensaje, el('a', { class: 'boton boton-secundario', href: '#/ordenes' }, 'Ver todas las órdenes')));
        return;
    }
    pintarDetalle(contenedor, respuesta.datos);
}

function pintarDetalle(contenedor, orden) {
    const usuario = usuarioActual();
    const creador = orden.creadaPorUsuarioId === usuario.id ? 'Tú' : `Usuario #${orden.creadaPorUsuarioId}`;

    contenedor.replaceChildren(
        volverALista(),
        cabecera(`Orden #${orden.id}`, orden.proveedor, ...acciones(contenedor, orden)),
        el('section', { class: 'tarjeta' }, etapas(orden.estado)),
        el('div', { class: 'rejilla-dos' },
            el('section', { class: 'tarjeta' },
                el('h2', {}, 'Datos de la orden'),
                el('dl', { class: 'datos' },
                    el('dt', {}, 'Proveedor'), el('dd', {}, orden.proveedor),
                    el('dt', {}, 'Estado'), el('dd', {}, insigniaEstado(orden.estado)),
                    el('dt', {}, 'Monto'), el('dd', { class: 'mono' }, formatearDop(orden.montoDop)),
                    el('dt', {}, 'Creada por'), el('dd', {}, creador),
                    el('dt', {}, 'Creada'), el('dd', {}, formatearFecha(orden.fechaCreacion)),
                    el('dt', {}, 'Último cambio'), el('dd', {}, formatearFecha(orden.fechaActualizacion)))),
            tarjetaTotalUsd(orden)));
}

/** Botones según el estado: Borrador → Enviar / Cancelar; Enviada → Recibir / Cancelar (solo Administrador). */
function acciones(contenedor, orden) {
    const botones = [];
    const puedeCancelar = orden.estado === 'Borrador' || (orden.estado === 'Enviada' && esAdministrador());

    if (puedeCancelar) {
        botones.push(el('button', {
            class: 'boton boton-secundario',
            type: 'button',
            onclick: async evento => {
                const boton = evento.currentTarget; // después del await, el evento ya no lo tiene
                const aceptado = await confirmar(`Cancelar la orden #${orden.id}`,
                    `La orden a ${orden.proveedor} pasará a Cancelada y no se podrá enviar ni recibir.`,
                    { textoBoton: 'Cancelar orden', peligro: true });
                if (aceptado) {
                    await cambiarEstado(contenedor, orden, 'cancelar', 'Orden cancelada.', boton);
                }
            },
        }, 'Cancelar orden'));
    }
    if (orden.estado === 'Borrador') {
        botones.push(el('button', {
            class: 'boton boton-primario',
            type: 'button',
            onclick: evento => cambiarEstado(contenedor, orden, 'enviar', 'Orden enviada al proveedor.', evento.currentTarget),
        }, icono('flecha'), 'Enviar al proveedor'));
    }
    if (orden.estado === 'Enviada') {
        botones.push(el('button', {
            class: 'boton boton-primario',
            type: 'button',
            onclick: evento => cambiarEstado(contenedor, orden, 'recibir', 'Orden recibida. La mercancía entró al inventario.', evento.currentTarget),
        }, icono('caja'), 'Marcar como recibida'));
    }
    return botones;
}

async function cambiarEstado(contenedor, orden, accion, textoExito, boton) {
    const respuesta = await mientras(boton, () => api('POST', `/api/ordenes/${orden.id}/${accion}`));
    if (!respuesta.ok) {
        // Por ejemplo: un Estándar sin el permiso RecibirOrdenesDeCompra, o una orden que cambió en otra pestaña.
        toast(respuesta.mensaje, 'error');
        return;
    }
    toast(textoExito, 'exito');
    pintarDetalle(contenedor, respuesta.datos);
}

/** Recorrido de la orden. Cancelada reemplaza a la etapa que no llegó a ocurrir. */
function etapas(estado) {
    const pasos = estado === 'Cancelada' ? ['Borrador', 'Cancelada'] : ['Borrador', 'Enviada', 'Recibida'];
    const actual = pasos.indexOf(estado);
    return el('ol', { class: 'etapas', 'aria-label': `Estado actual: ${estado}` },
        pasos.map((paso, indice) => {
            let clase = indice < actual ? 'hecha' : indice === actual ? 'actual' : null;
            if (paso === 'Cancelada') {
                clase = 'cancelada';
            }
            return el('li', { class: clase, 'aria-current': indice === actual ? 'step' : null }, paso);
        }));
}

/** Total en dólares: se pide al abrir el detalle. Si el servicio externo falla (503), se explica y se puede reintentar. */
function tarjetaTotalUsd(orden) {
    const cuerpo = el('div', {}, cargando('Consultando la tasa del día…'));
    const tarjeta = el('section', { class: 'tarjeta' }, el('h2', {}, 'Total en dólares'), cuerpo);

    async function consultar() {
        cuerpo.replaceChildren(cargando('Consultando la tasa del día…'));
        const respuesta = await api('GET', `/api/ordenes/${orden.id}/total-usd`);
        if (!respuesta.ok) {
            cuerpo.replaceChildren(
                alerta(respuesta.mensaje, respuesta.estado === 503 ? 'info' : 'error'),
                el('div', { class: 'acciones-formulario' },
                    el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button', onclick: consultar }, 'Reintentar')));
            return;
        }
        const total = respuesta.datos;
        cuerpo.replaceChildren(
            el('p', { class: 'cifra-grande' }, formatearUsd(total.montoUsd)),
            el('p', { class: 'texto-suave', style: { marginTop: '10px' } },
                `${formatearDop(total.montoDop)} a ${formatearDop(total.pesosPorDolar)} por dólar`),
            el('p', { class: 'rotulo', style: { marginTop: '6px' } }, `Tasa del ${total.fechaTasa}`));
    }

    consultar();
    return tarjeta;
}

function volverALista() {
    return el('a', { class: 'volver', href: '#/ordenes' }, icono('flecha'), 'Órdenes de compra');
}
