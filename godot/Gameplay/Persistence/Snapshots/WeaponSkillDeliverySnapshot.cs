using System.Text.Json;
using System.Text.Json.Serialization;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures WeaponSkillDelivery state while retaining version-one JSON property names.</summary>
internal sealed record WeaponSkillDeliverySnapshot(
    [property: JsonPropertyName("Value0")] JsonElement Tuning,
    [property: JsonPropertyName("Value1")] SavedVector Direction,
    [property: JsonPropertyName("Value2")] SavedVector Aim,
    [property: JsonPropertyName("Value3")] SavedVector ChainOrigin,
    [property: JsonPropertyName("Value4")] string Branch,
    [property: JsonPropertyName("Value5")] bool Secondary,
    [property: JsonPropertyName("Value6")] double ElapsedSeconds,
    [property: JsonPropertyName("Value7")] double NextJumpSeconds,
    [property: JsonPropertyName("Value8")] double NextSlashSeconds,
    [property: JsonPropertyName("Value9")] int JumpCount);
