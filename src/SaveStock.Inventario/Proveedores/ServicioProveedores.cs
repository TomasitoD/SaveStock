using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Inventario.Datos;

namespace SaveStock.Inventario.Proveedores;

/// <summary>Un producto que ofrece el proveedor, con su costo (solo lo ve el Administrador).</summary>
public record ProductoOfrecidoRespuesta(int ProductoId, string Nombre, string Sku, decimal CostoDop);

/// <summary>Lo que se muestra de un proveedor al Administrador.</summary>
public record ProveedorRespuesta(
    int Id,
    string Nombre,
    string? Contacto,
    DateTime FechaCreacion,
    IReadOnlyList<ProductoOfrecidoRespuesta> Productos);

/// <summary>Un producto del proveedor para el formulario de órdenes: sin costo.</summary>
public record ProductoOpcion(int ProductoId, string Nombre, string Sku);

/// <summary>Un proveedor para el formulario de órdenes: lo puede ver cualquier usuario, sin costos.</summary>
public record ProveedorOpcion(int Id, string Nombre, IReadOnlyList<ProductoOpcion> Productos);

/// <summary>Cuerpo de POST y PUT /api/proveedores.</summary>
public record DatosProveedor(string? Nombre, string? Contacto);

/// <summary>
/// Proveedores y los productos que ofrecen con su costo (#121, RF-NEG-15 y RF-NEG-16). Quién puede
/// llamar a cada operación lo decide Permisos en el Core: todo es del Administrador menos las
/// opciones sin costos, que usa cualquier usuario al crear una orden.
/// </summary>
public class ServicioProveedores
{
    public const string MensajeProveedorNoExiste = "No existe un proveedor con ese id.";
    public const string MensajeNombreRepetido = "Ya existe un proveedor con ese nombre.";
    public const string MensajeContactoLargo = "El contacto no puede superar los 200 caracteres.";
    public const string MensajeTieneOrdenes = "El proveedor tiene órdenes de compra y no se puede eliminar.";
    public const string MensajeProductoNoExiste = "No existe un producto con ese id.";
    public const string MensajeCostoObligatorio = "El costo es obligatorio.";
    public const string MensajeCostoNegativo = "El costo no puede ser negativo.";
    public const string MensajeNoOfreceProducto = "El proveedor no ofrece ese producto.";

    private readonly InventarioDbContext _db;
    private readonly IReloj _reloj;

    public ServicioProveedores(InventarioDbContext db, IReloj reloj)
    {
        _db = db;
        _reloj = reloj;
    }

    /// <summary>RF-NEG-15: todos los proveedores ordenados por nombre, con sus productos y costos.</summary>
    public async Task<IReadOnlyList<ProveedorRespuesta>> ListarAsync()
    {
        var proveedores = await _db.Proveedores.AsNoTracking().Include(p => p.Productos).OrderBy(p => p.Nombre).ToListAsync();
        var nombresProductos = await _db.Productos.AsNoTracking().ToDictionaryAsync(p => p.Id);

        return proveedores.Select(p => ARespuesta(p, nombresProductos)).ToList();
    }

