using System.Globalization;
using System.Text;
using SaveStock.Web.Comun;

namespace SaveStock.Tests.Unitarias.Reportes;

/// <summary>El CSV que abre Excel: BOM, punto y coma, comillas y decimales (RF-REP-08).</summary>
public class ExportadorCsvTests
{
    private static string SinBom(byte[] bytes) => Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

    [Fact]
    [Trait("Requisito", "RF-REP-08")]
    public void Generar_EmpiezaConBomDeUtf8()
    {
        // Preparar
        string[] encabezados = ["Producto"];

        // Actuar
        var bytes = ExportadorCsv.Generar(encabezados, []);

        // Verificar: EF BB BF es la marca que le dice a Excel que el archivo es UTF-8.
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Fact]
    [Trait("Requisito", "RF-REP-08")]
    public void Generar_SeparaConPuntoYComaYTerminaCadaFilaConCrLf()
    {
        // Preparar
        string[] encabezados = ["Producto", "Unidades"];
        string[][] filas = [["Café molido", "5"]];

        // Actuar
        var texto = SinBom(ExportadorCsv.Generar(encabezados, filas));

        // Verificar
        Assert.Equal("Producto;Unidades\r\nCafé molido;5\r\n", texto);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-08")]
    [InlineData("Arroz", "Arroz")]
    [InlineData("Caribe; S.A.", "\"Caribe; S.A.\"")]
    [InlineData("Dijo \"hola\"", "\"Dijo \"\"hola\"\"\"")]
    [InlineData("línea 1\nlínea 2", "\"línea 1\nlínea 2\"")]
    [InlineData("", "")]
    public void Escapar_EncierraEntreComillasSoloLoQueLoNecesita(string campo, string esperado)
    {
        // Actuar
        var resultado = ExportadorCsv.Escapar(campo);

        // Verificar
        Assert.Equal(esperado, resultado);
    }

    [Theory]
    [Trait("Requisito", "RF-REP-08")]
    [InlineData("1234.5", "1234.50")]
    [InlineData("0", "0.00")]
    [InlineData("-200.456", "-200.46")]
    public void Numero_UsaPuntoDecimalYDosDecimales(string valor, string esperado)
    {
        // Preparar
        var monto = decimal.Parse(valor, CultureInfo.InvariantCulture);

        // Actuar
        var texto = ExportadorCsv.Numero(monto);

        // Verificar
        Assert.Equal(esperado, texto);
    }
}
