namespace SaveStock.Inventario.Proveedores;

/// <summary>
/// Proveedor al que el negocio le compra (RF-NEG-15). Solo el Administrador lo ve y lo edita.
/// Las reglas (nombre obligatorio y único) las aplica <see cref="ServicioProveedores"/>.
/// </summary>
public class Proveedor
{
    public const int LargoMaximoNombre = 100;
    public const int LargoMaximoContacto = 200;

    public int Id { get; set; }

    /// <summary>Nombre del proveedor. Obligatorio, hasta 100 caracteres y único sin distinguir mayúsculas.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Teléfono, correo o persona de contacto. Opcional, hasta 200 caracteres.</summary>
    public string? Contacto { get; set; }

    /// <summary>Fecha de creación en UTC (RD-11).</summary>
    public DateTime FechaCreacion { get; set; }

    /// <summary>Productos que ofrece este proveedor, cada uno con su costo (RF-NEG-16).</summary>
    public List<ProductoDeProveedor> Productos { get; set; } = new();
}
