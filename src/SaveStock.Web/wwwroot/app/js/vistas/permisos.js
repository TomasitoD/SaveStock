// Permisos (RF-GP-01 a RF-GP-09, #44, #118).
//
// Cualquier usuario: pide un permiso (POST /api/permisos/solicitudes { permiso }) y ve sus
// solicitudes (GET /api/permisos/solicitudes/mias) con el estado y el motivo si fue rechazada.
// Los permisos que se pueden pedir vienen de GET /api/permisos/catalogo (RF-GP-09).
// Administrador: además ve las pendientes de todos (GET /api/permisos/solicitudes/pendientes) y las
// aprueba (POST .../{id}/aprobar) o las rechaza con un motivo (POST .../{id}/rechazar { motivo }),
// y consulta el historial de todas las solicitudes (GET /api/permisos/solicitudes, RF-GP-08).
//
// La pestaña va en la dirección (#/permisos?pestana=historial) para que se pueda volver a ella.
// Las reglas (no resolver la propia, no repetir una pendiente) las aplica la API: aquí solo se
// muestra el mensaje que responde.

import { api } from '../api.js';
import { usuarioActual, esAdministrador } from '../sesion.js';
import {
    el, cabecera, tabla, campo, alerta, mientras, toast, modal, confirmar,
    formatearFecha, insigniaEstado, cargando, icono,
} from '../ui.js';

// Texto que el usuario entiende para cada permiso del catálogo. La lista de permisos la da la API;
// si llega uno que no está aquí, se muestra con su nombre tal cual y sin descripción.
const TEXTO_PERMISO = {
    VerListadoUsuarios: {
        nombre: 'Ver el listado de usuarios',
        descripcion: 'Consultar la lista de usuarios del sistema, que por rol es solo de Administradores.',
    },
    RecibirOrdenesDeCompra: {
        nombre: 'Recibir órdenes de compra',
        descripcion: 'Marcar como recibidas tus propias órdenes de compra enviadas, que por rol es solo de Administradores.',
    },
};

function nombrePermiso(valor) {
    return TEXTO_PERMISO[valor]?.nombre ?? valor;
}

function descripcionPermiso(valor) {
    return TEXTO_PERMISO[valor]?.descripcion ?? '';
}

// Pestañas del Administrador. Un Estándar solo ve sus solicitudes, sin pestañas.
const PESTANAS = [
    { valor: 'pendientes', texto: 'Por resolver' },
    { valor: 'historial', texto: 'Historial' },
    { valor: 'mias', texto: 'Mis solicitudes' },
];

export async function mostrar(contenedor, parametros) {
    const admin = esAdministrador();
    const pestana = !admin ? 'mias'
        : PESTANAS.some(p => p.valor === parametros.pestana) ? parametros.pestana : 'pendientes';

    contenedor.append(cabecera('Permisos',
        admin
            ? 'Resuelve las solicitudes de los usuarios y revisa las tuyas.'
            : 'Pide un permiso que tu rol no te da y sigue el estado de tus solicitudes.'));

    if (admin) {
        contenedor.append(el('nav', { class: 'pestanas', 'aria-label': 'Secciones de permisos' },
            PESTANAS.map(p => enlacePestana(p.texto, `#/permisos?pestana=${p.valor}`, pestana === p.valor))));
    }

    const zona = el('div', { class: 'vista' });
    contenedor.append(zona);

    if (pestana === 'pendientes') {
        await mostrarPendientes(zona);
    } else if (pestana === 'historial') {
        await mostrarHistorial(zona);
    } else {
        await mostrarMias(zona);
    }
}

function enlacePestana(texto, ruta, activa) {
    return el('a', { href: ruta, 'aria-selected': activa ? 'true' : 'false' }, texto);
}

// ---------- Mis solicitudes ----------

async function mostrarMias(zona) {
    const zonaTabla = el('section', {}, cargando());
    const zonaFormulario = el('section', { class: 'tarjeta' }, el('h2', {}, 'Pedir un permiso'), cargando());
    zona.replaceChildren(
        el('div', { class: 'rejilla-dos' }, zonaFormulario, ayudaEstados()),
        el('h2', {}, 'Mis solicitudes'),
        zonaTabla);
    await Promise.all([
        cargarFormulario(zonaFormulario, () => cargarMias(zonaTabla)),
        cargarMias(zonaTabla),
    ]);
}

