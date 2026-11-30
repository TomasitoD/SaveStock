using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Correo;
using SaveStock.Core.Datos;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// GET /api/admin/correos (RF-NOT-11, RD-06): solo un Administrador consulta la cola, y nunca ve el cuerpo.
/// </summary>
public class ConsultaColaCorreosTests : IClassFixture<SaveStockFactory>
{
    private const string CuerpoSecreto = "Tu código de recuperación es 123456.";

    private readonly SaveStockFactory _fabrica;

    public ConsultaColaCorreosTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    /// <summary>Cada prueba usa correos propios porque la base se comparte dentro de la clase.</summary>
    private static string Correo(string prefijo) => $"{prefijo}.{Guid.NewGuid():N}@negocio.com";

    private Task<Usuario> CrearAsync(string prefijo, Rol rol) =>
        _fabrica.CrearUsuarioAsync("Usuario " + prefijo, Correo(prefijo), "clave1234", rol);

    private async Task EncolarAsync(string destinatario)
    {
        using var alcance = _fabrica.Services.CreateScope();
        await alcance.ServiceProvider.GetRequiredService<ICorreoCola>()
            .EncolarAsync(destinatario, "Recupera tu contraseña", CuerpoSecreto);
    }

    /// <summary>
    /// Encola un correo que se envía, uno que agota sus intentos (queda Fallido) y uno que sigue
    /// Pendiente, y devuelve sus destinatarios.
    /// </summary>
    private async Task<(string Enviado, string Fallido, string Pendiente)> PrepararColaAsync()
    {
        var enviado = Correo("enviado");
        var fallido = Correo("fallido");
        await EncolarAsync(enviado);
        await EncolarAsync(fallido);

        var enviador = new EnviadorDePrueba { FallarPara = fallido };
        for (var ejecucion = 0; ejecucion < ProcesadorColaCorreos.MaximoIntentos; ejecucion++)
        {
            await ProcesarAsync(enviador);
        }

        var pendiente = Correo("pendiente");
        await EncolarAsync(pendiente);
        return (enviado, fallido, pendiente);
    }

    /// <summary>Corre el procesador sobre la base de la web, como lo hace SaveStock.Enviador.</summary>
    private async Task ProcesarAsync(IEnviadorCorreo enviador)
    {
        using var alcance = _fabrica.Services.CreateScope();
        var proveedor = alcance.ServiceProvider;
        await new ProcesadorColaCorreos(
            proveedor.GetRequiredService<CoreDbContext>(), enviador, proveedor.GetRequiredService<IReloj>()).ProcesarAsync();
    }

    private static async Task<List<JsonElement>> LeerCorreosAsync(HttpResponseMessage respuesta)
    {
        var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        return json.EnumerateArray().ToList();
    }

    private static JsonElement Buscar(List<JsonElement> correos, string destinatario) =>
        correos.Single(c => c.GetProperty("destinatario").GetString() == destinatario);

