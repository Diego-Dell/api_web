using ApiWeb.Data;
using ApiWeb.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using System.Text.Json;

// Prueba transaccional en Supabase; no levanta un servidor ni conserva datos de prueba.
// VETLINK_TEST_CONFIG apunta a configuración privada, fuera del repositorio.
var archivo = Environment.GetEnvironmentVariable("VETLINK_TEST_CONFIG") ?? throw new InvalidOperationException("Indicá VETLINK_TEST_CONFIG para comprobar el Supabase compartido.");
var config = JsonDocument.Parse(await File.ReadAllTextAsync(archivo));
var fuente = new NpgsqlDataSourceBuilder(config.RootElement.GetProperty("ConnectionStrings").GetProperty("Supabase").GetString());
fuente.MapEnum<Etapa>("etapa"); fuente.MapEnum<TipoAtencion>("tipo_atencion"); fuente.MapEnum<TipoEvento>("tipo_evento");
fuente.MapEnum<Aptitud>("aptitud"); fuente.MapEnum<Prenez>("prenez"); fuente.MapEnum<TipoPrevencion>("tipo_prevencion");
fuente.MapEnum<EstadoPrevencion>("estado_prevencion"); fuente.MapEnum<RolGranja>("rol_granja"); fuente.MapEnum<RolInvitado>("rol_invitado");
await using var datos = fuente.Build();
await using var conexion = await datos.OpenConnectionAsync();
var opciones = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(conexion, o => o
    .MapEnum<Etapa>("etapa").MapEnum<TipoAtencion>("tipo_atencion").MapEnum<TipoEvento>("tipo_evento")
    .MapEnum<Aptitud>("aptitud").MapEnum<Prenez>("prenez").MapEnum<TipoPrevencion>("tipo_prevencion")
    .MapEnum<EstadoPrevencion>("estado_prevencion").MapEnum<RolGranja>("rol_granja").MapEnum<RolInvitado>("rol_invitado")).Options;
await using var primero = new AppDbContext(opciones);
await using var tx = await primero.Database.BeginTransactionAsync();
try
{
    await primero.Database.ExecuteSqlRawAsync("SELECT set_config('request.jwt.claims', json_build_object('sub',(select id from public.cuentas where administrador_tecnico and activa limit 1),'role','authenticated')::text,true)");
    await primero.Database.ExecuteSqlRawAsync("SET LOCAL ROLE authenticated");
    var granja = await primero.Granjas.AsNoTracking().FirstAsync(g => g.Confirmada);
    var ficha = new FichaBovina { GranjaId = granja.Id, Identificacion = "TRANSACCIONAL-" + Guid.NewGuid(), Etapa = Etapa.Vaca };
    primero.FichasBovinas.Add(ficha);
    await primero.SaveChangesAsync();
    await using var segundo = new AppDbContext(opciones);
    await segundo.Database.UseTransactionAsync(tx.GetDbTransaction());
    var copia = await segundo.FichasBovinas.SingleAsync(f => f.Id == ficha.Id);
    if (!primero.Model.FindEntityType(typeof(FichaBovina))!.FindProperty("Version")!.IsConcurrencyToken)
        throw new Exception("La versión no protege la escritura.");
    ficha.Nombre = "Primera edición"; ficha.Version++;
    await primero.SaveChangesAsync();
    copia.Nombre = "Edición desactualizada"; copia.Version++;
    try { await segundo.SaveChangesAsync(); throw new Exception("Se sobrescribió una edición concurrente."); }
    catch (DbUpdateConcurrencyException) { Console.WriteLine("CORRECTO: la segunda edición se rechazó sin sobrescribir la primera."); }
}
finally { await tx.RollbackAsync(); }
Console.WriteLine("CORRECTO: transacción revertida; no quedaron fichas ni auditorías de prueba.");
