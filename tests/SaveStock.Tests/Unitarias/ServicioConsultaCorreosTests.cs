using SaveStock.Core.Comun;
using SaveStock.Core.Correo;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias;

public sealed class ServicioConsultaCorreosTests : IDisposable
{
    private readonly BaseDatosEnMemoria _base = new();
    private readonly RelojFalso _reloj = new();

    public void Dispose() => _base.Dispose();

    private ServicioConsultaCorreos CrearServicio() => new(_base.CrearContexto());

    /// <summary>Guarda un correo en el estado indicado, con la fecha de creación del reloj.</summary>
    private async Task<int> GuardarAsync(string destinatario, EstadoCorreo estado, int intentos = 0, string? ultimoError = null)
    {
        using var db = _base.CrearContexto();
        var correo = new CorreoEnCola
        {
            Destinatario = destinatario,
            Asunto = "Activa tu cuenta",
            Cuerpo = "Abre este enlace para activarla: http://localhost/activar?token=secreto",
            Estado = estado,
            Intentos = intentos,
            FechaCreacion = _reloj.AhoraUtc,
            FechaUltimoIntento = estado == EstadoCorreo.Pendiente && intentos == 0 ? null : _reloj.AhoraUtc,
            FechaEnvio = estado == EstadoCorreo.Enviado ? _reloj.AhoraUtc : null,
            UltimoError = ultimoError,
        };
        db.CorreosEnCola.Add(correo);
        await db.SaveChangesAsync();
        return correo.Id;
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Sin_estado_devuelve_todos_del_mas_nuevo_al_mas_viejo()
    {
        // Preparar
        var idViejo = await GuardarAsync("ana@negocio.com", EstadoCorreo.Enviado);
        _reloj.Avanzar(TimeSpan.FromHours(1));
        var idMedio = await GuardarAsync("luis@negocio.com", EstadoCorreo.Fallido, 3, "No se pudo conectar con el servidor SMTP.");
        _reloj.Avanzar(TimeSpan.FromHours(1));
        var idNuevo = await GuardarAsync("marta@negocio.com", EstadoCorreo.Pendiente);

        // Actuar
        var resultado = await CrearServicio().ListarAsync(null);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal([idNuevo, idMedio, idViejo], resultado.Valor!.Select(c => c.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Un_estado_vacio_devuelve_todos(string estado)
    {
        // Preparar
        await GuardarAsync("ana@negocio.com", EstadoCorreo.Enviado);
        await GuardarAsync("luis@negocio.com", EstadoCorreo.Fallido, 3, "No se pudo conectar con el servidor SMTP.");

        // Actuar
        var resultado = await CrearServicio().ListarAsync(estado);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(2, resultado.Valor!.Count);
    }

    [Theory]
    [InlineData("Fallido")]
    [InlineData("fallido")]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Con_estado_solo_devuelve_los_de_ese_estado(string estado)
    {
        // Preparar
        await GuardarAsync("ana@negocio.com", EstadoCorreo.Enviado);
        await GuardarAsync("marta@negocio.com", EstadoCorreo.Pendiente);
        var idFallido = await GuardarAsync("luis@negocio.com", EstadoCorreo.Fallido, 3, "No se pudo conectar con el servidor SMTP.");

        // Actuar
        var resultado = await CrearServicio().ListarAsync(estado);

        // Verificar
        var correo = Assert.Single(resultado.Valor!);
        Assert.Equal(idFallido, correo.Id);
        Assert.Equal(EstadoCorreo.Fallido, correo.Estado);
        Assert.Equal(3, correo.Intentos);
        Assert.Equal("No se pudo conectar con el servidor SMTP.", correo.UltimoError);
        Assert.Equal(_reloj.AhoraUtc, correo.FechaUltimoIntento);
        Assert.Null(correo.FechaEnvio);
    }

    [Theory]
    [InlineData("Perdido")]
    [InlineData("3")]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Un_estado_que_no_existe_es_un_error_de_validacion_que_lista_los_validos(string estado)
    {
        // Preparar
        await GuardarAsync("ana@negocio.com", EstadoCorreo.Enviado);

        // Actuar
        var resultado = await CrearServicio().ListarAsync(estado);

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal("El estado no es válido. Estados válidos: Pendiente, Enviando, Enviado, Fallido.", resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public void La_respuesta_no_tiene_el_cuerpo_del_correo()
    {
        // Preparar
        var propiedades = typeof(CorreoEnColaRespuesta).GetProperties().Select(p => p.Name);

        // Actuar y Verificar: el cuerpo lleva enlaces de activación y códigos de recuperación.
        Assert.DoesNotContain(nameof(CorreoEnCola.Cuerpo), propiedades);
    }
}
