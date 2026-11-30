using System.Reflection;
using System.Runtime.CompilerServices;
using SaveStock.Core.Auditoria;
using SaveStock.Core.Comun;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Tests.Apoyo;

namespace SaveStock.Tests.Unitarias.Auditoria;

/// <summary>
/// Consulta del historial con sus filtros (RF-AUD-07) y que no se pueda editar ni borrar (RF-AUD-06).
/// Cada prueba tiene su propia base en memoria (RD-12).
/// </summary>
public sealed class ServicioAuditoriaTests : IDisposable
{
    private readonly BaseDatosEnMemoria _bd = new();
    private readonly RelojFalso _reloj = new();

    public void Dispose() => _bd.Dispose();

    private static DateTime Utc(int mes, int dia, int hora = 0, int minuto = 0, int segundo = 0) =>
        new(2026, mes, dia, hora, minuto, segundo, DateTimeKind.Utc);

    /// <summary>Guarda un registro con la fecha indicada, como lo haría cualquier servicio auditado.</summary>
    private async Task RegistrarAsync(Usuario actor, string entidad, int entidadId, DateTime fecha)
    {
        _reloj.AhoraUtc = fecha;
        using var db = _bd.CrearContexto();
        new ServicioAuditoria(db, _reloj).Registrar(actor, AccionAuditoria.CambiarRol, entidad, entidadId, new { Rol = "Estandar" }, new { Rol = "Administrador" });
        await db.SaveChangesAsync();
    }

    private async Task<Resultado<IReadOnlyList<RegistroAuditoriaRespuesta>>> ListarAsync(int? usuarioId = null, string? entidad = null, string? desde = null, string? hasta = null)
    {
        using var db = _bd.CrearContexto();
        return await new ServicioAuditoria(db, _reloj).ListarAsync(usuarioId, entidad, RangoFechas.Crear(desde, hasta).Valor!);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-01")]
    public async Task Listar_DevuelveTodosLosCamposDelRegistro()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 7, Utc(11, 20, 9, 30));

