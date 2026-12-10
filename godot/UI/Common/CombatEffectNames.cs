using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Common;

/// <summary>Resolves production combat effect labels without depending on laboratory fixtures.</summary>
public static class CombatEffectNames
{
    /// <summary>Returns the localized label of a production effect, preserving unknown identities.</summary>
    /// <param name="id">The effect definition recorded by combat.</param>
    /// <returns>The localized production label, or the original identity for an unregistered effect.</returns>
    public static string Name(EffectDefinitionId id) => id == DamageTakenEffectDefinition.ExposedId ? L.Text("Exposed")
        : id == StatusEffectIds.Ignite ? L.Text("Ignited")
        : id == StatusEffectIds.Bleed ? L.Text("Bleeding")
        : id == StatusEffectIds.Poison ? L.Text("Poisoned")
        : id.ToString();
}
