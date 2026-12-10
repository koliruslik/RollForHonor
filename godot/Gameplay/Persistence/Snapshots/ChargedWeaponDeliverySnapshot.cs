using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures ChargedWeaponDelivery state while retaining version-one JSON property names.</summary>
internal sealed record ChargedWeaponDeliverySnapshot(
    [property: JsonPropertyName("Value0")] double DurationSeconds,
    [property: JsonPropertyName("Value1")] double ReadyFraction,
    [property: JsonPropertyName("Value2")] double ElapsedSeconds,
    [property: JsonPropertyName("Value3")] bool ReleaseRequested,
    [property: JsonPropertyName("Value4")] bool Completed,
    [property: JsonPropertyName("Value5")] bool Releasing = false,
    [property: JsonPropertyName("Value6")] bool ReleaseFullPower = false,
    [property: JsonPropertyName("Value7")] double ReleaseElapsedSeconds = 0,
    [property: JsonPropertyName("Value8")] double ReleaseStartFrame = 0);
