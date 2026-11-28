using System.Linq;
using System.Text.Json;
using Godot;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Godot.Content.Progression;

/// <summary>Loads the runtime level curve shared by immediate monster rewards and the experience HUD.</summary>
public static class ExperienceContent
{
    /// <summary>Gets immutable cumulative thresholds for levels one through ten.</summary>
    public static ExperienceCurve Curve { get; } = Load();

    private static ExperienceCurve Load()
    {
        using var document = JsonDocument.Parse(FileAccess.GetFileAsString("res://Content/Progression/experience.json"));

        return new(document.RootElement.GetProperty("thresholds").EnumerateArray()
            .Select(value => value.GetInt64()));
    }
}
