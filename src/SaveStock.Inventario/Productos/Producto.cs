namespace SaveStock.Inventario.Productos;

/// <summary>
/// Producto del catálogo del inventario (#99): lo que el negocio vende y del que lleva el stock.
/// Las reglas (obligatorios, SKU único, números no negativos) las aplica <see cref="ServicioProductos"/>.
/// </summary>
public class Producto
{
    public const int LargoMaximoNombre = 100;
    public const int LargoMaximoSku = 40;
    public const int LargoMaximoDescripcion = 500;

    public int Id { get; set; }

    /// <summary>Nombre del producto. Obligatorio, hasta 100 caracteres.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>
    /// Código del producto (Stock Keeping Unit). Obligatorio, hasta 40 caracteres y único sin
    /// distinguir mayúsculas: "ARR-01" y "arr-01" son el mismo SKU.
    /// </summary>
    public string Sku { get; set; } = string.Empty;

    /// <summary>Descripción opcional, hasta 500 caracteres. Si no se envía queda en null.</summary>
    public string? Descripcion { get; set; }

    /// <summary>Precio en pesos dominicanos (DOP). Nunca negativo.</summary>
    public decimal PrecioDop { get; set; }

    /// <summary>Unidades disponibles. Nunca negativo.</summary>
    public int Stock { get; set; }

    /// <summary>Cantidad desde la que el stock se considera bajo. Nunca negativo.</summary>
    public int StockMinimo { get; set; }

    /// <summary>Fecha de creación en UTC (RD-11).</summary>
    public DateTime FechaCreacion { get; set; }

    /// <summary>
    /// RF-NEG-14: el stock está bajo cuando no supera el mínimo (stock &lt;= stockMinimo).
    /// Se calcula al leerlo: no se guarda en la base (una propiedad sin setter no la mapea EF Core).
    /// </summary>
    public bool StockBajo => Stock <= StockMinimo;
}
