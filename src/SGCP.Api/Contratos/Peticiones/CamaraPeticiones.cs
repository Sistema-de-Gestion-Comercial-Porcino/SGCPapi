using System.ComponentModel.DataAnnotations;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Contratos.Peticiones;

/// <summary>Alta o edición de una cámara. Las temperaturas son obligatorias salvo en AMBIENTE, donde se ignoran.</summary>
public record CamaraPeticion([Required, StringLength(20)] string Codigo, [Required, StringLength(80)] string Nombre,
    TipoCamara Tipo, decimal CapacidadKg, decimal? TemperaturaMinima, decimal? TemperaturaMaxima);
