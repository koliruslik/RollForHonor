using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures EnemyController state while retaining version-one JSON property names.</summary>
internal sealed record EnemyControllerSnapshot(
    [property: JsonPropertyName("Value0")] double SecondaryStartRemainingSeconds,
    [property: JsonPropertyName("Value1")] double SecondaryWindupRemainingSeconds,
    [property: JsonPropertyName("Value2")] SavedVector SecondaryAim,
    [property: JsonPropertyName("Value3")] SavedVector LastSeenPosition,
    [property: JsonPropertyName("Value4")] double PursuitMemoryRemainingSeconds,
    [property: JsonPropertyName("Value5")] double DecisionDelaySeconds,
    [property: JsonPropertyName("Value6")] double PathDelaySeconds,
    [property: JsonPropertyName("Value7")] SavedVector Waypoint,
    [property: JsonPropertyName("Value8")] bool ThinkingEnabled,
    [property: JsonPropertyName("Value9")] bool HasVisibleTarget,
    [property: JsonPropertyName("Value10")] bool UseSecondarySkills,
    [property: JsonPropertyName("Value11")] bool TacticalEnabled,
    [property: JsonPropertyName("Value12")] float DetectionRange,
    [property: JsonPropertyName("Value13")] float AttackRange,
    [property: JsonPropertyName("Value14")] double PursuitMemorySeconds,
    [property: JsonPropertyName("Value15")] double SecondaryStartDelaySeconds,
    [property: JsonPropertyName("Value16")] double SecondaryWindupSeconds);
