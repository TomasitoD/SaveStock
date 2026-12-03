// Vista provisional: se reemplaza por la vista completa de esta sección.

import { cabecera, vacio } from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Órdenes de compra', 'Pedidos a proveedores, de borrador a recibidos.'),
        vacio('Próximamente'));
}