    public async Task<Resultado<ProveedorRespuesta>> ConsultarAsync(int idProveedor)
    {
        var proveedor = await _db.Proveedores.AsNoTracking().Include(p => p.Productos).FirstOrDefaultAsync(p => p.Id == idProveedor);
        if (proveedor is null)
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeProveedorNoExiste);
        }

        var productos = await _db.Productos.AsNoTracking().ToDictionaryAsync(p => p.Id);
        return Resultado<ProveedorRespuesta>.Ok(ARespuesta(proveedor, productos));
    }

    /// <summary>
    /// RF-NEG-17: los proveedores con los productos que ofrecen, sin costos. Es lo que ve el
    /// Estándar al armar una orden: él pide productos, no decide precios.
    /// </summary>
    public async Task<IReadOnlyList<ProveedorOpcion>> ListarOpcionesAsync()
    {
        var proveedores = await ListarAsync();
        return proveedores
            .Select(p => new ProveedorOpcion(p.Id, p.Nombre, p.Productos.Select(o => new ProductoOpcion(o.ProductoId, o.Nombre, o.Sku)).ToList()))
            .ToList();
    }

    public async Task<Resultado<ProveedorRespuesta>> CrearAsync(DatosProveedor? datos)
    {
        datos ??= new DatosProveedor(null, null);
        var validacion = Validar(datos);
        if (!validacion.Exito)
        {
            return Resultado<ProveedorRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        if (await ExisteNombreAsync(datos.Nombre!.Trim(), idQueSeEdita: null))
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.Conflicto, MensajeNombreRepetido);
        }

        var proveedor = new Proveedor { FechaCreacion = _reloj.AhoraUtc };
        CopiarDatos(datos, proveedor);
        _db.Proveedores.Add(proveedor);
        await _db.SaveChangesAsync();
        return await ConsultarAsync(proveedor.Id);
    }

    public async Task<Resultado<ProveedorRespuesta>> EditarAsync(int idProveedor, DatosProveedor? datos)
    {
        var proveedor = await _db.Proveedores.FindAsync(idProveedor);
        if (proveedor is null)
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeProveedorNoExiste);
        }

        datos ??= new DatosProveedor(null, null);
        var validacion = Validar(datos);
        if (!validacion.Exito)
        {
            return Resultado<ProveedorRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        if (await ExisteNombreAsync(datos.Nombre!.Trim(), idProveedor))
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.Conflicto, MensajeNombreRepetido);
        }

        CopiarDatos(datos, proveedor);
        await _db.SaveChangesAsync();
        return await ConsultarAsync(proveedor.Id);
    }

    /// <summary>Un proveedor con órdenes no se elimina (409): las órdenes lo necesitan para su historial.</summary>
    public async Task<Resultado> EliminarAsync(int idProveedor)
    {
        var proveedor = await _db.Proveedores.FindAsync(idProveedor);
        if (proveedor is null)
        {
            return Resultado.Error(TipoError.NoEncontrado, MensajeProveedorNoExiste);
        }

        if (await _db.OrdenesDeCompra.AnyAsync(o => o.ProveedorId == idProveedor))
        {
            return Resultado.Error(TipoError.Conflicto, MensajeTieneOrdenes);
        }

        _db.Proveedores.Remove(proveedor);
        await _db.SaveChangesAsync();
        return Resultado.Ok("El proveedor fue eliminado.");
    }

    /// <summary>
    /// RF-NEG-16: agrega el producto a lo que ofrece el proveedor o, si ya lo ofrecía, actualiza su costo.
    /// Las órdenes ya creadas no cambian: cada línea guardó el costo del momento.
    /// </summary>
    public async Task<Resultado<ProveedorRespuesta>> GuardarProductoAsync(int idProveedor, int idProducto, decimal? costoDop)
    {
        if (!await _db.Proveedores.AnyAsync(p => p.Id == idProveedor))
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeProveedorNoExiste);
        }

        if (!await _db.Productos.AnyAsync(p => p.Id == idProducto))
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeProductoNoExiste);
        }

        if (costoDop is null)
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.Validacion, MensajeCostoObligatorio);
        }

        if (costoDop < 0)
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.Validacion, MensajeCostoNegativo);
        }

        var oferta = await _db.ProductosDeProveedor.FirstOrDefaultAsync(o => o.ProveedorId == idProveedor && o.ProductoId == idProducto);
        if (oferta is null)
        {
            oferta = new ProductoDeProveedor { ProveedorId = idProveedor, ProductoId = idProducto };
            _db.ProductosDeProveedor.Add(oferta);
        }

        oferta.CostoDop = costoDop.Value;
        await _db.SaveChangesAsync();
        return await ConsultarAsync(idProveedor);
    }

    /// <summary>RF-NEG-16: el proveedor deja de ofrecer el producto.</summary>
    public async Task<Resultado<ProveedorRespuesta>> QuitarProductoAsync(int idProveedor, int idProducto)
    {
        if (!await _db.Proveedores.AnyAsync(p => p.Id == idProveedor))
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeProveedorNoExiste);
        }

        var oferta = await _db.ProductosDeProveedor.FirstOrDefaultAsync(o => o.ProveedorId == idProveedor && o.ProductoId == idProducto);
        if (oferta is null)
        {
            return Resultado<ProveedorRespuesta>.Error(TipoError.NoEncontrado, MensajeNoOfreceProducto);
        }

        _db.ProductosDeProveedor.Remove(oferta);
        await _db.SaveChangesAsync();
        return await ConsultarAsync(idProveedor);
    }

    private static Resultado Validar(DatosProveedor datos)
    {
        var nombre = ValidadorEntrada.ValidarTextoObligatorio(datos.Nombre, "El nombre", Proveedor.LargoMaximoNombre);
        if (!nombre.Exito)
        {
            return nombre;
        }

        if (datos.Contacto is not null && datos.Contacto.Trim().Length > Proveedor.LargoMaximoContacto)
        {
            return Resultado.Error(TipoError.Validacion, MensajeContactoLargo);
        }

        return Resultado.Ok();
    }

    /// <summary>true si otro proveedor ya usa el nombre, sin distinguir mayúsculas (como el SKU).</summary>
    private async Task<bool> ExisteNombreAsync(string nombre, int? idQueSeEdita)
    {
        var nombreEnMinusculas = nombre.ToLower();
        return await _db.Proveedores.AnyAsync(p => p.Nombre.ToLower() == nombreEnMinusculas && p.Id != idQueSeEdita);
    }

    private static void CopiarDatos(DatosProveedor datos, Proveedor proveedor)
    {
        proveedor.Nombre = datos.Nombre!.Trim();
        proveedor.Contacto = string.IsNullOrWhiteSpace(datos.Contacto) ? null : datos.Contacto.Trim();
    }

    /// <summary>Arma la respuesta con el nombre y el SKU actuales de cada producto ofrecido.</summary>
    private static ProveedorRespuesta ARespuesta(Proveedor proveedor, Dictionary<int, Productos.Producto> productos) => new(
        proveedor.Id,
        proveedor.Nombre,
        proveedor.Contacto,
        proveedor.FechaCreacion,
        proveedor.Productos
            .Where(o => productos.ContainsKey(o.ProductoId))
            .Select(o => new ProductoOfrecidoRespuesta(o.ProductoId, productos[o.ProductoId].Nombre, productos[o.ProductoId].Sku, o.CostoDop))
            .OrderBy(o => o.Nombre)
            .ToList());
}
