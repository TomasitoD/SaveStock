using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.Productos;

namespace SaveStock.Inventario.Ventas;

/// <summary>
/// Una línea de lo que llega para registrar una venta. No tiene precio a propósito: el precio se
/// copia del catálogo (Producto.PrecioDop) y solo se cambia en Productos; si la petición trae uno, se ignora.
/// </summary>
public record DatosLineaVenta(int? ProductoId, int? Cantidad);

/// <summary>
/// Cuerpo de POST /api/ventas. Todo es opcional en el tipo para que un dato ausente lo rechace
/// el servicio con un 400 claro (RD-07).
/// </summary>
public record DatosVenta(string? Cliente, List<DatosLineaVenta>? Lineas);

/// <summary>Lo que se muestra de una línea de venta.</summary>
public record LineaVentaRespuesta(int ProductoId, string NombreProducto, decimal PrecioUnitarioDop, int Cantidad, decimal SubtotalDop);

/// <summary>Lo que se muestra de una venta.</summary>
public record VentaRespuesta(int Id, int UsuarioId, string? Cliente, DateTime Fecha, decimal TotalDop, IReadOnlyList<LineaVentaRespuesta> Lineas);

/// <summary>
/// Órdenes de venta (#122, RF-NEG-20 a RF-NEG-22). Cualquier usuario con sesión vende (Permisos);
/// que el Estándar vea solo sus ventas lo verifica este servicio.
/// </summary>
public class ServicioVentas
{
    public const string MensajeSinLineas = "La venta debe tener al menos un producto.";
    public const string MensajeLineaSinProducto = "Cada línea debe indicar el producto.";
    public const string MensajeCantidadInvalida = "La cantidad de cada producto debe ser mayor que 0.";
    public const string MensajeProductoRepetido = "Un producto no puede aparecer dos veces en la misma venta.";
    public const string MensajeClienteLargo = "El cliente no puede superar los 100 caracteres.";
    public const string MensajeVentaNoExiste = "No existe una venta con ese id.";

    private readonly InventarioDbContext _db;
    private readonly IReloj _reloj;

    public ServicioVentas(InventarioDbContext db, IReloj reloj)
    {
        _db = db;
        _reloj = reloj;
    }

    /// <summary>
    /// RF-NEG-20 y RF-NEG-21: registra la venta y descuenta el stock de cada producto en una sola
    /// transacción. Si a algún producto no le alcanza el stock responde 409 y no cambia nada.
    /// </summary>
    public async Task<Resultado<VentaRespuesta>> RegistrarAsync(Usuario usuario, DatosVenta? datos)
    {
        var validacion = Validar(datos);
        if (!validacion.Exito)
        {
            return Resultado<VentaRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        var venta = new OrdenVenta
        {
            UsuarioId = usuario.Id,
            Cliente = string.IsNullOrWhiteSpace(datos!.Cliente) ? null : datos.Cliente.Trim(),
            Fecha = _reloj.AhoraUtc,
        };

        // Los productos se leen antes de abrir la transacción (nombre y precio para copiarlos).
        // Así, dentro de la transacción solo hay escrituras: en SQLite, una transacción que primero
        // lee y después escribe puede chocar con otra que hace lo mismo al mismo tiempo.
        var idsProductos = datos.Lineas!.Select(l => l.ProductoId!.Value).ToList();
        var productos = await _db.Productos
            .AsNoTracking()
            .Where(p => idsProductos.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        if (productos.Count != idsProductos.Count)
        {
            return Resultado<VentaRespuesta>.Error(TipoError.NoEncontrado, ServicioProductos.MensajeProductoNoExiste);
        }

        await using var transaccion = await _db.Database.BeginTransactionAsync();

        foreach (var linea in datos.Lineas)
        {
            var producto = productos[linea.ProductoId!.Value];
            var idProducto = producto.Id;
            var cantidad = linea.Cantidad!.Value;

            // Descuento atómico (protección contra sobreventa): la base resta la cantidad solo si
            // todavía hay stock suficiente, en una sola sentencia:
            //   UPDATE Productos SET Stock = Stock - @cantidad WHERE Id = @id AND Stock >= @cantidad
            // Si dos ventas compiten por la última unidad, una actualiza 1 fila y la otra 0.
            // No se lee el stock para guardarlo después porque, entre la lectura y el guardado,
            // otra venta podría llevarse las mismas unidades.
            var filas = await _db.Productos
                .Where(p => p.Id == idProducto && p.Stock >= cantidad)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Stock, x => x.Stock - cantidad));

            if (filas == 0)
            {
                // Se deshacen los descuentos de las líneas anteriores: la venta no cambia nada.
                await transaccion.RollbackAsync();
                var disponible = await _db.Productos.Where(p => p.Id == idProducto).Select(p => p.Stock).FirstAsync();
                return Resultado<VentaRespuesta>.Error(
                    TipoError.Conflicto,
                    $"No hay stock suficiente de \"{producto.Nombre}\": quedan {disponible} unidades.");
            }

            venta.Lineas.Add(new LineaVenta
            {
                ProductoId = idProducto,
                NombreProducto = producto.Nombre,
                PrecioUnitarioDop = producto.PrecioDop,
                Cantidad = cantidad,
            });
        }

        venta.TotalDop = venta.Lineas.Sum(l => l.PrecioUnitarioDop * l.Cantidad);
        _db.OrdenesVenta.Add(venta);
        await _db.SaveChangesAsync();
        await transaccion.CommitAsync();

        return Resultado<VentaRespuesta>.Ok(ARespuesta(venta));
    }

