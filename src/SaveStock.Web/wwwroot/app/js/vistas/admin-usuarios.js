// Usuarios (solo Administrador, RF-CA-06).
//
// - GET /api/admin/usuarios → [{ id, nombre, correo, rol, activo, cuentaActivada }]
// - PUT /api/admin/usuarios/{id}/rol { rol: 'Administrador' | 'Estandar' }
// - POST /api/admin/usuarios/{id}/desactivar y /reactivar
// - POST /api/admin/usuarios/{id}/forzar-restablecimiento: invalida la contraseña y le envía un código.
//
// Cada acción pide confirmación y, al terminar, se vuelve a pedir la lista. Las reglas (no cambiar
// el propio rol, no desactivarse a sí mismo) las aplica la API; en la fila propia no se muestran botones.

import { api } from '../api.js';
import { usuarioActual } from '../sesion.js';
import {
    el, cabecera, tabla, campo, alerta, cargando, mientras, toast, confirmar, icono,
    insigniaRol, textoRol,
} from '../ui.js';

export async function mostrar(contenedor) {
    const buscador = el('input', { type: 'search', name: 'buscar', placeholder: 'Nombre o correo', autocomplete: 'off' });
    const zonaTabla = el('div', {}, cargando());
    let usuarios = [];

    contenedor.append(
        cabecera('Usuarios', 'Cambia el rol, desactiva o reactiva cuentas y fuerza un cambio de contraseña.'),
        el('div', { class: 'filtros' }, campo('Buscar', buscador)),
        zonaTabla);

    const pintar = () => {
        const texto = buscador.value.trim().toLowerCase();
        const visibles = usuarios.filter(u =>
            !texto || u.nombre.toLowerCase().includes(texto) || u.correo.toLowerCase().includes(texto));
        zonaTabla.replaceChildren(tablaUsuarios(visibles, cargar));
    };

    const cargar = async () => {
        const respuesta = await api('GET', '/api/admin/usuarios');
        if (!respuesta.ok) {
            zonaTabla.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        usuarios = respuesta.datos;
        pintar();
    };

    buscador.addEventListener('input', pintar);
    await cargar();
}

function tablaUsuarios(usuarios, recargar) {
    const miId = usuarioActual()?.id;

    return tabla([
        {
            titulo: 'Usuario',
            valor: u => el('div', { class: 'celda-doble' },
                el('strong', {}, u.nombre, u.id === miId ? el('span', { class: 'texto-suave' }, ' (tú)') : null),
                el('small', {}, u.correo)),
        },
        { titulo: 'Rol', valor: u => insigniaRol(u.rol) },
        { titulo: 'Estado', valor: u => insigniaCuenta(u) },
        { titulo: 'Acciones', clase: 'columna-acciones', valor: u => u.id === miId ? el('span', { class: 'texto-suave' }, '—') : acciones(u, recargar) },
    ], usuarios, 'No hay usuarios que coincidan con la búsqueda.');
}

/** Activo, Inactivo (desactivado por un Administrador) o Sin activar (no abrió el enlace del correo). */
function insigniaCuenta(usuario) {
    if (!usuario.activo) {
        return el('span', { class: 'insignia insignia-neutra' }, 'Inactivo');
    }
    if (!usuario.cuentaActivada) {
        return el('span', { class: 'insignia insignia-aviso' }, 'Sin activar');
    }
    return el('span', { class: 'insignia insignia-exito' }, 'Activo');
}

function acciones(usuario, recargar) {
    const otroRol = usuario.rol === 'Administrador' ? 'Estandar' : 'Administrador';

    const botonRol = el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button' },
        `Hacer ${textoRol(otroRol)}`);
    botonRol.addEventListener('click', () => ejecutar(botonRol, recargar, {
        titulo: 'Cambiar rol',
        texto: `${usuario.nombre} pasará de ${textoRol(usuario.rol)} a ${textoRol(otroRol)}.`,
        textoBoton: `Hacer ${textoRol(otroRol)}`,
        peticion: () => api('PUT', `/api/admin/usuarios/${usuario.id}/rol`, { rol: otroRol }),
    }));

    const botonClave = el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button', title: 'Forzar cambio de contraseña' },
        icono('llave'), 'Contraseña');
    botonClave.addEventListener('click', () => ejecutar(botonClave, recargar, {
        titulo: 'Forzar cambio de contraseña',
        texto: `La contraseña actual de ${usuario.nombre} deja de servir y se le envía un código a ${usuario.correo} para elegir una nueva.`,
        textoBoton: 'Forzar cambio',
        peligro: true,
        peticion: () => api('POST', `/api/admin/usuarios/${usuario.id}/forzar-restablecimiento`),
    }));

    const botonEstado = usuario.activo
        ? el('button', { class: 'boton boton-peligro boton-pequeno', type: 'button' }, 'Desactivar')
        : el('button', { class: 'boton boton-primario boton-pequeno', type: 'button' }, 'Reactivar');
    botonEstado.addEventListener('click', () => ejecutar(botonEstado, recargar, usuario.activo
        ? {
            titulo: 'Desactivar usuario',
            texto: `${usuario.nombre} no podrá iniciar sesión y se cerrarán sus sesiones abiertas. Puedes reactivarlo después.`,
            textoBoton: 'Desactivar',
            peligro: true,
            peticion: () => api('POST', `/api/admin/usuarios/${usuario.id}/desactivar`),
        }
        : {
            titulo: 'Reactivar usuario',
            texto: `${usuario.nombre} podrá volver a iniciar sesión.`,
            textoBoton: 'Reactivar',
            peticion: () => api('POST', `/api/admin/usuarios/${usuario.id}/reactivar`),
        }));

    return el('div', { class: 'acciones' }, botonRol, botonClave, botonEstado);
}

/** Pide confirmación, llama a la API, muestra su mensaje y recarga la lista. */
async function ejecutar(boton, recargar, accion) {
    const aceptado = await confirmar(accion.titulo, accion.texto, { textoBoton: accion.textoBoton, peligro: accion.peligro });
    if (!aceptado) {
        return;
    }
    const respuesta = await mientras(boton, accion.peticion);
    toast(respuesta.mensaje ?? 'Listo.', respuesta.ok ? 'exito' : 'error');
    if (respuesta.ok) {
        await recargar();
    }
}
