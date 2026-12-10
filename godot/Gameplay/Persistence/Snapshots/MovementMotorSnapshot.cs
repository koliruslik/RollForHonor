using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures MovementMotor state while retaining version-one JSON property names.</summary>
internal sealed record MovementMotorSnapshot(
    [property: JsonPropertyName("Value0")] SavedVector BurstVelocity,
    [property: JsonPropertyName("Value1")] double BurstRemainingSeconds,
    [property: JsonPropertyName("Value2")] SavedVector MovementIntent,
    [property: JsonPropertyName("Value3")] SavedVector Velocity);
