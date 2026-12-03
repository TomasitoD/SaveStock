using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.OrdenesDeCompra;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Las rutas de /api/ordenes a través de la web de prueba (RF-NEG-02 a RF-NEG-06). La base se comparte
/// dentro de la clase, así que cada prueba crea sus propios usuarios con correos únicos.
/// </summary>
public class OrdenesDeCompraTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public OrdenesDeCompraTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private Task<Usuario> CrearAsync(string prefijo, Rol rol = Rol.Estandar) =>
        _fabrica.CrearUsuarioAsync("Usuario " + prefijo, $"{prefijo}.{Guid.NewGuid():N}@negocio.com", "Clave-Segura-123", rol);

    private static async Task<JsonElement> LeerJsonAsync(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<JsonElement>())!;

    private static async Task<string?> EstadoDeAsync(HttpResponseMessage respuesta) =>
        (await LeerJsonAsync(respuesta)).GetProperty("estado").GetString();

    private static async Task<int> CrearOrdenAsync(HttpClient cliente, string proveedor = "Distribuidora Central")
    {
        var respuesta = await cliente.PostAsJsonAsync("/api/ordenes", new { proveedor, montoDop = 5000m });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await LeerJsonAsync(respuesta)).GetProperty("id").GetInt32();
    }

    private static async Task<int> CrearOrdenEnviadaAsync(HttpClient cliente)
    {
        var id = await CrearOrdenAsync(cliente);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"/api/ordenes/{id}/enviar", null)).StatusCode);
        return id;
    }

    /// <summary>El Estándar pide RecibirOrdenesDeCompra y el Administrador se lo aprueba.</summary>
    private static async Task DarPermisoDeRecibirAsync(HttpClient estandar, HttpClient admin)
    {
        var solicitud = await estandar.PostAsJsonAsync("/api/permisos/solicitudes", new { permiso = "RecibirOrdenesDeCompra" });
        var id = (await LeerJsonAsync(solicitud)).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/permisos/solicitudes/{id}/aprobar", null)).StatusCode);
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-06")]
    [InlineData("POST", "/api/ordenes")]
    [InlineData("GET", "/api/ordenes")]
    [InlineData("GET", "/api/ordenes/1")]
    [InlineData("GET", "/api/ordenes/1/total-usd")]
    [InlineData("POST", "/api/ordenes/1/enviar")]
    [InlineData("POST", "/api/ordenes/1/recibir")]
    [InlineData("POST", "/api/ordenes/1/cancelar")]
    public async Task RutaDeOrdenes_SinSesion_Responde401(string metodo, string ruta)
    {
        // Preparar
        using var cliente = _fabrica.CreateClient();
        using var peticion = new HttpRequestMessage(new HttpMethod(metodo), ruta);

        // Actuar
        var respuesta = await cliente.SendAsync(peticion);

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task CrearOrden_Responde201EnBorradorConSuCreador()
    {
        // Preparar
        var ana = await CrearAsync("ana");
        using var cliente = await _fabrica.ClienteConSesionAsync(ana);

        // Actuar
        var respuesta = await cliente.PostAsJsonAsync("/api/ordenes", new { proveedor = "Distribuidora Central", montoDop = 5000m });

        // Verificar
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var orden = await LeerJsonAsync(respuesta);
        Assert.Equal("Borrador", orden.GetProperty("estado").GetString());
        Assert.Equal(ana.Id, orden.GetProperty("creadaPorUsuarioId").GetInt32());
        Assert.Equal(5000m, orden.GetProperty("montoDop").GetDecimal());
    }

    [Fact]
    [Trait("Requisito", "RD-07")]
    public async Task CrearOrden_SinProveedor_Responde400()
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));

        // Actuar
        var respuesta = await cliente.PostAsJsonAsync("/api/ordenes", new { proveedor = "   " });

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ListarOrdenes_DeUnEstandar_SoloTraeLasSuyas()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        var deAna = await CrearOrdenAsync(ana);
        await CrearOrdenAsync(luis);

        // Actuar
        var respuesta = await ana.GetAsync("/api/ordenes");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var orden = Assert.Single((await LeerJsonAsync(respuesta)).EnumerateArray());
        Assert.Equal(deAna, orden.GetProperty("id").GetInt32());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ConsultarOrden_Propia_Responde200()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenAsync(ana, "Agro Cibao");

        // Actuar
        var respuesta = await ana.GetAsync($"/api/ordenes/{id}");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Agro Cibao", (await LeerJsonAsync(respuesta)).GetProperty("proveedor").GetString());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ConsultarOrden_DeOtroEstandar_Responde404()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        var deLuis = await CrearOrdenAsync(luis);

        // Actuar
        var respuesta = await ana.GetAsync($"/api/ordenes/{deLuis}");

        // Verificar
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal(ServicioOrdenesCompra.MensajeOrdenNoExiste, (await LeerJsonAsync(respuesta)).GetProperty("mensaje").GetString());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-04")]
    public async Task EnviarOrden_EnBorrador_Responde200Enviada()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/enviar", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Enviada", await EstadoDeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-04")]
    public async Task EnviarOrden_YaEnviada_Responde400YNoCambia()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenEnviadaAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/enviar", null);

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("Enviada", await EstadoDeAsync(await ana.GetAsync($"/api/ordenes/{id}")));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-05")]
    public async Task CancelarOrden_EnBorrador_Responde200Cancelada()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/cancelar", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Cancelada", await EstadoDeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task CancelarOrden_EnviadaPorUnEstandar_Responde403()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenEnviadaAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/cancelar", null);

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-05")]
    public async Task EnviarOrden_Cancelada_Responde400PorqueEsTerminal()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenAsync(ana);
        await ana.PostAsync($"/api/ordenes/{id}/cancelar", null);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/enviar", null);

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_PropiaSinElPermiso_Responde403()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        var id = await CrearOrdenEnviadaAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/recibir", null);

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal(ServicioOrdenesCompra.MensajeNecesitaPermiso, (await LeerJsonAsync(respuesta)).GetProperty("mensaje").GetString());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_PropiaConElPermiso_Responde200Recibida()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        using var admin = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));
        await DarPermisoDeRecibirAsync(ana, admin);
        var id = await CrearOrdenEnviadaAsync(ana);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{id}/recibir", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Recibida", await EstadoDeAsync(respuesta));
    }

    // #61
    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_DeOtroEstandarConElPermiso_Responde404YNoCambia()
    {
        // Preparar
        using var ana = await _fabrica.ClienteConSesionAsync(await CrearAsync("ana"));
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        using var admin = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));
        await DarPermisoDeRecibirAsync(ana, admin);
        var deLuis = await CrearOrdenEnviadaAsync(luis);

        // Actuar
        var respuesta = await ana.PostAsync($"/api/ordenes/{deLuis}/recibir", null);

        // Verificar
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("Enviada", await EstadoDeAsync(await luis.GetAsync($"/api/ordenes/{deLuis}")));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-06")]
    public async Task RecibirOrden_PorElAdministrador_Responde200SinPedirElPermiso()
    {
        // Preparar
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        using var admin = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));
        var deLuis = await CrearOrdenEnviadaAsync(luis);

        // Actuar
        var respuesta = await admin.PostAsync($"/api/ordenes/{deLuis}/recibir", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Recibida", await EstadoDeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-02")]
    public async Task ConsultarOrden_QueNoExiste_Responde404()
    {
        // Preparar
        using var admin = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));

        // Actuar
        var respuesta = await admin.GetAsync("/api/ordenes/999999");

        // Verificar
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
