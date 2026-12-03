// Historial de auditoría (solo Administrador, RF-AUD-07).
//
// GET /api/admin/auditoria?usuarioId=&entidad=&desde=&hasta= → del más nuevo al más viejo:
//   [{ id, usuarioId, usuarioCorreo, accion, entidad, entidadId, fecha, valorAnterior, valorNuevo }]
// valorAnterior y valorNuevo son textos JSON con solo los campos que cambiaron ("{}" si no había).
// Aquí se leen con JSON.parse (dentro de try, por si llega algo que no es JSON) y se muestran como
// "Campo: anterior → nuevo". Los valores se insertan como texto, nunca como HTML.
//
// Los filtros van en la dirección (#/admin/auditoria?entidad=Usuario&desde=...).

import { api } from '../api.js';
import { el, cabecera, tabla, campo, alerta, cargando, icono, formatearFecha } from '../ui.js';

const ENTIDADES = [
    { valor: 'SolicitudPermiso', texto: 'Solicitud de permiso' },
    { valor: 'Documento', texto: 'Documento' },
    { valor: 'Usuario', texto: 'Usuario' },
];

// Texto de cada acción (AccionAuditoria en el Core). Si llega una que no está, se muestra tal cual.
const ACCIONES = {
    AprobarSolicitudPermiso: 'Aprobó una solicitud',
    RechazarSolicitudPermiso: 'Rechazó una solicitud',
    SubirDocumento: 'Subió un documento',
    EliminarDocumento: 'Eliminó un documento',
    CambiarRol: 'Cambió el rol',
    DesactivarUsuario: 'Desactivó un usuario',
    ReactivarUsuario: 'Reactivó un usuario',
    ForzarRestablecimientoContrasena: 'Forzó un cambio de contraseña',
    RestablecerContrasena: 'Restableció su contraseña',
};

const FILTROS = ['usuarioId', 'entidad', 'desde', 'hasta'];

export async function mostrar(contenedor, parametros) {
    const filtros = Object.fromEntries(FILTROS.map(f => [f, parametros[f] ?? '']));

    const zonaFiltros = el('div', {}, cargando());
    const zonaTabla = el('div', {}, cargando());
    contenedor.append(
        cabecera('Auditoría', 'Quién cambió qué y cuándo. El historial no se puede editar ni borrar.'),
        zonaFiltros,
        zonaTabla);

    // La lista de usuarios es para el selector del filtro; si falla, el filtro queda como número.
    const consulta = new URLSearchParams(Object.entries(filtros).filter(([, valor]) => valor));
    const [usuarios, registros] = await Promise.all([
        api('GET', '/api/admin/usuarios'),
        api('GET', `/api/admin/auditoria${consulta.size ? `?${consulta}` : ''}`),
    ]);

    zonaFiltros.replaceChildren(formularioFiltros(filtros, usuarios.ok ? usuarios.datos : null));

    if (!registros.ok) {
        // 400 con un mensaje claro si un filtro no es válido (por ejemplo, "desde" después de "hasta").
        zonaTabla.replaceChildren(alerta(registros.mensaje));
        return;
    }

    zonaTabla.replaceChildren(tabla([
        { titulo: 'Fecha', valor: r => el('span', { style: { whiteSpace: 'nowrap' } }, formatearFecha(r.fecha)) },
        {
            titulo: 'Usuario',
            valor: r => el('div', { class: 'celda-doble' }, r.usuarioCorreo, el('small', { class: 'mono' }, `id ${r.usuarioId}`)),
        },
        { titulo: 'Acción', valor: r => ACCIONES[r.accion] ?? r.accion },
        {
            titulo: 'Sobre',
            valor: r => el('div', { class: 'celda-doble' },
                ENTIDADES.find(e => e.valor === r.entidad)?.texto ?? r.entidad,
                el('small', { class: 'mono' }, `id ${r.entidadId}`)),
        },
        { titulo: 'Cambio', valor: r => cambios(r.valorAnterior, r.valorNuevo) },
    ], registros.datos, hayFiltros(filtros)
        ? 'No hay registros con estos filtros.'
        : 'Todavía no hay cambios registrados.'));
}

