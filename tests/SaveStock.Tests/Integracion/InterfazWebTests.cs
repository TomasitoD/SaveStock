using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Interfaz web en /app (#100): archivos estáticos que consumen la API. Las páginas Razor siguen en "/".
/// </summary>
public class InterfazWebTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public InterfazWebTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private HttpClient NuevoCliente() =>
        _fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task App_sin_barra_final_redirige_a_app_con_barra()
    {
        // Preparar
        var cliente = NuevoCliente();

        // Actuar
        var respuesta = await cliente.GetAsync("/app");

        // Verificar
        Assert.True(respuesta.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently);
        Assert.EndsWith("/app/", respuesta.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task App_con_barra_final_entrega_la_pagina_de_la_interfaz_sin_sesion()
    {
        // Preparar
        var cliente = NuevoCliente();

        // Actuar
        var respuesta = await cliente.GetAsync("/app/");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("text/html", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Contains("/app/js/app.js", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_raiz_sigue_siendo_la_pagina_razor_de_inicio()
    {
        // Preparar
        var cliente = NuevoCliente();

        // Actuar
        var respuesta = await cliente.GetAsync("/");

        // Verificar
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.DoesNotContain("/app/js/app.js", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_hoja_de_estilos_tiene_todas_sus_llaves_cerradas()
    {
        // Preparar: una regla cortada deja una llave abierta y el navegador descarta todo lo que sigue (#115).
        var cliente = NuevoCliente();

        // Actuar
        var css = await cliente.GetStringAsync("/app/css/app.css");

        // Verificar: sin los comentarios, cada { tiene su }.
        var sinComentarios = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        Assert.Equal(sinComentarios.Count(c => c == '{'), sinComentarios.Count(c => c == '}'));
    }
}
