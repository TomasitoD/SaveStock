using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// /api/reportes/compras, /ventas, /general y /general.csv de punta a punta: sesión, rol y fechas
/// (RF-REP-06 a RF-REP-08, RD-06). La base se comparte dentro de la clase.
/// </summary>
public class ReportesComprasVentasTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public ReportesComprasVentasTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private Task<Usuario> CrearAsync(string prefijo, Rol rol = Rol.Estandar) =>
        _fabrica.CrearUsuarioAsync("Usuario " + prefijo, $"{prefijo}.{Guid.NewGuid():N}@example.com", "clave1234", rol);

    [Theory]
    [Trait("Requisito", "RF-REP-08")]
    [InlineData("/api/reportes/general")]
    [InlineData("/api/reportes/general.csv")]
    public async Task General_Estandar_Responde403(string ruta)
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("estandar"));

        // Actuar
        var respuesta = await cliente.GetAsync(ruta);

        // Verificar
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-06")]
    [InlineData("/api/reportes/compras")]
    [InlineData("/api/reportes/ventas")]
    public async Task ComprasYVentas_Estandar_Responde200ConTotales(string ruta)
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("estandar"));

        // Actuar
        var respuesta = await cliente.GetAsync($"{ruta}?desde=2026-11-01&hasta=2026-11-30");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, json.GetProperty("filas").ValueKind);
        Assert.Equal(JsonValueKind.Object, json.GetProperty("totales").ValueKind);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-07")]
    [InlineData("/api/reportes/compras")]
    [InlineData("/api/reportes/ventas")]
    [InlineData("/api/reportes/general")]
    [InlineData("/api/reportes/general.csv")]
    public async Task Reporte_FechaMalEscrita_Responde400(string ruta)
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));

        // Actuar
        var respuesta = await cliente.GetAsync($"{ruta}?desde=30-11-2026");

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(RangoFechas.MensajeDesdeInvalida, json.GetProperty("mensaje").GetString());
    }

    [Fact]
    [Trait("Requisito", "RF-REP-08")]
    public async Task GeneralCsv_Administrador_DescargaUnCsvParaExcel()
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));

        // Actuar
        var respuesta = await cliente.GetAsync("/api/reportes/general.csv?desde=2026-11-01&hasta=2026-11-30");

        // Verificar: adjunto con nombre, UTF-8 con BOM, encabezados con ";" y la fila TOTAL al final.
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("text/csv", respuesta.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", respuesta.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("reporte-general-2026-11-01-2026-11-30.csv", respuesta.Content.Headers.ContentDisposition.FileName?.Trim('"'));

        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lineas = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("Producto;SKU;Proveedores;", lineas[0]);
        Assert.StartsWith("TOTAL;", lineas[^1]);
    }
}
