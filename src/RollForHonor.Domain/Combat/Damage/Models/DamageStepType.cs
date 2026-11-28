namespace RollForHonor.Domain.Combat.Damage.Models;

/// <summary>
/// Identifies a stage recorded in a damage calculation.
/// </summary>
public enum DamageStepType
{
    WeaponRoll,
    FlatBonus,
    AttackQuality,
    AttackerModifier,
    DamageConversion,
    AuraAbsorption,
    ShieldAbsorption,
    ArmorMitigation,
    ResistanceMitigation,
    Finalization,

    /// <summary>An independent critical d20 check applied after primary quality.</summary>
    CriticalCheck,

    /// <summary>A recipient-side received-damage coefficient applied after defenses.</summary>
    TargetModifier,

    /// <summary>A captured skill coefficient applied to weapon-base rolls before separate source additions.</summary>
    SkillBaseMultiplier
}
