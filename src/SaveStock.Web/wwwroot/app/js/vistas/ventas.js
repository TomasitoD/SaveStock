// Ventas (#122, RF-NEG-20 a RF-NEG-22).
//
// - GET /api/productos?buscar=texto      catálogo para elegir productos (precio y stock)
// - POST /api/ventas                     registrar { cliente, lineas: [{ productoId, cantidad }] } → 201
//                                        (409 si no alcanza el stock: se muestra el mensaje de la API)
// - GET /api/ventas                      lista (un Estándar solo recibe las suyas)
// - GET /api/ventas/{id}                 detalle
//
// Direcciones: #/ventas (caja y lista) y #/ventas/12 (detalle).
// La petición no lleva precio: el precio lo pone la API desde el catálogo. Aquí solo se muestra
// para calcular el total en pantalla.

import { api } from '../api.js';
import { usuarioActual } from '../sesion.js';
import {
    el, cabecera, tabla, campo, alerta, toast, mientras, icono, cargando, vacio,
    formatearDop, formatearFecha, alDejarDeEscribir,
} from '../ui.js';

export async function mostrar(contenedor, parametros) {
    if (parametros.id) {
        await mostrarDetalle(contenedor, parametros.id);
    } else {
        await mostrarCajaYLista(contenedor);
    }
}

// ---------- Caja (nueva venta) y lista ----------

