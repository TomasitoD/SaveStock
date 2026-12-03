// Vista provisional: se reemplaza por la vista completa de esta sección.

import { cabecera, vacio } from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Inicio', 'Resumen del día de tu negocio.'),
        vacio('Próximamente'));
}
