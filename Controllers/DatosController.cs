using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ApiWeb.Controllers;

// Contrato compatible con PostgREST y Storage. Solo destinos fijos de VetLink.
// El JWT se valida en ASP.NET y se conserva para que Supabase aplique RLS.
[ApiController, Authorize, Route("api/datos")]
[RequestSizeLimit(12 * 1024 * 1024)]
public sealed class DatosController(IHttpClientFactory clientes, IConfiguration config) : ControllerBase
{
    private static readonly HashSet<string> Lecturas = [
        "cuentas", "granjas", "vinculaciones", "invitaciones", "fichas_bovinas", "tratamientos",
        "prevenciones", "aplicaciones", "eventos_reproductivos", "atenciones_clinicas", "observaciones_cuidados"
    ];
    private static readonly HashSet<string> Funciones = [
        "es_administrador", "mis_invitaciones", "aceptar_invitacion", "expulsar_miembro",
        "registrar_granja", "confirmar_granja", "rechazar_granja", "adjuntar_documento_granja"
    ];

    [HttpGet("rest/v1/{tabla}")]
    public Task Leer(string tabla) => Lecturas.Contains(tabla)
        ? Enviar("rest/v1/" + tabla, filtros: true) : Rechazar(404);

    [HttpPost("rest/v1/rpc/{nombre}")]
    public Task Ejecutar(string nombre) => Funciones.Contains(nombre)
        ? Enviar("rest/v1/rpc/" + nombre) : Rechazar(404);

    [HttpPost("rest/v1/invitaciones")]
    public Task Invitar() => Guardar("invitaciones", ["granja_id", "correo", "rol"]);

    [HttpPatch("rest/v1/granjas")]
    public Task ActualizarRunsa() => Request.Query["id"].ToString() is string id &&
        id.StartsWith("eq.", StringComparison.Ordinal) && Guid.TryParse(id[3..], out _)
        ? Guardar("granjas", ["runsa"]) : Rechazar(400);

    private async Task Guardar(string tabla, string[] campos)
    {
        if (!Request.HasJsonContentType()) { await Rechazar(415); return; }
        Request.EnableBuffering();
        try
        {
            using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: HttpContext.RequestAborted);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                doc.RootElement.EnumerateObject().Any(p => !campos.Contains(p.Name)) ||
                campos.Any(c => !doc.RootElement.TryGetProperty(c, out _)))
            { await Rechazar(400); return; }
        }
        catch (JsonException) { await Rechazar(400); return; }
        Request.Body.Position = 0;
        await Enviar("rest/v1/" + tabla, filtros: true);
    }

    // Antes del alta o de recuperar la contraseña aún no existe sesión.
    [AllowAnonymous, HttpPost("rest/v1/rpc/estado_cuenta")]
    public Task EstadoCuenta() => Enviar("rest/v1/rpc/estado_cuenta", publico: true);

    [AllowAnonymous, HttpPost("functions/v1/registrar-granja")]
    public Task Registrar() => Enviar("functions/v1/registrar-granja", publico: true);

    [HttpPost("functions/v1/dynamic-action")]
    public Task Notificar() => Enviar("functions/v1/dynamic-action");

    private const string Objetos = "storage/v1/object/";
    private const string Bucket = "documentos-granjas/";
    [HttpPost(Objetos + Bucket + "{**archivo}")]
    public Task Subir(string archivo) => Documento(archivo, false, false);

    [HttpPost(Objetos + "sign/" + Bucket + "{**archivo}")]
    public Task Firmar(string archivo) => Documento(archivo, true, false);

    [AllowAnonymous, HttpGet(Objetos + "sign/" + Bucket + "{**archivo}")]
    public Task LeerFirmado(string archivo) => Documento(archivo, true, true);

    private Task Documento(string archivo, bool firma, bool descarga)
    {
        var partes = archivo.Split('/');
        if (partes.Any(p => p is "" or "." or ".." || p.Contains('\\') || p.Contains('%')) ||
            !archivo.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return Rechazar(400);
        if (!firma && partes[0] != User.FindFirst("sub")?.Value) return Rechazar(403);
        var ruta = Objetos + (firma ? "sign/" : "") + Bucket + string.Join('/', partes.Select(Uri.EscapeDataString));
        if (descarga)
        {
            var token = Request.Query["token"].ToString();
            if (string.IsNullOrWhiteSpace(token)) return Rechazar(400);
            ruta += QueryString.Create("token", token);
        }
        return Enviar(ruta, firmado: descarga);
    }

    private Task Rechazar(int estado)
    {
        Response.StatusCode = estado;
        return Response.WriteAsJsonAsync(new { error = "Operación no disponible" });
    }

    private async Task Enviar(string ruta, bool filtros = false, bool publico = false, bool firmado = false)
    {
        var origen = (config["SUPABASE_URL"] ?? config["Supabase:Url"])?.TrimEnd('/');
        if (origen == null || !origen.StartsWith("https://")) { await Rechazar(503); return; }
        if (filtros)
        {
            if (Request.Query.Keys.Any(k => k is not ("select" or "order" or "id" or "cuenta_id" or
                "activa" or "granja_id" or "vigente" or "aceptada" or "confirmada" or "ficha_id" or
                "anulado" or "tratamiento_id" or "fecha_hora_real"))) { await Rechazar(400); return; }
            ruta += Request.QueryString;
        }
        using var pedido = new HttpRequestMessage(new HttpMethod(Request.Method), origen + "/" + ruta);
        if (!firmado)
        {
            var clave = config["SUPABASE_PUBLISHABLE_KEY"];
            if (string.IsNullOrWhiteSpace(clave)) clave = Request.Headers["apikey"].ToString();
            if (!clave.StartsWith("sb_publishable_", StringComparison.Ordinal)) { await Rechazar(503); return; }
            pedido.Headers.Add("apikey", clave);
            if (!publico) pedido.Headers.Authorization = AuthenticationHeaderValue.Parse(Request.Headers.Authorization.ToString());
            else if (ruta.StartsWith("functions/")) pedido.Headers.Authorization = new("Bearer", clave);
        }
        foreach (var h in new[] { "Accept", "Prefer", "x-upsert" })
            if (Request.Headers.TryGetValue(h, out var v)) pedido.Headers.TryAddWithoutValidation(h, v.ToArray());
        if (!HttpMethods.IsGet(Request.Method))
        {
            pedido.Content = new StreamContent(Request.Body);
            if (Request.ContentType != null) pedido.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(Request.ContentType);
            pedido.Content.Headers.ContentLength = Request.ContentLength;
        }
        Response.Headers.CacheControl = "private, no-store";
        var ct = HttpContext.RequestAborted;
        try
        {
            using var cliente = clientes.CreateClient("DatosVetLink");
            using var resultado = await cliente.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, ct);
            Response.StatusCode = (int)resultado.StatusCode;
            Response.ContentType = resultado.Content.Headers.ContentType?.ToString() ?? "application/json";
            if (firmado && resultado.IsSuccessStatusCode) Response.ContentType = "application/pdf";
            if (resultado.Headers.TryGetValues("Content-Range", out var rango)) Response.Headers.ContentRange = rango.First();
            await resultado.Content.CopyToAsync(Response.Body, ct);
        }
        catch (Exception e) when ((e is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested && !Response.HasStarted)
        { await Rechazar(503); }
    }
}
