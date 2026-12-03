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
    decimal MontoDop);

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
    /// Convierte el monto en pesos de la orden a dólares con la tasa de ExchangeRate-API.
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
        var montoUsd = Math.Round(orden.MontoDop / pesosPorDolar, 2);
        return Resultado<TotalEnDolaresRespuesta>.Ok(
            new TotalEnDolaresRespuesta(orden.Id, orden.MontoDop, pesosPorDolar, montoUsd, tasa.Valor.FechaActualizacion));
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
    /// </summary>
    public async Task<Resultado<OrdenDeCompraRespuesta>> RecibirAsync(Usuario usuario, int idOrden)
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
        var recibida = await CambiarEstadoAsync(usuario, orden, EstadoOrdenCompra.Recibida);
        if (!recibida.Exito)
        {
            return recibida;
        }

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

    private async Task<Resultado<OrdenDeCompraRespuesta>> CambiarEstadoAsync(Usuario usuario, OrdenDeCompra? orden, EstadoOrdenCompra hacia)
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
        var orden = await _db.OrdenesDeCompra.FindAsync(idOrden);
        var esVisible = orden is not null && (usuario.Rol == Rol.Administrador || orden.CreadaPorUsuarioId == usuario.Id);
        return esVisible ? orden : null;
    }

    private static OrdenDeCompraRespuesta ARespuesta(OrdenDeCompra orden) => new(
        orden.Id, orden.Proveedor, orden.Estado, orden.CreadaPorUsuarioId, orden.FechaCreacion, orden.FechaActualizacion, orden.MontoDop);
}
