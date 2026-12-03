// Íconos de línea (24 × 24) como SVG en el código: sin librerías ni archivos aparte.
// Cada ícono es una lista de trazos (atributo "d" de <path>). icono('productos') devuelve un <svg>.

const TRAZOS = {
    inicio: ['M3 10.5 12 3l9 7.5', 'M5 9v12h14V9', 'M10 21v-6h4v6'],
    productos: ['M21 7.5 12 3 3 7.5v9L12 21l9-4.5z', 'M3 7.5l9 4.5 9-4.5', 'M12 12v9', 'M7.5 5.2l9 4.6'],
    ordenes: ['M9 3h6v4H9z', 'M9 5H5v16h14V5h-4', 'M8.5 12h7', 'M8.5 16h4.5'],
    documentos: ['M14 3H6v18h12V7z', 'M14 3v4h4', 'M9 13h6', 'M9 17h6'],
    permisos: ['M12 3 4 6v6c0 4.4 3.4 8 8 9 4.6-1 8-4.6 8-9V6z', 'M9 12l2 2 4-4'],
    notificaciones: ['M6 16v-5a6 6 0 0 1 12 0v5l2 2H4z', 'M10 21h4'],
    reportes: ['M4 4v16h16', 'M8 16v-4', 'M12 16V8', 'M16 16v-6'],
    usuarios: ['M3 20v-1a5 5 0 0 1 5-5h3a5 5 0 0 1 5 5v1', 'M9.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7z', 'M21 20v-1a4.5 4.5 0 0 0-3-4.2', 'M16 4.2a3.5 3.5 0 0 1 0 6.6'],
    auditoria: ['M3 12a9 9 0 1 0 2.6-6.4L3 8', 'M3 3v5h5', 'M12 7.5V12l3 2'],
    correos: ['M3 5h18v14H3z', 'M3 6l9 7 9-7'],
    perfil: ['M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8z', 'M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1'],
    salir: ['M9 4H5v16h4', 'M16 8l4 4-4 4', 'M20 12H10'],
    menu: ['M4 6h16', 'M4 12h16', 'M4 18h16'],
    cerrar: ['M6 6l12 12', 'M18 6 6 18'],
    exito: ['M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z', 'M8 12.5l2.5 2.5L16 9.5'],
    error: ['M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z', 'M12 7.5v5.5', 'M12 16.5v.5'],
    info: ['M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z', 'M12 11v5.5', 'M12 7.5v.5'],
    caja: ['M3 8l9-5 9 5v8l-9 5-9-5z', 'M3 8l9 5 9-5', 'M12 13v8'],
    mas: ['M12 5v14', 'M5 12h14'],
    descargar: ['M12 4v11', 'M7 10l5 5 5-5', 'M5 20h14'],
    subir: ['M12 20V9', 'M7 14l5-5 5 5', 'M5 4h14'],
    buscar: ['M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14z', 'M20 20l-4-4'],
    editar: ['M4 20h4L19 9l-4-4L4 16z', 'M13.5 6.5l4 4'],
    eliminar: ['M4 7h16', 'M9 7V4h6v3', 'M6 7l1 13h10l1-13'],
    flecha: ['M5 12h14', 'M13 6l6 6-6 6'],
    llave: ['M8 15a4 4 0 1 0 0-8 4 4 0 0 0 0 8z', 'M11.5 11H21', 'M18 11v3', 'M15 11v2'],
    ventas: ['M3 5h2l2.4 10.2a1 1 0 0 0 1 .8h8.9a1 1 0 0 0 1-.8L20 8H6.2', 'M9 20h.01', 'M17 20h.01'],
};

const SVG = 'http://www.w3.org/2000/svg';

export function icono(nombre) {
    const svg = document.createElementNS(SVG, 'svg');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('fill', 'none');
    svg.setAttribute('stroke', 'currentColor');
    svg.setAttribute('stroke-width', '1.75');
    svg.setAttribute('stroke-linecap', 'round');
    svg.setAttribute('stroke-linejoin', 'round');
    svg.setAttribute('aria-hidden', 'true');
    for (const trazo of TRAZOS[nombre] ?? TRAZOS.caja) {
        const path = document.createElementNS(SVG, 'path');
        path.setAttribute('d', trazo);
        svg.append(path);
    }
    return svg;
}
