using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Datos;
using SaveStock.Inventario.OrdenesDeCompra;
using SaveStock.Inventario.Productos;
using SaveStock.Inventario.Proveedores;
using SaveStock.Inventario.Ventas;

namespace SaveStock.Inventario.Datos;

/// <summary>
/// Base de datos del inventario en su propio archivo SQLite (datos/inventario.db por defecto).
/// Está separada de la del Core: el Core no sabe que existe (RD-03).
/// </summary>
public class InventarioDbContext : DbContext
{
    public InventarioDbContext(DbContextOptions<InventarioDbContext> opciones)
        : base(opciones)
    {
    }

    public DbSet<OrdenDeCompra> OrdenesDeCompra => Set<OrdenDeCompra>();

    public DbSet<Producto> Productos => Set<Producto>();

    public DbSet<OrdenVenta> OrdenesVenta => Set<OrdenVenta>();

    public DbSet<LineaVenta> LineasVenta => Set<LineaVenta>();

    public DbSet<Proveedor> Proveedores => Set<Proveedor>();

    public DbSet<ProductoDeProveedor> ProductosDeProveedor => Set<ProductoDeProveedor>();

    public DbSet<LineaOrdenCompra> LineasOrdenCompra => Set<LineaOrdenCompra>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Igual que en el Core: las fechas se guardan en UTC y al leerlas se marcan como UTC (RD-11).
        configurationBuilder.Properties<DateTime>().HaveConversion<ConversorFechaUtc>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrdenDeCompra>(orden =>
        {
            orden.Property(o => o.Proveedor).HasMaxLength(OrdenDeCompra.LargoMaximoProveedor).IsRequired();

            // El estado se guarda como texto ("Borrador", "Enviada"...) para que la base se lea sola.
            // Token de concurrencia (RD-04): al guardar, EF agrega "AND Estado = <estado leído>" al UPDATE.
            // Si otra petición cambió el estado entre la lectura y el guardado, no se actualiza ninguna
            // fila y SaveChanges lanza DbUpdateConcurrencyException (el servicio responde 409).
            orden.Property(o => o.Estado).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            orden.HasIndex(o => o.Estado);

            // CreadaPorUsuarioId apunta a un usuario de otra base: es un número simple, sin clave foránea.
            orden.Property(o => o.CreadaPorUsuarioId).IsRequired();

            // Proveedores y recepción real (#121): las líneas se borran con su orden.
            orden.HasMany(o => o.Lineas).WithOne().HasForeignKey(l => l.OrdenDeCompraId).OnDelete(DeleteBehavior.Cascade);
            orden.HasIndex(o => o.ProveedorId);
        });

        modelBuilder.Entity<LineaOrdenCompra>(linea =>
        {
            linea.Property(l => l.NombreProducto).HasMaxLength(Producto.LargoMaximoNombre).IsRequired();

            // ProductoId no es clave foránea: la línea guarda una copia del nombre y del costo, así
            // la orden se sigue leyendo aunque el producto se elimine del catálogo después.
            linea.HasIndex(l => l.ProductoId);
        });

        // Proveedores (#121). Igual que el SKU, el nombre es único sin distinguir mayúsculas.
        modelBuilder.Entity<Proveedor>(proveedor =>
        {
            proveedor.Property(p => p.Nombre).HasMaxLength(Proveedor.LargoMaximoNombre).IsRequired().UseCollation("NOCASE");
            proveedor.HasIndex(p => p.Nombre).IsUnique();
            proveedor.Property(p => p.Contacto).HasMaxLength(Proveedor.LargoMaximoContacto);

            // Al eliminar el proveedor se borran también los productos que ofrecía.
            proveedor.HasMany(p => p.Productos).WithOne().HasForeignKey(o => o.ProveedorId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductoDeProveedor>(oferta =>
        {
            oferta.HasIndex(o => new { o.ProveedorId, o.ProductoId }).IsUnique();

            // Si se elimina un producto del catálogo, ningún proveedor lo sigue ofreciendo.
            oferta.HasOne<Producto>().WithMany().HasForeignKey(o => o.ProductoId).OnDelete(DeleteBehavior.Cascade);
        });

        // Catálogo de productos (#99)
        modelBuilder.Entity<Producto>(producto =>
        {
            producto.Property(p => p.Nombre).HasMaxLength(Producto.LargoMaximoNombre).IsRequired();
            producto.Property(p => p.Descripcion).HasMaxLength(Producto.LargoMaximoDescripcion);

            // NOCASE hace que SQLite compare el SKU sin distinguir mayúsculas, así el índice único
            // también rechaza "arr-01" si ya existe "ARR-01". El servicio lo revisa antes y responde 409;
            // el índice es la última defensa de la base.
            producto.Property(p => p.Sku).HasMaxLength(Producto.LargoMaximoSku).IsRequired().UseCollation("NOCASE");
            producto.HasIndex(p => p.Sku).IsUnique();
        });

        // Órdenes de venta (#122). ProductoId no lleva clave foránea a Productos: la línea guarda
        // una copia del nombre y del precio, y la venta se conserva aunque el producto se elimine.
        modelBuilder.Entity<OrdenVenta>(venta =>
        {
            venta.Property(v => v.Cliente).HasMaxLength(OrdenVenta.LargoMaximoCliente);
            venta.HasIndex(v => v.UsuarioId);
            venta.HasMany(v => v.Lineas).WithOne().HasForeignKey(l => l.OrdenVentaId);
        });

        modelBuilder.Entity<LineaVenta>(linea =>
            linea.Property(l => l.NombreProducto).HasMaxLength(Producto.LargoMaximoNombre).IsRequired());
    }
}
