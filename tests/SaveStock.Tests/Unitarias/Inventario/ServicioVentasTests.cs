using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.Productos;
using SaveStock.Inventario.Ventas;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Inventario;

/// <summary>
/// Órdenes de venta (#122) contra una base SQLite en memoria del inventario, sin levantar la web (RD-12).
/// Cada prueba crea su propia base.
/// </summary>
public sealed class ServicioVentasTests : IDisposable
{
    private readonly SqliteConnection _conexion = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly List<InventarioDbContext> _contextos = [];

    private static readonly Usuario Cajero = new() { Id = 10, Nombre = "Cajero", Rol = Rol.Estandar };
    private static readonly Usuario OtroCajero = new() { Id = 11, Nombre = "Otro cajero", Rol = Rol.Estandar };
    private static readonly Usuario Administrador = new() { Id = 1, Nombre = "Admin", Rol = Rol.Administrador };

    public ServicioVentasTests()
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

    private InventarioDbContext CrearContexto() =>
        new(new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(_conexion).Options);

    private ServicioVentas NuevoServicio()
    {
        var contexto = CrearContexto();
        _contextos.Add(contexto);
        return new ServicioVentas(contexto, _reloj);
    }

    private async Task<Producto> CrearProductoAsync(string nombre, decimal precio, int stock)
    {
        using var db = CrearContexto();
        var producto = new Producto { Nombre = nombre, Sku = $"S-{Guid.NewGuid():N}", PrecioDop = precio, Stock = stock };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();
        return producto;
    }

    private async Task<int> StockDeAsync(int idProducto)
    {
        using var db = CrearContexto();
        return (await db.Productos.FindAsync(idProducto))!.Stock;
    }

