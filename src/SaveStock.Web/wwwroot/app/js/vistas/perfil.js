// Mi perfil: datos del usuario (GET /api/sesion/yo), cambiar la contraseña
// (PUT /api/contrasena/cambiar { contrasenaActual, contrasenaNueva }) y cerrar sesión.
// Al cambiar la contraseña el servidor cierra todas las sesiones, así que se vuelve a iniciar sesión.

import { api } from '../api.js';
import { cargarUsuario, cerrarSesion, cerrarSesionLocal } from '../sesion.js';
import { el, cabecera, campo, alerta, datosFormulario, mientras, toast, icono, insigniaRol } from '../ui.js';

export async function mostrar(contenedor) {
    const usuario = await cargarUsuario();

    const botonSalir = el('button', { class: 'boton boton-secundario', type: 'button' }, icono('salir'), 'Cerrar sesión');
    botonSalir.addEventListener('click', async () => {
        await mientras(botonSalir, cerrarSesion);
        toast('Cerraste sesión.', 'exito');
        location.hash = '#/iniciar-sesion';
    });

    contenedor.append(
        cabecera('Mi perfil', 'Tus datos y la contraseña de tu cuenta.', botonSalir),
        el('div', { class: 'rejilla-dos' },
            el('section', { class: 'tarjeta' },
                el('h2', {}, 'Datos de la cuenta'),
                el('dl', { class: 'datos' },
                    el('dt', {}, 'Nombre'), el('dd', {}, usuario.nombre),
                    el('dt', {}, 'Correo'), el('dd', {}, usuario.correo),
                    el('dt', {}, 'Rol'), el('dd', {}, insigniaRol(usuario.rol)),
                    el('dt', {}, 'Id'), el('dd', { class: 'mono' }, usuario.id))),
            formularioContrasena()));
}

function formularioContrasena() {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario', type: 'submit' }, 'Cambiar contraseña');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Contraseña actual', el('input', { name: 'contrasenaActual', type: 'password', autocomplete: 'current-password', required: true })),
        campo('Contraseña nueva', el('input', { name: 'contrasenaNueva', type: 'password', autocomplete: 'new-password', required: true }),
            'Al menos 8 caracteres, con letras y números.'),
        campo('Repite la contraseña nueva', el('input', { name: 'confirmacion', type: 'password', autocomplete: 'new-password', required: true })),
        el('div', { class: 'acciones-formulario' }, boton));

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const { contrasenaActual, contrasenaNueva, confirmacion } = datosFormulario(formulario);

        if (contrasenaNueva !== confirmacion) {
            zonaMensaje.replaceChildren(alerta('Las dos contraseñas nuevas no coinciden.'));
            return;
        }

        const respuesta = await mientras(boton, () =>
            api('PUT', '/api/contrasena/cambiar', { contrasenaActual, contrasenaNueva }));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }

        // El servidor ya revocó las sesiones: solo falta olvidar el token en el navegador.
        cerrarSesionLocal();
        toast(respuesta.mensaje, 'exito');
        location.hash = '#/iniciar-sesion';
    });

    return el('section', { class: 'tarjeta' },
        el('h2', {}, 'Cambiar contraseña'),
        el('p', { class: 'texto-suave', style: { marginBottom: '16px' } }, 'Al cambiarla se cierran tus sesiones abiertas y vuelves a entrar con la nueva.'),
        formulario);
}