function hayFiltros(filtros) {
    return FILTROS.some(f => filtros[f]);
}

function formularioFiltros(filtros, usuarios) {
    const controlUsuario = usuarios
        ? el('select', { name: 'usuarioId' },
            el('option', { value: '' }, 'Todos'),
            usuarios.map(u => el('option', { value: u.id, selected: String(u.id) === filtros.usuarioId }, `${u.nombre} (${u.correo})`)))
        : el('input', { name: 'usuarioId', type: 'number', min: 1, value: filtros.usuarioId, placeholder: 'Id' });

    const controlEntidad = el('select', { name: 'entidad' },
        el('option', { value: '' }, 'Todas'),
        ENTIDADES.map(e => el('option', { value: e.valor, selected: e.valor === filtros.entidad }, e.texto)));

    const formulario = el('form', { class: 'filtros', 'aria-label': 'Filtros del historial' },
        campo('Usuario', controlUsuario),
        campo('Sobre', controlEntidad),
        campo('Desde', el('input', { type: 'date', name: 'desde', value: filtros.desde })),
        campo('Hasta', el('input', { type: 'date', name: 'hasta', value: filtros.hasta })),
        el('button', { class: 'boton boton-primario', type: 'submit' }, icono('buscar'), 'Filtrar'),
        hayFiltros(filtros) ? el('a', { class: 'boton boton-enlace', href: '#/admin/auditoria' }, 'Quitar filtros') : null);

    formulario.addEventListener('submit', evento => {
        evento.preventDefault();
        const consulta = new URLSearchParams();
        for (const [nombre, valor] of new FormData(formulario)) {
            if (String(valor).trim()) {
                consulta.set(nombre, String(valor).trim());
            }
        }
        location.hash = consulta.size ? `#/admin/auditoria?${consulta}` : '#/admin/auditoria';
    });

    return formulario;
}

/** Convierte el texto JSON en objeto. Si no es un objeto JSON válido, devuelve null. */
function leerJson(texto) {
    try {
        const valor = JSON.parse(texto);
        return valor && typeof valor === 'object' && !Array.isArray(valor) ? valor : null;
    } catch {
        return null;
    }
}

/** Lista "Campo: anterior → nuevo" con todos los campos que aparecen en alguno de los dos lados. */
function cambios(textoAnterior, textoNuevo) {
    const anterior = leerJson(textoAnterior);
    const nuevo = leerJson(textoNuevo);

    // Si alguno no se pudo leer, se muestran los textos tal cual.
    if (!anterior || !nuevo) {
        return el('dl', { class: 'cambios' },
            el('dt', {}, 'Antes'), el('dd', {}, el('del', {}, textoAnterior ?? '—')),
            el('dt', {}, 'Después'), el('dd', {}, el('ins', {}, textoNuevo ?? '—')));
    }

    const campos = [...new Set([...Object.keys(anterior), ...Object.keys(nuevo)])];
    if (campos.length === 0) {
        return el('span', { class: 'texto-suave' }, 'Sin detalle');
    }

    return el('dl', { class: 'cambios' }, campos.map(nombre => [
        el('dt', {}, nombre),
        el('dd', {},
            nombre in anterior ? el('del', {}, valorLegible(anterior[nombre])) : null,
            nombre in anterior && nombre in nuevo ? icono('flecha') : null,
            nombre in nuevo ? el('ins', {}, valorLegible(nuevo[nombre])) : null),
    ]));
}

function valorLegible(valor) {
    if (valor === null || valor === undefined) {
        return 'vacío';
    }
    if (typeof valor === 'boolean') {
        return valor ? 'sí' : 'no';
    }
    if (typeof valor === 'object') {
        return JSON.stringify(valor);
    }
    return String(valor);
}
