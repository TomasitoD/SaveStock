using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.OrdenesDeCompra;

namespace SaveStock.Inventario.Reportes;

/// <summary>Una fila del reporte: lo que se le compró a un proveedor en el período (RF-REP-02).</summary>
public record ComprasPorProveedor(string Proveedor, int CantidadOrdenes, decimal TotalDop, decimal PromedioDop);

/// <summary>
/// Reportes del módulo de inventario (RF-REP-02 a RF-REP-05). Responde: ¿a qué proveedores le estamos
/// comprando más, y cuánto dinero en pesos le hemos comprometido a cada uno en el período?
/// </summary>
public class ServicioReportesInventario
{
    private readonly InventarioDbContext _db;

    public ServicioReportesInventario(InventarioDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Agrupa las órdenes por proveedor, sin distinguir mayúsculas, con su cantidad, total y promedio en
    /// DOP, de mayor a menor total. Las órdenes Canceladas no cuentan. Filtra por fecha de creación
    /// (RF-REP-05). Un Administrador ve todas las órdenes; un Estándar, solo las que creó (RF-REP-04).
    /// </summary>
    public async Task<IReadOnlyList<ComprasPorProveedor>> ComprasPorProveedorAsync(Usuario usuario, RangoFechas rango)
    {
        var ordenes = _db.OrdenesDeCompra
            .AsNoTracking()
            .Where(o => o.Estado != EstadoOrdenCompra.Cancelada);

        if (usuario.Rol != Rol.Administrador)
        {
            ordenes = ordenes.Where(o => o.CreadaPorUsuarioId == usuario.Id);
        }

        if (rango.DesdeUtc is { } desde)
        {
            ordenes = ordenes.Where(o => o.FechaCreacion >= desde);
        }

        if (rango.HastaExclusivoUtc is { } hastaExclusivo)
        {
            ordenes = ordenes.Where(o => o.FechaCreacion < hastaExclusivo);
        }

        // RF-REP-03: la base agrupa (GROUP BY) y calcula COUNT, SUM y AVG; solo vuelve una fila por
        // proveedor. SQLite no tiene un tipo decimal (EF Core guarda MontoDop como texto), pero EF Core
        // registra en la conexión sus propias funciones ef_sum y ef_avg, que suman en decimal exacto,
        // y ordena el total con la intercalación EF_DECIMAL. Así no hace falta pasar por double ni
        // traer las órdenes a memoria.
        //
        // Hallazgo H2: "Agro Cibao" y "agro cibao" son el mismo proveedor. Se agrupa por el nombre en
        // minúsculas (ToLower se traduce a lower() de SQL) y se muestra el nombre tal como se escribió
        // en la primera orden del grupo (la de menor Id), que la base busca con una subconsulta.
        // Los datos guardados no cambian.
        var grupos = await ordenes
            .GroupBy(o => o.Proveedor.ToLower())
            .Select(grupo => new
            {
                Clave = grupo.Key,
                Proveedor = grupo.OrderBy(o => o.Id).Select(o => o.Proveedor).First(),
                Cantidad = grupo.Count(),
                Total = grupo.Sum(o => o.MontoDop),
                Promedio = grupo.Average(o => o.MontoDop),
            })
            .OrderByDescending(grupo => grupo.Total)
            .ThenBy(grupo => grupo.Clave) // El desempate tampoco distingue mayúsculas.
            .ToListAsync();

        return grupos
            .Select(grupo => new ComprasPorProveedor(grupo.Proveedor, grupo.Cantidad, grupo.Total, ACentavos(grupo.Promedio)))
            .ToList();
    }

    /// <summary>
    /// El promedio puede tener más de 2 decimales (20 000 / 3 = 6 666.666...). Se redondea a centavos
    /// "hacia afuera" (667.285 → 667.29), como se redondea el dinero a mano; Math.Round por defecto
    /// redondearía al par (667.28). El total no se redondea: es una suma exacta de montos con centavos.
    /// </summary>
    private static decimal ACentavos(decimal monto) => Math.Round(monto, 2, MidpointRounding.AwayFromZero);
}
