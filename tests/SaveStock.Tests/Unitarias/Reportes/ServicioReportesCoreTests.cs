using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Datos;
using SaveStock.Core.GestionPermisos;
using SaveStock.Core.Reportes;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Reportes;

/// <summary>
/// Reporte de solicitudes de permiso por estado contra una base SQLite en memoria, sin levantar la
/// web (RD-12). Cada prueba crea su base y fija a mano la fecha de creación de cada solicitud.
/// </summary>
public sealed class ServicioReportesCoreTests : IDisposable
{
    private static readonly DateTime QuinceDeNoviembre = new(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime QuinceDeOctubre = new(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly BaseDatosEnMemoria _bd = new();
    private readonly RelojFalso _reloj = new();
    private readonly List<CoreDbContext> _contextos = [];

    public void Dispose()
    {
        foreach (var contexto in _contextos)
        {
            contexto.Dispose();
        }

        _bd.Dispose();
    }

    private ServicioReportesCore NuevoServicio()
    {
        var contexto = _bd.CrearContexto();
        _contextos.Add(contexto);
        return new ServicioReportesCore(contexto);
    }

    /// <summary>Rango a partir de los textos de la petición; la prueba falla si el rango no es válido.</summary>
    private static RangoFechas Rango(string? desde, string? hasta)
    {
        var rango = RangoFechas.Crear(desde, hasta);
        Assert.True(rango.Exito, rango.Mensaje);
        return rango.Valor!;
    }

    /// <summary>
    /// Guarda una solicitud creada en la fecha indicada y la lleva al estado pedido con la máquina de
    /// estados (el estado no se puede asignar directo, RD-04).
    /// </summary>
    private async Task CrearSolicitudAsync(Usuario solicitante, Usuario administrador, EstadoSolicitudPermiso estado, DateTime fechaCreacion)
    {
        var solicitud = new SolicitudPermiso
        {
            SolicitanteId = solicitante.Id,
            Permiso = PermisoSolicitable.VerListadoUsuarios,
            FechaCreacion = fechaCreacion,
        };

        if (estado == EstadoSolicitudPermiso.Aplicada)
        {
            MaquinaEstadosSolicitudPermiso.Aplicar(solicitud, EstadoSolicitudPermiso.Aprobada, EjecutorTransicion.Administrador, _reloj, administrador.Id);
            MaquinaEstadosSolicitudPermiso.Aplicar(solicitud, EstadoSolicitudPermiso.Aplicada, EjecutorTransicion.Sistema, _reloj);
        }
        else if (estado == EstadoSolicitudPermiso.Rechazada)
        {
            MaquinaEstadosSolicitudPermiso.Aplicar(solicitud, EstadoSolicitudPermiso.Rechazada, EjecutorTransicion.Administrador, _reloj, administrador.Id, "No corresponde.");
        }

        Assert.Equal(estado, solicitud.Estado);

        using var db = _bd.CrearContexto();
        db.SolicitudesPermiso.Add(solicitud);
        await db.SaveChangesAsync();
    }

    /// <summary>Los datos de CR-01: 5 solicitudes de noviembre, 2 de ellas de luis.</summary>
    private async Task<(Usuario Admin, Usuario Luis, Usuario Marta)> CrearDatosDeNoviembreAsync()
    {
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        var marta = await _bd.CrearUsuarioAsync("marta@example.com");

        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Pendiente, QuinceDeNoviembre);
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Aplicada, QuinceDeNoviembre);
        await CrearSolicitudAsync(marta, admin, EstadoSolicitudPermiso.Pendiente, QuinceDeNoviembre);
        await CrearSolicitudAsync(marta, admin, EstadoSolicitudPermiso.Aplicada, QuinceDeNoviembre);
        await CrearSolicitudAsync(marta, admin, EstadoSolicitudPermiso.Rechazada, QuinceDeNoviembre);
        return (admin, luis, marta);
    }

    private static int CantidadDe(ReporteSolicitudesPorEstado reporte, EstadoSolicitudPermiso estado) =>
        reporte.PorEstado.Single(fila => fila.Estado == estado).Cantidad;

    [Fact]
    [Trait("Requisito", "RF-REP-01")]
    public async Task SolicitudesPorEstado_Administrador_DevuelveUnElementoPorEstadoYElTotal()
    {
        // Preparar
        var (admin, _, _) = await CrearDatosDeNoviembreAsync();

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango("2026-11-01", "2026-11-30"));

