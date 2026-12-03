// Iniciar sesión: POST /api/sesion/iniciar { correo, contrasena } → { token, expiraEn }.

import { api } from '../api.js';
import { guardarSesion, cargarUsuario, tomarDestino, tomarAviso } from '../sesion.js';
import { el, campo, alerta, datosFormulario, mientras, toast } from '../ui.js';

export async function mostrar(contenedor, parametros) {
    const zonaMensaje = el('div');
    const aviso = tomarAviso();
    if (aviso) {
        zonaMensaje.append(alerta(aviso, 'info'));
    }

    const boton = el('button', { class: 'boton boton-primario boton-ancho', type: 'submit' }, 'Iniciar sesión');
    const formulario = el('form', { class: 'formulario', novalidate: true },
        zonaMensaje,
        campo('Correo', el('input', { name: 'correo', type: 'email', autocomplete: 'username', required: true, value: parametros.correo ?? '' })),
        campo('Contraseña', el('input', { name: 'contrasena', type: 'password', autocomplete: 'current-password', required: true })),
        boton);

    formulario.addEventListener('submit', async evento => {
        evento.preventDefault();
        const datos = datosFormulario(formulario);

        const respuesta = await mientras(boton, () => api('POST', '/api/sesion/iniciar', datos));
        if (!respuesta.ok) {
            // 401 credenciales incorrectas, 403 cuenta sin activar o desactivada, 423 bloqueada por intentos.
            zonaMensaje.replaceChildren(alerta(respuesta.mensaje));
            return;
        }

        guardarSesion(respuesta.datos.token);
        const usuario = await cargarUsuario();
        toast(`Hola, ${usuario?.nombre ?? ''}.`, 'exito');
        location.hash = tomarDestino() ?? '#/inicio';
    });

    contenedor.append(
        el('h1', {}, 'Iniciar sesión'),
        el('p', {}, 'Entra con el correo y la contraseña de tu cuenta.'),
        formulario,
        el('div', { class: 'acceso-enlaces' },
            el('a', { href: '#/recuperar' }, 'Olvidé mi contraseña'),
            el('a', { href: '#/registro' }, 'Crear una cuenta')));

    formulario.querySelector(parametros.correo ? 'input[name="contrasena"]' : 'input[name="correo"]').focus();
}
