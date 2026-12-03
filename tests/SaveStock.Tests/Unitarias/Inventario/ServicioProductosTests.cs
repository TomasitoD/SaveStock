using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.Productos;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Inventario;

/// <summary>
/// Catálogo de productos contra una base SQLite en memoria del inventario, sin levantar la web (RD-12).
/// Cada prueba crea su propia base.
/// </summary>
public sealed class ServicioProductosTests : IDisposable
{
    private readonly SqliteConnection _conexion = new("Data Source=:memory:");
    private readonly RelojFalso _reloj = new();
    private readonly List<InventarioDbContext> _contextos = [];

    public ServicioProductosTests()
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

    private ServicioProductos NuevoServicio()
    {
        var contexto = CrearContexto();
        _contextos.Add(contexto);
        return new ServicioProductos(contexto, _reloj);
    }

    private static DatosProducto Datos(
        string? nombre = "Arroz Selecto 5 lb",
        string? sku = "ARR-001",
        string? descripcion = "Saco de arroz",
        decimal? precioDop = 250m,
        int? stock = 20,
        int? stockMinimo = 5) =>
        new(nombre, sku, descripcion, precioDop, stock, stockMinimo);

    /// <summary>Crea un producto con el servicio y devuelve su respuesta (falla la prueba si no se pudo).</summary>
    private async Task<ProductoRespuesta> CrearProductoAsync(DatosProducto datos)
    {
        var creado = await NuevoServicio().CrearAsync(datos);
        Assert.True(creado.Exito, creado.Mensaje);
        return creado.Valor!;
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConDatosValidos_GuardaElProductoConLaFechaDelReloj()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(nombre: "  Arroz Selecto 5 lb  ", sku: " ARR-001 "));