        // Verificar: 3 filas para 5 registros (CR-01).
        Assert.Equal(3, reporte.PorEstado.Count);
        Assert.Equal(2, CantidadDe(reporte, EstadoSolicitudPermiso.Pendiente));
        Assert.Equal(2, CantidadDe(reporte, EstadoSolicitudPermiso.Aplicada));
        Assert.Equal(1, CantidadDe(reporte, EstadoSolicitudPermiso.Rechazada));
        Assert.Equal(5, reporte.Total);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-03")]
    public async Task SolicitudesPorEstado_EstadoSinSolicitudes_NoApareceEnElReporte()
    {
        // Preparar
        var (admin, _, _) = await CrearDatosDeNoviembreAsync();

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(admin, RangoFechas.Todo);

        // Verificar: ninguna quedó en Aprobada (el sistema la pasa enseguida a Aplicada).
        Assert.DoesNotContain(reporte.PorEstado, fila => fila.Estado == EstadoSolicitudPermiso.Aprobada);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-04")]
    public async Task SolicitudesPorEstado_Estandar_CuentaSoloSusSolicitudes()
    {
        // Preparar
        var (_, luis, _) = await CrearDatosDeNoviembreAsync();

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(luis, Rango("2026-11-01", "2026-11-30"));

        // Verificar: sus 2 solicitudes (1 Pendiente y 1 Aplicada) y nada de marta (CR-03).
        Assert.Equal(2, reporte.Total);
        Assert.Equal(1, CantidadDe(reporte, EstadoSolicitudPermiso.Pendiente));
        Assert.Equal(1, CantidadDe(reporte, EstadoSolicitudPermiso.Aplicada));
        Assert.DoesNotContain(reporte.PorEstado, fila => fila.Estado == EstadoSolicitudPermiso.Rechazada);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public async Task SolicitudesPorEstado_DosRangosDistintos_CuentanSoloLosRegistrosDeCadaRango()
    {
        // Preparar: 2 solicitudes de octubre además de las 5 de noviembre (CR-04).
        var (admin, luis, _) = await CrearDatosDeNoviembreAsync();
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Pendiente, QuinceDeOctubre);
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Rechazada, QuinceDeOctubre);

        // Actuar
        var octubre = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango("2026-10-01", "2026-10-31"));
        var noviembre = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango("2026-11-01", "2026-11-30"));

        // Verificar
        Assert.Equal(2, octubre.Total);
        Assert.Equal(1, CantidadDe(octubre, EstadoSolicitudPermiso.Pendiente));
        Assert.Equal(1, CantidadDe(octubre, EstadoSolicitudPermiso.Rechazada));
        Assert.Equal(5, noviembre.Total);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public async Task SolicitudesPorEstado_SinFechas_AbarcaTodo()
    {
        // Preparar
        var (admin, luis, _) = await CrearDatosDeNoviembreAsync();
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Pendiente, QuinceDeOctubre);

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango(null, null));

        // Verificar
        Assert.Equal(6, reporte.Total);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-05")]
    [InlineData("2026-11-30", 1)]
    [InlineData("2026-11-29", 0)]
    public async Task SolicitudesPorEstado_CreadaElUltimoDiaALas2330_SeCuentaSoloSiHastaIncluyeEseDia(string hasta, int esperadas)
    {
        // Preparar (CR-05)
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Pendiente, new DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc));

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango("2026-11-01", hasta));

        // Verificar
        Assert.Equal(esperadas, reporte.Total);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public async Task SolicitudesPorEstado_CreadaJustoALaMedianocheDeDesde_SeCuenta()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@example.com", rol: Rol.Administrador);
        var luis = await _bd.CrearUsuarioAsync("luis@example.com");
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Pendiente, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        await CrearSolicitudAsync(luis, admin, EstadoSolicitudPermiso.Rechazada, new DateTime(2026, 10, 31, 23, 59, 59, DateTimeKind.Utc));

        // Actuar
        var reporte = await NuevoServicio().SolicitudesPorEstadoAsync(admin, Rango("2026-11-01", null));

        // Verificar
        Assert.Equal(1, reporte.Total);
        Assert.Equal(1, CantidadDe(reporte, EstadoSolicitudPermiso.Pendiente));
    }
}
