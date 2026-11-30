using System.Globalization;
using System.Text.RegularExpressions;
using ApiWeb.Data;
using NpgsqlTypes;

namespace ApiWeb.Controllers;

// 1. Reglas comunes de dosis: unidades permitidas y total de dosis de un tratamiento.
public static partial class IndicacionesVetLink
{
    public static readonly string[] Unidades = ["ml", "L", "mg", "g", "UI", "mg/kg", "ml/kg", "comprimido", "bolo", "pomo"];

    public static string? UnidadValida(string? unidad) =>
        Unidades.FirstOrDefault(u => string.Equals(u, unidad?.Trim(), StringComparison.OrdinalIgnoreCase));

    // 1.1. Con el script aplicado, el total sale de la base (la misma función que usa la web).
    public static async Task<int?> TotalDosisAsync(AppDbContext db, string? frecuencia, string? duracion, DateOnly inicio, CancellationToken ct)
    {
        if (!AppDbContext.TotalDosisEnBase) return TotalDosis(frecuencia, duracion, inicio);
        var valor = await db.LlamarAsync("select public.calcular_total_dosis(@f, @d, @i)", ct,
            ("f", frecuencia, NpgsqlDbType.Text), ("d", duracion, NpgsqlDbType.Text), ("i", inicio, NpgsqlDbType.Date));
        return valor is null ? null : Convert.ToInt32(valor, CultureInfo.InvariantCulture);
    }

    // 2. "Cada" en horas ("24 h") y "Duración" en días ("5 días"); "Dosis única" equivale a 1.
    public static int? TotalDosis(string? frecuencia, string? duracion, DateOnly inicio)
    {
        if (frecuencia is not null && frecuencia.Contains("única", StringComparison.OrdinalIgnoreCase)) return 1;
        var horasDuracion = Horas(duracion, 24);
        if (duracion is not null && duracion.Contains("mes", StringComparison.OrdinalIgnoreCase))
        {
            var periodo = DuracionRegex().Match(duracion.Trim());
            if (!periodo.Success) return null;
            var cantidad = int.Parse(periodo.Groups[1].Value, CultureInfo.InvariantCulture);
            horasDuracion = (inicio.AddMonths(cantidad).DayNumber - inicio.DayNumber) * 24;
        }
        if (frecuencia is not null && frecuencia.Contains("mes", StringComparison.OrdinalIgnoreCase))
        {
            var intervalo = CadaRegex().Match(frecuencia.Trim());
            var diasMes = horasDuracion / 24;
            if (!intervalo.Success || diasMes is not > 0) return null;
            var meses = int.Parse(intervalo.Groups[1].Value, CultureInfo.InvariantCulture);
            var fin = inicio.AddDays((int)diasMes.Value);
            var distancia = (fin.Year - inicio.Year) * 12 + fin.Month - inicio.Month;
            var ultima = distancia / meses;
            return ultima > 0 && inicio.AddMonths(ultima * meses) >= fin ? ultima : ultima + 1;
        }
        var horas = Horas(frecuencia, 1);
        var dias = horasDuracion;
        if (horas is not > 0 || dias is not > 0) return null;
        return Math.Max(1, (int)Math.Ceiling(dias.Value / horas.Value));
    }

    public static bool FormatoCada(string? texto) => CadaRegex().IsMatch(texto?.Trim() ?? "") || (texto?.Contains("única", StringComparison.OrdinalIgnoreCase) ?? false);
    // 3. Límite por unidad, igual que la app: 720 horas, 365 días o 24 meses.
    public static bool DentroDelLimite(string? texto)
    {
        var m = NumeroRegex().Match(texto ?? "");
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out var n)) return true;
        var u = m.Groups[2].Value.ToLowerInvariant();
        return n <= (u.StartsWith("mes") ? 24 : u.StartsWith('d') ? 365 : 720);
    }

    public static bool FormatoDuracion(string? texto) => DuracionRegex().IsMatch(texto?.Trim() ?? "");

    private static double? Horas(string? texto, double porDefecto)
    {
        var m = NumeroRegex().Match(texto ?? "");
        if (!m.Success) return null;
        var n = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        var u = m.Groups[2].Value.ToLowerInvariant();
        return u.StartsWith('h') ? n : u.StartsWith('d') ? n * 24 : u.StartsWith('s') ? n * 24 * 7 : n * porDefecto;
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*([a-záéíóú]*)", RegexOptions.IgnoreCase)]
    private static partial Regex NumeroRegex();
    [GeneratedRegex(@"^([1-9]\d{0,2})\s*(?:h|d[ií]as?|mes(?:es)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex CadaRegex();
    [GeneratedRegex(@"^([1-9]\d{0,2})\s*(?:d[ií]as?|mes(?:es)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex DuracionRegex();
}
