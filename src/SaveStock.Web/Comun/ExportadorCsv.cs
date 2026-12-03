using System.Globalization;
using System.Text;

namespace SaveStock.Web.Comun;

/// <summary>
/// Arma un archivo CSV que Excel abre bien con la configuración regional en español (RF-REP-08).
/// Sin paquetes externos:
/// <list type="bullet">
/// <item>UTF-8 con BOM: sin esos 3 bytes al inicio, Excel lee "Café" como "CafÃ©".</item>
/// <item>Separador <c>;</c>: Excel en español espera punto y coma.</item>
/// <item>Números con cultura invariante y 2 decimales (<c>1234.50</c>): salen igual en cualquier servidor.</item>
/// <item>Un campo que contiene <c>;</c>, comillas o saltos de línea va entre comillas, y sus comillas se duplican.</item>
/// </list>
/// </summary>
public static class ExportadorCsv
{
    public const char Separador = ';';

    /// <summary>Genera los bytes del archivo: la fila de encabezados y después cada fila de datos.</summary>
    public static byte[] Generar(IReadOnlyList<string> encabezados, IEnumerable<IReadOnlyList<string>> filas)
    {
        var texto = new StringBuilder();
        AgregarFila(texto, encabezados);
        foreach (var fila in filas)
        {
            AgregarFila(texto, fila);
        }

        // UTF8Encoding(true) devuelve el BOM (EF BB BF) en GetPreamble.
        var codificacion = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return [.. codificacion.GetPreamble(), .. codificacion.GetBytes(texto.ToString())];
    }

    /// <summary>Un monto o promedio con 2 decimales y punto decimal: 1234.5m → "1234.50".</summary>
    public static string Numero(decimal valor) => valor.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Un número entero (unidades, stock) sin separador de miles.</summary>
    public static string Numero(int valor) => valor.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Si el campo tiene el separador, comillas o un salto de línea, se encierra entre comillas y
    /// cada comilla interna se escribe doble: Dijo "hola" → "Dijo ""hola""".
    /// </summary>
    public static string Escapar(string? campo)
    {
        var valor = campo ?? string.Empty;
        var necesitaComillas = valor.Contains(Separador) || valor.Contains('"') || valor.Contains('\n') || valor.Contains('\r');
        return necesitaComillas ? "\"" + valor.Replace("\"", "\"\"") + "\"" : valor;
    }

    private static void AgregarFila(StringBuilder texto, IReadOnlyList<string> campos)
    {
        texto.AppendJoin(Separador, campos.Select(Escapar));

        // Fin de línea CRLF, el que indica el estándar de CSV (RFC 4180).
        texto.Append("\r\n");
    }
}
