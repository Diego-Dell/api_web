using ApiWeb.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ApiWeb.Controllers;

// Operaciones en línea y atómicas: PostgreSQL comprueba al dueño con la identidad del JWT.
[ApiController, Authorize, Route("api/traslados")]
public sealed class TrasladosController(AppDbContext db) : ControllerBase
{
    [HttpGet("destinos")]
    public Task<IActionResult> Destinos(Guid origenId, string busqueda, CancellationToken ct) =>
        Ejecutar("select public.destinos_traslado(@origen,@busqueda)::text", ct,
            new("origen", origenId), new("busqueda", busqueda));

    [HttpGet]
    public Task<IActionResult> Listar(Guid granjaId, Guid? fichaId, CancellationToken ct) =>
        Ejecutar("select public.listar_traslados(@granja,@ficha)::text", ct,
            new("granja", granjaId), new NpgsqlParameter("ficha", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)fichaId ?? DBNull.Value });

    [HttpPost, RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Solicitar([FromForm] SolicitudTraslado dto, CancellationToken ct)
    {
        if (dto.Gma is null || dto.Gma.Length < 5 || dto.Gma.Length > 10 * 1024 * 1024)
            return BadRequest(new { error = "Adjuntá la GMA en PDF de hasta 10 MB" });
        await using var archivo = new MemoryStream();
        await dto.Gma.CopyToAsync(archivo, ct);
        var bytes = archivo.ToArray();
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) return BadRequest(new { error = "El documento debe ser un PDF válido" });
        return await Ejecutar("select to_jsonb(public.solicitar_traslado(@id,@ficha,@destino,@version,@gma))::text", ct,
            new("id", dto.Id), new("ficha", dto.FichaId), new("destino", dto.DestinoId),
            new("version", dto.Version), new("gma", bytes));
    }

    [HttpPost("{id:guid}/responder")]
    public Task<IActionResult> Responder(Guid id, RespuestaTraslado dto, CancellationToken ct) =>
        Ejecutar("select to_jsonb(public.resolver_traslado(@id,@accion))::text", ct,
            new("id", id), new("accion", dto.Accion));

    [HttpGet("{id:guid}/gma")]
    public async Task<IActionResult> Gma(Guid id, CancellationToken ct)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            await using var cmd = new NpgsqlCommand("select public.documento_traslado(@id)", (NpgsqlConnection)db.Database.GetDbConnection());
            cmd.Parameters.AddWithValue("id", id);
            var bytes = (byte[]?)await cmd.ExecuteScalarAsync(ct);
            return bytes is null ? NotFound() : File(bytes, "application/pdf", "GMA.pdf");
        }
        catch (PostgresException ex) { return Error(ex); }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private async Task<IActionResult> Ejecutar(string sql, CancellationToken ct, params NpgsqlParameter[] parametros)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, (NpgsqlConnection)db.Database.GetDbConnection());
            cmd.Parameters.AddRange(parametros);
            var resultado = await cmd.ExecuteScalarAsync(ct);
            return Content(resultado?.ToString() ?? "null", "application/json");
        }
        catch (PostgresException ex) { return Error(ex); }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private IActionResult Error(PostgresException ex) => ex.SqlState switch
    {
        "42501" => StatusCode(403, new { error = ex.MessageText }),
        "P0001" => Conflict(new { error = ex.MessageText }),
        "23505" => Conflict(new { error = "Ya existe una solicitud pendiente o esa identificación en el destino" }),
        _ => StatusCode(500, new { error = "No se pudo confirmar el traslado. Actualizá la lista antes de reintentar" })
    };
}

public sealed class SolicitudTraslado
{
    public Guid Id { get; set; }
    public Guid FichaId { get; set; }
    public Guid DestinoId { get; set; }
    public int Version { get; set; }
    public IFormFile? Gma { get; set; }
}
public sealed record RespuestaTraslado(string Accion);
