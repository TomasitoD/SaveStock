// Crear cuenta: POST /api/cuentas/registro { nombre, correo, contrasena } → 201 { mensaje }.
// La cuenta queda inactiva hasta que el usuario abre el enlace de activación que le llega por correo.
// Si no le llegó: POST /api/cuentas/reenviar-activacion { correo }.

import { api } from '../api.js';
import { el, campo, alerta, datosFormulario, mientras, toast } from '../ui.js';

export async function mostrar(contenedor) {
    const zonaMensaje = el('div');
    const boton = el('button', { class: 'boton boton-primario boton-ancho', type: 'submit' }, 'Crear cuenta');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Nombre', el('input', { name: 'nombre', autocomplete: 'name', required: true })),
        campo('Correo', el('input', { name: 'correo', type: 'email', autocomplete: 'email', required: true })),
        campo('Contraseña', el('input', { name: 'contrasena', type: 'password', autocomplete: 'new-password', required: true }),
            'Al menos 8 caracteres, con letras y números.'),
        boton);

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);

        const respuesta = await mientras(boton, () => api('POST', '/api/cuentas/registro', datos));
        if (!respuesta.ok) {
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }
        contenedor.replaceChildren(...cuentaCreada(respuesta.mensaje, datos.correo));
    });

    contenedor.append(
        el('h1', {}, 'Crear cuenta'),
        el('p', {}, 'Después te enviamos un correo con el enlace para activarla.'),
        formulario,
        el('div', { class: 'acceso-enlaces' },
            el('span', { class: 'texto-suave' }, '¿Ya tienes cuenta?'),
            el('a', { href: '#/iniciar-sesion' }, 'Iniciar sesión')));

    formulario.querySelector('input').focus();
}

/** Pantalla después de registrarse: qué sigue y cómo pedir otro enlace de activación. */
function cuentaCreada(mensaje, correo) {
    const botonReenviar = el('button', { class: 'boton boton-secundario boton-ancho', type: 'button' }, 'Reenviar el enlace de activación');
    botonReenviar.addEventListener('click', async () => {
        const respuesta = await mientras(botonReenviar, () => api('POST', '/api/cuentas/reenviar-activacion', { correo }));
        toast(respuesta.mensaje ?? 'Listo.', respuesta.ok ? 'exito' : 'error');
    });

    return [
        el('h1', {}, 'Revisa tu correo'),
        el('p', {}, 'Abre el enlace que te enviamos para activar la cuenta. Después ya puedes iniciar sesión.'),
        el('div', { class: 'formulario' },
            alerta(mensaje, 'exito'),
            el('a', { class: 'boton boton-primario boton-ancho', href: `#/iniciar-sesion?correo=${encodeURIComponent(correo)}` }, 'Ir a iniciar sesión'),
            botonReenviar),
    ];
}
