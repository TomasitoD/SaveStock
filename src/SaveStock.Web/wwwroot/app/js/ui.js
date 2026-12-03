// Piezas de interfaz que usan todas las vistas.
//
// Regla de seguridad: los datos que vienen de la API NUNCA se insertan con innerHTML. Todo se
// construye con el(), que convierte los textos en nodos de texto (textContent). Así, un nombre de
// producto como "<script>…" se muestra tal cual y no se ejecuta.

import { icono } from './iconos.js';

export { icono };

/**
 * Crea un elemento del DOM de forma segura.
 *   el('button', { class: 'boton', onclick: guardar }, 'Guardar')
 *   el('tr', { dataset: { id: 5 } }, el('td', {}, producto.nombre))
 * - Los textos y números de "hijos" se vuelven nodos de texto; los nodos se agregan tal cual;
 *   las listas se recorren; null, undefined y false se ignoran.
 * - Atributos: class, dataset, style (objeto), on<evento> (función), y propiedades como value,
 *   checked o disabled. El resto se pone con setAttribute (true = atributo vacío).
 */
export function el(etiqueta, atributos = {}, ...hijos) {
    const nodo = document.createElement(etiqueta);

    for (const [nombre, valor] of Object.entries(atributos ?? {})) {
        if (valor === null || valor === undefined || valor === false) {
            continue;
        }
        if (nombre === 'class') {
            nodo.className = valor;
        } else if (nombre === 'dataset') {
            Object.assign(nodo.dataset, valor);
        } else if (nombre === 'style' && typeof valor === 'object') {
            Object.assign(nodo.style, valor);
        } else if (nombre.startsWith('on') && typeof valor === 'function') {
            nodo.addEventListener(nombre.slice(2), valor);
        } else if (PROPIEDADES.includes(nombre)) {
            nodo[nombre] = valor;
        } else {
            nodo.setAttribute(nombre, valor === true ? '' : String(valor));
        }
    }

    agregarHijos(nodo, hijos);
    return nodo;
}

// Se asignan como propiedad (no como atributo) para que reflejen el estado actual del control.
const PROPIEDADES = ['value', 'checked', 'disabled', 'selected', 'hidden', 'required', 'multiple'];

function agregarHijos(nodo, hijos) {
    for (const hijo of hijos) {
        if (hijo === null || hijo === undefined || hijo === false) {
            continue;
        }
        if (Array.isArray(hijo)) {
            agregarHijos(nodo, hijo);
        } else if (hijo instanceof Node) {
            nodo.append(hijo);
        } else {
            nodo.append(document.createTextNode(String(hijo)));
        }
    }
}

// ---------- Estructura de una página ----------

/** Fila de título: cabecera('Productos', 'Lo que tienes en el almacén.', botonNuevo) */
export function cabecera(titulo, subtitulo, ...acciones) {
    return el('div', { class: 'pagina-cabecera' },
        el('div', {},
            el('h1', {}, titulo),
            subtitulo ? el('p', {}, subtitulo) : null),
        acciones.length ? el('div', { class: 'acciones' }, acciones) : null);
}

/** Estado vacío: vacio('Todavía no hay órdenes.', botonCrear) */
export function vacio(texto, accion) {
    return el('div', { class: 'vacio' }, icono('caja'), el('p', {}, texto), accion ?? null);
}

export function cargando(texto = 'Cargando…') {
    return el('div', { class: 'cargando', role: 'status' }, texto);
}

/**
 * Tabla a partir de columnas y filas.
 *   tabla([{ titulo: 'Nombre', valor: p => p.nombre },
 *          { titulo: 'Stock', valor: p => p.stock, clase: 'numero' }], productos)
 * "valor" devuelve un texto o un nodo. "clase" (opcional) se pone en la celda y el encabezado.
 * Si no hay filas, muestra vacio(textoVacio).
 */
export function tabla(columnas, filas, textoVacio = 'No hay datos para mostrar.') {
    if (!filas || filas.length === 0) {
        return vacio(textoVacio);
    }
    return el('div', { class: 'tabla-contenedor' },
        el('table', { class: 'tabla' },
            el('thead', {}, el('tr', {}, columnas.map(c => el('th', { class: c.clase, scope: 'col' }, c.titulo)))),
            el('tbody', {}, filas.map(fila =>
                el('tr', {}, columnas.map(c => el('td', { class: c.clase }, c.valor(fila))))))));
}

/** Grupo etiqueta + control para formularios: campo('Correo', el('input', { name: 'correo' }), 'Ayuda opcional') */
export function campo(etiqueta, control, ayuda) {
    return el('label', { class: 'campo' }, el('span', {}, etiqueta), control, ayuda ? el('small', {}, ayuda) : null);
}

