using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.Reportes;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Reportes;

/// <summary>
/// Reporte de compras por proveedor contra una base SQLite en memoria del inventario, sin levantar la
/// web (RD-12). Cada prueba crea su base y fija a mano la fecha de creación de cada orden.
/// </summary>
public sealed class ServicioReportesInventarioTests : IDisposable
{
    private const string Caribe = "Distribuidora Caribe";
    private const string Cibao = "Agro Cibao";

    private static readonly DateTime QuinceDeNoviembre = new(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime QuinceDeOctubre = new(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc);

    // El inventario guarda solo el id de quien creó la orden (no hay clave foránea a la base del Core),
    // así que alcanza con usuarios en memoria.
    private static readonly Usuario Admin = new() { Id = 1, Correo = "admin@example.com", Rol = Rol.Administrador };
    private static readonly Usuario Luis = new() { Id = 4, Correo = "luis@example.com", Rol = Rol.Estandar };
    private static readonly Usuario Marta = new() { Id = 5, Correo = "marta@example.com", Rol = Rol.Estandar };

    private readonly SqliteConnection _conexion = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly List<InventarioDbContext> _contextos = [];

    public ServicioReportesInventarioTests()
    {
        _conexion.Open();
        using var db = CrearContexto();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _conexion.Dispose();
    }

    private InventarioDbContext CrearContexto(Action<string>? registrarSql = null)
    {
        var opciones = new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexion);
        if (registrarSql is not null)
        {
            opciones.LogTo(registrarSql, [RelationalEventId.CommandExecuted]);
        }

        return new InventarioDbContext(opciones.Options);
    }

    private ServicioReportesInventario NuevoServicio(Action<string>? registrarSql = null)
    {
        var contexto = CrearContexto(registrarSql);
        _contextos.Add(contexto);
        return new ServicioReportesInventario(contexto);
    }

    private static RangoFechas Rango(string? desde, string? hasta)
    {
        var rango = RangoFechas.Crear(desde, hasta);
        Assert.True(rango.Exito, rango.Mensaje);
        return rango.Valor!;
    }

    /// <summary>Guarda una orden creada en la fecha indicada. Si se pide, la cancela con la máquina de estados (RD-04).</summary>
    private async Task CrearOrdenAsync(Usuario creador, string proveedor, decimal montoDop, DateTime fechaCreacion, bool cancelada = false)
    {
        var orden = new OrdenDeCompra
        {
            Proveedor = proveedor,
            MontoDop = montoDop,
            CreadaPorUsuarioId = creador.Id,
            FechaCreacion = fechaCreacion,
            FechaActualizacion = fechaCreacion,
        };

        if (cancelada)
        {
            Assert.True(MaquinaEstadosOrdenCompra.Aplicar(orden, EstadoOrdenCompra.Cancelada, Rol.Administrador, _reloj).Exito);
        }

        using var db = CrearContexto();
        db.OrdenesDeCompra.Add(orden);
        await db.SaveChangesAsync();
    }

    /// <summary>Los datos de CR-02: 3 órdenes a Caribe (una de luis), 1 a Cibao y 1 a Cibao cancelada.</summary>
    private async Task CrearDatosDeNoviembreAsync()
    {
        await CrearOrdenAsync(Luis, Caribe, 10_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Caribe, 20_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Admin, Caribe, 30_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Cibao, 5_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Cibao, 99_000m, QuinceDeNoviembre, cancelada: true);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-02")]
    public async Task ComprasPorProveedor_Administrador_AgrupaPorProveedorDeMayorAMenorTotal()
    {
        // Preparar
        await CrearDatosDeNoviembreAsync();

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Admin, Rango("2026-11-01", "2026-11-30"));

        // Verificar (CR-02)
        Assert.Collection(
            reporte,
            caribe => Assert.Equal(new ComprasPorProveedor(Caribe, 3, 60_000m, 20_000m), caribe),
            cibao => Assert.Equal(new ComprasPorProveedor(Cibao, 1, 5_000m, 5_000m), cibao));
    }

    [Fact]
    [Trait("Requisito", "RF-REP-02")]
    public async Task ComprasPorProveedor_OrdenCancelada_NoCuenta()
    {
        // Preparar: Cibao solo tiene una orden y está cancelada.
        await CrearOrdenAsync(Marta, Caribe, 1_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Cibao, 99_000m, QuinceDeNoviembre, cancelada: true);

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Admin, RangoFechas.Todo);

