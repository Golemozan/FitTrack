using System.Text.Json.Serialization;
namespace FitTrack.API.Models;

/// <summary>
/// Bir günün mezura ölçüleri (cm) ve yağ oranı. Gün başına tek satır; aynı güne yeni giriş günceller.
/// Hepsi isteğe bağlı: kullanıcı yalnız beli ölçebilir.
/// </summary>
public class BodyMeasurement : IUserOwned
{
    [JsonIgnore]
    public Guid UserId { get; set; }

    public Guid Id { get; set; }
    public DateTime LoggedAt { get; set; }
    public double? WaistCm { get; set; }
    public double? ChestCm { get; set; }
    public double? HipsCm { get; set; }
    public double? NeckCm { get; set; }
    public double? ArmCm { get; set; }
    public double? ThighCm { get; set; }
    public double? CalfCm { get; set; }
    public double? BodyFatPct { get; set; }
    public string? Notes { get; set; }
}
