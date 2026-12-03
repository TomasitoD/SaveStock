using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Correo;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias;

public sealed class ProcesadorColaCorreosTests : IDisposable
{
    private readonly BaseDatosEnMemoria _base = new();
    private readonly RelojFalso _reloj = new();

    public void Dispose() => _base.Dispose();

    private ProcesadorColaCorreos CrearProcesador(IEnviadorCorreo enviador) => new(_base.CrearContexto(), enviador, _reloj);

    /// <summary>Encola un correo con la cola real, como lo haría una operación de negocio.</summary>
    private async Task<int> EncolarAsync(string destinatario = "ana@negocio.com")
    {
        using var db = _base.CrearContexto();
        await new CorreoCola(db, _reloj).EncolarAsync(destinatario, "Activa tu cuenta", "Abre este enlace para activarla.");
        return await db.CorreosEnCola.MaxAsync(c => c.Id);
    }

    private async Task<CorreoEnCola> LeerAsync(int id)
    {
        using var db = _base.CrearContexto();
        return await db.CorreosEnCola.SingleAsync(c => c.Id == id);
    }

    [Fact]
    public async Task Procesar_envia_el_pendiente_y_lo_marca_enviado_con_la_fecha_del_reloj()
    {
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso();
        _reloj.Avanzar(TimeSpan.FromMinutes(5));

        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(1, resumen.Enviados);
        Assert.Equal(0, resumen.Fallidos);
        Assert.Equal(0, resumen.Pendientes);
        var enviado = Assert.Single(enviador.Enviados);
        Assert.Equal("ana@negocio.com", enviado.Destinatario);
        Assert.Equal("Activa tu cuenta", enviado.Asunto);

        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviado, correo.Estado);
        Assert.Equal(_reloj.AhoraUtc, correo.FechaEnvio);
        Assert.Null(correo.UltimoError);
    }

    [Fact]
    public async Task Procesar_dos_veces_no_reenvia_el_correo()
    {
        await EncolarAsync();
        var enviador = new EnviadorFalso();

        await CrearProcesador(enviador).ProcesarAsync();
        var segunda = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(1, enviador.Llamadas);
        Assert.Equal(0, segunda.Enviados);
        Assert.Equal(0, segunda.Pendientes);
    }

    [Fact]
    public async Task Un_correo_enviado_nunca_se_vuelve_a_tomar()
    {
        var id = await EncolarAsync();
        await CrearProcesador(new EnviadorFalso()).ProcesarAsync();
        var fechaEnvio = (await LeerAsync(id)).FechaEnvio;

        // Llega otro correo: solo se envía el nuevo.
        _reloj.Avanzar(TimeSpan.FromHours(1));
        var idNuevo = await EncolarAsync("luis@negocio.com");
        var enviador = new EnviadorFalso();
        await CrearProcesador(enviador).ProcesarAsync();

        var enviado = Assert.Single(enviador.Enviados);
        Assert.Equal("luis@negocio.com", enviado.Destinatario);
        Assert.Equal(fechaEnvio, (await LeerAsync(id)).FechaEnvio);
        Assert.Equal(EstadoCorreo.Enviado, (await LeerAsync(idNuevo)).Estado);
    }

    [Fact]
    public async Task Si_el_envio_falla_queda_pendiente_con_un_intento_y_el_error()
    {
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP smtp.ejemplo.com:587.") };

        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(0, resumen.Enviados);
        Assert.Equal(1, resumen.Fallidos);
        Assert.Equal(1, resumen.Pendientes);
        var fallo = Assert.Single(resumen.Fallos);
        Assert.Equal(id, fallo.CorreoId);

        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Pendiente, correo.Estado);
        Assert.Equal(1, correo.Intentos);
        Assert.Equal("No se pudo conectar con el servidor SMTP smtp.ejemplo.com:587.", correo.UltimoError);
        Assert.Null(correo.FechaEnvio);
    }

    [Fact]
    public async Task Un_correo_que_fallo_se_envia_en_la_siguiente_ejecucion()
    {
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP.") };
        await CrearProcesador(enviador).ProcesarAsync();

        enviador.Error = null;
        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(1, resumen.Enviados);
        Assert.Equal(2, enviador.Llamadas);
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviado, correo.Estado);
        Assert.Equal(1, correo.Intentos);
        Assert.Null(correo.UltimoError);
    }

    [Fact]
    public async Task Un_error_inesperado_no_guarda_su_mensaje_original()
    {
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new InvalidOperationException("usuario=admin contrasena=secreta") };

        await CrearProcesador(enviador).ProcesarAsync();

        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Pendiente, correo.Estado);
        Assert.Equal("Error inesperado al enviar el correo (InvalidOperationException).", correo.UltimoError);
        Assert.DoesNotContain("secreta", correo.UltimoError);
    }

    [Fact]
    public async Task Un_error_muy_largo_se_recorta()
    {
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException(new string('x', 1000)) };

        await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(ProcesadorColaCorreos.LargoMaximoError, (await LeerAsync(id)).UltimoError!.Length);
    }

    [Fact]
    public async Task Un_fallo_no_impide_enviar_los_demas()
    {
        var idFalla = await EncolarAsync("falla@negocio.com");
        var idBien = await EncolarAsync("luis@negocio.com");
        var enviador = new EnviadorFalso { FallarPara = "falla@negocio.com" };

        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(1, resumen.Enviados);
        Assert.Equal(1, resumen.Fallidos);
        Assert.Equal(1, resumen.Pendientes);
        Assert.Equal(EstadoCorreo.Pendiente, (await LeerAsync(idFalla)).Estado);
        Assert.Equal(EstadoCorreo.Enviado, (await LeerAsync(idBien)).Estado);
    }

    [Fact]
    public async Task Un_correo_que_otro_enviador_ya_reclamo_no_se_toca()
    {
        var id = await EncolarAsync();
        using (var db = _base.CrearContexto())
        {
            await db.CorreosEnCola.Where(c => c.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Estado, EstadoCorreo.Enviando));
        }

        var enviador = new EnviadorFalso();
        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(0, enviador.Llamadas);
        Assert.Equal(0, resumen.Enviados);
        Assert.Equal(EstadoCorreo.Enviando, (await LeerAsync(id)).Estado);
    }

    [Fact]
    public async Task Dos_enviadores_a_la_vez_no_mandan_el_mismo_correo_dos_veces()
    {
        await EncolarAsync("ana@negocio.com");
        await EncolarAsync("luis@negocio.com");
        var enviador = new EnviadorFalso();

        // Mientras el primero envía el primer correo, arranca un segundo enviador sobre la misma base.
        ProcesadorColaCorreos? segundo = null;
        enviador.AlEnviar = async () =>
        {
            if (segundo is null)
            {
                segundo = CrearProcesador(enviador);
                await segundo.ProcesarAsync();
            }
        };

        await CrearProcesador(enviador).ProcesarAsync();

        Assert.Equal(2, enviador.Llamadas);
        Assert.Equal(["ana@negocio.com", "luis@negocio.com"], enviador.Enviados.Select(e => e.Destinatario).Order());
    }

    // RF-NOT-10: reintentos limitados y estado Fallido (CC-02).

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Con_el_smtp_caido_queda_pendiente_dos_veces_y_fallido_al_tercer_intento()
    {
        // Preparar
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP smtp.invalido:587.") };

        // Actuar y Verificar: 1.ª y 2.ª ejecución, sigue Pendiente con la hora de cada intento.
        for (var ejecucion = 1; ejecucion < ProcesadorColaCorreos.MaximoIntentos; ejecucion++)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(10));
            await CrearProcesador(enviador).ProcesarAsync();

            var pendiente = await LeerAsync(id);
            Assert.Equal(EstadoCorreo.Pendiente, pendiente.Estado);
            Assert.Equal(ejecucion, pendiente.Intentos);
            Assert.Equal(_reloj.AhoraUtc, pendiente.FechaUltimoIntento);
        }

        // Actuar: 3.ª ejecución.
        _reloj.Avanzar(TimeSpan.FromMinutes(10));
        var horaTercerIntento = _reloj.AhoraUtc;
        await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Fallido, correo.Estado);
        Assert.Equal(3, correo.Intentos);
        Assert.Equal("No se pudo conectar con el servidor SMTP smtp.invalido:587.", correo.UltimoError);
        Assert.Equal(horaTercerIntento, correo.FechaUltimoIntento);
        Assert.Null(correo.FechaEnvio);
        Assert.Equal(3, enviador.Llamadas);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Un_correo_fallido_no_se_vuelve_a_intentar_en_la_cuarta_ejecucion()
    {
        // Preparar
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP.") };
        for (var ejecucion = 0; ejecucion < ProcesadorColaCorreos.MaximoIntentos; ejecucion++)
        {
            await CrearProcesador(enviador).ProcesarAsync();
        }

        var fechaTercerIntento = (await LeerAsync(id)).FechaUltimoIntento;

        // Actuar: 4.ª ejecución, ya con el servidor de vuelta.
        _reloj.Avanzar(TimeSpan.FromHours(1));
        enviador.Error = null;
        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        Assert.Equal(ProcesadorColaCorreos.MaximoIntentos, enviador.Llamadas);
        Assert.Empty(enviador.Enviados);
        Assert.Equal(0, resumen.Enviados);
        Assert.Equal(0, resumen.Fallidos);
        Assert.Equal(0, resumen.Pendientes);
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Fallido, correo.Estado);
        Assert.Equal(3, correo.Intentos);
        Assert.Equal(fechaTercerIntento, correo.FechaUltimoIntento);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task El_fallo_dice_si_el_correo_queda_pendiente_o_fallido()
    {
        // Preparar
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP.") };

        // Actuar
        var primera = await CrearProcesador(enviador).ProcesarAsync();
        var segunda = await CrearProcesador(enviador).ProcesarAsync();
        var tercera = await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        Assert.Equal(new FalloEnvio(id, "ana@negocio.com", "No se pudo conectar con el servidor SMTP.", 1, EstadoCorreo.Pendiente), Assert.Single(primera.Fallos));
        Assert.Equal(EstadoCorreo.Pendiente, Assert.Single(segunda.Fallos).Estado);
        var ultimo = Assert.Single(tercera.Fallos);
        Assert.Equal(EstadoCorreo.Fallido, ultimo.Estado);
        Assert.Equal(3, ultimo.Intentos);
        Assert.Equal(1, tercera.Fallidos);
        Assert.Equal(0, tercera.Pendientes);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Si_sale_en_el_ultimo_intento_queda_enviado_y_no_fallido()
    {
        // Preparar: dos intentos fallidos.
        var id = await EncolarAsync();
        var enviador = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP.") };
        await CrearProcesador(enviador).ProcesarAsync();
        await CrearProcesador(enviador).ProcesarAsync();

        // Actuar: el tercero sale bien.
        enviador.Error = null;
        await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviado, correo.Estado);
        Assert.Equal(2, correo.Intentos);
        Assert.Null(correo.UltimoError);
        Assert.Single(enviador.Enviados);
    }

    // RF-NOT-11: cada correo registra su historia (CC-03).

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Cada_correo_registra_su_estado_intentos_fechas_y_ultimo_error()
    {
        // Preparar: uno que sale, uno que falla hasta quedar Fallido y uno que llega después y nunca se intenta.
        var idEnviado = await EncolarAsync("luis@negocio.com");
        var idFallido = await EncolarAsync("falla@negocio.com");
        var enviador = new EnviadorFalso { FallarPara = "falla@negocio.com" };

        // Actuar
        for (var ejecucion = 0; ejecucion < ProcesadorColaCorreos.MaximoIntentos; ejecucion++)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(10));
            await CrearProcesador(enviador).ProcesarAsync();
        }

        var idSinIntentar = await EncolarAsync("marta@negocio.com");

        // Verificar
        var enviado = await LeerAsync(idEnviado);
        Assert.Equal(EstadoCorreo.Enviado, enviado.Estado);
        Assert.Equal(0, enviado.Intentos);
        Assert.NotNull(enviado.FechaEnvio);
        Assert.Equal(enviado.FechaEnvio, enviado.FechaUltimoIntento);
        Assert.Null(enviado.UltimoError);

        var fallido = await LeerAsync(idFallido);
        Assert.Equal(EstadoCorreo.Fallido, fallido.Estado);
        Assert.Equal(3, fallido.Intentos);
        Assert.Equal(_reloj.AhoraUtc, fallido.FechaUltimoIntento);
        Assert.Null(fallido.FechaEnvio);
        Assert.Equal("El servidor SMTP rechazó el envío (código 550).", fallido.UltimoError);

        var sinIntentar = await LeerAsync(idSinIntentar);
        Assert.Equal(EstadoCorreo.Pendiente, sinIntentar.Estado);
        Assert.Equal(0, sinIntentar.Intentos);
        Assert.Equal(_reloj.AhoraUtc, sinIntentar.FechaCreacion);
        Assert.Null(sinIntentar.FechaUltimoIntento);
        Assert.Null(sinIntentar.FechaEnvio);
        Assert.Null(sinIntentar.UltimoError);
    }

    // RF-NOT-12: ejecutar el procesador dos veces no duplica (CC-05).

    [Fact]
    [Trait("Requisito", "RF-NOT-12")]
    public async Task Dos_ejecuciones_seguidas_envian_dos_correos_y_luego_ninguno()
    {
        // Preparar
        var idAna = await EncolarAsync("ana@negocio.com");
        var idLuis = await EncolarAsync("luis@negocio.com");
        var enviador = new EnviadorFalso();

        // Actuar
        var primera = await CrearProcesador(enviador).ProcesarAsync();
        var segunda = await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        Assert.Equal(2, primera.Enviados);
        Assert.Equal(0, segunda.Enviados);
        Assert.Equal(["ana@negocio.com", "luis@negocio.com"], enviador.Enviados.Select(e => e.Destinatario).Order());
        foreach (var id in new[] { idAna, idLuis })
        {
            var correo = await LeerAsync(id);
            Assert.Equal(EstadoCorreo.Enviado, correo.Estado);
            Assert.NotNull(correo.FechaEnvio);
        }
    }

    // #34: un correo que quedó en Enviando porque el enviador se interrumpió.

    /// <summary>Simula que el enviador se corta (Ctrl+C) en medio del envío: el correo queda en Enviando.</summary>
    private async Task InterrumpirEnvioAsync()
    {
        using var cancelacion = new CancellationTokenSource();
        var enviador = new EnviadorFalso
        {
            AlEnviar = () =>
            {
                cancelacion.Cancel();
                cancelacion.Token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CrearProcesador(enviador).ProcesarAsync(cancelacion.Token));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Un_envio_interrumpido_queda_enviando_con_la_hora_del_reclamo()
    {
        // Preparar
        var id = await EncolarAsync();
        _reloj.Avanzar(TimeSpan.FromMinutes(1));

        // Actuar
        await InterrumpirEnvioAsync();

        // Verificar
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviando, correo.Estado);
        Assert.Equal(_reloj.AhoraUtc, correo.FechaUltimoIntento);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Un_correo_en_enviando_pasado_el_tiempo_limite_vuelve_a_la_cola_y_se_envia()
    {
        // Preparar
        var id = await EncolarAsync();
        await InterrumpirEnvioAsync();
        _reloj.Avanzar(ProcesadorColaCorreos.TiempoLimiteEnviando + TimeSpan.FromMinutes(1));
        var enviador = new EnviadorFalso();

        // Actuar
        var resumen = await CrearProcesador(enviador).ProcesarAsync();

        // Verificar: el intento cortado cuenta como intento.
        Assert.Equal(1, resumen.Enviados);
        Assert.Single(enviador.Enviados);
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviado, correo.Estado);
        Assert.Equal(1, correo.Intentos);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-12")]
    public async Task Un_correo_en_enviando_antes_del_tiempo_limite_no_se_toca()
    {
        // Preparar: otro enviador lo reclamó hace poco y puede estar mandándolo ahora mismo.
        var id = await EncolarAsync();
        await InterrumpirEnvioAsync();
        _reloj.Avanzar(ProcesadorColaCorreos.TiempoLimiteEnviando - TimeSpan.FromMinutes(1));
        var enviador = new EnviadorFalso();

        // Actuar
        await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        Assert.Equal(0, enviador.Llamadas);
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Enviando, correo.Estado);
        Assert.Equal(0, correo.Intentos);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-10")]
    public async Task Un_correo_interrumpido_en_su_ultimo_intento_queda_fallido_y_no_se_envia()
    {
        // Preparar: ya falló dos veces y el tercer intento se cortó.
        var id = await EncolarAsync();
        var fallando = new EnviadorFalso { Error = new ErrorEnvioCorreoException("No se pudo conectar con el servidor SMTP.") };
        for (var ejecucion = 1; ejecucion < ProcesadorColaCorreos.MaximoIntentos; ejecucion++)
        {
            await CrearProcesador(fallando).ProcesarAsync();
        }

        await InterrumpirEnvioAsync();
        _reloj.Avanzar(ProcesadorColaCorreos.TiempoLimiteEnviando + TimeSpan.FromMinutes(1));
        var enviador = new EnviadorFalso();

        // Actuar
        await CrearProcesador(enviador).ProcesarAsync();

        // Verificar
        Assert.Equal(0, enviador.Llamadas);
        var correo = await LeerAsync(id);
        Assert.Equal(EstadoCorreo.Fallido, correo.Estado);
        Assert.Equal(ProcesadorColaCorreos.MaximoIntentos, correo.Intentos);
        Assert.Equal(ProcesadorColaCorreos.MensajeEnvioInterrumpido, correo.UltimoError);
    }

    /// <summary>Enviador de prueba: no manda nada, cuenta las llamadas y puede simular fallas.</summary>
    private sealed class EnviadorFalso : IEnviadorCorreo
    {
        public List<(string Destinatario, string Asunto, string Cuerpo)> Enviados { get; } = [];

        public int Llamadas { get; private set; }

        /// <summary>Si no es null, toda llamada lanza esta excepción.</summary>
        public Exception? Error { get; set; }

        /// <summary>Si no es null, solo falla el envío a este destinatario.</summary>
        public string? FallarPara { get; set; }

        /// <summary>Se ejecuta al empezar cada envío (para simular otro proceso al mismo tiempo).</summary>
        public Func<Task>? AlEnviar { get; set; }

        public async Task EnviarAsync(string destinatario, string asunto, string cuerpo, CancellationToken cancelacion = default)
        {
            Llamadas++;
            if (AlEnviar is not null)
            {
                await AlEnviar();
            }

            if (Error is not null)
            {
                throw Error;
            }

            if (destinatario == FallarPara)
            {
                throw new ErrorEnvioCorreoException("El servidor SMTP rechazó el envío (código 550).");
            }

            Enviados.Add((destinatario, asunto, cuerpo));
        }
    }
}
