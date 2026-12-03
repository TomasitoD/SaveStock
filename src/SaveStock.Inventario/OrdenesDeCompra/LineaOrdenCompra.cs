namespace SaveStock.Inventario.OrdenesDeCompra;

/// <summary>
/// Un producto pedido en una orden de compra (RF-NEG-17). El nombre y el costo se copian al crear
/// la orden: si después cambia el catálogo, la orden conserva lo que se pidió y a qué precio.
/// </summary>
public class LineaOrdenCompra
{
    public int Id { get; set; }

    public int OrdenDeCompraId { get; set; }

    public int ProductoId { get; set; }

    /// <summary>Nombre del producto en el momento de crear la orden.</summary>
    public string NombreProducto { get; set; } = string.Empty;

    /// <summary>Costo de una unidad según el proveedor en el momento de crear la orden.</summary>
    public decimal CostoUnitarioDop { get; set; }

    /// <summary>Unidades pedidas. Siempre mayor que 0.</summary>
    public int CantidadSolicitada { get; set; }

    /// <summary>Unidades que realmente llegaron (RF-NEG-18). Es null hasta que la orden se recibe.</summary>
    public int? CantidadRecibida { get; set; }
}