/** Los valores de un <form> como objeto: { correo: '...', contrasena: '...' } */
export function datosFormulario(formulario) {
    return Object.fromEntries(new FormData(formulario));
}

/** Mensaje dentro de un formulario. tipo: 'error' | 'exito' | 'info' */
export function alerta(mensaje, tipo = 'error') {
    return el('div', { class: `alerta alerta-${tipo}`, role: tipo === 'error' ? 'alert' : 'status' },
        icono(tipo === 'exito' ? 'exito' : tipo), el('p', {}, mensaje));
}

/**
 * Desactiva el botón mientras corre la tarea (evita dobles envíos) y muestra que está esperando.
 *   await mientras(boton, () => api('POST', '/api/ordenes', datos))
 */
export async function mientras(boton, tarea) {
    boton.disabled = true;
    boton.setAttribute('aria-busy', 'true');
    try {
        return await tarea();
    } finally {
        boton.disabled = false;
        boton.removeAttribute('aria-busy');
    }
}

// ---------- Avisos, modal y confirmación ----------

/** Aviso temporal abajo a la derecha. tipo: 'exito' | 'error' | 'info' */
export function toast(mensaje, tipo = 'info') {
    const contenedor = document.getElementById('toasts');
    const aviso = el('div', { class: `toast toast-${tipo}`, role: tipo === 'error' ? 'alert' : 'status' },
        icono(tipo), el('p', {}, mensaje));
    contenedor.append(aviso);
    setTimeout(() => {
        aviso.classList.add('toast-saliendo');
        setTimeout(() => aviso.remove(), 200);
    }, tipo === 'error' ? 6000 : 4000);
}

/**
 * Ventana modal con <dialog> (el navegador maneja el foco y la tecla Escape).
 * contenido: texto o nodo. Devuelve { cerrar, dialogo }.
 */
export function modal(titulo, contenido) {
    const dialogo = el('dialog', { class: 'modal', 'aria-label': titulo });
    const cerrar = () => dialogo.close();

    dialogo.append(
        el('div', { class: 'modal-cabecera' },
            el('h2', {}, titulo),
            el('button', { class: 'boton-icono', type: 'button', 'aria-label': 'Cerrar', onclick: cerrar }, icono('cerrar'))),
        el('div', { class: 'modal-cuerpo' }, contenido));

    // Clic en el fondo oscuro (fuera de la caja) también cierra.
    dialogo.addEventListener('click', evento => {
        if (evento.target === dialogo) {
            cerrar();
        }
    });
    dialogo.addEventListener('close', () => dialogo.remove());

    document.body.append(dialogo);
    dialogo.showModal();
    return { cerrar, dialogo };
}

/**
 * Pide confirmación. Resuelve true si el usuario acepta y false si cancela o cierra.
 *   if (await confirmar('Cancelar la orden', 'La orden 12 pasará a Cancelada.')) { ... }
 * opciones (opcional): { textoBoton: 'Eliminar', peligro: true }
 */
export function confirmar(titulo, texto, opciones = {}) {
    return new Promise(resolver => {
        let aceptado = false;
        const botonAceptar = el('button', {
            class: `boton ${opciones.peligro ? 'boton-peligro' : 'boton-primario'}`,
            type: 'button',
            onclick: () => { aceptado = true; ventana.cerrar(); },
        }, opciones.textoBoton ?? 'Confirmar');

        const ventana = modal(titulo, [
            el('p', { class: 'texto-suave' }, texto),
            el('div', { class: 'modal-pie' },
                el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
                botonAceptar),
        ]);
        ventana.dialogo.addEventListener('close', () => resolver(aceptado));
        botonAceptar.focus();
    });
}

// ---------- Formatos ----------

const formatoFecha = new Intl.DateTimeFormat('es-DO', { dateStyle: 'medium', timeStyle: 'short' });
const formatoDop = new Intl.NumberFormat('es-DO', { style: 'currency', currency: 'DOP' });
const formatoUsd = new Intl.NumberFormat('es-DO', { style: 'currency', currency: 'USD' });

/**
 * Fecha y hora local a partir de la fecha UTC de la API.
 * Si el texto no trae zona horaria (por ejemplo "2026-11-29T14:00:00"), se toma como UTC,
 * porque el servidor siempre guarda en UTC (RD-11).
 */
export function formatearFecha(iso) {
    if (!iso) {
        return '—';
    }
    const tieneZona = /Z$|[+-]\d\d:\d\d$/.test(iso);
    const fecha = new Date(tieneZona ? iso : `${iso}Z`);
    return Number.isNaN(fecha.getTime()) ? String(iso) : formatoFecha.format(fecha);
}

export function formatearDop(numero) {
    return numero === null || numero === undefined ? '—' : formatoDop.format(numero);
}

export function formatearUsd(numero) {
    return numero === null || numero === undefined ? '—' : formatoUsd.format(numero);
}

