using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SaveStock.Core.ControlAcceso.Entidades;
using SaveStock.Core.Notificaciones;

namespace SaveStock.Tests.Integracion;

/// <summary>
/// Los endpoints /api/notificaciones de punta a punta: sesión, bandeja propia y preferencia de
/// correo (RF-NOT-01 a RF-NOT-07, RD-06). La fábrica se comparte entre las pruebas de la clase, así
/// que cada una crea sus propios usuarios y busca solo los avisos que la nombran.
/// </summary>
public class NotificacionesTests : IClassFixture<SaveStockFactory>
{
    private readonly SaveStockFactory _fabrica;

    public NotificacionesTests(SaveStockFactory fabrica)
    {
        _fabrica = fabrica;
    }

    private async Task<(Usuario Usuario, HttpClient Cliente)> UsuarioConSesionAsync(Rol rol = Rol.Estandar)
    {
        var correo = $"{Guid.NewGuid():N}@negocio.com";
        var usuario = await _fabrica.CrearUsuarioAsync("Prueba", correo, "clave1234", rol);
        return (usuario, await _fabrica.ClienteConSesionAsync(usuario));
    }

    private static async Task<List<NotificacionRespuesta>> BandejaAsync(HttpClient cliente, bool soloNoLeidas = false)
    {
        var ruta = soloNoLeidas ? "/api/notificaciones?soloNoLeidas=true" : "/api/notificaciones";
        return (await cliente.GetFromJsonAsync<List<NotificacionRespuesta>>(ruta))!;
    }

