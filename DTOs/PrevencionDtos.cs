using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using ApiWeb.Models;

namespace ApiWeb.DTOs;

public sealed class CrearPrevencionDto
{
    public Guid? Id { get; set; }
    public Guid FichaBovinaId { get; set; }
    public Guid CuentaVeterinarioId { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter)), EnumDataType(typeof(TipoPrevencion))]
    public TipoPrevencion Tipo { get; set; }
    [Required, StringLength(200, MinimumLength = 1)] public string Nombre { get; set; } = string.Empty;
    public DateOnly FechaProgramada { get; set; }
    // F5: dosis y unidad para vacunas y desparasitaciones (opcionales en controles).
    public decimal? Dosis { get; set; }
    [StringLength(30)] public string? Unidad { get; set; }
}

public sealed class ActualizarPrevencionDto
{
    [Range(1, int.MaxValue)] public int Version { get; set; }
    public Guid FichaBovinaId { get; set; }
    public Guid CuentaVeterinarioId { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter)), EnumDataType(typeof(TipoPrevencion))]
    public TipoPrevencion Tipo { get; set; }
    [Required, StringLength(200, MinimumLength = 1)] public string Nombre { get; set; } = string.Empty;
    public DateOnly FechaProgramada { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter)), EnumDataType(typeof(EstadoPrevencion))]
    public EstadoPrevencion Estado { get; set; }
    public DateTime? FechaRealizacion { get; set; }
}

// F5: dosis de una vacuna o desparasitación programada antes de que fuera obligatoria.
public sealed class IndicarDosisPrevencionDto
{
    public int Version { get; set; }
    public decimal Dosis { get; set; }
    [Required, StringLength(30)] public string Unidad { get; set; } = string.Empty;
}

// 1. Completar un control preventivo: versión vista y fecha de realización.
public sealed class CompletarControlDto
{
    [Required, StringLength(1000)] public string Resultado { get; set; } = string.Empty;
    public int Version { get; set; }
    public DateTime FechaRealizacion { get; set; }
}

public sealed record PrevencionDto(Guid Id, Guid FichaBovinaId, Guid CuentaVeterinarioId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] TipoPrevencion Tipo,
    string Nombre, DateOnly FechaProgramada,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] EstadoPrevencion Estado,
    DateTime? FechaRealizacion, int Version, decimal? Dosis = null, string? Unidad = null, string? Resultado = null);
