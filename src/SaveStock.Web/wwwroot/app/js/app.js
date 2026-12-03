// Punto de entrada de la interfaz: arma la barra lateral y la superior, y hace de router.
//
// Router por hash: la parte después de # decide qué vista se muestra (/app/#/productos).
// Cambiar el hash no recarga la página; el navegador avisa con el evento "hashchange".
//
// Formato de la dirección: #/ruta[/id][?clave=valor&...]
//   #/ordenes/12?pestana=detalle  →  vista de #/ordenes con parametros { id: '12', pestana: 'detalle' }
//
// Cada vista es un módulo que exporta: async function mostrar(contenedor, parametros).
// El router le pasa un contenedor vacío; la vista lo llena (y muestra su propia carga si la necesita).

import { rutas, rutasAcceso, RUTA_INICIAL, RUTA_ACCESO } from './rutas.js';
import { api } from './api.js';
import { cargarUsuario, esAdministrador, obtenerToken, cerrarSesion, guardarDestino } from './sesion.js';
import { el, icono, cabecera, vacio, cargando, toast, codigoDeBarras, textoRol } from './ui.js';

const zonaAcceso = document.getElementById('acceso');
const zonaAplicacion = document.getElementById('aplicacion');
const principal = document.getElementById('contenido');

// Cada navegación tiene un número. Si llega otra antes de terminar, la anterior se abandona.
let numeroNavegacion = 0;
// Id del usuario para el que ya se armó la barra lateral (se rearma si cambia de usuario).
let barraArmadaPara = null;

window.addEventListener('hashchange', navegar);
window.addEventListener('savestock:notificaciones', actualizarCampana);
prepararBarraSuperior();
navegar();

async function navegar() {
    const numero = ++numeroNavegacion;
    const { camino, parametros } = leerDireccion();
    cerrarMenu();
    // Una ventana abierta (por ejemplo, "Nueva orden") pertenece a la pantalla anterior: se cierra.
    document.querySelectorAll('dialog[open]').forEach(dialogo => dialogo.close());

    // 1. Pantallas de acceso: no piden sesión. Si ya hay una, se va al inicio.
    const deAcceso = buscarRuta(rutasAcceso, camino);
    if (deAcceso) {
        if (obtenerToken() && await cargarUsuario()) {
            location.hash = RUTA_INICIAL;
            return;
        }
        if (numero === numeroNavegacion) {
            await mostrarVista(deAcceso.ruta, { ...parametros, id: deAcceso.id }, zonaDeAcceso());
        }
        return;
    }

    // 2. El resto exige sesión.
    const usuario = await cargarUsuario();
    if (numero !== numeroNavegacion) {
        return;
    }
    if (!usuario) {
        if (camino !== '' && camino !== '#/' && location.hash !== RUTA_ACCESO) {
            guardarDestino(location.hash);
        }
        location.hash = RUTA_ACCESO;
        return;
    }

    const encontrada = buscarRuta(rutas, camino);
    if (!encontrada && (camino === '' || camino === '#' || camino === '#/')) {
        location.hash = RUTA_INICIAL;
        return;
    }

    const contenedor = zonaDeAplicacion(usuario, encontrada?.ruta);

    if (!encontrada) {
        document.title = 'Página no encontrada · SaveStock';
        contenedor.append(
            cabecera('Página no encontrada', 'La dirección no corresponde a ninguna sección.'),
            vacio('Revisa el enlace o vuelve al inicio.', el('a', { class: 'boton boton-primario', href: RUTA_INICIAL }, 'Ir al inicio')));
        return;
    }

    if (encontrada.ruta.soloAdmin && !esAdministrador()) {
        document.title = `${encontrada.ruta.titulo} · SaveStock`;
        contenedor.append(
            cabecera(encontrada.ruta.titulo),
            vacio('Esta sección es solo para Administradores.', el('a', { class: 'boton boton-secundario', href: RUTA_INICIAL }, 'Ir al inicio')));
        return;
    }

    await mostrarVista(encontrada.ruta, { ...parametros, id: encontrada.id }, contenedor);
}

/** Carga el módulo de la vista y llama a su mostrar(). Si algo falla, muestra un error amable. */
async function mostrarVista(ruta, parametros, contenedor) {
    document.title = `${ruta.titulo} · SaveStock`;
    if (parametros.id === undefined) {
        delete parametros.id;
    }
    contenedor.replaceChildren(cargando());

    try {
        const modulo = await ruta.modulo();
        contenedor.replaceChildren();
        await modulo.mostrar(contenedor, parametros);
    } catch (error) {
        console.error(error);
        contenedor.replaceChildren(
            cabecera(ruta.titulo),
            vacio('No se pudo abrir esta sección. Recarga la página o inténtalo de nuevo.',
                el('button', { class: 'boton boton-secundario', type: 'button', onclick: navegar }, 'Reintentar')));
    }
}

// ---------- Dirección ----------

function leerDireccion() {
    const [camino, consulta = ''] = location.hash.split('?');
    return { camino, parametros: Object.fromEntries(new URLSearchParams(consulta)) };
}

/** Busca la ruta exacta o con un segmento más: '#/ordenes/12' → { ruta: '#/ordenes', id: '12' }. */
function buscarRuta(lista, camino) {
    for (const ruta of lista) {
        if (camino === ruta.ruta) {
            return { ruta, id: undefined };
        }
        if (camino.startsWith(`${ruta.ruta}/`)) {
            return { ruta, id: decodeURIComponent(camino.slice(ruta.ruta.length + 1)) };
        }
    }
    return null;
}

// ---------- Zonas de la página ----------

