using System.Collections.Generic;
using System.Linq;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Builds explanation snapshots from committed combat results without recalculation or randomness.</summary>
public static class CombatInspectionTopics
{
    /// <summary>Captures the attack roll, bonus and every actual damage die.</summary>
    /// <param name="source">The source display name.</param>
    /// <param name="target">The target display name.</param>
    /// <param name="resolved">The committed result.</param>
    /// <returns>A roll card retaining its original facts.</returns>
    public static InspectionTopic Dice(string source, string target, ResolvedCombat resolved)
    {
        var roll = resolved.Resolution.Result.Target.AttackRoll;
        var facts = resolved.Resolution.DiceTrace.Rolls
            .Select(value => new InspectionFact($"{value.Formula} [{string.Join(", ", value.Results)}] = {value.Total}", HonorTheme.Parchment));

        return new(L.Format($"{source} → {target} · d20 {roll?.Roll.Total.ToString() ?? "—"}"),
            roll?.ToString() ?? L.Text("This action did not include an attack roll."), HonorTheme.Secondary,
            [CombatGlossary.Link(new StatKey(StatType.AttackModifier))], facts);
    }

    /// <summary>Captures actual rolls and effective damage changes in one compact card.</summary>
    /// <param name="result">The committed target result.</param>
    /// <returns>A damage explanation, including an explicit absent-stage state.</returns>
    public static InspectionTopic Damage(TargetCombatResult result)
    {
        if (result.DamageResolution is not { } damage)
        {
            return new(L.Text("Damage"), L.Text("This action did not include a damage stage."), HonorTheme.Secondary);
        }

        var facts = new List<InspectionFact>
        {
            new(L.Format($"Total damage: {damage.AfterDefenses.Damage.Components.Sum(component => component.Amount)}"), HonorTheme.Parchment)
        };
        facts.AddRange(damage.AfterDefenses.Damage.Components
            .Select(component => component.Type)
            .Distinct()
            .Order()
            .Select(type => new InspectionFact(L.Format($"{type}: {Amount(damage.AfterDefenses.Damage, type)}"), CombatGlossary.DamageColor(type))));

        foreach (var step in damage.AfterDefenses.Breakdown.Steps)
        {
            var changes = TypedFacts(step.Input, step.Output);
            if (step.Type != DamageStepType.WeaponRoll && changes.Length == 0)
            {
                continue;
            }

            facts.Add(new(StepName(step.Type), HonorTheme.Parchment));
            if (step.Type != DamageStepType.SkillBaseMultiplier)
            {
                for (var index = 0; index < step.ComponentRolls.Count; index++)
                {
                    var recorded = step.ComponentRolls[index];
                    var component = recorded.Component;
                    var faces = string.Join(", ", recorded.Roll.Results);
                    facts.Add(new(L.Format($"{component.Type}: {recorded.Roll.Formula} [{faces}] {component.FlatDamage:+0;-0;0} → {recorded.Amount}"), CombatGlossary.DamageColor(component.Type)));
                    if (component.Multiplier != 1)
                    {
                        facts.Add(new(L.Format($"Damage multiplier: ×{component.Multiplier:0.####}"), HonorTheme.Secondary));
                    }
                }
            }

            if (step.Multiplier is { } coefficient && coefficient != 1)
            {
                facts.Add(new(L.Format($"Damage multiplier: ×{coefficient:0.####}"), HonorTheme.Secondary));
            }

            if (step.DecisionRoll is null && step.FlatBonus is { } flat && flat != 0)
            {
                facts.Add(new(L.Format($"Added flat damage: {flat:+0;-0;0}"), HonorTheme.Secondary));
            }

            if (step.Type != DamageStepType.WeaponRoll)
            {
                facts.AddRange(changes);
            }
        }

        return new(L.Text("Damage breakdown"), "",
            HonorTheme.Secondary, facts: facts);
    }

    private static string StepName(DamageStepType type) => type switch
    {
        DamageStepType.WeaponRoll => L.Text("Weapon dice"),
        DamageStepType.SkillBaseMultiplier => L.Text("Skill base damage"),
        DamageStepType.AttackerModifier => L.Text("Source modifiers"),
        DamageStepType.TargetModifier => L.Text("Damage taken penalty"),
        DamageStepType.CriticalCheck => L.Text("Critical damage"),
        DamageStepType.AttackQuality => L.Text("Attack quality"),
        DamageStepType.ArmorMitigation => L.Text("Armor reduction"),
        DamageStepType.ResistanceMitigation => L.Text("Resistance reduction"),
        DamageStepType.Finalization => L.Text("Minimum physical damage"),
        _ => type.ToString()
    };

    private static InspectionFact[] TypedFacts(DamagePacket before, DamagePacket after) => before.Components
        .Concat(after.Components)
        .Select(component => component.Type)
        .Distinct()
        .Order()
        .Where(type => Amount(before, type) != Amount(after, type))
        .Select(type => new InspectionFact(L.Format($"{type}  {Amount(before, type)} → {Amount(after, type)}"), CombatGlossary.DamageColor(type)))
        .ToArray();

    private static int Amount(DamagePacket packet, DamageType type) => packet.Components
        .Where(component => component.Type == type)
        .Sum(component => component.Amount);
}
