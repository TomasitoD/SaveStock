using Microsoft.EntityFrameworkCore;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.GestionPermisos;
using SaveStock.Core.Notificaciones;
using SaveStock.Inventario.Datos;
using SaveStock.Inventario.TasaDeCambio;

namespace SaveStock.Inventario.OrdenesDeCompra;

/// <summary>Lo que se muestra de una orden de compra.</summary>
public record OrdenDeCompraRespuesta(
    int Id,
    string Proveedor,
    EstadoOrdenCompra Estado,
    int CreadaPorUsuarioId,
    DateTime FechaCreacion,
    DateTime FechaActualizacion,
    decimal MontoDop,
    int? ProveedorId,
    decimal? MontoRecibidoDop,
    IReadOnlyList<LineaOrdenCompraRespuesta> Lineas);

/// <summary>Una línea de la orden con lo pedido, lo recibido y sus subtotales.</summary>
public record LineaOrdenCompraRespuesta(
    int ProductoId,
    string NombreProducto,
    decimal CostoUnitarioDop,
    int CantidadSolicitada,
    int? CantidadRecibida,
    decimal SubtotalSolicitadoDop,
    decimal? SubtotalRecibidoDop);

/// <summary>Un producto que se pide al crear una orden (RF-NEG-17).</summary>
public record LineaPedida(int? ProductoId, int? Cantidad);

/// <summary>Lo que realmente llegó de un producto al recibir una orden (RF-NEG-18).</summary>
public record LineaRecibida(int? ProductoId, int? CantidadRecibida);

/// <summary>Total de una orden convertido a dólares con la tasa del día.</summary>
public record TotalEnDolaresRespuesta(int OrdenId, decimal MontoDop, decimal PesosPorDolar, decimal MontoUsd, string FechaTasa);

/// <summary>
/// Operaciones de las órdenes de compra (RF-NEG-02). Los cambios de estado los decide solo
/// <see cref="MaquinaEstadosOrdenCompra"/> (RD-04). Un Estándar trabaja con sus propias órdenes;
/// un Administrador, con todas.
/// </summary>
public class ServicioOrdenesCompra
{
    public const string MensajeOrdenNoExiste = "No existe una orden de compra con ese id.";
    public const string MensajeMontoNegativo = "El monto no puede ser negativo.";
    public const string MensajeOrdenCambio = "La orden cambió mientras se procesaba la operación. Consúltala e inténtalo de nuevo.";
    public const string MensajeNecesitaPermiso = "Necesitas el permiso RecibirOrdenesDeCompra aprobado para recibir órdenes.";

    // Proveedores y recepción real (#121)
    public const string MensajeProveedorNoExiste = "No existe un proveedor con ese id.";
    public const string MensajeSinLineas = "La orden necesita al menos un producto.";
    public const string MensajeProductoNoOfrecido = "El proveedor no ofrece uno de los productos pedidos.";
    public const string MensajeCantidadInvalida = "La cantidad de cada producto debe ser mayor que 0.";
    public const string MensajeProductoRepetido = "Un producto aparece más de una vez en la orden.";
    public const string MensajeProductoNoEstaEnOrden = "Uno de los productos recibidos no está en la orden.";
    public const string MensajeRecibidaInvalida = "Lo recibido de cada producto debe estar entre 0 y lo pedido.";

    // Notificaciones (#70)
    public const string TituloOrdenRecibida = "Orden de compra recibida";

    private readonly InventarioDbContext _db;
    private readonly ServicioGestionPermisos _gestionPermisos;
    private readonly IReloj _reloj;
    private readonly ITasaDeCambio _tasaDeCambio;
    private readonly ServicioNotificaciones _notificaciones;

    public ServicioOrdenesCompra(
        InventarioDbContext db,
        ServicioGestionPermisos gestionPermisos,
        IReloj reloj,
        ITasaDeCambio tasaDeCambio,
        ServicioNotificaciones notificaciones)
    {
        _db = db;
        _gestionPermisos = gestionPermisos;
        _reloj = reloj;
        _tasaDeCambio = tasaDeCambio;
        _notificaciones = notificaciones;
    }

