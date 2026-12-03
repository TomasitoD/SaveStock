using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Las rutas de /api/proveedores y la orden por productos a través de la web de prueba (#121).
/// La base se comparte dentro de la clase, así que cada prueba usa nombres y correos únicos.
/// </summary>
public class ProveedoresTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public ProveedoresTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private async Task<HttpClient> ClienteAsync(string prefijo, Rol rol = Rol.Estandar)
    {
        var usuario = await _fabrica.CrearUsuarioAsync("Usuario " + prefijo, $"{prefijo}.{Guid.NewGuid():N}@negocio.com", "Clave-Segura-123", rol);
        return await _fabrica.ClienteConSesionAsync(usuario);
    }

    private static async Task<JsonElement> LeerJsonAsync(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<JsonElement>())!;

    /// <summary>Crea un producto y un proveedor que lo ofrece a 40 pesos. Devuelve sus ids.</summary>
    private static async Task<(int Proveedor, int Producto)> PrepararAsync(HttpClient admin)
    {
        var unico = Guid.NewGuid().ToString("N")[..8];
        var producto = await LeerJsonAsync(await admin.PostAsJsonAsync("/api/productos", new { nombre = "Harina " + unico, sku = "HAR-" + unico, stock = 5 }));
        var proveedor = await LeerJsonAsync(await admin.PostAsJsonAsync("/api/proveedores", new { nombre = "Molinos " + unico, contacto = "809-555-0199" }));
        var idProducto = producto.GetProperty("id").GetInt32();
        var idProveedor = proveedor.GetProperty("id").GetInt32();
        var oferta = await admin.PutAsJsonAsync($"/api/proveedores/{idProveedor}/productos/{idProducto}", new { costoDop = 40m });
        Assert.Equal(HttpStatusCode.OK, oferta.StatusCode);
        return (idProveedor, idProducto);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-15")]
    public async Task Estandar_NoPuedeVerNiCrearProveedores()
    {
        // Preparar
        var estandar = await ClienteAsync("estandar");

        // Actuar
        var listar = await estandar.GetAsync("/api/proveedores");
        var crear = await estandar.PostAsJsonAsync("/api/proveedores", new { nombre = "Proveedor pirata" });

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, listar.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, crear.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-17")]
    public async Task Opciones_LasVeElEstandarSinCostos()
    {
        // Preparar
        var admin = await ClienteAsync("admin", Rol.Administrador);
        var (idProveedor, idProducto) = await PrepararAsync(admin);
        var estandar = await ClienteAsync("estandar");

        // Actuar
        var respuesta = await estandar.GetAsync("/api/proveedores/opciones");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
        var proveedor = (await LeerJsonAsync(respuesta)).EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == idProveedor);
        Assert.Equal(idProducto, proveedor.GetProperty("productos")[0].GetProperty("productoId").GetInt32());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-18")]
    public async Task CrearYRecibirOrdenPorProductos_SumaLoRecibidoAlStock()
    {
        // Preparar
        var admin = await ClienteAsync("admin", Rol.Administrador);
        var (idProveedor, idProducto) = await PrepararAsync(admin);

        // Actuar: se piden 10, llegan 7.
        var creada = await admin.PostAsJsonAsync("/api/ordenes", new { proveedorId = idProveedor, lineas = new[] { new { productoId = idProducto, cantidad = 10 } } });
        var orden = await LeerJsonAsync(creada);
        var id = orden.GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/ordenes/{id}/enviar", null);
        var recibida = await admin.PostAsJsonAsync($"/api/ordenes/{id}/recibir", new { lineas = new[] { new { productoId = idProducto, cantidadRecibida = 7 } } });

        // Verificar
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        Assert.Equal(400m, orden.GetProperty("montoDop").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, recibida.StatusCode);
        var json = await LeerJsonAsync(recibida);
        Assert.Equal("Recibida", json.GetProperty("estado").GetString());
        Assert.Equal(280m, json.GetProperty("montoRecibidoDop").GetDecimal());
        Assert.Equal(7, json.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetInt32());
        var producto = await LeerJsonAsync(await admin.GetAsync($"/api/productos/{idProducto}"));
        Assert.Equal(12, producto.GetProperty("stock").GetInt32());
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-15")]
    public async Task EliminarProveedorConOrdenes_Responde409()
    {
        // Preparar
        var admin = await ClienteAsync("admin", Rol.Administrador);
        var (idProveedor, idProducto) = await PrepararAsync(admin);
        await admin.PostAsJsonAsync("/api/ordenes", new { proveedorId = idProveedor, lineas = new[] { new { productoId = idProducto, cantidad = 1 } } });

        // Actuar
        var respuesta = await admin.DeleteAsync($"/api/proveedores/{idProveedor}");

        // Verificar
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
    }
}