/** Muestra la pantalla de acceso (panel de marca + formulario) y devuelve el contenedor de la vista. */
function zonaDeAcceso() {
    zonaAplicacion.hidden = true;
    zonaAcceso.hidden = false;
    barraArmadaPara = null;

    if (!zonaAcceso.firstChild) {
        zonaAcceso.append(
            el('section', { class: 'acceso-panel' },
                el('a', { class: 'marca', href: RUTA_ACCESO }, nombreMarca()),
                el('div', {},
                    el('p', { class: 'acceso-titular' }, 'Cada caja, ', el('span', {}, 'contada.')),
                    el('p', { class: 'acceso-texto' }, 'Productos, órdenes de compra y documentos de tu negocio, al día y en un solo lugar.')),
                el('div', { class: 'acceso-pie' },
                    codigoDeBarras('SAVESTOCK'),
                    el('p', { class: 'rotulo' }, 'Inventario para negocios pequeños'))),
            el('main', { class: 'acceso-contenido' }));
    }

    const contenedor = el('div', { class: 'tarjeta-acceso vista' });
    zonaAcceso.querySelector('.acceso-contenido').replaceChildren(contenedor);
    return contenedor;
}

/** Muestra la aplicación con barra lateral, marca la sección actual y devuelve el contenedor. */
function zonaDeAplicacion(usuario, rutaActual) {
    zonaAcceso.hidden = true;
    zonaAplicacion.hidden = false;

    if (barraArmadaPara !== usuario.id) {
        armarBarraLateral();
        armarUsuario(usuario);
        barraArmadaPara = usuario.id;
    }

    for (const enlace of document.querySelectorAll('.enlace-menu')) {
        const activo = enlace.getAttribute('href') === rutaActual?.ruta;
        enlace.classList.toggle('activo', activo);
        if (activo) {
            enlace.setAttribute('aria-current', 'page');
        } else {
            enlace.removeAttribute('aria-current');
        }
    }

    document.getElementById('ruta-actual').replaceChildren(
        rutaActual ? `${rutaActual.grupo} / ` : '',
        el('strong', {}, rutaActual?.titulo ?? 'Página no encontrada'));

    actualizarCampana();

    // Un contenedor nuevo por navegación: si una vista anterior termina tarde, escribe en uno que ya no se ve.
    const contenedor = el('div', { class: 'vista' });
    principal.replaceChildren(contenedor);
    window.scrollTo(0, 0);
    principal.focus({ preventScroll: true });
    return contenedor;
}

function nombreMarca() {
    return [el('span', { class: 'marca-nombre' }, 'Save', el('span', {}, 'Stock')), codigoDeBarras('SAVESTOCK')];
}

function armarBarraLateral() {
    document.getElementById('marca').replaceChildren(...nombreMarca());

    // Agrupa las rutas visibles por su grupo, en el orden en que están en rutas.js.
    const grupos = new Map();
    for (const ruta of rutas) {
        if (ruta.soloAdmin && !esAdministrador()) {
            continue;
        }
        if (!grupos.has(ruta.grupo)) {
            grupos.set(ruta.grupo, []);
        }
        grupos.get(ruta.grupo).push(ruta);
    }

    document.getElementById('navegacion').replaceChildren(
        ...[...grupos].map(([grupo, rutasDelGrupo]) =>
            el('div', { class: 'navegacion-grupo' },
                el('p', { class: 'rotulo' }, grupo),
                rutasDelGrupo.map(ruta =>
                    el('a', { class: 'enlace-menu', href: ruta.ruta }, icono(ruta.icono), ruta.titulo)))));
}

function armarUsuario(usuario) {
    const iniciales = usuario.nombre.split(/\s+/).filter(Boolean).slice(0, 2).map(p => p[0].toUpperCase()).join('');
    document.getElementById('usuario-actual').replaceChildren(
        el('span', { class: 'avatar', 'aria-hidden': 'true' }, iniciales || '?'),
        el('span', { class: 'usuario-datos' },
            el('strong', {}, usuario.nombre),
            el('span', { class: 'rotulo' }, textoRol(usuario.rol))));
}

// ---------- Barra superior ----------

function prepararBarraSuperior() {
    const botonMenu = document.getElementById('boton-menu');
    botonMenu.append(icono('menu'));
    botonMenu.addEventListener('click', () => {
        const abierto = zonaAplicacion.classList.toggle('menu-abierto');
        document.getElementById('fondo-menu').hidden = !abierto;
        botonMenu.setAttribute('aria-expanded', String(abierto));
    });
    document.getElementById('fondo-menu').addEventListener('click', cerrarMenu);

    document.getElementById('campana').append(icono('notificaciones'));

    const botonSalir = document.getElementById('boton-salir');
    botonSalir.append(icono('salir'));
    botonSalir.addEventListener('click', async () => {
        await cerrarSesion();
        toast('Cerraste sesión.', 'exito');
        location.hash = RUTA_ACCESO;
    });
}

function cerrarMenu() {
    zonaAplicacion.classList.remove('menu-abierto');
    document.getElementById('fondo-menu').hidden = true;
    document.getElementById('boton-menu').setAttribute('aria-expanded', 'false');
}

/** Pone en la campana cuántas notificaciones sin leer tiene el usuario. */
async function actualizarCampana() {
    if (!obtenerToken()) {
        return;
    }
    const respuesta = await api('GET', '/api/notificaciones?soloNoLeidas=true');
    const campana = document.getElementById('campana');
    campana.querySelector('.contador')?.remove();
    if (!respuesta.ok) {
        return;
    }

    const sinLeer = respuesta.datos.length;
    campana.setAttribute('aria-label', sinLeer ? `Notificaciones: ${sinLeer} sin leer` : 'Notificaciones');
    if (sinLeer > 0) {
        campana.append(el('span', { class: 'contador', 'aria-hidden': 'true' }, sinLeer > 99 ? '99+' : sinLeer));
    }
}
