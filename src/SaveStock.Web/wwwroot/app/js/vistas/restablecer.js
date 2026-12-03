// Restablecer contraseña con el código del correo:
// POST /api/contrasena/restablecer { correo, codigo, contrasenaNueva }.

import { api } from '../api.js';
import { el, campo, alerta, datosFormulario, mientras, toast } from '../ui.js';

export async function mostrar(contenedor, parametros) {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario boton-ancho', type: 'submit' }, 'Guardar contraseña nueva');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Correo', el('input', { name: 'correo', type: 'email', autocomplete: 'username', required: true, value: parametros.correo ?? '' })),
        campo('Código', el('input', { name: 'codigo', autocomplete: 'one-time-code', required: true, class: 'mono' }),
            'El código que te llegó por correo.'),
        campo('Contraseña nueva', el('input', { name: 'contrasenaNueva', type: 'password', autocomplete: 'new-password', required: true }),
            'Al menos 8 caracteres, con letras y números.'),
        campo('Repite la contraseña nueva', el('input', { name: 'confirmacion', type: 'password', autocomplete: 'new-password', required: true })),
        boton);

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const { correo, codigo, contrasenaNueva, confirmacion } = datosFormulario(formulario);

        // La confirmación solo existe en la pantalla: el servidor no la recibe.
        if (contrasenaNueva !== confirmacion) {
            zonaMensaje.replaceChildren(alerta('Las dos contraseñas no coinciden.'));
            return;
        }

        const respuesta = await mientras(boton, () =>
            api('POST', '/api/contrasena/restablecer', { correo, codigo, contrasenaNueva }));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        toast(respuesta.mensaje, 'exito');
        location.hash = `#/iniciar-sesion?correo=${encodeURIComponent(correo)}`;
    });

    contenedor.append(
        el('h1', {}, 'Contraseña nueva'),
        el('p', {}, 'Escribe el código que te enviamos y elige una contraseña nueva.'),
        formulario,
        el('div', { class: 'acceso-enlaces' },
            el('a', { href: '#/iniciar-sesion' }, 'Volver a iniciar sesión'),
            el('a', { href: '#/recuperar' }, 'Pedir otro código')));

    formulario.querySelector(parametros.correo ? 'input[name="codigo"]' : 'input').focus();
}
