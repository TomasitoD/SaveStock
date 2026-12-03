// Sesión del navegador: guarda el token que devuelve POST /api/sesion/iniciar y los datos del usuario.
//
// El token va en sessionStorage (no en localStorage): se borra al cerrar la pestaña y no queda
// guardado en el equipo. Los datos del usuario se piden una vez a GET /api/sesion/yo y se guardan
// en memoria mientras la página está abierta.

import { api } from './api.js';

const CLAVE_TOKEN = 'savestock.token';

let usuario = null;

export function guardarSesion(token) {
    sessionStorage.setItem(CLAVE_TOKEN, token);
    usuario = null;
}

export function obtenerToken() {
    return sessionStorage.getItem(CLAVE_TOKEN);
}

/** Olvida el token y el usuario en este navegador (no llama al servidor). */
export function cerrarSesionLocal() {
    sessionStorage.removeItem(CLAVE_TOKEN);
    usuario = null;
}

/**
 * Devuelve { id, nombre, correo, rol } del usuario con sesión, o null si no hay sesión válida.
 * La primera vez lo pide al servidor; después usa la copia en memoria.
 */
export async function cargarUsuario() {
    if (usuario) {
        return usuario;
    }
    if (!obtenerToken()) {
        return null;
    }
    const respuesta = await api('GET', '/api/sesion/yo');
    usuario = respuesta.ok ? respuesta.datos : null;
    return usuario;
}

/** El usuario ya cargado (o null). No llama al servidor. */
export function usuarioActual() {
    return usuario;
}

export function esAdministrador() {
    return usuario?.rol === 'Administrador';
}

/** Cierra la sesión en el servidor (revoca el token) y después en el navegador. */
export async function cerrarSesion() {
    if (obtenerToken()) {
        await api('POST', '/api/sesion/cerrar');
    }
    cerrarSesionLocal();
}

// ---------- Datos que sobreviven al paso por la pantalla de inicio de sesión ----------

const CLAVE_DESTINO = 'savestock.destino';
const CLAVE_AVISO = 'savestock.aviso';

/** Recuerda a qué ruta quería entrar el usuario antes de que se le pidiera iniciar sesión. */
export function guardarDestino(ruta) {
    sessionStorage.setItem(CLAVE_DESTINO, ruta);
}

/** Devuelve la ruta guardada (o null) y la olvida. */
export function tomarDestino() {
    const destino = sessionStorage.getItem(CLAVE_DESTINO);
    sessionStorage.removeItem(CLAVE_DESTINO);
    return destino;
}

/** Un mensaje para mostrar en la pantalla de inicio de sesión (por ejemplo, "Tu sesión terminó"). */
export function guardarAviso(texto) {
    sessionStorage.setItem(CLAVE_AVISO, texto);
}

export function tomarAviso() {
    const aviso = sessionStorage.getItem(CLAVE_AVISO);
    sessionStorage.removeItem(CLAVE_AVISO);
    return aviso;
}
