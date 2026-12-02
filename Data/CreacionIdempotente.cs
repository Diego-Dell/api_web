using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ApiWeb.Data;

// RF-07: serializa los reintentos del mismo UUID y lo entrega al trigger de creación.
// El bloqueo y la configuración duran únicamente esta transacción.
public static class CreacionIdempotente
{
    public static async Task<IDbContextTransaction> Iniciar(AppDbContext db, Guid? id, string tabla, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        if (id is Guid valor && valor != Guid.Empty)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({tabla + valor}, 0))", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('vetlink.id_creacion', {valor.ToString()}, true), set_config('vetlink.tabla_creacion', {tabla}, true)", ct);
        }
        return tx;
    }
}