    private static DatosVenta Venta(params (int ProductoId, int Cantidad)[] lineas) =>
        new("Juan Pérez", lineas.Select(l => new DatosLineaVenta(l.ProductoId, l.Cantidad)).ToList());

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task Registrar_DescuentaElStockYCopiaNombreYPrecio()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        var aceite = await CrearProductoAsync("Aceite", 400m, 5);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 3), (aceite.Id, 2)));

        // Verificar
        Assert.True(resultado.Exito, resultado.Mensaje);
        Assert.Equal(7, await StockDeAsync(arroz.Id));
        Assert.Equal(3, await StockDeAsync(aceite.Id));
        var venta = resultado.Valor!;
        Assert.Equal(Cajero.Id, venta.UsuarioId);
        Assert.Equal("Juan Pérez", venta.Cliente);
        Assert.Equal(_reloj.AhoraUtc, venta.Fecha);
        Assert.Equal(1550m, venta.TotalDop);
        var lineaArroz = Assert.Single(venta.Lineas, l => l.ProductoId == arroz.Id);
        Assert.Equal("Arroz", lineaArroz.NombreProducto);
        Assert.Equal(250m, lineaArroz.PrecioUnitarioDop);
        Assert.Equal(750m, lineaArroz.SubtotalDop);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task Registrar_ConservaElPrecioAunqueDespuesCambieEnElCatalogo()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        var venta = (await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 1)))).Valor!;
        using (var db = CrearContexto())
        {
            var producto = (await db.Productos.FindAsync(arroz.Id))!;
            producto.PrecioDop = 999m;
            await db.SaveChangesAsync();
        }

        // Actuar
        var consultada = await NuevoServicio().ConsultarAsync(Cajero, venta.Id);

        // Verificar
        Assert.Equal(250m, Assert.Single(consultada.Valor!.Lineas).PrecioUnitarioDop);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task Registrar_SinStockSuficiente_Responde409YNoCambiaNada()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 2);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 3)));

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
        Assert.Contains("Arroz", resultado.Mensaje);
        Assert.Contains("2", resultado.Mensaje);
        Assert.Equal(2, await StockDeAsync(arroz.Id));
        Assert.Empty(await NuevoServicio().ListarAsync(Administrador));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task Registrar_SiSoloLaSegundaLineaNoTieneStock_NoDescuentaLaPrimera()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        var aceite = await CrearProductoAsync("Aceite", 400m, 1);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 4), (aceite.Id, 2)));

        // Verificar
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
        Assert.Contains("Aceite", resultado.Mensaje);
        Assert.Equal(10, await StockDeAsync(arroz.Id));
        Assert.Equal(1, await StockDeAsync(aceite.Id));
        Assert.Empty(await NuevoServicio().ListarAsync(Administrador));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task Registrar_DosVentasDeLaUltimaUnidad_SoloLaPrimeraSeRegistra()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 1);

        // Actuar
        var primera = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 1)));
        var segunda = await NuevoServicio().RegistrarAsync(OtroCajero, Venta((arroz.Id, 1)));

        // Verificar
        Assert.True(primera.Exito, primera.Mensaje);
        Assert.Equal(TipoError.Conflicto, segunda.TipoError);
        Assert.Equal(0, await StockDeAsync(arroz.Id));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-21")]
    public async Task Registrar_DosVentasSimultaneasDeLaUltimaUnidad_ExactamenteUnaTieneExito()
    {
        // Preparar: una base en archivo, con una conexión por venta, como dos peticiones reales.
        var ruta = Path.Combine(Path.GetTempPath(), $"ventas-{Guid.NewGuid():N}.db");
        var cadena = $"Data Source={ruta};Pooling=False";
        InventarioDbContext Contexto() => new(new DbContextOptionsBuilder<InventarioDbContext>().UseSqlite(cadena).Options);
        int idProducto;
        using (var db = Contexto())
        {
            db.Database.EnsureCreated();
            var producto = new Producto { Nombre = "Arroz", Sku = "ARR-1", PrecioDop = 250m, Stock = 1 };
            db.Productos.Add(producto);
            await db.SaveChangesAsync();
            idProducto = producto.Id;
        }

        try
        {
            using var db1 = Contexto();
            using var db2 = Contexto();

            // Actuar
            var resultados = await Task.WhenAll(
                Task.Run(() => new ServicioVentas(db1, _reloj).RegistrarAsync(Cajero, Venta((idProducto, 1)))),
                Task.Run(() => new ServicioVentas(db2, _reloj).RegistrarAsync(OtroCajero, Venta((idProducto, 1)))));

            // Verificar
            Assert.Equal(1, resultados.Count(r => r.Exito));
            Assert.Equal(1, resultados.Count(r => r.TipoError == TipoError.Conflicto));
            using var lectura = Contexto();
            Assert.Equal(0, (await lectura.Productos.FindAsync(idProducto))!.Stock);
            Assert.Equal(1, await lectura.OrdenesVenta.CountAsync());
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-20")]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Registrar_ConCantidadNoPositiva_Responde400(int cantidad)
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, cantidad)));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioVentas.MensajeCantidadInvalida, resultado.Mensaje);
        Assert.Equal(10, await StockDeAsync(arroz.Id));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task Registrar_SinLineas_Responde400()
    {
        // Actuar
        var sinCuerpo = await NuevoServicio().RegistrarAsync(Cajero, null);
        var sinLineas = await NuevoServicio().RegistrarAsync(Cajero, new DatosVenta(null, []));

        // Verificar
        Assert.Equal(TipoError.Validacion, sinCuerpo.TipoError);
        Assert.Equal(ServicioVentas.MensajeSinLineas, sinLineas.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task Registrar_ConProductoRepetido_Responde400()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 1), (arroz.Id, 2)));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioVentas.MensajeProductoRepetido, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task Registrar_ConClienteDeMasDe100Caracteres_Responde400()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        var datos = new DatosVenta(new string('a', 101), [new DatosLineaVenta(arroz.Id, 1)]);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, datos);

        // Verificar
        Assert.Equal(ServicioVentas.MensajeClienteLargo, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-20")]
    public async Task Registrar_ConProductoInexistente_Responde404YNoDescuentaLosDemas()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);

        // Actuar
        var resultado = await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 1), (int.MaxValue, 1)));

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(10, await StockDeAsync(arroz.Id));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-22")]
    public async Task Listar_ElEstandarVeSoloLasSuyasYElAdministradorTodas()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        await NuevoServicio().RegistrarAsync(Cajero, Venta((arroz.Id, 1)));
        _reloj.Avanzar(TimeSpan.FromMinutes(1));
        await NuevoServicio().RegistrarAsync(OtroCajero, Venta((arroz.Id, 1)));

        // Actuar
        var delCajero = await NuevoServicio().ListarAsync(Cajero);
        var todas = await NuevoServicio().ListarAsync(Administrador);

        // Verificar
        Assert.Equal(Cajero.Id, Assert.Single(delCajero).UsuarioId);
        Assert.Equal(2, todas.Count);
        Assert.Equal(OtroCajero.Id, todas[0].UsuarioId);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-22")]
    public async Task Consultar_VentaAjenaParaUnEstandar_Responde404()
    {
        // Preparar
        var arroz = await CrearProductoAsync("Arroz", 250m, 10);
        var venta = (await NuevoServicio().RegistrarAsync(OtroCajero, Venta((arroz.Id, 1)))).Valor!;

        // Actuar
        var ajena = await NuevoServicio().ConsultarAsync(Cajero, venta.Id);
        var comoAdministrador = await NuevoServicio().ConsultarAsync(Administrador, venta.Id);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, ajena.TipoError);
        Assert.True(comoAdministrador.Exito);
    }
}
