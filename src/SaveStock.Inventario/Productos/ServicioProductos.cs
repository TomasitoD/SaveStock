using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Inventario.Datos;

namespace SaveStock.Inventario.Productos;

/// <summary>Lo que se muestra de un producto.</summary>
public record ProductoRespuesta(
    int Id,
    string Nombre,
    string Sku,
    string? Descripcion,
    decimal PrecioDop,
    int Stock,
    int StockMinimo,
    bool StockBajo,
    DateTime FechaCreacion);

/// <summary>
/// Datos que llegan para crear o editar un producto (el cuerpo de POST y PUT /api/productos).
/// Todo es opcional en el tipo para que un dato ausente lo rechace el servicio con un 400 claro (RD-07).
/// Si no se envían, el precio, el stock y el stock mínimo quedan en 0.
/// </summary>
public record DatosProducto(
    string? Nombre,
    string? Sku,
    string? Descripcion,
    decimal? PrecioDop,
    int? Stock,
    int? StockMinimo);

/// <summary>
/// Catálogo de productos (#99, RF-NEG-10 a RF-NEG-14). Quién puede llamar a cada operación lo
/// decide Permisos en el Core (consultar: cualquier usuario con sesión; crear, editar y eliminar:
/// Administrador). Aquí viven las reglas de los datos.
/// </summary>
public class ServicioProductos
{
    public const string MensajeProductoNoExiste = "No existe un producto con ese id.";
    public const string MensajeSkuRepetido = "Ya existe un producto con ese SKU.";
    public const string MensajeDescripcionLarga = "La descripción no puede superar los 500 caracteres.";
    public const string MensajePrecioNegativo = "El precio no puede ser negativo.";
    public const string MensajeStockNegativo = "El stock no puede ser negativo.";
    public const string MensajeStockMinimoNegativo = "El stock mínimo no puede ser negativo.";

    private readonly InventarioDbContext _db;
    private readonly IReloj _reloj;

    public ServicioProductos(InventarioDbContext db, IReloj reloj)
    {
        _db = db;
        _reloj = reloj;
    }

    /// <summary>
    /// RF-NEG-10: todos los productos ordenados por nombre. Si llega un texto en <paramref name="buscar"/>,
    /// solo los que lo contienen en el nombre o en el SKU, sin distinguir mayúsculas.
    /// </summary>
    public async Task<IReadOnlyList<ProductoRespuesta>> ListarAsync(string? buscar)
    {
        var consulta = _db.Productos.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            // ToLower se traduce a lower() de SQL: así "arroz", "Arroz" y "ARROZ" encuentran lo mismo.
            var texto = buscar.Trim().ToLower();
            consulta = consulta.Where(p => p.Nombre.ToLower().Contains(texto) || p.Sku.ToLower().Contains(texto));
        }

        var productos = await consulta
            .OrderBy(p => p.Nombre.ToLower())
            .ThenBy(p => p.Id)
            .ToListAsync();

