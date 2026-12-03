// Proveedores y sus costos (solo Administrador, RF-NEG-15 y RF-NEG-16).
//
// - GET /api/proveedores                                   lista con los productos que ofrece cada uno y su costo
// - POST /api/proveedores                                  crear { nombre, contacto } → 201
// - PUT /api/proveedores/{id}                              editar { nombre, contacto }
// - DELETE /api/proveedores/{id}                           eliminar (409 si tiene órdenes)
// - PUT /api/proveedores/{id}/productos/{productoId}       agregar o cambiar el costo { costoDop }
// - DELETE /api/proveedores/{id}/productos/{productoId}    dejar de ofrecer el producto
// - GET /api/productos                                     catálogo para elegir qué producto ofrece
//
// Los Estándar nunca ven costos: al crear una orden usan /api/proveedores/opciones.

import { api } from '../api.js';
import {
    el, cabecera, tabla, campo, alerta, modal, confirmar, toast, mientras, icono, cargando,
    formatearDop, datosFormulario, numeroOVacio,
} from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Proveedores', 'A quién le compras y cuánto te cuesta cada producto.',
            el('button', { class: 'boton boton-primario', type: 'button', onclick: () => abrirFormulario(contenedor) }, icono('mas'), 'Nuevo proveedor')),
        cargando());
    await pintarLista(contenedor);
}

async function pintarLista(contenedor) {
    const respuesta = await api('GET', '/api/proveedores');
    const lugar = contenedor.querySelector('.cargando, .lista-proveedores');
    if (!respuesta.ok) {
        lugar.replaceWith(alerta(respuesta.mensaje));
        return;
    }

    const lista = el('div', { class: 'lista-proveedores' },
        respuesta.datos.length === 0
            ? el('p', { class: 'texto-suave' }, 'Todavía no hay proveedores. Crea el primero para poder hacer órdenes por productos.')
            : respuesta.datos.map(proveedor => tarjetaProveedor(contenedor, proveedor)));
    lugar.replaceWith(lista);
}

/** Un proveedor con sus datos, sus botones y la tabla de productos que ofrece con su costo. */
function tarjetaProveedor(contenedor, proveedor) {
    const columnas = [
        { titulo: 'Producto', valor: p => p.nombre },
        { titulo: 'SKU', valor: p => el('span', { class: 'mono' }, p.sku) },
        { titulo: 'Costo', clase: 'numero', valor: p => formatearDop(p.costoDop) },
        {
            titulo: el('span', { class: 'solo-lector' }, 'Acciones'),
            clase: 'columna-acciones',
            valor: p => el('div', { class: 'acciones' },
                el('button', { class: 'boton boton-pequeno', type: 'button', onclick: () => abrirOferta(contenedor, proveedor, p) }, 'Cambiar costo'),
                el('button', {
                    class: 'boton boton-pequeno',
                    type: 'button',
                    onclick: async () => {
                        const respuesta = await api('DELETE', `/api/proveedores/${proveedor.id}/productos/${p.productoId}`);
                        toast(respuesta.ok ? `${proveedor.nombre} ya no ofrece ${p.nombre}.` : respuesta.mensaje, respuesta.ok ? 'exito' : 'error');
                        await pintarLista(contenedor);
                    },
                }, 'Quitar')),
        },
    ];

    return el('section', { class: 'tarjeta' },
        el('div', { class: 'cabecera-proveedor' },
            el('div', {},
                el('h2', {}, proveedor.nombre),
                el('p', { class: 'texto-suave' }, proveedor.contacto ?? 'Sin contacto')),
            el('div', { class: 'acciones' },
                el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button', onclick: () => abrirOferta(contenedor, proveedor, null) }, icono('mas'), 'Producto'),
                el('button', { class: 'boton boton-secundario boton-pequeno', type: 'button', onclick: () => abrirFormulario(contenedor, proveedor) }, 'Editar'),
                el('button', {
                    class: 'boton boton-secundario boton-pequeno',
                    type: 'button',
                    onclick: async () => {
                        const aceptado = await confirmar(`Eliminar ${proveedor.nombre}`,
                            'Se borra el proveedor y la lista de productos que ofrece. Si tiene órdenes, no se puede eliminar.',
                            { textoBoton: 'Eliminar', peligro: true });
                        if (!aceptado) {
                            return;
                        }
                        const respuesta = await api('DELETE', `/api/proveedores/${proveedor.id}`);
                        toast(respuesta.ok ? 'Proveedor eliminado.' : respuesta.mensaje, respuesta.ok ? 'exito' : 'error');
                        await pintarLista(contenedor);
                    },
                }, 'Eliminar'))),
        tabla(columnas, proveedor.productos, 'Este proveedor todavía no ofrece productos.'));
}

