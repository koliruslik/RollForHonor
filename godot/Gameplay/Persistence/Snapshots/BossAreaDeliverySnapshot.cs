using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures BossAreaDelivery state while retaining version-one JSON property names.</summary>
internal sealed record BossAreaDeliverySnapshot(
    [property: JsonPropertyName("Value0")] SavedVector Origin,
    [property: JsonPropertyName("Value1")] SavedVector Direction,
    [property: JsonPropertyName("Value2")] int AttackKind,
    [property: JsonPropertyName("Value3")] double WindupSeconds,
    [property: JsonPropertyName("Value4")] double ElapsedSeconds,
    [property: JsonPropertyName("Value5")] bool HasStruck,
    [property: JsonPropertyName("Value6")] bool IsCharging,
    [property: JsonPropertyName("Value7")] SavedVector BombOrigin,
    [property: JsonPropertyName("Value8")] bool HasImpacted);
