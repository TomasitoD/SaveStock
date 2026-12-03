using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Productos;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// /api/productos en la web de prueba (#99): quién puede hacer qué (RD-06) y los caminos felices.
/// La base se comparte dentro de la clase, así que cada prueba usa SKU propios.
/// </summary>
public class ProductosTests : IClassFixture<SaveStockFactory>
{
    private const string MensajeSinPermiso = "No tienes permiso para realizar esta operación.";

    private readonly SaveStockFactory _fabrica;

    public ProductosTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private record ProductoLeido(
        int Id,
        string Nombre,
        string Sku,
        string? Descripcion,
        decimal PrecioDop,
        int Stock,
        int StockMinimo,
        bool StockBajo,
        DateTime FechaCreacion);

    private static string SkuUnico() => $"P-{Guid.NewGuid():N}";

    private static object Cuerpo(string sku, string nombre = "Arroz Selecto 5 lb", int stock = 20, int stockMinimo = 5) => new
    {
        nombre,
        sku,
        descripcion = "Saco de arroz",
        precioDop = 250.50m,
        stock,
        stockMinimo,
    };

    private async Task<HttpClient> ClienteAsync(Rol rol)
    {
        var usuario = await _fabrica.CrearUsuarioAsync("Usuario", $"{rol}.{Guid.NewGuid():N}@negocio.com", "clave1234", rol);
        return await _fabrica.ClienteConSesionAsync(usuario);
    }

