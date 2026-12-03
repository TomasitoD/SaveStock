// Vista provisional: se reemplaza por la vista completa de esta sección.

import { cabecera, vacio } from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Cola de correos', 'Correos pendientes, enviados y fallidos.'),
        vacio('Próximamente'));
}