        // Verificar
        Assert.True(resultado.Exito);
        var producto = resultado.Valor!;
        Assert.True(producto.Id > 0);
        Assert.Equal("Arroz Selecto 5 lb", producto.Nombre);
        Assert.Equal("ARR-001", producto.Sku);
        Assert.Equal("Saco de arroz", producto.Descripcion);
        Assert.Equal(250m, producto.PrecioDop);
        Assert.Equal(20, producto.Stock);
        Assert.Equal(5, producto.StockMinimo);
        Assert.Equal(_reloj.AhoraUtc, producto.FechaCreacion);
        Assert.Equal(DateTimeKind.Utc, producto.FechaCreacion.Kind);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_SinDescripcionNiNumeros_DejaLaDescripcionNulaYLosNumerosEnCero()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(new DatosProducto("Azúcar", "AZU-01", "   ", null, null, null));

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Null(resultado.Valor!.Descripcion);
        Assert.Equal(0m, resultado.Valor.PrecioDop);
        Assert.Equal(0, resultado.Valor.Stock);
        Assert.Equal(0, resultado.Valor.StockMinimo);
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-11")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Crear_SinNombre_RechazaConValidacion(string? nombre)
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(nombre: nombre));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal("El nombre es obligatorio.", resultado.Mensaje);
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-11")]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Crear_SinSku_RechazaConValidacion(string? sku)
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(sku: sku));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal("El SKU es obligatorio.", resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_SinCuerpo_RechazaConValidacion()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(null);

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConTextosMasLargosQueElMaximo_RechazaConValidacion()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var nombreLargo = await servicio.CrearAsync(Datos(nombre: new string('a', Producto.LargoMaximoNombre + 1)));
        var skuLargo = await servicio.CrearAsync(Datos(sku: new string('A', Producto.LargoMaximoSku + 1)));
        var descripcionLarga = await servicio.CrearAsync(Datos(descripcion: new string('d', Producto.LargoMaximoDescripcion + 1)));

        // Verificar
        Assert.Equal(TipoError.Validacion, nombreLargo.TipoError);
        Assert.Equal(TipoError.Validacion, skuLargo.TipoError);
        Assert.Equal(TipoError.Validacion, descripcionLarga.TipoError);
        Assert.Equal(ServicioProductos.MensajeDescripcionLarga, descripcionLarga.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConTextosDelLargoMaximo_LosAcepta()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(
            nombre: new string('a', Producto.LargoMaximoNombre),
            sku: new string('A', Producto.LargoMaximoSku),
            descripcion: new string('d', Producto.LargoMaximoDescripcion)));

        // Verificar
        Assert.True(resultado.Exito, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConPrecioNegativo_RechazaConValidacion()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(precioDop: -0.01m));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioProductos.MensajePrecioNegativo, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConStockNegativo_RechazaConValidacion()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(stock: -1));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioProductos.MensajeStockNegativo, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConStockMinimoNegativo_RechazaConValidacion()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(stockMinimo: -1));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioProductos.MensajeStockMinimoNegativo, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConLosLimitesDeLosTipos_NoFalla()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.CrearAsync(Datos(precioDop: 0m, stock: int.MaxValue, stockMinimo: int.MaxValue));

        // Verificar
        Assert.True(resultado.Exito, resultado.Mensaje);
        Assert.Equal(int.MaxValue, resultado.Valor!.Stock);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-11")]
    public async Task Crear_ConUnSkuQueYaExisteEscritoDistinto_RechazaConConflicto()
    {
        // Preparar
        await CrearProductoAsync(Datos(sku: "ARR-001"));

        // Actuar
        var resultado = await NuevoServicio().CrearAsync(Datos(nombre: "Otro arroz", sku: " arr-001 "));

        // Verificar
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
        Assert.Equal(ServicioProductos.MensajeSkuRepetido, resultado.Mensaje);
        Assert.Single(await NuevoServicio().ListarAsync(null));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task Listar_SinBusqueda_DevuelveTodosOrdenadosPorNombreSinDistinguirMayusculas()
    {
        // Preparar
        await CrearProductoAsync(Datos(nombre: "Habichuelas rojas", sku: "HAB-01"));
        await CrearProductoAsync(Datos(nombre: "aceite de soya", sku: "ACE-01"));
        await CrearProductoAsync(Datos(nombre: "Café molido", sku: "CAF-01"));

        // Actuar
        var productos = await NuevoServicio().ListarAsync("  ");

        // Verificar
        Assert.Equal(["aceite de soya", "Café molido", "Habichuelas rojas"], productos.Select(p => p.Nombre));
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task Listar_ConBusqueda_EncuentraPorNombreOSkuSinDistinguirMayusculas()
    {
        // Preparar
        await CrearProductoAsync(Datos(nombre: "Arroz Selecto", sku: "GRANO-01"));
        await CrearProductoAsync(Datos(nombre: "Harina", sku: "ARZ-HAR"));
        await CrearProductoAsync(Datos(nombre: "Leche", sku: "LAC-01"));

        // Actuar
        var porNombre = await NuevoServicio().ListarAsync("ARROZ");
        var porSku = await NuevoServicio().ListarAsync("arz");
        var porAmbos = await NuevoServicio().ListarAsync(" ar ");
        var sinCoincidencias = await NuevoServicio().ListarAsync("pan");

        // Verificar
        Assert.Equal(["Arroz Selecto"], porNombre.Select(p => p.Nombre));
        Assert.Equal(["Harina"], porSku.Select(p => p.Nombre));
        Assert.Equal(["Arroz Selecto", "Harina"], porAmbos.Select(p => p.Nombre));
        Assert.Empty(sinCoincidencias);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-10")]
    public async Task Consultar_UnIdQueNoExiste_RechazaConNoEncontrado()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.ConsultarAsync(999);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
        Assert.Equal(ServicioProductos.MensajeProductoNoExiste, resultado.Mensaje);
    }

    [Theory]
    [Trait("Requisito", "RF-NEG-14")]
    [InlineData(4, 5, true)]
    [InlineData(5, 5, true)]
    [InlineData(6, 5, false)]
    [InlineData(0, 0, true)]
    public async Task StockBajo_EsVerdaderoCuandoElStockNoSuperaElMinimo(int stock, int stockMinimo, bool esperado)
    {
        // Preparar
        var creado = await CrearProductoAsync(Datos(stock: stock, stockMinimo: stockMinimo));

        // Actuar
        var consultado = await NuevoServicio().ConsultarAsync(creado.Id);

        // Verificar
        Assert.Equal(esperado, creado.StockBajo);
        Assert.Equal(esperado, consultado.Valor!.StockBajo);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-12")]
    public async Task Editar_ConDatosValidos_ReemplazaLosDatosYConservaLaFechaDeCreacion()
    {
        // Preparar
        var creado = await CrearProductoAsync(Datos());
        _reloj.Avanzar(TimeSpan.FromDays(3));

        // Actuar
        var resultado = await NuevoServicio().EditarAsync(creado.Id, Datos(nombre: "Arroz Premium", sku: "arr-001", descripcion: null, precioDop: 300m, stock: 2, stockMinimo: 5));

        // Verificar
        Assert.True(resultado.Exito, resultado.Mensaje);
        var guardado = (await NuevoServicio().ConsultarAsync(creado.Id)).Valor!;
        Assert.Equal("Arroz Premium", guardado.Nombre);
        Assert.Equal("arr-001", guardado.Sku);
        Assert.Null(guardado.Descripcion);
        Assert.Equal(300m, guardado.PrecioDop);
        Assert.True(guardado.StockBajo);
        Assert.Equal(creado.FechaCreacion, guardado.FechaCreacion);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-12")]
    public async Task Editar_ConElSkuDeOtroProducto_RechazaConConflicto()
    {
        // Preparar
        await CrearProductoAsync(Datos(nombre: "Arroz", sku: "ARR-001"));
        var leche = await CrearProductoAsync(Datos(nombre: "Leche", sku: "LAC-001"));

        // Actuar
        var resultado = await NuevoServicio().EditarAsync(leche.Id, Datos(nombre: "Leche", sku: "Arr-001"));

        // Verificar
        Assert.Equal(TipoError.Conflicto, resultado.TipoError);
        Assert.Equal("LAC-001", (await NuevoServicio().ConsultarAsync(leche.Id)).Valor!.Sku);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-12")]
    public async Task Editar_ConDatosInvalidos_RechazaYNoCambiaElProducto()
    {
        // Preparar
        var creado = await CrearProductoAsync(Datos());

        // Actuar
        var resultado = await NuevoServicio().EditarAsync(creado.Id, Datos(stock: -5));

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(20, (await NuevoServicio().ConsultarAsync(creado.Id)).Valor!.Stock);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-12")]
    public async Task Editar_UnIdQueNoExiste_RechazaConNoEncontrado()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.EditarAsync(999, Datos());

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-13")]
    public async Task Eliminar_UnProductoQueExiste_LoBorraYSuSkuQuedaLibre()
    {
        // Preparar
        var creado = await CrearProductoAsync(Datos(sku: "ARR-001"));

        // Actuar
        var resultado = await NuevoServicio().EliminarAsync(creado.Id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(TipoError.NoEncontrado, (await NuevoServicio().ConsultarAsync(creado.Id)).TipoError);
        Assert.True((await NuevoServicio().CrearAsync(Datos(sku: "ARR-001"))).Exito);
    }

    [Fact]
    [Trait("Requisito", "RF-NEG-13")]
    public async Task Eliminar_UnIdQueNoExiste_RechazaConNoEncontrado()
    {
        // Preparar
        var servicio = NuevoServicio();

        // Actuar
        var resultado = await servicio.EliminarAsync(999);

        // Verificar
        Assert.Equal(TipoError.NoEncontrado, resultado.TipoError);
    }
}
