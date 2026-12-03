// Documentos: facturas, cotizaciones y otros archivos.
//
// - GET /api/documentos                    lista (un Estándar ve los suyos; el Administrador, todos)
// - POST /api/documentos                   subir: multipart/form-data con el archivo en el campo "archivo"
// - GET /api/documentos/{id}/descargar     archivo (exige el token, por eso se usa descargar() de api.js)
// - DELETE /api/documentos/{id}            eliminar (quien lo subió o un Administrador)

import { api, descargar } from '../api.js';
import { esAdministrador, usuarioActual } from '../sesion.js';
import {
    el, cabecera, tabla, alerta, confirmar, toast, mientras, icono, cargando, formatearFecha, formatearTamano,
} from '../ui.js';

const TAMANO_MAXIMO = 10 * 1024 * 1024; // el mismo límite que aplica el servidor (10 MB)

export async function mostrar(contenedor) {
    const zonaTabla = el('div');
    const resumen = el('p', { class: 'resumen' });

    // Input de archivo invisible: lo abren el botón de la cabecera y la zona para soltar.
    const selector = el('input', { type: 'file', hidden: true });
    const botonSubir = el('button', { class: 'boton boton-primario', type: 'button', onclick: () => selector.click() }, icono('subir'), 'Subir documento');

    async function cargar() {
        zonaTabla.replaceChildren(cargando());
        const respuesta = await api('GET', '/api/documentos');
        if (!respuesta.ok) {
            zonaTabla.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        const documentos = [...respuesta.datos].sort((a, b) => new Date(b.fechaSubida) - new Date(a.fechaSubida));
        const total = documentos.reduce((suma, d) => suma + d.tamanoBytes, 0);
        resumen.replaceChildren(`${documentos.length} ${documentos.length === 1 ? 'documento' : 'documentos'} · ${formatearTamano(total)} en total`);
        zonaTabla.replaceChildren(tabla(columnas(cargar), documentos, 'Todavía no hay documentos. Sube el primero con el botón o arrastrándolo aquí arriba.'));
    }

    async function subir(archivo) {
        if (!archivo) {
            return;
        }
        if (archivo.size > TAMANO_MAXIMO) {
            toast(`El archivo pesa ${formatearTamano(archivo.size)}; el máximo es 10 MB.`, 'error');
            return;
        }
        const datos = new FormData();
        datos.append('archivo', archivo);

        const respuesta = await mientras(botonSubir, () => api('POST', '/api/documentos', datos));
        selector.value = '';
        if (!respuesta.ok) {
            toast(respuesta.mensaje, 'error');
            return;
        }
        toast(`Se subió ${respuesta.datos.nombre}.`, 'exito');
        await cargar();
    }

    selector.addEventListener('change', () => subir(selector.files[0]));

    contenedor.append(
        cabecera('Documentos', 'Facturas, cotizaciones y otros archivos de tu negocio.', botonSubir),
        selector,
        zonaParaSoltar(subir, () => selector.click()),
        resumen,
        zonaTabla);

    await cargar();
}

function columnas(alCambiar) {
    const usuario = usuarioActual();
    const admin = esAdministrador();

    return [
        {
            titulo: 'Documento',
            clase: 'celda-principal',
            valor: d => [el('strong', {}, d.nombre), el('small', {}, d.tipo)],
        },
        { titulo: 'Extensión', valor: d => el('span', { class: 'codigo' }, extension(d.nombre)) },
        { titulo: 'Tamaño', clase: 'numero', valor: d => formatearTamano(d.tamanoBytes) },
        { titulo: 'Subido por', valor: d => (d.subidoPorUsuarioId === usuario.id ? 'Tú' : d.subidoPorCorreo) },
        { titulo: 'Fecha', valor: d => formatearFecha(d.fechaSubida) },
        {
            titulo: el('span', { class: 'solo-lector' }, 'Acciones'),
            clase: 'columna-acciones',
            valor: d => el('div', { class: 'acciones' },
                el('button', {
                    class: 'boton boton-pequeno',
                    type: 'button',
                    onclick: async evento => {
                        const respuesta = await mientras(evento.currentTarget, () => descargar(`/api/documentos/${d.id}/descargar`, d.nombre));
                        if (!respuesta.ok) {
                            toast(respuesta.mensaje, 'error');
                        }
                    },
                }, icono('descargar'), 'Descargar'),
                // Eliminar: solo quien lo subió o un Administrador (la API lo vuelve a verificar).
                admin || d.subidoPorUsuarioId === usuario.id
                    ? el('button', {
                        class: 'boton boton-pequeno boton-secundario',
                        type: 'button',
                        'aria-label': `Eliminar ${d.nombre}`,
                        onclick: () => eliminar(d, alCambiar),
                    }, icono('eliminar'))
                    : null),
        },
    ];
}

async function eliminar(documento, alEliminar) {
    const aceptado = await confirmar(`Eliminar ${documento.nombre}`,
        'El documento y su archivo se borran del sistema. Esta acción no se puede deshacer.',
        { textoBoton: 'Eliminar documento', peligro: true });
    if (!aceptado) {
        return;
    }
    const respuesta = await api('DELETE', `/api/documentos/${documento.id}`);
    if (!respuesta.ok) {
        toast(respuesta.mensaje, 'error');
        return;
    }
    toast(respuesta.mensaje ?? 'Documento eliminado.', 'exito');
    await alEliminar();
}

/** Zona donde se puede soltar un archivo arrastrado desde el equipo (o hacer clic para elegirlo). */
function zonaParaSoltar(alSoltar, alHacerClic) {
    const zona = el('div', {
        class: 'zona-subida',
        role: 'button',
        tabindex: 0,
        onclick: alHacerClic,
        onkeydown: evento => {
            if (evento.key === 'Enter' || evento.key === ' ') {
                evento.preventDefault();
                alHacerClic();
            }
        },
    },
    icono('subir'),
    el('strong', {}, 'Arrastra un archivo aquí o haz clic para elegirlo'),
    el('span', {}, 'Hasta 10 MB por archivo.'));

    // dragover debe cancelarse para que el navegador permita soltar.
    zona.addEventListener('dragover', evento => {
        evento.preventDefault();
        zona.classList.add('arrastrando');
    });
    zona.addEventListener('dragleave', () => zona.classList.remove('arrastrando'));
    zona.addEventListener('drop', evento => {
        evento.preventDefault();
        zona.classList.remove('arrastrando');
        alSoltar(evento.dataTransfer.files[0]);
    });
    return zona;
}

function extension(nombre) {
    const punto = nombre.lastIndexOf('.');
    return punto > 0 ? nombre.slice(punto + 1).toUpperCase() : '—';
}
