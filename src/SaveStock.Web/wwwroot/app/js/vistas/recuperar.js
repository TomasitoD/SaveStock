// Olvidé mi contraseña: POST /api/contrasena/recuperar { correo }.
// El servidor responde siempre lo mismo (exista o no el correo) y, si existe, envía un código.

import { api } from '../api.js';
import { el, campo, alerta, datosFormulario, mientras } from '../ui.js';

export async function mostrar(contenedor, parametros) {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario boton-ancho', type: 'submit' }, 'Enviar código');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Correo de tu cuenta', el('input', { name: 'correo', type: 'email', autocomplete: 'email', required: true, value: parametros.correo ?? '' })),
        boton);

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);

        const respuesta = await mientras(boton, () => api('POST', '/api/contrasena/recuperar', datos));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        contenedor.replaceChildren(
            el('h1', {}, 'Revisa tu correo'),
            el('p', {}, 'Con el código que te llegó puedes elegir una contraseña nueva.'),
            el('div', { class: 'formulario' },
                alerta(respuesta.mensaje, 'exito'),
                el('a', { class: 'boton boton-primario boton-ancho', href: `#/restablecer?correo=${encodeURIComponent(datos.correo)}` }, 'Ya tengo el código')),
            el('div', { class: 'acceso-enlaces' }, el('a', { href: '#/iniciar-sesion' }, 'Volver a iniciar sesión')));
    });

    contenedor.append(
        el('h1', {}, 'Recuperar contraseña'),
        el('p', {}, 'Escribe tu correo y te enviamos un código para elegir una contraseña nueva.'),
        formulario,
        el('div', { class: 'acceso-enlaces' },
            el('a', { href: '#/iniciar-sesion' }, 'Volver a iniciar sesión'),
            el('a', { href: '#/restablecer' }, 'Ya tengo un código')));

    formulario.querySelector('input').focus();
}
