// Productos: catálogo con precio y existencias.
//
// - GET /api/productos?buscar=texto     lista (busca por nombre o SKU)
// - POST /api/productos                 crear      (solo Administrador)
// - PUT /api/productos/{id}             editar     (solo Administrador)
// - DELETE /api/productos/{id}          eliminar   (solo Administrador, responde 204)
// Cuerpo: { nombre, sku, descripcion, precioDop, stock, stockMinimo }.
//
// Parámetros de la dirección: ?buscar=texto y ?filtro=stock-bajo (los usa el inicio).
// Los botones de crear, editar y eliminar solo se muestran al Administrador; la API igual lo verifica.

import { api } from '../api.js';
import { esAdministrador } from '../sesion.js';
import {
    el, cabecera, tabla, campo, alerta, modal, confirmar, toast, mientras, icono, cargando,
    formatearDop, datosFormulario, numeroOVacio, alDejarDeEscribir,
} from '../ui.js';

export async function mostrar(contenedor, parametros) {
    const admin = esAdministrador();

    const buscador = el('input', { type: 'search', placeholder: 'Buscar por nombre o SKU', value: parametros.buscar ?? '', 'aria-label': 'Buscar productos' });
    const soloStockBajo = el('input', { type: 'checkbox', checked: parametros.filtro === 'stock-bajo' });
    const resumen = el('p', { class: 'resumen' });
    const zonaTabla = el('div');

    // Lista que llegó en la última búsqueda; el filtro de stock bajo se aplica sobre ella sin volver a pedirla.
    let productos = [];

    async function cargar() {
        zonaTabla.replaceChildren(cargando());
        const texto = buscador.value.trim();
        const respuesta = await api('GET', texto ? `/api/productos?buscar=${encodeURIComponent(texto)}` : '/api/productos');
        if (!respuesta.ok) {
            zonaTabla.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        productos = respuesta.datos;
        pintar();
    }

    function pintar() {
        const visibles = soloStockBajo.checked ? productos.filter(p => p.stockBajo) : productos;
        const conStockBajo = productos.filter(p => p.stockBajo).length;
        resumen.replaceChildren(`${productos.length} ${productos.length === 1 ? 'producto' : 'productos'} · ${conStockBajo} con stock bajo`);

        const columnas = [
            { titulo: 'SKU', valor: p => el('span', { class: 'codigo' }, p.sku) },
            {
                titulo: 'Producto',
                clase: 'celda-principal',
                valor: p => [el('strong', {}, p.nombre), p.descripcion ? el('small', { title: p.descripcion }, p.descripcion) : null],
            },
            { titulo: 'Precio', clase: 'numero', valor: p => formatearDop(p.precioDop) },
            { titulo: 'Stock', clase: 'numero', valor: p => String(p.stock) },
            { titulo: 'Mínimo', clase: 'numero', valor: p => String(p.stockMinimo) },
            {
                titulo: 'Estado',
                valor: p => p.stockBajo
                    ? el('span', { class: 'insignia insignia-aviso' }, 'Stock bajo')
                    : el('span', { class: 'insignia insignia-exito' }, 'Disponible'),
            },
        ];
        if (admin) {
            columnas.push({
                titulo: el('span', { class: 'solo-lector' }, 'Acciones'),
                clase: 'columna-acciones',
                valor: p => el('div', { class: 'acciones' },
                    el('button', { class: 'boton boton-pequeno', type: 'button', onclick: () => abrirFormulario(p, cargar) }, 'Editar'),
                    el('button', { class: 'boton boton-pequeno boton-secundario', type: 'button', 'aria-label': `Eliminar ${p.nombre}`, onclick: () => eliminar(p, cargar) }, icono('eliminar'))),
            });
        }

        const textoVacio = buscador.value.trim()
            ? 'Ningún producto coincide con la búsqueda.'
            : soloStockBajo.checked ? 'Ningún producto está por debajo de su stock mínimo.' : 'Todavía no hay productos en el catálogo.';
        zonaTabla.replaceChildren(tabla(columnas, visibles, textoVacio));
    }

    buscador.addEventListener('input', alDejarDeEscribir(cargar));
    soloStockBajo.addEventListener('change', pintar);

    contenedor.append(
        cabecera('Productos', 'Catálogo con precios y existencias.',
            admin ? el('button', { class: 'boton boton-primario', type: 'button', onclick: () => abrirFormulario(null, cargar) }, icono('mas'), 'Nuevo producto') : null),
        el('div', { class: 'filtros' },
            el('div', { class: 'buscador' }, icono('buscar'), buscador),
            el('label', { class: 'casilla' }, soloStockBajo, 'Solo stock bajo')),
        resumen,
        zonaTabla);

    await cargar();
}

/** Modal para crear (producto = null) o editar un producto. Al guardar, llama a alGuardar(). */
function abrirFormulario(producto, alGuardar) {
    const editando = producto !== null;
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, editando ? 'Guardar cambios' : 'Crear producto');

    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        el('div', { class: 'fila-campos' },
            campo('Nombre', el('input', { name: 'nombre', required: true, value: producto?.nombre ?? '' })),
            campo('SKU', el('input', { name: 'sku', class: 'mono', required: true, value: producto?.sku ?? '' }), 'Código único del producto.')),
        campo('Descripción', el('textarea', { name: 'descripcion', rows: 3, value: producto?.descripcion ?? '' }), 'Opcional.'),
        el('div', { class: 'fila-campos' },
            campo('Precio (RD$)', el('input', { name: 'precioDop', type: 'number', min: 0, step: '0.01', inputmode: 'decimal', value: producto?.precioDop ?? '' })),
            campo('Stock', el('input', { name: 'stock', type: 'number', min: 0, step: 1, value: producto?.stock ?? '' })),
            campo('Stock mínimo', el('input', { name: 'stockMinimo', type: 'number', min: 0, step: 1, value: producto?.stockMinimo ?? '' }))),
        el('div', { class: 'modal-pie' },
            el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
            boton));

    const ventana = modal(editando ? `Editar ${producto.nombre}` : 'Nuevo producto', formulario);
    formulario.querySelector('input').focus();

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);
        const cuerpo = {
            nombre: datos.nombre,
            sku: datos.sku,
            descripcion: datos.descripcion,
            precioDop: numeroOVacio(datos.precioDop),
            stock: numeroOVacio(datos.stock),
            stockMinimo: numeroOVacio(datos.stockMinimo),
        };

        const respuesta = await mientras(boton, () =>
            editando ? api('PUT', `/api/productos/${producto.id}`, cuerpo) : api('POST', '/api/productos', cuerpo));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        ventana.cerrar();
        toast(editando ? 'Producto actualizado.' : 'Producto creado.', 'exito');
        alGuardar();
    });
}

async function eliminar(producto, alEliminar) {
    const aceptado = await confirmar(
        `Eliminar ${producto.nombre}`,
        `El producto ${producto.sku} se quita del catálogo. Esta acción no se puede deshacer.`,
        { textoBoton: 'Eliminar producto', peligro: true });
    if (!aceptado) {
        return;
    }
    const respuesta = await api('DELETE', `/api/productos/${producto.id}`);
    if (!respuesta.ok) {
        toast(respuesta.mensaje, 'error');
        return;
    }
    toast('Producto eliminado.', 'exito');
    alEliminar();
}