async function cargarMias(zonaTabla) {
    const respuesta = await api('GET', '/api/permisos/solicitudes/mias');
    if (!respuesta.ok) {
        zonaTabla.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    zonaTabla.replaceChildren(tabla([
        { titulo: 'N.º', valor: s => el('span', { class: 'mono' }, s.id) },
        { titulo: 'Permiso', valor: s => nombrePermiso(s.permiso) },
        { titulo: 'Estado', valor: s => insigniaEstado(s.estado) },
        { titulo: 'Pedida', clase: 'fecha', valor: s => formatearFecha(s.fechaCreacion) },
        { titulo: 'Resuelta', valor: s => resolucion(s) },
        { titulo: 'Motivo del rechazo', valor: s => s.motivoRechazo ?? el('span', { class: 'texto-suave' }, '—') },
    ], respuesta.datos, 'Todavía no has pedido ningún permiso.'));
}

/** "29 nov 2026, 10:15 · por Ana" o un guion si sigue pendiente. */
function resolucion(solicitud) {
    if (!solicitud.fechaResolucion) {
        return el('span', { class: 'texto-suave' }, '—');
    }
    return el('span', {},
        formatearFecha(solicitud.fechaResolucion),
        solicitud.aprobador ? el('span', { class: 'texto-suave' }, ` · por ${solicitud.aprobador.nombre}`) : null);
}

/** Pide el catálogo a la API y, con él, arma el formulario. Si falla, muestra el mensaje de la API. */
async function cargarFormulario(zonaFormulario, alCrear) {
    const titulo = zonaFormulario.firstChild;
    const respuesta = await api('GET', '/api/permisos/catalogo');
    if (!respuesta.ok) {
        zonaFormulario.replaceChildren(titulo, alerta(respuesta.mensaje));
        return;
    }
    if (respuesta.datos.length === 0) {
        zonaFormulario.replaceChildren(titulo, el('p', { class: 'texto-suave' }, 'No hay permisos que se puedan pedir.'));
        return;
    }
    zonaFormulario.replaceChildren(titulo, formularioSolicitud(respuesta.datos, alCrear));
}

function formularioSolicitud(catalogo, alCrear) {
    const zonaMensaje = el('div');
    const descripcion = el('small', {}, descripcionPermiso(catalogo[0]));
    const selector = el('select', { name: 'permiso', required: true },
        catalogo.map(permiso => el('option', { value: permiso }, nombrePermiso(permiso))));
    selector.addEventListener('change', () => {
        descripcion.textContent = descripcionPermiso(selector.value);
    });

    const etiqueta = campo('Permiso', selector);
    etiqueta.append(descripcion);

    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, icono('permisos'), 'Pedir permiso');
    const formulario = el('form', { class: 'formulario' },
        zonaMensaje,
        etiqueta,
        el('div', { class: 'acciones-formulario' }, boton));

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const respuesta = await mientras(boton, () =>
            api('POST', '/api/permisos/solicitudes', { permiso: selector.value }));
        if (!respuesta.ok) {
            // 409: ya tiene el permiso o ya hay una pendiente para el mismo.
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        zonaMensaje.replaceChildren();
        toast('Solicitud enviada. Un Administrador la revisará.', 'exito');
        await alCrear();
    });

    return formulario;
}

function ayudaEstados() {
    return el('section', { class: 'tarjeta' },
        el('h2', {}, 'Cómo avanza una solicitud'),
        el('div', { class: 'datos' },
            el('div', {}, insigniaEstado('Pendiente')), el('p', {}, 'Espera que un Administrador la revise.'),
            el('div', {}, insigniaEstado('Aplicada')), el('p', {}, 'Se aprobó y ya tienes el permiso.'),
            el('div', {}, insigniaEstado('Rechazada')), el('p', {}, 'No se aprobó. El motivo aparece en la tabla.')),
        el('p', { class: 'texto-suave', style: { marginTop: '14px' } }, 'Recibes una notificación cuando se resuelve.'));
}

// ---------- Historial (Administrador) ----------

/**
 * Todas las solicitudes de todos los usuarios, de la más reciente a la más antigua (RF-GP-08).
 * El filtro por estado se aplica aquí, sobre la lista que ya llegó: no vuelve a llamar a la API.
 */
