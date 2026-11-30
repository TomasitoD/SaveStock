using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Los endpoints /api/reportes de punta a punta: sesión, filtro de fechas y "un Estándar solo ve lo
/// suyo" (RF-REP-01 a RF-REP-05, RD-06, RD-07). La base se comparte dentro de la clase, así que cada
/// prueba crea sus propios usuarios.
/// </summary>
public class ReportesTests : IClassFixture<SaveStockFactory>
{
    private const string RutaSolicitudes = "/api/reportes/solicitudes-permiso";
    private const string RutaCompras = "/api/reportes/compras-por-proveedor";

    private readonly SaveStockFactory _fabrica;

    public ReportesTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private Task<Usuario> CrearAsync(string prefijo, Rol rol = Rol.Estandar) =>
        _fabrica.CrearUsuarioAsync("Usuario " + prefijo, $"{prefijo}.{Guid.NewGuid():N}@example.com", "clave1234", rol);

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> LeerJsonAsync(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<JsonElement>())!;

    private static async Task CrearSolicitudAsync(HttpClient cliente)
    {
        var respuesta = await cliente.PostAsync("/api/permisos/solicitudes", Json("{\"permiso\":\"VerListadoUsuarios\"}"));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
    }

    private static async Task CrearOrdenAsync(HttpClient cliente, string proveedor, decimal montoDop)
    {
        var respuesta = await cliente.PostAsJsonAsync("/api/ordenes", new { proveedor, montoDop });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-04")]
    [InlineData(RutaSolicitudes)]
    [InlineData(RutaCompras)]
    public async Task Reporte_SinSesion_Responde401(string ruta)
    {
        // Preparar
        var cliente = _fabrica.CreateClient();

        // Actuar
        var respuesta = await cliente.GetAsync($"{ruta}?desde=2026-11-01&hasta=2026-11-30");

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-05")]
    [InlineData(RutaSolicitudes, "desde=30-11-2026", RangoFechas.MensajeDesdeInvalida)]
    [InlineData(RutaCompras, "desde=30-11-2026", RangoFechas.MensajeDesdeInvalida)]
    [InlineData(RutaSolicitudes, "desde=2026-11-01&hasta=30-11-2026", RangoFechas.MensajeHastaInvalida)]
    [InlineData(RutaSolicitudes, "desde=2026-12-01&hasta=2026-11-01", RangoFechas.MensajeRangoInvertido)]
    [InlineData(RutaCompras, "desde=2026-12-01&hasta=2026-11-01", RangoFechas.MensajeRangoInvertido)]
    public async Task Reporte_FechaMalEscritaORangoInvertido_Responde400DiciendoQueFechaEstaMal(string ruta, string filtro, string mensaje)
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));

        // Actuar
        var respuesta = await cliente.GetAsync($"{ruta}?{filtro}");

        // Verificar: solo el mensaje en español, sin traza (RD-07, RD-08).
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(mensaje, (await LeerJsonAsync(respuesta)).GetProperty("mensaje").GetString());
    }

    // Hallazgo H1: una fecha extrema en el filtro respondía 500 en vez de una respuesta controlada (RD-07, RD-08).
    [Theory]
    [Trait("Requisito", "RF-REP-05")]
    [InlineData(RutaSolicitudes)]
    [InlineData(RutaCompras)]
    public async Task Reporte_HastaElUltimoDiaPosible_Responde200(string ruta)
    {
        // Preparar
        using var cliente = await _fabrica.ClienteConSesionAsync(await CrearAsync("admin", Rol.Administrador));

        // Actuar
        var respuesta = await cliente.GetAsync($"{ruta}?desde=0001-01-01&hasta=9999-12-31");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-04")]
    public async Task SolicitudesPorEstado_Estandar_CuentaSoloLasSuyas()
    {
        // Preparar: luis y marta crean una solicitud cada uno.
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        using var marta = await _fabrica.ClienteConSesionAsync(await CrearAsync("marta"));
        await CrearSolicitudAsync(luis);
        await CrearSolicitudAsync(marta);

        // Actuar
        var respuesta = await luis.GetAsync(RutaSolicitudes);

        // Verificar: una fila { estado, cantidad } y el total, sin la de marta.
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var reporte = await LeerJsonAsync(respuesta);
        var fila = Assert.Single(reporte.GetProperty("porEstado").EnumerateArray());
        Assert.Equal("Pendiente", fila.GetProperty("estado").GetString());
        Assert.Equal(1, fila.GetProperty("cantidad").GetInt32());
        Assert.Equal(1, reporte.GetProperty("total").GetInt32());
    }

    [Fact]
    [Trait("Requisito", "RF-REP-04")]
    public async Task ComprasPorProveedor_Estandar_DevuelveSoloSusOrdenes()
    {
        // Preparar: luis crea una orden a Caribe; marta, otra a Caribe y una a Cibao.
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        using var marta = await _fabrica.ClienteConSesionAsync(await CrearAsync("marta"));
        await CrearOrdenAsync(luis, "Distribuidora Caribe", 10_000m);
        await CrearOrdenAsync(marta, "Distribuidora Caribe", 20_000m);
        await CrearOrdenAsync(marta, "Agro Cibao", 5_000m);

        // Actuar
        var respuesta = await luis.GetAsync(RutaCompras);

        // Verificar: un solo proveedor con su orden, con los nombres de campo del contrato (CR-02).
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var fila = Assert.Single((await LeerJsonAsync(respuesta)).EnumerateArray());
        Assert.Equal("Distribuidora Caribe", fila.GetProperty("proveedor").GetString());
        Assert.Equal(1, fila.GetProperty("cantidadOrdenes").GetInt32());
        Assert.Equal(10_000m, fila.GetProperty("totalDop").GetDecimal());
        Assert.Equal(10_000m, fila.GetProperty("promedioDop").GetDecimal());
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public async Task ComprasPorProveedor_RangoQueNoIncluyeLaFechaDeCreacion_NoDevuelveNada()
    {
        // Preparar: la orden se crea hoy (reloj real); el rango es de un año que ya pasó.
        using var luis = await _fabrica.ClienteConSesionAsync(await CrearAsync("luis"));
        await CrearOrdenAsync(luis, "Distribuidora Caribe", 10_000m);

        // Actuar
        var respuesta = await luis.GetAsync($"{RutaCompras}?desde=2000-01-01&hasta=2000-12-31");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty((await LeerJsonAsync(respuesta)).EnumerateArray());
    }
}
