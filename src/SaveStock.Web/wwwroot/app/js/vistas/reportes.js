// Vista provisional: se reemplaza por la vista completa de esta sección.

import { cabecera, vacio } from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Reportes', 'Movimiento del negocio por rango de fechas.'),
        vacio('Próximamente'));
}