    /// <summary>
    /// RF-NEG-17: crea una orden en Borrador eligiendo un proveedor del catálogo y cuántas unidades
    /// de sus productos se piden. Quien pide no escribe precios: el costo de cada línea se copia de
    /// lo que ofrece el proveedor y el monto de la orden es la suma de cantidad por costo.
    /// </summary>
    public async Task<Resultado<OrdenDeCompraRespuesta>> CrearConLineasAsync(Usuario usuario, int? idProveedor, IReadOnlyList<LineaPedida>? lineas)
    {
        var proveedor = idProveedor is null
            ? null
            : await _db.Proveedores.Include(p => p.Productos).FirstOrDefaultAsync(p => p.Id == idProveedor);
        if (proveedor is null)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeProveedorNoExiste);
        }

        if (lineas is null || lineas.Count == 0)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeSinLineas);
        }

        if (lineas.Any(l => l.Cantidad is null || l.Cantidad <= 0))
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeCantidadInvalida);
        }

        if (lineas.Select(l => l.ProductoId).Distinct().Count() != lineas.Count)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeProductoRepetido);
        }

        var ahora = _reloj.AhoraUtc;
        var orden = new OrdenDeCompra
        {
            Proveedor = proveedor.Nombre,
            ProveedorId = proveedor.Id,
            CreadaPorUsuarioId = usuario.Id,
            FechaCreacion = ahora,
            FechaActualizacion = ahora,
        };

        foreach (var linea in lineas)
        {
            var oferta = proveedor.Productos.FirstOrDefault(o => o.ProductoId == linea.ProductoId);
            var producto = oferta is null ? null : await _db.Productos.FindAsync(oferta.ProductoId);
            if (oferta is null || producto is null)
            {
                return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeProductoNoOfrecido);
            }

            orden.Lineas.Add(new LineaOrdenCompra
            {
                ProductoId = producto.Id,
                NombreProducto = producto.Nombre,
                CostoUnitarioDop = oferta.CostoDop,
                CantidadSolicitada = linea.Cantidad!.Value,
            });
        }

        orden.MontoDop = orden.Lineas.Sum(l => l.CantidadSolicitada * l.CostoUnitarioDop);

        _db.OrdenesDeCompra.Add(orden);
        await _db.SaveChangesAsync();
        return Resultado<OrdenDeCompraRespuesta>.Ok(ARespuesta(orden));
    }

    /// <summary>
    /// Formato anterior (legado, antes de #121): crea una orden sin líneas con el proveedor escrito
    /// a mano y un monto opcional. Se mantiene para no romper a los clientes y pruebas existentes;
    /// una orden así no tiene productos y al recibirla no cambia el stock.
    /// Crea una orden en Borrador. El proveedor es obligatorio; el monto en pesos es opcional
    /// (si no se envía queda en 0) y no puede ser negativo (RD-07).
    /// </summary>
    public async Task<Resultado<OrdenDeCompraRespuesta>> CrearAsync(Usuario usuario, string? proveedor, decimal? montoDop = null)
    {
        var validacion = ValidadorEntrada.ValidarTextoObligatorio(proveedor, "proveedor", OrdenDeCompra.LargoMaximoProveedor);
        if (!validacion.Exito)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(validacion.TipoError, validacion.Mensaje);
        }

        var monto = montoDop ?? 0m;
        if (monto < 0)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Validacion, MensajeMontoNegativo);
        }

        var ahora = _reloj.AhoraUtc;
        var orden = new OrdenDeCompra
        {
            Proveedor = proveedor!.Trim(),
            MontoDop = monto,
            CreadaPorUsuarioId = usuario.Id,
            FechaCreacion = ahora,
            FechaActualizacion = ahora,
        };

        _db.OrdenesDeCompra.Add(orden);
        await _db.SaveChangesAsync();
        return Resultado<OrdenDeCompraRespuesta>.Ok(ARespuesta(orden));
    }

    /// <summary>Un Administrador ve todas las órdenes; un Estándar, solo las suyas.</summary>
    public async Task<IReadOnlyList<OrdenDeCompraRespuesta>> ListarAsync(Usuario usuario)
    {
        var ordenes = await _db.OrdenesDeCompra
            .AsNoTracking()
            .Include(o => o.Lineas)
            .Where(o => usuario.Rol == Rol.Administrador || o.CreadaPorUsuarioId == usuario.Id)
            .OrderBy(o => o.Id)
            .ToListAsync();

        return ordenes.Select(ARespuesta).ToList();
    }

    public async Task<Resultado<OrdenDeCompraRespuesta>> ConsultarAsync(Usuario usuario, int idOrden)
    {
        var orden = await BuscarVisibleAsync(usuario, idOrden);
        return orden is null
            ? Resultado<OrdenDeCompraRespuesta>.Error(TipoError.NoEncontrado, MensajeOrdenNoExiste)
            : Resultado<OrdenDeCompraRespuesta>.Ok(ARespuesta(orden));
    }

    /// <summary>
    /// Convierte el monto en pesos de la orden a dólares con la tasa de ExchangeRate-API. Si la orden ya
    /// se recibió, se convierte lo que se paga (el monto recibido, RF-NEG-19); si no, lo pedido.
    /// Solo lee la orden: si la API falla, devuelve su rechazo (RD-07, RD-08) y la orden no cambia.
    /// </summary>
    public async Task<Resultado<TotalEnDolaresRespuesta>> TotalEnDolaresAsync(Usuario usuario, int idOrden)
    {
        var orden = await BuscarVisibleAsync(usuario, idOrden);
        if (orden is null)
        {
            return Resultado<TotalEnDolaresRespuesta>.Error(TipoError.NoEncontrado, MensajeOrdenNoExiste);
        }

        var tasa = await _tasaDeCambio.ObtenerUsdDopAsync();
        if (!tasa.Exito)
        {
            return Resultado<TotalEnDolaresRespuesta>.Error(tasa.TipoError, tasa.Mensaje);
        }

        var pesosPorDolar = tasa.Valor!.PesosPorDolar;
        var montoDop = orden.MontoRecibidoDop ?? orden.MontoDop;
        var montoUsd = Math.Round(montoDop / pesosPorDolar, 2);
        return Resultado<TotalEnDolaresRespuesta>.Ok(
            new TotalEnDolaresRespuesta(orden.Id, montoDop, pesosPorDolar, montoUsd, tasa.Valor.FechaActualizacion));
    }

    public async Task<Resultado<OrdenDeCompraRespuesta>> EnviarAsync(Usuario usuario, int idOrden)
    {
        var orden = await BuscarVisibleAsync(usuario, idOrden);
        return await CambiarEstadoAsync(usuario, orden, EstadoOrdenCompra.Enviada);
    }

    public async Task<Resultado<OrdenDeCompraRespuesta>> CancelarAsync(Usuario usuario, int idOrden)
    {
        var orden = await BuscarVisibleAsync(usuario, idOrden);
        return await CambiarEstadoAsync(usuario, orden, EstadoOrdenCompra.Cancelada);
    }

    /// <summary>
    /// Registra que llegó la mercancía. Un Estándar necesita que Gestión de permisos le haya
    /// concedido RecibirOrdenesDeCompra (si no, 403) y solo recibe sus propias órdenes: una ajena
    /// responde 404, igual que al consultarla, enviarla o cancelarla. El Administrador recibe
    /// cualquiera. Si se recibe, se avisa a quien creó la orden (RF-NOT-03).
    ///
    /// RF-NEG-18 y RF-NEG-19: en <paramref name="recibidas"/> se indica lo que realmente llegó de cada
    /// producto (entre 0 y lo pedido); un producto que no se indica llegó completo. En la misma
    /// transacción que el cambio de estado se guarda lo recibido por línea, se suma al stock (con un
    /// UPDATE atómico, como las ventas) y se calcula el monto a pagar. Si llegó menos, la orden igual queda Recibida y la diferencia queda
    /// en la línea (pedido contra recibido).
    /// </summary>
    public async Task<Resultado<OrdenDeCompraRespuesta>> RecibirAsync(Usuario usuario, int idOrden, IReadOnlyList<LineaRecibida>? recibidas = null)
    {
        // Primero el permiso: sin él no se lee la orden, así no se revela si existe o no.
        if (usuario.Rol != Rol.Administrador)
        {
            var permisos = await _gestionPermisos.ListarPermisosOtorgadosAsync(usuario.Id);
            if (!permisos.Contains(PermisoSolicitable.RecibirOrdenesDeCompra))
            {
                return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Prohibido, MensajeNecesitaPermiso);
            }
        }

        var orden = await BuscarVisibleAsync(usuario, idOrden);
        if (orden is null)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.NoEncontrado, MensajeOrdenNoExiste);
        }

        // Se valida todo lo recibido antes de tocar nada: si algo está mal, la orden y el stock no cambian.
        var cantidades = CalcularRecibido(orden, recibidas ?? []);
        if (!cantidades.Exito)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(cantidades.TipoError, cantidades.Mensaje);
        }

        // Una transacción explícita junta la suma al stock y el cambio de estado: o se guardan los dos o
        // ninguno. Si el token de concurrencia de Estado rechaza el cambio (409), se deshace también el stock.
        await using var transaccion = await _db.Database.BeginTransactionAsync();

        var recibida = await CambiarEstadoAsync(usuario, orden, EstadoOrdenCompra.Recibida, async () =>
        {
            foreach (var linea in orden.Lineas)
            {
                var cantidadRecibida = cantidades.Valor![linea.ProductoId];
                linea.CantidadRecibida = cantidadRecibida;

                // El stock se suma en la base con un UPDATE atómico (Stock = Stock + n), igual que las
                // ventas lo restan. Así no se usa un valor leído antes: si una venta descontó stock entre
                // la lectura y el guardado, no se pierde ese descuento. Si el producto ya no está en el
                // catálogo, el UPDATE no afecta ninguna fila.
                await _db.Productos
                    .Where(p => p.Id == linea.ProductoId)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock + cantidadRecibida));
            }

            if (orden.Lineas.Count > 0)
            {
                orden.MontoRecibidoDop = orden.Lineas.Sum(l => l.CantidadRecibida!.Value * l.CostoUnitarioDop);
            }
        });
        if (!recibida.Exito)
        {
            await transaccion.RollbackAsync();
            return recibida;
        }

        await transaccion.CommitAsync();

        // RF-NOT-03: el cambio de estado ya quedó guardado en la base del inventario; ahora se avisa
        // a quien creó la orden. La notificación vive en la base del Core, que el inventario usa a
        // través del servicio (el Core no conoce al inventario, RD-03).
        var respuesta = recibida.Valor!;
        await _notificaciones.NotificarAsync(
            respuesta.CreadaPorUsuarioId,
            TituloOrdenRecibida,
            $"La orden de compra número {respuesta.Id} del proveedor {respuesta.Proveedor} fue recibida.");

        return recibida;
    }

    /// <summary>
    /// Cuántas unidades llegaron de cada producto de la orden (RF-NEG-18): lo indicado en
    /// <paramref name="recibidas"/> o, si no se indicó, lo pedido. Rechaza productos que no están en la
    /// orden, repetidos o cantidades fuera de 0..pedido.
    /// </summary>
    private static Resultado<Dictionary<int, int>> CalcularRecibido(OrdenDeCompra orden, IReadOnlyList<LineaRecibida> recibidas)
    {
        if (recibidas.Select(r => r.ProductoId).Distinct().Count() != recibidas.Count)
        {
            return Resultado<Dictionary<int, int>>.Error(TipoError.Validacion, MensajeProductoRepetido);
        }

        var cantidades = orden.Lineas.ToDictionary(l => l.ProductoId, l => l.CantidadSolicitada);
        foreach (var recibida in recibidas)
        {
            var linea = orden.Lineas.FirstOrDefault(l => l.ProductoId == recibida.ProductoId);
            if (linea is null)
            {
                return Resultado<Dictionary<int, int>>.Error(TipoError.Validacion, MensajeProductoNoEstaEnOrden);
            }

            if (recibida.CantidadRecibida is null || recibida.CantidadRecibida < 0 || recibida.CantidadRecibida > linea.CantidadSolicitada)
            {
                return Resultado<Dictionary<int, int>>.Error(TipoError.Validacion, MensajeRecibidaInvalida);
            }

            cantidades[linea.ProductoId] = recibida.CantidadRecibida.Value;
        }

        return Resultado<Dictionary<int, int>>.Ok(cantidades);
    }

    /// <summary>
    /// Aplica el cambio de estado con la máquina y lo guarda. <paramref name="cambiosExtra"/> se ejecuta
    /// solo si la máquina acepta el cambio, y lo que modifica se guarda en el mismo SaveChanges.
    /// </summary>
    private async Task<Resultado<OrdenDeCompraRespuesta>> CambiarEstadoAsync(
        Usuario usuario, OrdenDeCompra? orden, EstadoOrdenCompra hacia, Func<Task>? cambiosExtra = null)
    {
        if (orden is null)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.NoEncontrado, MensajeOrdenNoExiste);
        }

        var cambio = MaquinaEstadosOrdenCompra.Aplicar(orden, hacia, usuario.Rol, _reloj);
        if (!cambio.Exito)
        {
            return Resultado<OrdenDeCompraRespuesta>.Error(cambio.TipoError, cambio.Mensaje);
        }

        if (cambiosExtra is not null)
        {
            await cambiosExtra();
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Otra petición cambió el estado de esta orden después de que la leímos (RD-04).
            // El UPDATE no afectó ninguna fila, así que en la base gana el primer cambio y este no se aplica.
            return Resultado<OrdenDeCompraRespuesta>.Error(TipoError.Conflicto, MensajeOrdenCambio);
        }

        return Resultado<OrdenDeCompraRespuesta>.Ok(ARespuesta(orden));
    }

    /// <summary>La orden si el usuario puede trabajar con ella; si no, null, igual que si no existiera.</summary>
    private async Task<OrdenDeCompra?> BuscarVisibleAsync(Usuario usuario, int idOrden)
    {
        var orden = await _db.OrdenesDeCompra.Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == idOrden);
        var esVisible = orden is not null && (usuario.Rol == Rol.Administrador || orden.CreadaPorUsuarioId == usuario.Id);
        return esVisible ? orden : null;
    }

    private static OrdenDeCompraRespuesta ARespuesta(OrdenDeCompra orden) => new(
        orden.Id,
        orden.Proveedor,
        orden.Estado,
        orden.CreadaPorUsuarioId,
        orden.FechaCreacion,
        orden.FechaActualizacion,
        orden.MontoDop,
        orden.ProveedorId,
        orden.MontoRecibidoDop,
        LineasARespuesta(orden.Lineas));

    /// <summary>
    /// Las líneas con sus subtotales (cantidad por costo copiado). Sin líneas (formato anterior) se usa
    /// siempre el mismo arreglo vacío, así dos respuestas de la misma orden siguen siendo iguales al compararlas.
    /// </summary>
    private static IReadOnlyList<LineaOrdenCompraRespuesta> LineasARespuesta(List<LineaOrdenCompra> lineas) =>
        lineas.Count == 0
            ? Array.Empty<LineaOrdenCompraRespuesta>()
            : lineas
            .OrderBy(l => l.Id)
            .Select(l => new LineaOrdenCompraRespuesta(
                l.ProductoId,
                l.NombreProducto,
                l.CostoUnitarioDop,
                l.CantidadSolicitada,
                l.CantidadRecibida,
                l.CantidadSolicitada * l.CostoUnitarioDop,
                l.CantidadRecibida * l.CostoUnitarioDop))
            .ToList();
}
