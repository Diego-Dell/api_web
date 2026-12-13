using ApiWeb.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text;

var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
    ["SUPABASE_URL"] = "https://datos.invalid"
}).Build();
var remoto = new Simulado();
async Task Probar(Func<DatosController, Task> ejecutar, string metodo, string consulta, string cuerpo, int esperado, string? ruta)
{
    var contexto = new DefaultHttpContext();
    contexto.Request.Method = metodo;
    contexto.Request.Headers.Authorization = "Bearer prueba";
    contexto.Request.Headers["apikey"] = "sb_publishable_prueba";
    contexto.Request.QueryString = new QueryString(consulta);
    contexto.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(cuerpo));
    contexto.Request.ContentType = "application/json";
    contexto.Response.Body = new MemoryStream();
    remoto.Url = null;
    var api = new DatosController(remoto, config) { ControllerContext = new() { HttpContext = contexto } };
    await ejecutar(api);
    if (contexto.Response.StatusCode != esperado || remoto.Url != ruta ||
        (ruta != null && (remoto.Cuerpo != cuerpo || remoto.Token != (ruta.Contains("estado_cuenta") ? null : "prueba"))))
        throw new Exception($"Falló {metodo} {ruta}: {contexto.Response.StatusCode} {remoto.Url}");
}
await Probar(c => c.Leer("cuentas"), "GET", "?select=nombre", "", 200, "/rest/v1/cuentas?select=nombre");
await Probar(c => c.Leer("otra"), "GET", "", "", 404, null);
await Probar(c => c.Ejecutar("es_administrador"), "POST", "", "{}", 200, "/rest/v1/rpc/es_administrador");
await Probar(c => c.Ejecutar("otra"), "POST", "", "{}", 404, null);
await Probar(c => c.EstadoCuenta(), "POST", "", "{}", 200, "/rest/v1/rpc/estado_cuenta");
await Probar(c => c.Invitar(), "POST", "?select=id", """{"correo":"a","granja_id":"1","rol":"trabajador"}""", 200, "/rest/v1/invitaciones?select=id");
await Probar(c => c.ActualizarRunsa(), "PATCH", "", "{}", 400, null);
await Probar(c => c.LeerFirmado("granja/doc.pdf"), "GET", "", "", 400, null);
Console.WriteLine("8 comprobaciones de datos correctas");
class Simulado : HttpMessageHandler, IHttpClientFactory
{
    public string? Url, Cuerpo, Token;
    public HttpClient CreateClient(string nombre) => new(this, false);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken ct)
    {
        Url = pedido.RequestUri!.PathAndQuery;
        Token = pedido.Headers.Authorization?.Parameter;
        Cuerpo = pedido.Content == null ? "" : await pedido.Content.ReadAsStringAsync(ct);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
    }
}