/** Crear o editar un proveedor (nombre y contacto). */
function abrirFormulario(contenedor, proveedor = null) {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, proveedor ? 'Guardar' : 'Crear proveedor');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Nombre', el('input', { name: 'nombre', required: true, maxlength: 100, value: proveedor?.nombre ?? '' })),
        campo('Contacto', el('input', { name: 'contacto', maxlength: 200, value: proveedor?.contacto ?? '' }), 'Teléfono, correo o persona. Opcional.'),
        el('div', { class: 'modal-pie' },
            el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
            boton));

    const ventana = modal(proveedor ? `Editar ${proveedor.nombre}` : 'Nuevo proveedor', formulario);
    formulario.querySelector('input').focus();

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);
        const respuesta = await mientras(boton, () => proveedor
            ? api('PUT', `/api/proveedores/${proveedor.id}`, datos)
            : api('POST', '/api/proveedores', datos));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        ventana.cerrar();
        toast(proveedor ? 'Proveedor actualizado.' : 'Proveedor creado.', 'exito');
        await pintarLista(contenedor);
    });
}

/**
 * Agregar un producto del catálogo a lo que ofrece el proveedor, o cambiar su costo si ya lo ofrecía.
 * Las órdenes ya creadas no cambian: cada una guardó el costo del momento.
 */
async function abrirOferta(contenedor, proveedor, oferta) {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, 'Guardar');
    const selector = el('select', { name: 'productoId', required: true, disabled: oferta !== null });
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Producto', selector),
        campo('Costo (RD$)', el('input', { name: 'costoDop', type: 'number', min: 0, step: '0.01', inputmode: 'decimal', required: true, value: oferta?.costoDop ?? '' }),
            'Lo que te cobra este proveedor por una unidad.'),
        el('div', { class: 'modal-pie' },
            el('button', { class: 'boton boton-secundario', type: 'button', onclick: () => ventana.cerrar() }, 'Cancelar'),
            boton));
    const ventana = modal(`Producto de ${proveedor.nombre}`, formulario);

    if (oferta) {
        selector.append(el('option', { value: oferta.productoId }, oferta.nombre));
    } else {
        const productos = await api('GET', '/api/productos');
        if (!productos.ok) {
            zonaMensaje.replaceChildren(alerta(productos.mensaje));
            return;
        }
        selector.append(el('option', { value: '' }, 'Elige un producto'),
            ...productos.datos.map(p => el('option', { value: p.id }, `${p.nombre} (${p.sku})`)));
    }

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const productoId = selector.value;
        const costo = numeroOVacio(datosFormulario(formulario).costoDop);
        if (productoId === '') {
            zonaMensaje.replaceChildren(alerta('Elige un producto.'));
            return;
        }
        const respuesta = await mientras(boton, () =>
            api('PUT', `/api/proveedores/${proveedor.id}/productos/${productoId}`, { costoDop: costo }));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        ventana.cerrar();
        toast('Costo guardado.', 'exito');
        await pintarLista(contenedor);
    });
}