    /// <summary>RF-NEG-22: el Administrador ve todas las ventas; el Estándar, solo las suyas. Las más recientes primero.</summary>
    public async Task<IReadOnlyList<VentaRespuesta>> ListarAsync(Usuario usuario)
    {
        var ventas = await _db.OrdenesVenta
            .AsNoTracking()
            .Include(v => v.Lineas)
            .Where(v => usuario.Rol == Rol.Administrador || v.UsuarioId == usuario.Id)
            .ToListAsync();

        // Se ordena en memoria, igual que las órdenes de compra: así el orden no depende de cómo
        // guarda SQLite las fechas convertidas.
        return ventas
            .OrderByDescending(v => v.Fecha)
            .ThenByDescending(v => v.Id)
            .Select(ARespuesta)
            .ToList();
    }

    /// <summary>RF-NEG-22: una venta ajena, para un Estándar, responde 404 igual que si no existiera.</summary>
    public async Task<Resultado<VentaRespuesta>> ConsultarAsync(Usuario usuario, int idVenta)
    {
        var venta = await _db.OrdenesVenta
            .AsNoTracking()
            .Include(v => v.Lineas)
            .FirstOrDefaultAsync(v => v.Id == idVenta);

        var esVisible = venta is not null && (usuario.Rol == Rol.Administrador || venta.UsuarioId == usuario.Id);
        return esVisible
            ? Resultado<VentaRespuesta>.Ok(ARespuesta(venta!))
            : Resultado<VentaRespuesta>.Error(TipoError.NoEncontrado, MensajeVentaNoExiste);
    }

    /// <summary>Las reglas de los datos, antes de tocar la base (RD-07).</summary>
    private static Resultado Validar(DatosVenta? datos)
    {
        if (datos?.Lineas is null || datos.Lineas.Count == 0)
        {
            return Resultado.Error(TipoError.Validacion, MensajeSinLineas);
        }

        if (datos.Cliente is not null && datos.Cliente.Trim().Length > OrdenVenta.LargoMaximoCliente)
        {
            return Resultado.Error(TipoError.Validacion, MensajeClienteLargo);
        }

        if (datos.Lineas.Any(l => l is null || l.ProductoId is null))
        {
            return Resultado.Error(TipoError.Validacion, MensajeLineaSinProducto);
        }

        if (datos.Lineas.Any(l => l.Cantidad is null || l.Cantidad <= 0))
        {
            return Resultado.Error(TipoError.Validacion, MensajeCantidadInvalida);
        }

        var productosDistintos = datos.Lineas.Select(l => l.ProductoId).Distinct().Count();
        if (productosDistintos != datos.Lineas.Count)
        {
            return Resultado.Error(TipoError.Validacion, MensajeProductoRepetido);
        }

        return Resultado.Ok();
    }

    private static VentaRespuesta ARespuesta(OrdenVenta venta) => new(
        venta.Id,
        venta.UsuarioId,
        venta.Cliente,
        venta.Fecha,
        venta.TotalDop,
        venta.Lineas
            .OrderBy(l => l.Id)
            .Select(l => new LineaVentaRespuesta(l.ProductoId, l.NombreProducto, l.PrecioUnitarioDop, l.Cantidad, l.PrecioUnitarioDop * l.Cantidad))
            .ToList());
}
