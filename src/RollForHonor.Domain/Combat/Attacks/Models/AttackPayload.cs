using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Dice.Models;

namespace RollForHonor.Domain.Combat.Attacks.Models;

/// <summary>
/// Describes the immutable rules and payload of an attack.
/// </summary>
public sealed record AttackPayload
{
    /// <summary>Gets the formula used to roll the attack.</summary>
    public DiceFormula AttackRoll { get; }

    /// <summary>Gets the flat modifier applied to the attack roll.</summary>
    public int AttackModifier { get; }

    /// <summary>Gets the natural-roll rules used to shift the attack outcome.</summary>
    public NaturalOutcomeShiftRules OutcomeShiftRules { get; }

    /// <summary>Gets the attack's typed damage components.</summary>
    public IReadOnlyList<DamageComponent> Damage { get; }

    /// <summary>Gets the effects carried by the attack.</summary>
    public IReadOnlyList<CombatEffectDefinition> Effects { get; }

    /// <summary>Gets immutable behavior definitions; these are not applied as persistent recipient statuses.</summary>
    public IReadOnlyList<AttackBehaviorDefinition> Behaviors { get; }

    /// <summary>Gets the classifications used by combat rules.</summary>
    public AttackTags Tags { get; }

    /// <summary>Gets the captured skill coefficient applied only to weapon-base components, before separate source additions.</summary>
    public decimal SkillBaseDamageMultiplier { get; }

    /// <summary>Gets the captured base weapon cadence used to normalize flat bonuses and select weapon-sized bonus dice, or null for independent attacks.</summary>
    public decimal? WeaponAttacksPerSecond { get; }

    /// <summary>
    /// Creates a validated attack payload.
    /// </summary>
    /// <param name="attackRoll">The formula used by the attack-roll stage.</param>
    /// <param name="attackModifier">The flat value added to the attack roll.</param>
    /// <param name="outcomeShiftRules">Natural-roll rules that shift the classified outcome.</param>
    /// <param name="damage">Typed dice and flat damage components.</param>
    /// <param name="effects">Effect definitions carried by the attack.</param>
    /// <param name="tags">Known classifications used by conditional rules.</param>
    /// <param name="behaviors">Optional behavior definitions selected and scheduled by composition.</param>
    /// <param name="skillBaseDamageMultiplier">Positive skill coefficient; one leaves weapon-base damage unchanged.</param>
    /// <param name="weaponAttacksPerSecond">Optional positive base weapon attacks per second, before character speed bonuses.</param>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    /// <exception cref="ArgumentException">A damage, status or behavior collection contains a null item.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Tags contain an unknown flag, the skill coefficient is not positive, or a supplied weapon cadence is not positive.</exception>
    public AttackPayload(
        DiceFormula attackRoll,
        int attackModifier,
        NaturalOutcomeShiftRules outcomeShiftRules,
        IReadOnlyList<DamageComponent> damage,
        IReadOnlyList<CombatEffectDefinition> effects,
        AttackTags tags, IReadOnlyList<AttackBehaviorDefinition>? behaviors = null, decimal skillBaseDamageMultiplier = 1,
        decimal? weaponAttacksPerSecond = null)
    {
        ArgumentNullException.ThrowIfNull(attackRoll);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(outcomeShiftRules);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(skillBaseDamageMultiplier);
        if (weaponAttacksPerSecond is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponAttacksPerSecond));
        }
        var behaviorValues = behaviors?.ToArray() ?? [];
        if (behaviorValues.Any(behavior => behavior is null))
            throw new ArgumentException("Attack behaviors cannot contain null.", nameof(behaviors));

        if (damage.Any(component => component is null))
        {
            throw new ArgumentException(
                "An attack cannot contain null damage components.",
                nameof(damage));
        }

        if (effects.Any(effect => effect is null))
        {
            throw new ArgumentException(
                "An attack cannot contain null effects.",
                nameof(effects));
        }

        const AttackTags knownTags =
            AttackTags.Melee |
            AttackTags.Ranged |
            AttackTags.Projectile |
            AttackTags.Spell |
            AttackTags.Area;

        if ((tags & ~knownTags) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tags));
        }

        AttackRoll = attackRoll;
        AttackModifier = attackModifier;
        OutcomeShiftRules = outcomeShiftRules;
        Damage = Array.AsReadOnly(damage.ToArray());
        Effects = Array.AsReadOnly(effects.ToArray());
        Behaviors = Array.AsReadOnly(behaviorValues);
        Tags = tags;
        SkillBaseDamageMultiplier = skillBaseDamageMultiplier;
        WeaponAttacksPerSecond = weaponAttacksPerSecond;
    }
}