        // Actuar
        var resultado = await ListarAsync();

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(resultado.Valor!);
        Assert.True(registro.Id > 0);
        Assert.Equal(admin.Id, registro.UsuarioId);
        Assert.Equal("admin@negocio.com", registro.UsuarioCorreo);
        Assert.Equal(AccionAuditoria.CambiarRol, registro.Accion);
        Assert.Equal(EntidadAuditada.Usuario, registro.Entidad);
        Assert.Equal(7, registro.EntidadId);
        Assert.Equal(Utc(11, 20, 9, 30), registro.Fecha);
        Assert.Equal(DateTimeKind.Utc, registro.Fecha.Kind);
        Assert.Equal("""{"Rol":"Estandar"}""", registro.ValorAnterior);
        Assert.Equal("""{"Rol":"Administrador"}""", registro.ValorNuevo);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-01")]
    public async Task Registrar_SinValorAnteriorNiNuevo_GuardaObjetosVacios()
    {
        // Preparar
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        using var db = _bd.CrearContexto();

        // Actuar
        new ServicioAuditoria(db, _reloj).Registrar(ana, AccionAuditoria.SubirDocumento, EntidadAuditada.Documento, 1, anterior: null, nuevo: null);
        await db.SaveChangesAsync();

        // Verificar
        var registro = Assert.Single((await ListarAsync()).Valor!);
        Assert.Equal("{}", registro.ValorAnterior);
        Assert.Equal("{}", registro.ValorNuevo);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Listar_SinFiltros_DevuelveTodoDelMasNuevoAlMasViejo()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 1, Utc(11, 10));
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 2, Utc(11, 12));
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 3, Utc(11, 11));

        // Actuar
        var resultado = await ListarAsync();

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal([2, 3, 1], resultado.Valor!.Select(r => r.EntidadId));
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Listar_PorUsuario_SoloDevuelveLoQueHizoEseUsuario()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 1, Utc(11, 10));
        await RegistrarAsync(ana, EntidadAuditada.Documento, 2, Utc(11, 11));
        await RegistrarAsync(admin, EntidadAuditada.SolicitudPermiso, 3, Utc(11, 12));

        // Actuar
        var resultado = await ListarAsync(usuarioId: admin.Id);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal([3, 1], resultado.Valor!.Select(r => r.EntidadId));
        Assert.All(resultado.Valor!, r => Assert.Equal(admin.Id, r.UsuarioId));
    }

    [Theory]
    [InlineData("Documento")]
    [InlineData("documento")]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Listar_PorEntidad_SoloDevuelveEsaEntidad(string entidad)
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 1, Utc(11, 10));
        await RegistrarAsync(admin, EntidadAuditada.Documento, 2, Utc(11, 11));
        await RegistrarAsync(admin, EntidadAuditada.SolicitudPermiso, 3, Utc(11, 12));

        // Actuar
        var resultado = await ListarAsync(entidad: entidad);

        // Verificar
        Assert.True(resultado.Exito);
        var registro = Assert.Single(resultado.Valor!);
        Assert.Equal(EntidadAuditada.Documento, registro.Entidad);
        Assert.Equal(2, registro.EntidadId);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Listar_PorRango_IncluyeElPrimerYElUltimoDiaCompletos()
    {
        // Preparar: rango del 10 al 20 de noviembre.
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 1, Utc(11, 9, 23, 59, 59)); // Un segundo antes del rango.
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 2, Utc(11, 10, 0, 0, 0)); // Primer instante del día "desde".
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 3, Utc(11, 15, 12, 0, 0));
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 4, Utc(11, 20, 23, 59, 59)); // Último segundo del día "hasta".
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 5, Utc(11, 21, 0, 0, 0)); // Ya es el día siguiente.

        // Actuar
        var resultado = await ListarAsync(desde: "2026-11-10", hasta: "2026-11-20");

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal([4, 3, 2], resultado.Valor!.Select(r => r.EntidadId));
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-07")]
    public async Task Listar_ConTodosLosFiltrosALaVez_LosCombina()
    {
        // Preparar
        var admin = await _bd.CrearUsuarioAsync("admin@negocio.com", rol: Rol.Administrador);
        var ana = await _bd.CrearUsuarioAsync("ana@negocio.com");
        await RegistrarAsync(admin, EntidadAuditada.Usuario, 1, Utc(11, 20));
        await RegistrarAsync(ana, EntidadAuditada.Documento, 2, Utc(11, 20));
        await RegistrarAsync(ana, EntidadAuditada.Documento, 3, Utc(11, 25));
        await RegistrarAsync(ana, EntidadAuditada.Usuario, 4, Utc(11, 20));

        // Actuar
        var resultado = await ListarAsync(usuarioId: ana.Id, entidad: "Documento", desde: "2026-11-20", hasta: "2026-11-20");

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(2, Assert.Single(resultado.Valor!).EntidadId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [Trait("Requisito", "RD-07")]
    public async Task Listar_UsuarioIdNoPositivo_EsErrorDeValidacion(int usuarioId)
    {
        // Actuar
        var resultado = await ListarAsync(usuarioId: usuarioId);

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioAuditoria.MensajeUsuarioInvalido, resultado.Mensaje);
    }

    [Theory]
    [InlineData("OrdenDeCompra")] // Las entidades de Inventario no se auditan en el Core (RD-03).
    [InlineData("Usuarios")]
    [Trait("Requisito", "RD-07")]
    public async Task Listar_EntidadQueNoSeAudita_EsErrorDeValidacion(string entidad)
    {
        // Actuar
        var resultado = await ListarAsync(entidad: entidad);

        // Verificar
        Assert.False(resultado.Exito);
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(ServicioAuditoria.MensajeEntidadInvalida, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-06")]
    public void RegistroAuditoria_SusPropiedadesSoloSeAsignanAlCrearlo()
    {
        // Preparar
        var propiedades = typeof(RegistroAuditoria).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        // Actuar
        var conSetterNormal = propiedades
            .Where(p => p.SetMethod is not null
                && !p.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)))
            .Select(p => p.Name)
            .ToList();

        // Verificar
        Assert.NotEmpty(propiedades);
        Assert.Empty(conSetterNormal);
    }

    [Fact]
    [Trait("Requisito", "RF-AUD-06")]
    public void ServicioAuditoria_SoloOfreceRegistrarYConsultar()
    {
        // Preparar y actuar
        var metodos = typeof(ServicioAuditoria)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .Order()
            .ToList();

        // Verificar: ninguna operación de edición ni de borrado.
        Assert.Equal([nameof(ServicioAuditoria.ListarAsync), nameof(ServicioAuditoria.Registrar)], metodos);
    }
}