        // Verificar
        Assert.Equal([Caribe], reporte.Select(fila => fila.Proveedor));
    }

    [Fact]
    [Trait("Requisito", "RF-REP-02")]
    public async Task ComprasPorProveedor_MontosConCentavos_DevuelveTotalYPromedioConDosDecimales()
    {
        // Preparar: montos con centavos (en double, 0.10 + 0.20 daría 0.30000000000000004).
        await CrearOrdenAsync(Marta, Caribe, 0.10m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Caribe, 0.20m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Cibao, 1_234.56m, QuinceDeNoviembre);
        await CrearOrdenAsync(Marta, Cibao, 100.01m, QuinceDeNoviembre);

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Admin, RangoFechas.Todo);

        // Verificar
        var cibao = reporte.Single(fila => fila.Proveedor == Cibao);
        Assert.Equal(1_334.57m, cibao.TotalDop);
        Assert.Equal(667.29m, cibao.PromedioDop); // 667.285 redondeado a 2 decimales.
        var caribe = reporte.Single(fila => fila.Proveedor == Caribe);
        Assert.Equal(0.30m, caribe.TotalDop);
        Assert.Equal(0.15m, caribe.PromedioDop);
    }

    // Hallazgo H2: el mismo proveedor escrito con otras mayúsculas salía en dos filas.
    [Fact]
    [Trait("Requisito", "RF-REP-02")]
    public async Task ComprasPorProveedor_MismoProveedorConOtrasMayusculas_SaleEnUnaSolaFilaConElNombreDeLaPrimeraOrden()
    {
        // Preparar: la primera orden escribe "Agro Cibao"; la segunda, "agro cibao".
        await CrearOrdenAsync(Marta, Cibao, 5_000m, QuinceDeNoviembre);
        await CrearOrdenAsync(Luis, "agro cibao", 7_000m, QuinceDeNoviembre);

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Admin, RangoFechas.Todo);

        // Verificar
        var fila = Assert.Single(reporte);
        Assert.Equal(new ComprasPorProveedor(Cibao, 2, 12_000m, 6_000m), fila);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-03")]
    public async Task ComprasPorProveedor_LaBaseAgrupaConGroupBy()
    {
        // Preparar
        await CrearDatosDeNoviembreAsync();
        var sqlEjecutado = new List<string>();

        // Actuar
        await NuevoServicio(sqlEjecutado.Add).ComprasPorProveedorAsync(Admin, RangoFechas.Todo);

        // Verificar: la agregación se pidió a la base, no se hizo con las órdenes en memoria.
        var consulta = Assert.Single(sqlEjecutado);
        Assert.Contains("GROUP BY", consulta);
        Assert.Contains("COUNT(", consulta);
        Assert.Contains("ef_sum(", consulta);
        Assert.Contains("ef_avg(", consulta);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-04")]
    public async Task ComprasPorProveedor_Estandar_DevuelveSoloSusOrdenes()
    {
        // Preparar
        await CrearDatosDeNoviembreAsync();

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Luis, Rango("2026-11-01", "2026-11-30"));

        // Verificar: solo su orden de Caribe; nada de marta ni del admin (CR-03).
        var fila = Assert.Single(reporte);
        Assert.Equal(new ComprasPorProveedor(Caribe, 1, 10_000m, 10_000m), fila);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public async Task ComprasPorProveedor_DosRangosDistintos_CuentanSoloLasOrdenesDeCadaRango()
    {
        // Preparar: 2 órdenes de octubre además de las de noviembre (CR-04).
        await CrearDatosDeNoviembreAsync();
        await CrearOrdenAsync(Luis, Cibao, 7_000m, QuinceDeOctubre);
        await CrearOrdenAsync(Marta, Cibao, 3_000m, QuinceDeOctubre);

        // Actuar
        var octubre = await NuevoServicio().ComprasPorProveedorAsync(Admin, Rango("2026-10-01", "2026-10-31"));
        var noviembre = await NuevoServicio().ComprasPorProveedorAsync(Admin, Rango("2026-11-01", "2026-11-30"));

        // Verificar
        Assert.Equal([new ComprasPorProveedor(Cibao, 2, 10_000m, 5_000m)], octubre);
        Assert.Equal(
            [new ComprasPorProveedor(Caribe, 3, 60_000m, 20_000m), new ComprasPorProveedor(Cibao, 1, 5_000m, 5_000m)],
            noviembre);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-05")]
    [InlineData("2026-11-30", 1)]
    [InlineData("2026-11-29", 0)]
    public async Task ComprasPorProveedor_CreadaElUltimoDiaALas2330_SeCuentaSoloSiHastaIncluyeEseDia(string hasta, int esperadas)
    {
        // Preparar
        await CrearOrdenAsync(Luis, Caribe, 10_000m, new DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc));

        // Actuar
        var reporte = await NuevoServicio().ComprasPorProveedorAsync(Admin, Rango("2026-11-01", hasta));

        // Verificar
        Assert.Equal(esperadas, reporte.Count);
    }
}