        return productos.Select(ARespuesta).ToList();
    }

    public async Task<Resultado<ProductoRespuesta>> ConsultarAsync(int idProducto)
    {
        var producto = await _db.Productos.FindAsync(idProducto);
        return producto is null
            ? Resultado<ProductoRespuesta>.Error(TipoError.NoEncontrado, MensajeProductoNoExiste)
            : Resultado<ProductoRespuesta>.Ok(ARespuesta(producto));
    }

    /// <summary>RF-NEG-11: crea un producto si los datos son válidos y el SKU no está usado.</summary>
    public async Task<Resultado<ProductoRespuesta>> CrearAsync(DatosProducto? datos)
    {
        datos ??= new DatosProducto(null, null, null, null, null, null);

        var validacion = Validar(datos);
        if (!validacion.Exito)
        {
            return Resultado<ProductoRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        var sku = datos.Sku!.Trim();
        if (await ExisteSkuAsync(sku, idQueSeEdita: null))
        {
            return Resultado<ProductoRespuesta>.Error(TipoError.Conflicto, MensajeSkuRepetido);
        }

        var producto = new Producto { FechaCreacion = _reloj.AhoraUtc };
        CopiarDatos(datos, producto);

        _db.Productos.Add(producto);
        await _db.SaveChangesAsync();
        return Resultado<ProductoRespuesta>.Ok(ARespuesta(producto));
    }

    /// <summary>
    /// RF-NEG-12: reemplaza los datos del producto con las mismas reglas que al crearlo. Puede
    /// conservar su propio SKU, pero no tomar el de otro producto. La fecha de creación no cambia.
    /// </summary>
    public async Task<Resultado<ProductoRespuesta>> EditarAsync(int idProducto, DatosProducto? datos)
    {
        var producto = await _db.Productos.FindAsync(idProducto);
        if (producto is null)
        {
            return Resultado<ProductoRespuesta>.Error(TipoError.NoEncontrado, MensajeProductoNoExiste);
        }

        datos ??= new DatosProducto(null, null, null, null, null, null);

        var validacion = Validar(datos);
        if (!validacion.Exito)
        {
            return Resultado<ProductoRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        var sku = datos.Sku!.Trim();
        if (await ExisteSkuAsync(sku, idQueSeEdita: idProducto))
        {
            return Resultado<ProductoRespuesta>.Error(TipoError.Conflicto, MensajeSkuRepetido);
        }

        CopiarDatos(datos, producto);
        await _db.SaveChangesAsync();
        return Resultado<ProductoRespuesta>.Ok(ARespuesta(producto));
    }

    /// <summary>RF-NEG-13: borra el producto de la base.</summary>
    public async Task<Resultado> EliminarAsync(int idProducto)
    {
        var producto = await _db.Productos.FindAsync(idProducto);
        if (producto is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeProductoNoExiste);
        }

        _db.Productos.Remove(producto);
        await _db.SaveChangesAsync();
        return Resultado.Ok("El producto fue eliminado.");
    }

    /// <summary>Las reglas de los datos, iguales al crear y al editar (RD-07).</summary>
    private static Resultado Validar(DatosProducto datos)
    {
        var nombre = ValidadorEntrada.ValidarTextoObligatorio(datos.Nombre, "El nombre", Producto.LargoMaximoNombre);
        if (!nombre.Exito)
        {
            return nombre;
        }

        var sku = ValidadorEntrada.ValidarTextoObligatorio(datos.Sku, "El SKU", Producto.LargoMaximoSku);
        if (!sku.Exito)
        {
            return sku;
        }

        if (datos.Descripcion is not null && datos.Descripcion.Trim().Length > Producto.LargoMaximoDescripcion)
        {
            return Resultado.Error(TipoError.Validacion, MensajeDescripcionLarga);
        }

        if (datos.PrecioDop < 0)
        {
            return Resultado.Error(TipoError.Validacion, MensajePrecioNegativo);
        }

        if (datos.Stock < 0)
        {
            return Resultado.Error(TipoError.Validacion, MensajeStockNegativo);
        }

        if (datos.StockMinimo < 0)
        {
            return Resultado.Error(TipoError.Validacion, MensajeStockMinimoNegativo);
        }

        return Resultado.Ok();
    }

    /// <summary>
    /// true si otro producto ya usa el SKU, sin distinguir mayúsculas (como pide la regla H2 de la
    /// auditoría). Al editar se excluye el propio producto para que pueda conservar su SKU.
    /// </summary>
    private async Task<bool> ExisteSkuAsync(string sku, int? idQueSeEdita)
    {
        var skuEnMinusculas = sku.ToLower();
        return await _db.Productos.AnyAsync(p => p.Sku.ToLower() == skuEnMinusculas && p.Id != idQueSeEdita);
    }

    /// <summary>Pasa los datos ya validados al producto: textos sin espacios alrededor y números ausentes en 0.</summary>
    private static void CopiarDatos(DatosProducto datos, Producto producto)
    {
        producto.Nombre = datos.Nombre!.Trim();
        producto.Sku = datos.Sku!.Trim();
        producto.Descripcion = string.IsNullOrWhiteSpace(datos.Descripcion) ? null : datos.Descripcion.Trim();
        producto.PrecioDop = datos.PrecioDop ?? 0m;
        producto.Stock = datos.Stock ?? 0;
        producto.StockMinimo = datos.StockMinimo ?? 0;
    }

    private static ProductoRespuesta ARespuesta(Producto producto) => new(
        producto.Id,
        producto.Nombre,
        producto.Sku,
        producto.Descripcion,
        producto.PrecioDop,
        producto.Stock,
        producto.StockMinimo,
        producto.StockBajo,
        producto.FechaCreacion);
}
