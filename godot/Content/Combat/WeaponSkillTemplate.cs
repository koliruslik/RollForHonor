#nullable enable
using System;
using System.Linq;
using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;

namespace RollForHonor.Godot.Content.Combat;

/// <summary>Shares one immutable weapon's attack content, delivery parameters and descriptions across any actor and the skill window.</summary>
public sealed class WeaponSkillTemplate
{
    /// <summary>Gets the stable weapon branch: bow, sword or wand.</summary>
    public string Branch { get; }

    /// <summary>Gets the immutable JSON snapshot used by delivery and presentation.</summary>
    public JsonElement Parameters { get; }

    /// <summary>Gets the English primary skill name used as a localization key.</summary>
    public string PrimaryName => Parameters.GetProperty("primaryName").GetString()!;

    /// <summary>Gets the English secondary skill name used as a localization key.</summary>
    public string SecondaryName => Parameters.GetProperty("name").GetString()!;

    /// <summary>Gets the secondary skill's base mana cost.</summary>
    public decimal Mana => Parameters.GetProperty("mana").GetDecimal();

    /// <summary>Gets secondary recovery in unpaused game seconds.</summary>
    public double Cooldown => Parameters.GetProperty("cooldown").GetDouble();

    internal WeaponSkillTemplate(string branch, JsonElement parameters)
    {
        Branch = branch;
        Parameters = parameters.Clone();
        var positive = branch == "wand" ? new[] { "range", "jumpRange", "jumpDelay" }
            : new[] { "distance", "duration" };
        positive = positive
            .Concat(new[] { "mana", "cooldown", "damage", "primaryRange", "projectileSpeed", "projectileLifetime" })
            .Concat(branch == "sword" ? new[] { "strikeRange", "primaryWindow", "secondaryWindow" } : Array.Empty<string>())
            .ToArray();
        if (positive.Any(field => !double.IsFinite(parameters.GetProperty(field).GetDouble()) || parameters.GetProperty(field).GetDouble() <= 0)
            || new[] { "name", "primaryName", "description", "primaryDescription", "upgrade" }.Any(field => string.IsNullOrWhiteSpace(parameters.GetProperty(field).GetString()))
            || branch == "wand" && parameters.GetProperty("targets").GetInt32() is < 1 or > 32
            || branch == "bow" && (parameters.GetProperty("damageTakenIncrease").GetDecimal() < 0 || parameters.GetProperty("debuffDuration").GetDouble() <= 0)
            || branch == "sword" && parameters.GetProperty("sectorDot").GetDouble() is < -1 or > 1
            || branch is not ("bow" or "sword" or "wand"))
        {
            throw new InvalidOperationException($"Invalid weapon skill template: {branch}.");
        }
    }

    /// <summary>Captures attack content using this template and optional equipment or an actor's authored primary fixture.</summary>
    /// <param name="weapon">Equipped weapon with its captured base scaling, or null for an actor without inventory equipment.</param>
    /// <param name="speed">Resolved positive attack-speed coefficient.</param>
    /// <param name="secondary">Whether to capture the secondary skill.</param>
    /// <param name="primary">Optional unequipped actor primary content, preserving authored damage, accuracy and cadence.</param>
    /// <returns>One immutable launch definition; no actor, input controller or live state is captured.</returns>
    public AttackDefinition CreateAttack(ItemInstance? weapon, decimal speed, bool secondary, AttackDefinition? primary = null)
    {
        if (!secondary && weapon is null && primary is not null)
        {
            return primary.BaseCosts.Count == 0 ? primary : new(primary.Key, primary.Attack, primary.Cooldown, [], primary.ExecutionRules);
        }

        var type = Branch == "sword" ? DamageType.Slashing : Branch == "wand" ? DamageType.Lightning : DamageType.Piercing;
        var damage = weapon?.Base.Weapon is not null ? ItemBaseScaling.WeaponDamage(weapon)
            : primary?.Attack.Damage ?? [new DamageComponent(new(1, 6), 3, type)];
        var multiplier = secondary ? Parameters.GetProperty("damage").GetDecimal() : 1;
        var chain = secondary && Branch == "wand";
        var payload = damage
            .Select(component => new DamageComponent(component.Dice, component.FlatDamage,
                chain ? DamageType.Lightning : component.Type, component.Multiplier))
            .ToArray();
        var projectile = Branch != "sword" && !chain;
        var tags = Branch == "sword" ? AttackTags.Melee : AttackTags.Ranged;
        tags |= projectile ? AttackTags.Projectile : AttackTags.None;
        tags |= Branch == "wand" ? AttackTags.Spell : AttackTags.None;
        CombatEffectDefinition[] effects = secondary && Branch == "bow"
            ? [new DamageTakenEffectDefinition(DamageTakenEffectDefinition.ExposedId, Parameters.GetProperty("damageTakenIncrease").GetDecimal(),
                TimeSpan.FromSeconds(Parameters.GetProperty("debuffDuration").GetDouble()))] : [];

        return new(secondary ? "weapon-secondary" : "arena-shot",
            new(new(1, 20), primary?.Attack.AttackModifier ?? 8, NaturalOutcomeShiftRules.Standard, payload, effects, tags,
                skillBaseDamageMultiplier: multiplier),
            TimeSpan.FromSeconds(secondary ? Cooldown
                : (double)(1 / Math.Max(0.01m, (weapon?.Base.Weapon?.AttacksPerSecond ?? 4) * speed))),
            secondary ? [new(new("mana"), Mana)] : [],
            new(AttackRepeatPolicy.OncePerTarget,
                projectile ? AttackStopCondition.CombatantContact | AttackStopCondition.EnvironmentContact : AttackStopCondition.None,
                TimeSpan.FromSeconds(projectile ? Parameters.GetProperty("projectileLifetime").GetDouble()
                    : Branch == "wand" ? Math.Max(2, Parameters.GetProperty("jumpDelay").GetDouble() * Parameters.GetProperty("targets").GetInt32() + 0.2)
                    : Math.Max(2, Parameters.GetProperty(secondary ? "secondaryWindow" : "primaryWindow").GetDouble() + 0.2))));
    }
}
