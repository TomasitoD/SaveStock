namespace SaveStock.Inventario.OrdenesDeCompra;

/// <summary>
/// Orden de compra a un proveedor: es lo que repone el stock del negocio.
/// Su estado solo cambia a través de <see cref="MaquinaEstadosOrdenCompra.Aplicar"/> (RD-04).
/// </summary>
public class OrdenDeCompra
{
    public const int LargoMaximoProveedor = 200;

    public int Id { get; set; }

    /// <summary>Nombre del proveedor al que se le hace el pedido. Obligatorio, hasta 200 caracteres.</summary>
    public string Proveedor { get; set; } = string.Empty;

    /// <summary>
    /// Monto total de la orden en pesos dominicanos (DOP). Si la orden tiene líneas es la suma de
    /// cantidad solicitada por costo (RF-NEG-17); en el formato anterior (legado) se escribía a mano.
    /// </summary>
    public decimal MontoDop { get; set; }

    /// <summary>
    /// Proveedor del catálogo (#121). En ese caso <see cref="Proveedor"/> guarda una copia de su nombre,
    /// así los reportes por proveedor siguen funcionando. Es null en las órdenes del formato anterior.
    /// </summary>
    public int? ProveedorId { get; set; }

    /// <summary>Productos pedidos (RF-NEG-17). Vacía en las órdenes del formato anterior.</summary>
    public List<LineaOrdenCompra> Lineas { get; set; } = new();

    /// <summary>
    /// Lo que se paga por lo que realmente llegó: suma de cantidad recibida por costo (RF-NEG-19).
    /// Es null hasta que una orden con líneas se recibe.
    /// </summary>
    public decimal? MontoRecibidoDop { get; set; }

    /// <summary>
    /// Estado actual. Toda orden nace en Borrador. El setter es interno para que fuera del
    /// módulo nadie lo cambie sin pasar por la máquina de estados.
    /// </summary>
    public EstadoOrdenCompra Estado { get; internal set; } = EstadoOrdenCompra.Borrador;

    /// <summary>
    /// Id del usuario del Core que creó la orden. No es una clave foránea: los usuarios viven
    /// en otra base (savestock.db) y el inventario no depende de sus tablas.
    /// </summary>
    public int CreadaPorUsuarioId { get; set; }

    /// <summary>Fecha de creación en UTC (RD-11).</summary>
    public DateTime FechaCreacion { get; set; }

    /// <summary>Fecha del último cambio en UTC (RD-11). Se actualiza en cada cambio de estado.</summary>
    public DateTime FechaActualizacion { get; set; }
}
