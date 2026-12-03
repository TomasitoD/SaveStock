namespace SaveStock.Inventario.Proveedores;

/// <summary>
/// Un producto que ofrece un proveedor y lo que cuesta comprárselo (RF-NEG-16).
/// Un proveedor ofrece cada producto una sola vez: (ProveedorId, ProductoId) es único.
/// </summary>
public class ProductoDeProveedor
{
    public int Id { get; set; }

    public int ProveedorId { get; set; }

    public int ProductoId { get; set; }

    /// <summary>Costo de una unidad en pesos dominicanos (DOP). Nunca negativo.</summary>
    public decimal CostoDop { get; set; }
}