    private async Task<ProductoLeido> CrearComoAdministradorAsync(string sku, int stock = 20, int stockMinimo = 5)
    {
        using var admin = await ClienteAsync(Rol.Administrador);
        var respuesta = await admin.PostAsJsonAsync("/api/productos", Cuerpo(sku, stock: stock, stockMinimo: stockMinimo));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ProductoLeido>())!;
    }

    private static HttpRequestMessage Peticion(HttpMethod metodo, string ruta, string? json = null) => new(metodo, ruta)
    {
        Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static async Task<string> LeerMensajeAsync(HttpResponseMessage respuesta)
    {
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        return cuerpo!["mensaje"];
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task SinSesion_CadaEndpointDeProductos_Responde401()
    {
        // Preparar
        using var cliente = _fabrica.CreateClient();
        var json = JsonSerializer.Serialize(Cuerpo(SkuUnico()));
        HttpRequestMessage[] peticiones =
        [
            Peticion(HttpMethod.Get, "/api/productos"),
            Peticion(HttpMethod.Get, "/api/productos/1"),
            Peticion(HttpMethod.Post, "/api/productos", json),
            Peticion(HttpMethod.Put, "/api/productos/1", json),
            Peticion(HttpMethod.Delete, "/api/productos/1"),
        ];

        foreach (var peticion in peticiones)
        {
            // Actuar
            var respuesta = await cliente.SendAsync(peticion);

            // Verificar
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        }
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    [Trait("Requisito", "RF-NEG-12")]
    [Trait("Requisito", "RF-NEG-13")]
    public async Task UnEstandar_RecibeProhibidoAlCrearEditarOEliminar_YElProductoNoCambia()
    {
        // Preparar
        var producto = await CrearComoAdministradorAsync(SkuUnico());
        using var estandar = await ClienteAsync(Rol.Estandar);
        var json = JsonSerializer.Serialize(Cuerpo(SkuUnico(), nombre: "Cambiado"));
        HttpRequestMessage[] peticiones =
        [
            Peticion(HttpMethod.Post, "/api/productos", json),
            Peticion(HttpMethod.Put, $"/api/productos/{producto.Id}", json),
            Peticion(HttpMethod.Delete, $"/api/productos/{producto.Id}"),
        ];

        foreach (var peticion in peticiones)
        {
            // Actuar
            var respuesta = await estandar.SendAsync(peticion);

            // Verificar
            Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
            Assert.Equal(MensajeSinPermiso, await LeerMensajeAsync(respuesta));
        }

        var despues = await estandar.GetFromJsonAsync<ProductoLeido>($"/api/productos/{producto.Id}");
        Assert.Equal(producto.Nombre, despues!.Nombre);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task UnEstandar_PuedeListarBuscarYConsultarProductos()
    {
        // Preparar
        var sku = SkuUnico();
        var producto = await CrearComoAdministradorAsync(sku);
        using var estandar = await ClienteAsync(Rol.Estandar);

        // Actuar
        var listado = await estandar.GetAsync("/api/productos");
        var busqueda = await estandar.GetFromJsonAsync<List<ProductoLeido>>($"/api/productos?buscar={sku.ToUpperInvariant()}");
        var consulta = await estandar.GetAsync($"/api/productos/{producto.Id}");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, listado.StatusCode);
        Assert.Equal([producto.Id], busqueda!.Select(p => p.Id));
        Assert.Equal(HttpStatusCode.OK, consulta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    [Trait("Requisito", "RF-NEG-14")]
    public async Task UnAdministrador_CreaUnProducto_Responde201ConLaFormaAcordada()
    {
        // Preparar
        using var admin = await ClienteAsync(Rol.Administrador);
        var sku = SkuUnico();

        // Actuar
        var respuesta = await admin.PostAsJsonAsync("/api/productos", Cuerpo(sku, stock: 3, stockMinimo: 5));

        // Verificar
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            ["id", "nombre", "sku", "descripcion", "precioDop", "stock", "stockMinimo", "stockBajo", "fechaCreacion"],
            json.RootElement.EnumerateObject().Select(propiedad => propiedad.Name));
        Assert.Equal(sku, json.RootElement.GetProperty("sku").GetString());
        Assert.Equal(250.50m, json.RootElement.GetProperty("precioDop").GetDecimal());
        Assert.True(json.RootElement.GetProperty("stockBajo").GetBoolean());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConDatosInvalidos_Responde400ConMensaje()
    {
        // Preparar
        using var admin = await ClienteAsync(Rol.Administrador);

        // Actuar
        var sinNombre = await admin.PostAsJsonAsync("/api/productos", Cuerpo(SkuUnico(), nombre: "  "));
        var stockNegativo = await admin.PostAsJsonAsync("/api/productos", Cuerpo(SkuUnico(), stock: -1));
        var stockConTexto = await admin.SendAsync(Peticion(HttpMethod.Post, "/api/productos", "{\"nombre\":\"Arroz\",\"sku\":\"X-1\",\"stock\":\"muchos\"}"));

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, sinNombre.StatusCode);
        Assert.Equal("El nombre es obligatorio.", await LeerMensajeAsync(sinNombre));
        Assert.Equal(HttpStatusCode.BadRequest, stockNegativo.StatusCode);
        Assert.Equal(ServicioProductos.MensajeStockNegativo, await LeerMensajeAsync(stockNegativo));
        Assert.Equal(HttpStatusCode.BadRequest, stockConTexto.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConUnSkuRepetidoEnOtrasMayusculas_Responde409()
    {
        // Preparar
        var sku = SkuUnico().ToLowerInvariant();
        await CrearComoAdministradorAsync(sku);
        using var admin = await ClienteAsync(Rol.Administrador);

        // Actuar
        var respuesta = await admin.PostAsJsonAsync("/api/productos", Cuerpo(sku.ToUpperInvariant()));

        // Verificar
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal(ServicioProductos.MensajeSkuRepetido, await LeerMensajeAsync(respuesta));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-12")]
    public async Task UnAdministrador_EditaUnProducto_Responde200ConLosDatosNuevos()
    {
        // Preparar
        var producto = await CrearComoAdministradorAsync(SkuUnico());
        using var admin = await ClienteAsync(Rol.Administrador);

        // Actuar
        var respuesta = await admin.PutAsJsonAsync($"/api/productos/{producto.Id}", Cuerpo(producto.Sku, nombre: "Arroz Premium", stock: 50));

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var editado = await respuesta.Content.ReadFromJsonAsync<ProductoLeido>();
        Assert.Equal("Arroz Premium", editado!.Nombre);
        Assert.Equal(50, editado.Stock);
        Assert.False(editado.StockBajo);
        Assert.Equal(producto.FechaCreacion, editado.FechaCreacion);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-13")]
    public async Task UnAdministrador_EliminaUnProducto_Responde204YLuegoNoExiste()
    {
        // Preparar
        var producto = await CrearComoAdministradorAsync(SkuUnico());
        using var admin = await ClienteAsync(Rol.Administrador);

        // Actuar
        var respuesta = await admin.DeleteAsync($"/api/productos/{producto.Id}");

        // Verificar
        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/productos/{producto.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/productos/{producto.Id}")).StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task Consultar_UnIdQueNoExiste_Responde404()
    {
        // Preparar
        using var estandar = await ClienteAsync(Rol.Estandar);

        // Actuar
        var respuesta = await estandar.GetAsync($"/api/productos/{int.MaxValue}");

        // Verificar
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal(ServicioProductos.MensajeProductoNoExiste, await LeerMensajeAsync(respuesta));
    }
}