    private static async Task<string> LeerMensajeAsync(HttpResponseMessage respuesta)
    {
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        return cuerpo!["mensaje"];
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task El_Administrador_ve_todos_los_correos_con_su_historia_y_sin_el_cuerpo()
    {
        // Preparar
        var (enviado, fallido, pendiente) = await PrepararColaAsync();
        var admin = await CrearAsync("admin", Rol.Administrador);
        using var cliente = await _fabrica.ClienteConSesionAsync(admin);

        // Actuar
        var respuesta = await cliente.GetAsync("/api/admin/correos");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.DoesNotContain(CuerpoSecreto, await respuesta.Content.ReadAsStringAsync());
        var correos = await LeerCorreosAsync(respuesta);

        string[] camposEsperados = ["id", "destinatario", "asunto", "estado", "intentos", "fechaCreacion", "fechaUltimoIntento", "fechaEnvio", "ultimoError"];
        foreach (var correo in correos)
        {
            Assert.Equal(camposEsperados, correo.EnumerateObject().Select(p => p.Name));
        }

        var elFallido = Buscar(correos, fallido);
        Assert.Equal("Fallido", elFallido.GetProperty("estado").GetString());
        Assert.Equal(3, elFallido.GetProperty("intentos").GetInt32());
        Assert.Equal("El servidor SMTP rechazó el envío (código 550).", elFallido.GetProperty("ultimoError").GetString());
        Assert.Equal(JsonValueKind.String, elFallido.GetProperty("fechaUltimoIntento").ValueKind);
        Assert.Equal(JsonValueKind.Null, elFallido.GetProperty("fechaEnvio").ValueKind);

        var elEnviado = Buscar(correos, enviado);
        Assert.Equal("Enviado", elEnviado.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.String, elEnviado.GetProperty("fechaEnvio").ValueKind);
        Assert.Equal(JsonValueKind.Null, elEnviado.GetProperty("ultimoError").ValueKind);

        var elPendiente = Buscar(correos, pendiente);
        Assert.Equal("Pendiente", elPendiente.GetProperty("estado").GetString());
        Assert.Equal(0, elPendiente.GetProperty("intentos").GetInt32());
        Assert.Equal(JsonValueKind.Null, elPendiente.GetProperty("fechaUltimoIntento").ValueKind);

        // El más nuevo primero: el pendiente se encoló al final.
        Assert.Equal(pendiente, correos[0].GetProperty("destinatario").GetString());
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Con_estado_Fallido_solo_vienen_los_fallidos()
    {
        // Preparar
        var (enviado, fallido, pendiente) = await PrepararColaAsync();
        var admin = await CrearAsync("admin", Rol.Administrador);
        using var cliente = await _fabrica.ClienteConSesionAsync(admin);

        // Actuar
        var respuesta = await cliente.GetAsync("/api/admin/correos?estado=Fallido");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var correos = await LeerCorreosAsync(respuesta);
        Assert.All(correos, c => Assert.Equal("Fallido", c.GetProperty("estado").GetString()));
        var destinatarios = correos.Select(c => c.GetProperty("destinatario").GetString()).ToList();
        Assert.Contains(fallido, destinatarios);
        Assert.DoesNotContain(enviado, destinatarios);
        Assert.DoesNotContain(pendiente, destinatarios);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Un_estado_que_no_existe_responde_400()
    {
        // Preparar
        var admin = await CrearAsync("admin", Rol.Administrador);
        using var cliente = await _fabrica.ClienteConSesionAsync(admin);

        // Actuar
        var respuesta = await cliente.GetAsync("/api/admin/correos?estado=Perdido");

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(ServicioConsultaCorreos.MensajeEstadoInvalido, await LeerMensajeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Un_Estandar_recibe_403()
    {
        // Preparar
        await EncolarAsync(Correo("pendiente"));
        var estandar = await CrearAsync("estandar", Rol.Estandar);
        using var cliente = await _fabrica.ClienteConSesionAsync(estandar);

        // Actuar
        var respuesta = await cliente.GetAsync("/api/admin/correos");

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("No tienes permiso para realizar esta operación.", await LeerMensajeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-11")]
    public async Task Sin_token_responde_401()
    {
        // Preparar
        using var cliente = _fabrica.CreateClient();

        // Actuar
        var respuesta = await cliente.GetAsync("/api/admin/correos?estado=Fallido");

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("Necesitas iniciar sesión.", await LeerMensajeAsync(respuesta));
    }

    /// <summary>Enviador de prueba: no manda nada y falla solo para el destinatario indicado.</summary>
    private sealed class EnviadorDePrueba : IEnviadorCorreo
    {
        public string? FallarPara { get; init; }

        public Task EnviarAsync(string destinatario, string asunto, string cuerpo, CancellationToken cancelacion = default)
        {
            if (destinatario == FallarPara)
            {
                throw new ErrorEnvioCorreoException("El servidor SMTP rechazó el envío (código 550).");
            }

            return Task.CompletedTask;
        }
    }
}
