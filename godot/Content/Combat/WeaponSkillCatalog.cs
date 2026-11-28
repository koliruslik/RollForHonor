#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Godot.Content.Combat;

/// <summary>Loads shared weapon templates once; player input, enemy controllers and descriptions consume the same data.</summary>
public static class WeaponSkillCatalog
{
    /// <summary>Gets all immutable templates in authored bow, sword and wand order.</summary>
    public static IReadOnlyList<WeaponSkillTemplate> All { get; } = Load();

    /// <summary>Finds a supported weapon template by stable branch.</summary>
    /// <param name="branch">The bow, sword or wand identity.</param>
    /// <returns>The single matching template.</returns>
    /// <exception cref="System.InvalidOperationException">The branch is not registered.</exception>
    public static WeaponSkillTemplate Get(string branch) => All.Single(template => template.Branch == branch);

    /// <summary>Resolves equipment compatibility independently of the actor using it.</summary>
    /// <param name="weapon">The equipped instance, or null for an authored actor template.</param>
    /// <param name="fallback">The actor's explicit branch when there is no recognized weapon tag.</param>
    /// <returns>A shared template chosen from actual weapon tags or the fallback.</returns>
    public static WeaponSkillTemplate ForWeapon(ItemInstance? weapon, string fallback = "bow") => All
        .FirstOrDefault(template => weapon?.Base.Tags.Contains(template.Branch) == true) ?? Get(fallback);

    private static IReadOnlyList<WeaponSkillTemplate> Load()
    {
        using var document = JsonDocument.Parse(FileAccess.GetFileAsString("res://Content/Combat/weapon-skills.json"));
        return System.Array.AsReadOnly(document.RootElement.EnumerateObject()
            .Select(entry => new WeaponSkillTemplate(entry.Name, entry.Value))
            .ToArray());
    }
}
