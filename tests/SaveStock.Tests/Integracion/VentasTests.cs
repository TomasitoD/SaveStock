using System.Net;
using System.Net.Http.Json;
using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// /api/ventas en la web de prueba (#122): exige sesión (RD-06), el camino feliz y el 409 por stock.
/// La base se comparte dentro de la clase, así que cada prueba crea sus propios productos.
/// </summary>
public class VentasTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public VentasTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private record ProductoLeido(int Id, int Stock);

    private record LineaLeida(int ProductoId, string NombreProducto, decimal PrecioUnitarioDop, int Cantidad, decimal SubtotalDop);

    private record VentaLeida(int Id, int UsuarioId, string? Cliente, decimal TotalDop, List<LineaLeida> Lineas);

    private async Task<HttpClient> ClienteAsync(Rol rol)
    {
        var usuario = await _fabrica.CrearUsuarioAsync("Usuario", $"{rol}.{Guid.NewGuid():N}@negocio.com", "clave1234", rol);
        return await _fabrica.ClienteConSesionAsync(usuario);
    }

    private async Task<ProductoLeido> CrearProductoAsync(int stock)
    {
        using var admin = await ClienteAsync(Rol.Administrador);
        var respuesta = await admin.PostAsJsonAsync("/api/productos", new
        {
            nombre = "Arroz Selecto",
            sku = $"V-{Guid.NewGuid():N}",
            precioDop = 250m,
            stock,
        });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ProductoLeido>())!;
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-22")]
    [InlineData("GET", "/api/ventas")]
    [InlineData("GET", "/api/ventas/1")]
    [InlineData("POST", "/api/ventas")]
    public async Task SinSesion_CadaEndpointDeVentas_Responde401(string metodo, string ruta)
    {
        // Preparar
        using var cliente = _fabrica.CreateClient();
        var peticion = new HttpRequestMessage(new HttpMethod(metodo), ruta)
        {
            Content = metodo == "POST" ? JsonContent.Create(new { lineas = new[] { new { productoId = 1, cantidad = 1 } } }) : null,
        };

        // Actuar
        var respuesta = await cliente.SendAsync(peticion);

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task UnEstandar_RegistraUnaVenta_Responde201YDescuentaElStock()
    {
        // Preparar
        var producto = await CrearProductoAsync(stock: 5);
        using var cajero = await ClienteAsync(Rol.Estandar);

        // Actuar
        var respuesta = await cajero.PostAsJsonAsync("/api/ventas", new
        {
            cliente = "Juan",
            lineas = new[] { new { productoId = producto.Id, cantidad = 2 } },
        });

        // Verificar
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var venta = (await respuesta.Content.ReadFromJsonAsync<VentaLeida>())!;
        Assert.Equal(500m, venta.TotalDop);
        Assert.Equal(2, Assert.Single(venta.Lineas).Cantidad);
        var leido = await cajero.GetFromJsonAsync<ProductoLeido>($"/api/productos/{producto.Id}");
        Assert.Equal(3, leido!.Stock);
        var consultada = await cajero.GetAsync($"/api/ventas/{venta.Id}");
        Assert.Equal(HttpStatusCode.OK, consultada.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task VentaSinStockSuficiente_Responde409ConElStockDisponible()
    {
        // Preparar
        var producto = await CrearProductoAsync(stock: 1);
        using var cajero = await ClienteAsync(Rol.Estandar);

        // Actuar
        var respuesta = await cajero.PostAsJsonAsync("/api/ventas", new
        {
            lineas = new[] { new { productoId = producto.Id, cantidad = 2 } },
        });

        // Verificar
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Contains("quedan 1", cuerpo!["mensaje"]);
        var leido = await cajero.GetFromJsonAsync<ProductoLeido>($"/api/productos/{producto.Id}");
        Assert.Equal(1, leido!.Stock);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task UnPrecioEnviadoEnLaPeticion_SeIgnoraYSeUsaElDelCatalogo()
    {
        // Preparar
        var producto = await CrearProductoAsync(stock: 5);
        using var admin = await ClienteAsync(Rol.Administrador);

        // Actuar: ni siquiera un Administrador fija el precio al vender.
        var respuesta = await admin.PostAsJsonAsync("/api/ventas", new
        {
            precioDop = 1m,
            totalDop = 1m,
            lineas = new[] { new { productoId = producto.Id, cantidad = 1, precioUnitarioDop = 1m, precioDop = 1m } },
        });

        // Verificar
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var venta = (await respuesta.Content.ReadFromJsonAsync<VentaLeida>())!;
        Assert.Equal(250m, Assert.Single(venta.Lineas).PrecioUnitarioDop);
        Assert.Equal(250m, venta.TotalDop);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task VentaConCuerpoInvalido_Responde400()
    {
        // Preparar
        using var cajero = await ClienteAsync(Rol.Estandar);

        // Actuar
        var respuesta = await cajero.PostAsJsonAsync("/api/ventas", new { lineas = Array.Empty<object>() });

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }
}
