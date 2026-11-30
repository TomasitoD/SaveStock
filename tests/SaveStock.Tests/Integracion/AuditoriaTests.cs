using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// GET /api/admin/auditoria de punta a punta: solo Administrador (RF-AUD-07, RD-06), filtros inválidos
/// con 400 (RD-07) y ninguna ruta para editar o borrar el historial (RF-AUD-06).
/// </summary>
public class AuditoriaTests : IClassFixture<SaveStockFactory>
{
    private const string Ruta = "/api/admin/auditoria";

    private readonly SaveStockFactory _fabrica;

    public AuditoriaTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    /// <summary>Cada prueba usa correos propios porque la base se comparte dentro de la clase.</summary>
    private Task<Usuario> CrearAsync(Rol rol) =>
        _fabrica.CrearUsuarioAsync("Prueba", $"{Guid.NewGuid():N}@negocio.com", "clave1234", rol);

    private static async Task<string> LeerMensajeAsync(HttpResponseMessage respuesta)
    {
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        return cuerpo!["mensaje"];
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Consultar_SinSesion_Responde401()
    {
        // Preparar
        var cliente = _fabrica.CreateClient();

        // Actuar
        var respuesta = await cliente.GetAsync(Ruta);

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?entidad=Usuario")]
    [InlineData("?usuarioId=abc")] // Aunque el filtro esté mal, primero se rechaza por rol (RD-06).
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Consultar_ComoEstandar_Responde403(string filtros)
    {
        // Preparar
        var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync(Rol.Estandar));

        // Actuar
        var respuesta = await cliente.GetAsync(Ruta + filtros);

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("?usuarioId=abc", ServicioAuditoria.MensajeUsuarioInvalido)]
    [InlineData("?usuarioId=0", ServicioAuditoria.MensajeUsuarioInvalido)]
    [InlineData("?entidad=OrdenDeCompra", ServicioAuditoria.MensajeEntidadInvalida)]
    [InlineData("?desde=2026-13-01", RangoFechas.MensajeDesdeInvalida)]
    [InlineData("?hasta=30/11/2026", RangoFechas.MensajeHastaInvalida)]
    [InlineData("?desde=2026-11-30&hasta=2026-11-01", RangoFechas.MensajeRangoInvertido)]
    [Trait("Requisito", "RD-07")]
    public async Task Consultar_ConFiltroInvalido_Responde400ConMensaje(string filtros, string mensaje)
    {
        // Preparar
        var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync(Rol.Administrador));

        // Actuar
        var respuesta = await cliente.GetAsync(Ruta + filtros);

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(mensaje, await LeerMensajeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-04")]
    public async Task CambiarRolPorLaApi_QuedaEnElHistorialYSeFiltraPorUsuarioEntidadYFecha()
    {
        // Preparar
        var admin = await CrearAsync(Rol.Administrador);
        var objetivo = await CrearAsync(Rol.Estandar);
        var cliente = await _fabrica.ClienteConSesionAsync(admin);
        var cambio = await cliente.PutAsync(
            $"/api/admin/usuarios/{objetivo.Id}/rol", new StringContent("""{"rol":"Administrador"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        var hoy = _fabrica.Services.GetRequiredService<IReloj>().AhoraUtc.ToString(RangoFechas.Formato);

        // Actuar
        var respuesta = await cliente.GetAsync($"{Ruta}?usuarioId={admin.Id}&entidad=Usuario&desde={hoy}&hasta={hoy}");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var registros = await respuesta.Content.ReadFromJsonAsync<List<RegistroAuditoriaRespuesta>>();
        var registro = Assert.Single(registros!);
        Assert.Equal(admin.Id, registro.UsuarioId);
        Assert.Equal(admin.Correo, registro.UsuarioCorreo);
        Assert.Equal(AccionAuditoria.CambiarRol, registro.Accion);
        Assert.Equal(EntidadAuditada.Usuario, registro.Entidad);
        Assert.Equal(objetivo.Id, registro.EntidadId);
        Assert.Equal("""{"Rol":"Estandar"}""", registro.ValorAnterior);
        Assert.Equal("""{"Rol":"Administrador"}""", registro.ValorNuevo);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-06")]
    public void Historial_SoloTieneUnaRutaGet_SinEdicionNiBorrado()
    {
        // Preparar
        _fabrica.CreateClient(); // Arranca la aplicación para que se registren los endpoints.
        var fuente = _fabrica.Services.GetRequiredService<EndpointDataSource>();

        // Actuar
        var deAuditoria = fuente.Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith(Ruta, StringComparison.OrdinalIgnoreCase) == true)
            .ToList();

        // Verificar
        var endpoint = Assert.Single(deAuditoria);
        var metodos = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods;
        Assert.Equal(["GET"], metodos);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("POST")]
    [Trait("Requisito", "RF-AUD-06")]
    public async Task Historial_NoAceptaEditarNiBorrar(string metodo)
    {
        // Preparar
        var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync(Rol.Administrador));

        // Actuar
        var respuesta = await cliente.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), $"{Ruta}/1"));
        var sobreLaColeccion = await cliente.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), Ruta));

        // Verificar: no existe la ruta (404) o existe solo para GET (405).
        Assert.Contains(respuesta.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Contains(sobreLaColeccion.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }
}
