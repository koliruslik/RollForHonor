using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures BossController state while retaining version-one JSON property names.</summary>
internal sealed record BossControllerSnapshot(
    [property: JsonPropertyName("Value0")] double AttackDelayRemainingSeconds,
    [property: JsonPropertyName("Value1")] int Sequence,
    [property: JsonPropertyName("Value2")] double? MovementLockRemainingSeconds = null);