// ---------- Insignias ----------

// Color de cada estado conocido de la API. Lo que no está aquí sale en gris (neutra).
const COLOR_ESTADO = {
    Borrador: 'neutra',
    Enviada: 'info',
    Recibida: 'exito',
    Cancelada: 'peligro',
    Pendiente: 'aviso',
    Aplicada: 'exito',
    Aprobada: 'exito',
    Rechazada: 'peligro',
    Enviando: 'info',
    Enviado: 'exito',
    Fallido: 'peligro',
    Activo: 'exito',
    Inactivo: 'neutra',
};

// Cómo se escribe en pantalla un valor que en la API va sin tilde.
const TEXTO_ESTADO = {
    Estandar: 'Estándar',
};

/** insigniaEstado('Recibida') → <span class="insignia insignia-exito">Recibida</span> */
export function insigniaEstado(estado) {
    const color = COLOR_ESTADO[estado] ?? 'neutra';
    return el('span', { class: `insignia insignia-${color}` }, TEXTO_ESTADO[estado] ?? estado);
}

/** 'Administrador' → amarilla, 'Estandar' → gris con el texto "Estándar". */
export function insigniaRol(rol) {
    return el('span', { class: `insignia ${rol === 'Administrador' ? 'insignia-aviso' : 'insignia-neutra'}` }, textoRol(rol));
}

export function textoRol(rol) {
    return TEXTO_ESTADO[rol] ?? rol;
}

// ---------- Marca ----------

/**
 * Código de barras decorativo hecho con el texto: cada letra se convierte en sus 7 bits y
 * cada bit es una barra (1 = gruesa, 0 = fina). El mismo texto siempre da las mismas barras.
 */
export function codigoDeBarras(texto) {
    const SVG = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(SVG, 'svg');
    let x = 0;

    const barra = ancho => {
        const rect = document.createElementNS(SVG, 'rect');
        rect.setAttribute('x', x);
        rect.setAttribute('width', ancho);
        rect.setAttribute('height', 10);
        svg.append(rect);
        x += ancho + 1.4;
    };

    barra(1); barra(1);                                    // guarda inicial
    for (const letra of texto) {
        const bits = (letra.charCodeAt(0) & 0x7f).toString(2).padStart(7, '0');
        for (const bit of bits) {
            barra(bit === '1' ? 2.6 : 0.9);
        }
    }
    barra(1); barra(1);                                    // guarda final

    svg.setAttribute('viewBox', `0 0 ${x} 10`);
    svg.setAttribute('preserveAspectRatio', 'none');
    svg.setAttribute('fill', 'currentColor');
    svg.setAttribute('class', 'codigo-barras');
    svg.setAttribute('aria-hidden', 'true');
    return svg;
}

/** Avisa a la barra superior que cambiaron las notificaciones (por ejemplo, al marcar una como leída). */
export function avisarCambioNotificaciones() {
    window.dispatchEvent(new Event('savestock:notificaciones'));
}

// ---------- Piezas del módulo de negocio (inicio, productos, órdenes, documentos) ----------

/**
 * Indicador con etiqueta y cifra: kpi('Stock bajo', 7, { href: '#/productos?filtro=stock-bajo', alerta: true, detalle: 'productos' })
 * Con href es un enlace; con alerta se marca en amarillo. Si el valor es null muestra "—".
 */
export function kpi(etiqueta, valor, opciones = {}) {
    return el(opciones.href ? 'a' : 'div', { class: opciones.alerta ? 'kpi kpi-alerta' : 'kpi', href: opciones.href },
        el('span', { class: 'kpi-etiqueta' }, etiqueta),
        el('span', { class: 'kpi-valor' }, valor ?? '—'),
        opciones.detalle ? el('span', { class: 'kpi-detalle' }, opciones.detalle) : null);
}

/** 1536 → "1.5 KB". */
export function formatearTamano(bytes) {
    if (bytes === null || bytes === undefined) {
        return '—';
    }
    const unidades = ['B', 'KB', 'MB', 'GB'];
    let valor = bytes;
    let indice = 0;
    while (valor >= 1024 && indice < unidades.length - 1) {
        valor /= 1024;
        indice++;
    }
    return `${indice === 0 ? valor : valor.toFixed(1)} ${unidades[indice]}`;
}

/** Texto de un input numérico como número, o null si está vacío (el servidor decide qué hacer). */
export function numeroOVacio(texto) {
    return texto === undefined || texto === null || String(texto).trim() === '' ? null : Number(texto);
}

/** Llama a la función cuando el usuario deja de escribir por "espera" milisegundos (para búsquedas). */
export function alDejarDeEscribir(funcion, espera = 300) {
    let temporizador;
    return (...argumentos) => {
        clearTimeout(temporizador);
        temporizador = setTimeout(() => funcion(...argumentos), espera);
    };
}