async function mostrarCajaYLista(contenedor) {
    // Carrito: productoId → { producto, cantidad }
    const carrito = new Map();

    const zonaCatalogo = el('div', {}, cargando());
    const zonaCarrito = el('div');
    const zonaMensaje = el('div');
    const inputCliente = el('input', { name: 'cliente', maxlength: 100, autocomplete: 'off' });
    const botonConfirmar = el('button', { class: 'boton boton-primario boton-ancho', type: 'button', onclick: confirmarVenta }, 'Confirmar venta');
    const totalVenta = el('strong', { class: 'mono' });
    const buscador = el('input', {
        type: 'search', placeholder: 'Buscar por nombre o SKU', 'aria-label': 'Buscar producto',
        oninput: alDejarDeEscribir(() => cargarCatalogo(buscador.value)),
    });
    const zonaLista = el('div', {}, cargando());

    contenedor.append(
        cabecera('Ventas', 'Vende productos del catálogo: el stock se descuenta al confirmar.'),
        el('div', { class: 'rejilla-dos' },
            el('section', { class: 'tarjeta tarjeta-columna' },
                el('h2', {}, 'Productos'),
                buscador,
                zonaCatalogo),
            // Ticket de la venta: productos elegidos, total siempre visible y el cierre (cliente + confirmar).
            el('section', { class: 'tarjeta tarjeta-columna' },
                el('h2', {}, 'Nueva venta'),
                zonaMensaje,
                zonaCarrito,
                el('p', { class: 'total-venta' }, el('span', {}, 'Total'), totalVenta),
                el('div', { class: 'formulario' },
                    campo('Cliente (opcional)', inputCliente, 'Aparece en el historial de ventas.'),
                    botonConfirmar))),
        el('section', { class: 'tarjeta' }, el('h2', {}, 'Ventas registradas'), zonaLista));

    pintarCarrito();
    await Promise.all([cargarCatalogo(''), cargarLista()]);

    async function cargarCatalogo(texto) {
        const ruta = texto.trim() ? `/api/productos?buscar=${encodeURIComponent(texto.trim())}` : '/api/productos';
        const respuesta = await api('GET', ruta);
        if (!respuesta.ok) {
            zonaCatalogo.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        zonaCatalogo.replaceChildren(tabla([
            { titulo: 'Producto', valor: p => p.nombre },
            { titulo: 'Precio', clase: 'numero', valor: p => formatearDop(p.precioDop) },
            { titulo: 'Stock', clase: 'numero', valor: p => p.stock },
            {
                titulo: el('span', { class: 'solo-lector' }, 'Agregar'),
                clase: 'columna-acciones',
                valor: p => el('button', {
                    class: 'boton boton-pequeno',
                    type: 'button',
                    disabled: p.stock <= 0, // sin stock no se puede agregar
                    onclick: () => agregar(p),
                }, p.stock <= 0 ? 'Agotado' : 'Agregar'),
            },
        ], respuesta.datos, 'No hay productos que coincidan.'));
    }

    function agregar(producto) {
        const linea = carrito.get(producto.id);
        if (linea) {
            linea.cantidad = Math.min(linea.cantidad + 1, producto.stock);
        } else {
            carrito.set(producto.id, { producto, cantidad: 1 });
        }
        pintarCarrito();
    }

    function pintarCarrito() {
        const lineas = [...carrito.values()];
        const total = lineas.reduce((suma, l) => suma + l.producto.precioDop * l.cantidad, 0);
        totalVenta.textContent = formatearDop(total);
        botonConfirmar.disabled = lineas.length === 0;
        if (lineas.length === 0) {
            zonaCarrito.replaceChildren(el('p', { class: 'carrito-vacio' }, 'Agrega productos desde la lista de Productos.'));
            return;
        }
        zonaCarrito.replaceChildren(
            tabla([
                { titulo: 'Producto', valor: l => l.producto.nombre },
                {
                    titulo: 'Cantidad',
                    valor: l => el('input', {
                        type: 'number', min: 1, max: l.producto.stock, step: 1, value: l.cantidad,
                        class: 'entrada-cantidad', 'aria-label': `Cantidad de ${l.producto.nombre}`,
                        onchange: evento => {
                            const cantidad = Number.parseInt(evento.target.value, 10);
                            l.cantidad = Number.isInteger(cantidad) && cantidad > 0 ? cantidad : 1;
                            pintarCarrito();
                        },
                    }),
                },
                { titulo: 'Subtotal', clase: 'numero', valor: l => formatearDop(l.producto.precioDop * l.cantidad) },
                {
                    titulo: el('span', { class: 'solo-lector' }, 'Quitar'),
                    clase: 'columna-acciones',
                    valor: l => el('button', {
                        class: 'boton boton-pequeno', type: 'button', 'aria-label': `Quitar ${l.producto.nombre}`,
                        onclick: () => { carrito.delete(l.producto.id); pintarCarrito(); },
                    }, icono('eliminar')),
                },
            ], lineas));
    }

    async function confirmarVenta() {
        const cuerpo = {
            cliente: inputCliente.value,
            lineas: [...carrito.values()].map(l => ({ productoId: l.producto.id, cantidad: l.cantidad })),
        };
        const respuesta = await mientras(botonConfirmar, () => api('POST', '/api/ventas', cuerpo));
        if (!respuesta.ok) {
            // Por ejemplo 409: "No hay stock suficiente de ...: quedan N unidades."
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        toast(`Venta #${respuesta.datos.id} registrada por ${formatearDop(respuesta.datos.totalDop)}.`, 'exito');
        location.hash = `#/ventas/${respuesta.datos.id}`;
    }

    async function cargarLista() {
        const respuesta = await api('GET', '/api/ventas');
        if (!respuesta.ok) {
            zonaLista.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        zonaLista.replaceChildren(tabla([
            { titulo: 'Venta', valor: v => el('a', { class: 'mono', href: `#/ventas/${v.id}` }, `#${v.id}`) },
            { titulo: 'Fecha', valor: v => formatearFecha(v.fecha) },
            { titulo: 'Cliente', valor: v => v.cliente ?? '—' },
            { titulo: 'Productos', clase: 'numero', valor: v => v.lineas.length },
            { titulo: 'Total', clase: 'numero', valor: v => formatearDop(v.totalDop) },
        ], respuesta.datos, 'Todavía no hay ventas.'));
    }
}

// ---------- Detalle ----------

async function mostrarDetalle(contenedor, id) {
    contenedor.append(cargando());
    const respuesta = await api('GET', `/api/ventas/${encodeURIComponent(id)}`);
    const volver = el('a', { class: 'volver', href: '#/ventas' }, icono('flecha'), 'Ventas');

    if (!respuesta.ok) {
        contenedor.replaceChildren(volver, cabecera(`Venta #${id}`),
            vacio(respuesta.mensaje, el('a', { class: 'boton boton-secundario', href: '#/ventas' }, 'Ver todas las ventas')));
        return;
    }

    const venta = respuesta.datos;
    const vendedor = venta.usuarioId === usuarioActual().id ? 'Tú' : `Usuario #${venta.usuarioId}`;
    contenedor.replaceChildren(
        volver,
        cabecera(`Venta #${venta.id}`, formatearFecha(venta.fecha)),
        el('section', { class: 'tarjeta' },
            el('dl', { class: 'datos' },
                el('dt', {}, 'Cliente'), el('dd', {}, venta.cliente ?? '—'),
                el('dt', {}, 'Vendida por'), el('dd', {}, vendedor),
                el('dt', {}, 'Total'), el('dd', { class: 'mono' }, formatearDop(venta.totalDop)))),
        el('section', { class: 'tarjeta' },
            el('h2', {}, 'Productos'),
            tabla([
                { titulo: 'Producto', valor: l => l.nombreProducto },
                { titulo: 'Precio', clase: 'numero', valor: l => formatearDop(l.precioUnitarioDop) },
                { titulo: 'Cantidad', clase: 'numero', valor: l => l.cantidad },
                { titulo: 'Subtotal', clase: 'numero', valor: l => formatearDop(l.subtotalDop) },
            ], venta.lineas)));
}
