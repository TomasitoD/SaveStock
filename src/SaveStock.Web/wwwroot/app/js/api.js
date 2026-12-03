// Única puerta hacia la API JSON de SaveStock. Todas las vistas llaman a api() o a descargar().
//
// - Agrega el encabezado Authorization: Bearer <token> si hay sesión.
// - Nunca lanza una excepción por un error HTTP: siempre devuelve { ok, estado, datos, mensaje }.
//   Así cada vista decide qué hacer con el mensaje que manda el servidor ({ "mensaje": "..." }).
// - Si el servidor responde 401 a una petición que llevaba token, la sesión venció o fue revocada:
//   se borra la sesión local y se vuelve a la pantalla de inicio de sesión.

import { obtenerToken, cerrarSesionLocal, guardarAviso } from './sesion.js';

const MENSAJE_SIN_CONEXION = 'No se pudo conectar con el servidor. Revisa tu conexión e inténtalo de nuevo.';

// Mensaje por si el servidor no mandó uno (no debería pasar, pero el usuario siempre ve algo útil).
const MENSAJES_POR_ESTADO = {
    400: 'Revisa los datos e inténtalo de nuevo.',
    401: 'Tu sesión terminó. Inicia sesión de nuevo.',
    403: 'No tienes permiso para realizar esta operación.',
    404: 'No se encontró lo que buscas.',
    409: 'La operación no se puede hacer en el estado actual.',
    423: 'La cuenta está bloqueada temporalmente.',
    503: 'Un servicio externo no está disponible. Inténtalo más tarde.',
};

/**
 * Llama a la API.
 * @param {string} metodo 'GET' | 'POST' | 'PUT' | 'DELETE'
 * @param {string} ruta por ejemplo '/api/ordenes'
 * @param {object|FormData} [cuerpo] objeto (se envía como JSON) o FormData (para subir archivos)
 * @returns {Promise<{ ok: boolean, estado: number, datos: any, mensaje: string|null }>}
 */
export async function api(metodo, ruta, cuerpo) {
    const tokenEnviado = obtenerToken();
    const opciones = { method: metodo, headers: encabezados(tokenEnviado) };

    if (cuerpo instanceof FormData) {
        // El navegador pone el Content-Type multipart con su separador.
        opciones.body = cuerpo;
    } else if (cuerpo !== undefined) {
        opciones.headers['Content-Type'] = 'application/json';
        opciones.body = JSON.stringify(cuerpo);
    }

    let respuesta;
    try {
        respuesta = await fetch(ruta, opciones);
    } catch {
        return { ok: false, estado: 0, datos: null, mensaje: MENSAJE_SIN_CONEXION };
    }

    const datos = await leerJson(respuesta);
    revisarSesionVencida(respuesta.status, tokenEnviado);

    return {
        ok: respuesta.ok,
        estado: respuesta.status,
        datos,
        mensaje: datos?.mensaje ?? (respuesta.ok ? null : mensajePorEstado(respuesta.status)),
    };
}

/**
 * Descarga un archivo que exige sesión (un enlace normal no lleva el token).
 * Se pide como blob, se crea una URL temporal y se hace clic en un enlace invisible.
 * @param {string} ruta por ejemplo '/api/documentos/3/descargar'
 * @param {string} [nombreArchivo] si falta, se usa el que manda el servidor
 * @returns {Promise<{ ok: boolean, estado: number, datos: null, mensaje: string|null }>}
 */
export async function descargar(ruta, nombreArchivo) {
    const tokenEnviado = obtenerToken();
    let respuesta;
    try {
        respuesta = await fetch(ruta, { headers: encabezados(tokenEnviado) });
    } catch {
        return { ok: false, estado: 0, datos: null, mensaje: MENSAJE_SIN_CONEXION };
    }

    if (!respuesta.ok) {
        const datos = await leerJson(respuesta);
        revisarSesionVencida(respuesta.status, tokenEnviado);
        return { ok: false, estado: respuesta.status, datos: null, mensaje: datos?.mensaje ?? mensajePorEstado(respuesta.status) };
    }

    const archivo = await respuesta.blob();
    const url = URL.createObjectURL(archivo);
    const enlace = document.createElement('a');
    enlace.href = url;
    enlace.download = nombreArchivo || nombreDesdeEncabezado(respuesta) || 'archivo';
    document.body.append(enlace);
    enlace.click();
    enlace.remove();
    // Se libera la URL un momento después, cuando el navegador ya empezó la descarga.
    setTimeout(() => URL.revokeObjectURL(url), 1000);

    return { ok: true, estado: respuesta.status, datos: null, mensaje: null };
}

function encabezados(token) {
    return token ? { Authorization: `Bearer ${token}` } : {};
}

/** Lee el cuerpo como JSON si lo es; si no hay cuerpo o no es JSON, devuelve null. */
async function leerJson(respuesta) {
    const tipo = respuesta.headers.get('Content-Type') ?? '';
    if (!tipo.includes('application/json')) {
        return null;
    }
    try {
        return await respuesta.json();
    } catch {
        return null;
    }
}

function revisarSesionVencida(estado, tokenEnviado) {
    // Sin token (por ejemplo, credenciales incorrectas al iniciar sesión) el 401 lo maneja la vista.
    if (estado === 401 && tokenEnviado) {
        cerrarSesionLocal();
        guardarAviso(MENSAJES_POR_ESTADO[401]);
        location.hash = '#/iniciar-sesion';
    }
}

function mensajePorEstado(estado) {
    return MENSAJES_POR_ESTADO[estado] ?? 'Ocurrió un error inesperado. Inténtalo de nuevo.';
}

/** Saca el nombre de Content-Disposition: attachment; filename="factura.pdf"; filename*=UTF-8''factura.pdf */
function nombreDesdeEncabezado(respuesta) {
    const encabezado = respuesta.headers.get('Content-Disposition') ?? '';
    const codificado = encabezado.match(/filename\*=UTF-8''([^;]+)/i);
    if (codificado) {
        return decodeURIComponent(codificado[1]);
    }
    const simple = encabezado.match(/filename="?([^";]+)"?/i);
    return simple ? simple[1] : null;
}
