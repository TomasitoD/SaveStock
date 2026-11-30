using SaveStock.Core.Comun;

namespace SaveStock.Tests.Unitarias.Reportes;

/// <summary>Conversión de los textos desde/hasta de un reporte en un rango de fechas UTC (RF-REP-05, RD-07).</summary>
public class RangoFechasTests
{
    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public void Crear_DosFechasValidas_HastaSeVuelveElDiaSiguienteParaIncluirloCompleto()
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear("2026-11-01", "2026-11-30");

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), resultado.Valor!.DesdeUtc);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), resultado.Valor.HastaExclusivoUtc);
        Assert.Equal(DateTimeKind.Utc, resultado.Valor.DesdeUtc!.Value.Kind);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-05")]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("  ", null)]
    public void Crear_SinFechas_EsUnRangoSinLimites(string? desde, string? hasta)
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear(desde, hasta);

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Null(resultado.Valor!.DesdeUtc);
        Assert.Null(resultado.Valor.HastaExclusivoUtc);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public void Crear_DesdeIgualAHasta_EsValidoYAbarcaEseDia()
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear("2026-11-30", "2026-11-30");

        // Verificar
        Assert.True(resultado.Exito);
        Assert.Equal(TimeSpan.FromDays(1), resultado.Valor!.HastaExclusivoUtc - resultado.Valor.DesdeUtc);
    }

    [Theory]
    [Trait("Requisito", "RD-07")]
    [InlineData("30-11-2026")]
    [InlineData("2026/11/30")]
    [InlineData("2026-13-01")]
    [InlineData("ayer")]
    public void Crear_DesdeConOtroFormato_DiceQueDesdeEstaMal(string desde)
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear(desde, "2026-11-30");

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(RangoFechas.MensajeDesdeInvalida, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RD-07")]
    public void Crear_HastaConOtroFormato_DiceQueHastaEstaMal()
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear("2026-11-01", "30-11-2026");

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(RangoFechas.MensajeHastaInvalida, resultado.Mensaje);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public void Crear_DesdePosteriorAHasta_EsErrorDeValidacion()
    {
        // Preparar y actuar
        var resultado = RangoFechas.Crear("2026-12-01", "2026-11-01");

        // Verificar
        Assert.Equal(TipoError.Validacion, resultado.TipoError);
        Assert.Equal(RangoFechas.MensajeRangoInvertido, resultado.Mensaje);
    }

    // Hallazgo H1: hasta=9999-12-31 provocaba un 500, porque sumarle un día se salía del rango de DateTime.
    [Fact]
    [Trait("Requisito", "RF-REP-05")]
    public void Crear_HastaElUltimoDiaPosible_EsValidoYNoTieneLimiteSuperior()
    {
        // Preparar
        var ultimoDia = "9999-12-31";

        // Actuar
        var resultado = RangoFechas.Crear("2026-11-01", ultimoDia);

        // Verificar: el último día representable incluido completo es lo mismo que no tener límite.
        Assert.True(resultado.Exito);
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), resultado.Valor!.DesdeUtc);
        Assert.Null(resultado.Valor.HastaExclusivoUtc);
    }
}