    private static async Task<int> LeerIdAsync(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

    /// <summary>El Estándar pide un permiso y devuelve el aviso que le llegó al Administrador por esa solicitud.</summary>
    private static async Task<NotificacionRespuesta> AvisoDeSolicitudAsync(HttpClient administrador, Usuario estandar, HttpClient clienteEstandar)
    {
        var creada = await clienteEstandar.PostAsJsonAsync("/api/permisos/solicitudes", new { permiso = "VerListadoUsuarios" });
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        return (await BandejaAsync(administrador)).Single(n => n.Mensaje.Contains(estandar.Correo));
    }

    [Theory]
    [Trait("Requisito", "RF-NOT-04")]
    [InlineData("GET", "/api/notificaciones")]
    [InlineData("POST", "/api/notificaciones/1/leer")]
    [InlineData("GET", "/api/notificaciones/preferencias")]
    [InlineData("PUT", "/api/notificaciones/preferencias")]
    public async Task SinToken_Responde401(string metodo, string ruta)
    {
        // Preparar
        var cliente = _fabrica.CreateClient();

        // Actuar
        var respuesta = await cliente.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), ruta));

        // Verificar
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-01")]
    public async Task CrearSolicitud_LlegaALaBandejaYALaColaDelAdministrador()
    {
        // Preparar
        var (administrador, clienteAdministrador) = await UsuarioConSesionAsync(Rol.Administrador);
        var (estandar, clienteEstandar) = await UsuarioConSesionAsync();

        // Actuar
        var aviso = await AvisoDeSolicitudAsync(clienteAdministrador, estandar, clienteEstandar);

        // Verificar: canal interno y correo pendiente; el solicitante no recibe nada.
        Assert.Equal("Nueva solicitud de permiso", aviso.Titulo);
        Assert.Contains("VerListadoUsuarios", aviso.Mensaje);
        Assert.False(aviso.Leida);
        Assert.Empty(await BandejaAsync(clienteEstandar));
        var correos = (await _fabrica.LeerCorreosEnColaAsync()).Where(c => c.Destinatario == administrador.Correo).ToList();
        var correo = Assert.Single(correos);
        Assert.Equal(aviso.Titulo, correo.Asunto);
        Assert.Contains(aviso.Mensaje, correo.Cuerpo);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_LaPropia_Responde200YSaleDeLasNoLeidas()
    {
        // Preparar
        var (_, clienteAdministrador) = await UsuarioConSesionAsync(Rol.Administrador);
        var (estandar, clienteEstandar) = await UsuarioConSesionAsync();
        var aviso = await AvisoDeSolicitudAsync(clienteAdministrador, estandar, clienteEstandar);

        // Actuar
        var primera = await clienteAdministrador.PostAsync($"/api/notificaciones/{aviso.Id}/leer", null);
        var segunda = await clienteAdministrador.PostAsync($"/api/notificaciones/{aviso.Id}/leer", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.True((await primera.Content.ReadFromJsonAsync<NotificacionRespuesta>())!.Leida);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.True((await BandejaAsync(clienteAdministrador)).Single(n => n.Id == aviso.Id).Leida);
        Assert.DoesNotContain(await BandejaAsync(clienteAdministrador, soloNoLeidas: true), n => n.Id == aviso.Id);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-05")]
    public async Task MarcarLeida_LaDeOtroUsuario_Responde404YNoLaCambia()
    {
        // Preparar
        var (_, clienteAdministrador) = await UsuarioConSesionAsync(Rol.Administrador);
        var (estandar, clienteEstandar) = await UsuarioConSesionAsync();
        var aviso = await AvisoDeSolicitudAsync(clienteAdministrador, estandar, clienteEstandar);

        // Actuar: el Estándar intenta marcar la del Administrador, y un id que no existe.
        var ajena = await clienteEstandar.PostAsync($"/api/notificaciones/{aviso.Id}/leer", null);
        var inexistente = await clienteEstandar.PostAsync("/api/notificaciones/999999/leer", null);

        // Verificar
        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        Assert.Contains("No existe una notificación con ese id.", await ajena.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.False((await BandejaAsync(clienteAdministrador)).Single(n => n.Id == aviso.Id).Leida);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task Preferencias_ArrancaEnTrueYSeDesactivaConPut()
    {
        // Preparar
        var (_, cliente) = await UsuarioConSesionAsync();

        // Actuar
        var inicial = await cliente.GetFromJsonAsync<PreferenciaNotificacionesRespuesta>("/api/notificaciones/preferencias");
        var cambio = await cliente.PutAsJsonAsync("/api/notificaciones/preferencias", new { recibirPorCorreo = false });
        var final = await cliente.GetFromJsonAsync<PreferenciaNotificacionesRespuesta>("/api/notificaciones/preferencias");

        // Verificar
        Assert.True(inicial!.RecibirPorCorreo);
        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        Assert.False((await cambio.Content.ReadFromJsonAsync<PreferenciaNotificacionesRespuesta>())!.RecibirPorCorreo);
        Assert.False(final!.RecibirPorCorreo);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task Preferencias_SinValor_Responde400()
    {
        // Preparar
        var (_, cliente) = await UsuarioConSesionAsync();

        // Actuar
        var respuesta = await cliente.PutAsJsonAsync("/api/notificaciones/preferencias", new { });

        // Verificar
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains("recibirPorCorreo", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-07")]
    public async Task CorreoDesactivado_LaSolicitudSoloLlegaALaBandeja()
    {
        // Preparar
        var (administrador, clienteAdministrador) = await UsuarioConSesionAsync(Rol.Administrador);
        var (estandar, clienteEstandar) = await UsuarioConSesionAsync();
        await clienteAdministrador.PutAsJsonAsync("/api/notificaciones/preferencias", new { recibirPorCorreo = false });

        // Actuar
        var aviso = await AvisoDeSolicitudAsync(clienteAdministrador, estandar, clienteEstandar);

        // Verificar
        Assert.Equal("Nueva solicitud de permiso", aviso.Titulo);
        Assert.DoesNotContain(await _fabrica.LeerCorreosEnColaAsync(), c => c.Destinatario == administrador.Correo);
    }

    [Fact]
    [Trait("Requisito", "RF-NOT-03")]
    public async Task RecibirOrden_LlegaALaBandejaDeQuienLaCreo()
    {
        // Preparar
        var (_, clienteAdministrador) = await UsuarioConSesionAsync(Rol.Administrador);
        var (_, clienteEstandar) = await UsuarioConSesionAsync();
        var creada = await clienteEstandar.PostAsJsonAsync("/api/ordenes", new { proveedor = "Distribuidora Caribe", montoDop = 15000 });
        var id = await LeerIdAsync(creada);
        await clienteEstandar.PostAsync($"/api/ordenes/{id}/enviar", null);
        Assert.Empty(await BandejaAsync(clienteEstandar));

        // Actuar
        var recibida = await clienteAdministrador.PostAsync($"/api/ordenes/{id}/recibir", null);

        // Verificar
        Assert.Equal(HttpStatusCode.OK, recibida.StatusCode);
        var aviso = Assert.Single(await BandejaAsync(clienteEstandar));
        Assert.Equal("Orden de compra recibida", aviso.Titulo);
        Assert.Contains(id.ToString(), aviso.Mensaje);
        Assert.Contains("Distribuidora Caribe", aviso.Mensaje);
    }
}