async function mostrarHistorial(zona) {
    zona.replaceChildren(cargando());
    const respuesta = await api('GET', '/api/permisos/solicitudes');
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const solicitudes = respuesta.datos;
    // Los estados que aparecen en la lista, en el orden en que se ven por primera vez.
    const estados = [...new Set(solicitudes.map(s => s.estado))];
    const selector = el('select', { name: 'estado' },
        el('option', { value: '' }, 'Todos'),
        estados.map(estado => el('option', { value: estado }, estado)));
    const cuenta = el('p', { class: 'texto-suave filtros-cuenta', 'aria-live': 'polite' });
    const zonaTabla = el('div');

    const pintar = () => {
        const filtradas = selector.value ? solicitudes.filter(s => s.estado === selector.value) : solicitudes;
        cuenta.textContent = `${filtradas.length} de ${solicitudes.length} solicitudes`;
        zonaTabla.replaceChildren(tabla([
            { titulo: 'N.º', valor: s => el('span', { class: 'mono' }, s.id) },
            { titulo: 'Solicitante', valor: s => s.solicitante.nombre },
            { titulo: 'Permiso', valor: s => nombrePermiso(s.permiso) },
            { titulo: 'Estado', valor: s => insigniaEstado(s.estado) },
            { titulo: 'Pedida', clase: 'fecha', valor: s => formatearFecha(s.fechaCreacion) },
            { titulo: 'Resuelta', valor: s => resolucion(s) },
            { titulo: 'Motivo del rechazo', valor: s => s.motivoRechazo ?? el('span', { class: 'texto-suave' }, '—') },
        ], filtradas, selector.value ? 'Ninguna solicitud tiene ese estado.' : 'Todavía nadie ha pedido un permiso.'));
    };
    selector.addEventListener('change', pintar);

    zona.replaceChildren(
        el('div', { class: 'filtros', role: 'search', 'aria-label': 'Filtrar el historial' },
            campo('Estado', selector),
            cuenta),
        zonaTabla);
    pintar();
}

// ---------- Por resolver (Administrador) ----------

async function mostrarPendientes(zona) {
    zona.replaceChildren(cargando());
    const respuesta = await api('GET', '/api/permisos/solicitudes/pendientes');
    if (!respuesta.ok) {
        zona.replaceChildren(alerta(respuesta.mensaje));
        return;
    }

    const recargar = () => mostrarPendientes(zona);
    const miId = usuarioActual()?.id;

    zona.replaceChildren(tabla([
        { titulo: 'N.º', valor: s => el('span', { class: 'mono' }, s.id) },
        { titulo: 'Solicitante', valor: s => s.solicitante.nombre },
        { titulo: 'Permiso', valor: s => nombrePermiso(s.permiso) },
        { titulo: 'Pedida', clase: 'fecha', valor: s => formatearFecha(s.fechaCreacion) },
        {
            titulo: 'Acciones',
            clase: 'columna-acciones',
            valor: s => s.solicitante.id === miId
                // La API también lo rechaza (RF-GP-07); aquí se avisa antes de intentarlo.
                ? el('span', { class: 'texto-suave' }, 'Tuya: la resuelve otro Administrador')
                : el('div', { class: 'acciones' },
                    el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button', onclick: () => rechazar(s, recargar) }, 'Rechazar'),
                    el('button', { class: 'boton boton-primario boton-pequeno', type: 'button', onclick: evento => aprobar(s, evento.currentTarget, recargar) }, 'Aprobar')),
        },
    ], respuesta.datos, 'No hay solicitudes por resolver.'));
}

async function aprobar(solicitud, boton, recargar) {
    const aceptado = await confirmar('Aprobar solicitud',
        `${solicitud.solicitante.nombre} recibirá el permiso «${nombrePermiso(solicitud.permiso)}» de inmediato.`,
        { textoBoton: 'Aprobar' });
    if (!aceptado) {
        return;
    }

    const respuesta = await mientras(boton, () => api('POST', `/api/permisos/solicitudes/${solicitud.id}/aprobar`));
    if (!respuesta.ok) {
        toast(respuesta.mensaje, 'error');
        return;
    }
    toast(`Solicitud aprobada. ${solicitud.solicitante.nombre} ya tiene el permiso.`, 'exito');
    await recargar();
}

function rechazar(solicitud, recargar) {
    const zonaMensaje = el('div');
    const motivo = el('textarea', { name: 'motivo', required: true, maxlength: 500, placeholder: 'Por ejemplo: ese permiso no hace falta para tu trabajo.' });
    const botonRechazar = el('button', { class: 'boton boton-peligro', type: 'submit' }, 'Rechazar');

    const formulario = el('form', { class: 'formulario', novalidate: true },
        el('p', { class: 'texto-suave' },
            `${solicitud.solicitante.nombre} pidió «${nombrePermiso(solicitud.permiso)}». Verá este motivo en sus solicitudes.`),
        zonaMensaje,
        campo('Motivo del rechazo', motivo),
        el('div', { class: 'modal-pie' },
            el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
            botonRechazar));

    const ventana = modal('Rechazar solicitud', formulario);
    motivo.focus();

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        if (!motivo.value.trim()) {
            zonaMensaje.replaceChildren(alerta('Escribe el motivo del rechazo.'));
            motivo.focus();
            return;
        }

        const respuesta = await mientras(botonRechazar, () =>
            api('POST', `/api/permisos/solicitudes/${solicitud.id}/rechazar`, { motivo: motivo.value.trim() }));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        ventana.cerrar();
        toast('Solicitud rechazada. Se le avisó al solicitante.', 'exito');
        await recargar();
    });
}
