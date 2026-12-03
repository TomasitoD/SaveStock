// Vista provisional: se reemplaza por la vista completa de esta sección.

import { cabecera, vacio } from '../ui.js';

export async function mostrar(contenedor) {
    contenedor.append(
        cabecera('Documentos', 'Facturas, cotizaciones y otros archivos.'),
        vacio('Próximamente'));
}
