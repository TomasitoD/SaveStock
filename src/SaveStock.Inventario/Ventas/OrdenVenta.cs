namespace SaveStock.Inventario.Ventas;

/// <summary>
/// Una venta registrada (#122, RF-NEG-20). Al guardarla se descuenta el stock de cada producto
/// en la misma transacción (RF-NEG-21). Las reglas las aplica <see cref="ServicioVentas"/>.
/// </summary>
public class OrdenVenta
{
    public const int LargoMaximoCliente = 100;

    public int Id { get; set; }

    /// <summary>Usuario que hizo la venta. Vive en la base del Core: es un número simple, sin clave foránea.</summary>
    public int UsuarioId { get; set; }

    /// <summary>Nombre del cliente. Opcional, hasta 100 caracteres.</summary>
    public string? Cliente { get; set; }

    /// <summary>Fecha de la venta en UTC (RD-11).</summary>
    public DateTime Fecha { get; set; }

    /// <summary>Suma de los subtotales de las líneas, en pesos dominicanos.</summary>
    public decimal TotalDop { get; set; }

    public List<LineaVenta> Lineas { get; set; } = [];
}

/// <summary>
/// Un producto dentro de una venta. El nombre y el precio se copian del catálogo al vender:
/// si después cambia el precio del producto, la venta conserva el precio con el que se cobró.
/// </summary>
public class LineaVenta
{
    public int Id { get; set; }

    public int OrdenVentaId { get; set; }

    public int ProductoId { get; set; }

    /// <summary>Nombre del producto en el momento de la venta.</summary>
    public string NombreProducto { get; set; } = string.Empty;

    /// <summary>Precio del producto (PrecioDop) en el momento de la venta.</summary>
    public decimal PrecioUnitarioDop { get; set; }

    /// <summary>Unidades vendidas. Siempre mayor que 0.</summary>
    public int Cantidad { get; set; }
}
