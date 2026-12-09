#nullable enable
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Godot.Content.Combat;

/// <summary>Loads shared weapon templates once; player input, enemy controllers and descriptions consume the same data.</summary>
public static class WeaponSkillCatalog
{
    /// <summary>Gets all immutable templates in authored bow, sword and wand order.</summary>
    public static IReadOnlyList<WeaponSkillTemplate> All { get; } = Load();

    private static readonly ConcurrentDictionary<(string Branch, int Rank), WeaponSkillTemplate> Ranked = new();

    /// <summary>Finds a supported weapon template by stable branch.</summary>
    /// <param name="branch">The bow, sword or wand identity.</param>
    /// <param name="rank">The secondary rank, from one through five.</param>
    /// <returns>The single matching template.</returns>
    /// <exception cref="System.InvalidOperationException">The branch is not registered.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">The rank is outside the supported range.</exception>
    public static WeaponSkillTemplate Get(string branch, int rank = 1)
    {
        System.ArgumentOutOfRangeException.ThrowIfLessThan(rank, 1);
        System.ArgumentOutOfRangeException.ThrowIfGreaterThan(rank, SkillAdvancement.MaximumRank);
        var basis = All.Single(template => template.Branch == branch);

        return rank == 1 ? basis : Ranked.GetOrAdd((branch, rank), _ => BuildRank(basis, rank));
    }

    /// <summary>Resolves equipment compatibility independently of the actor using it.</summary>
    /// <param name="weapon">The equipped instance, or null for an authored actor template.</param>
    /// <param name="fallback">The actor's explicit branch when there is no recognized weapon tag.</param>
    /// <returns>A shared template chosen from actual weapon tags or the fallback.</returns>
    public static WeaponSkillTemplate ForWeapon(ItemInstance? weapon, string fallback = "bow") => All
        .FirstOrDefault(template => weapon?.Base.Tags.Contains(template.Branch) == true) ?? Get(fallback);

    private static WeaponSkillTemplate BuildRank(WeaponSkillTemplate basis, int rank)
    {
        var parameters = JsonNode.Parse(basis.Parameters.GetRawText())!.AsObject();
        var added = rank - 1;
        switch (basis.Branch)
        {
            case "bow":
                parameters["distance"] = basis.Parameters.GetProperty("distance").GetDouble()
                    + added * basis.Parameters.GetProperty("distancePerRank").GetDouble();
                parameters["damageTakenIncrease"] = basis.Parameters.GetProperty("damageTakenIncrease").GetDecimal()
                    + added * basis.Parameters.GetProperty("damageTakenIncreasePerRank").GetDecimal();
                break;
            case "sword":
                parameters["lifesteal"] = basis.Parameters.GetProperty("lifesteal").GetDecimal()
                    + added * basis.Parameters.GetProperty("lifestealPerRank").GetDecimal();
                parameters["distance"] = basis.Parameters.GetProperty("distance").GetDouble()
                    + added * basis.Parameters.GetProperty("distancePerRank").GetDouble();
                break;
            case "wand":
                parameters["range"] = basis.Parameters.GetProperty("range").GetDouble()
                    + added * basis.Parameters.GetProperty("rangePerRank").GetDouble();
                parameters["jumpRange"] = basis.Parameters.GetProperty("jumpRange").GetDouble()
                    + added * basis.Parameters.GetProperty("jumpRangePerRank").GetDouble();
                parameters["targets"] = basis.Parameters.GetProperty("targets").GetInt32()
                    + added * basis.Parameters.GetProperty("jumpsPerRank").GetInt32();
                break;
        }

        using var document = JsonDocument.Parse(parameters.ToJsonString());
        return new(basis.Branch, document.RootElement, rank);
    }

    private static IReadOnlyList<WeaponSkillTemplate> Load()
    {
        using var document = JsonDocument.Parse(FileAccess.GetFileAsString("res://Content/Combat/weapon-skills.json"));
        return System.Array.AsReadOnly(document.RootElement.EnumerateObject()
            .Select(entry => new WeaponSkillTemplate(entry.Name, entry.Value))
            .ToArray());
    }
}
