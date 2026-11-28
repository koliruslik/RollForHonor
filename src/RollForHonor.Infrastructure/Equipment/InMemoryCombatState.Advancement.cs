using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <summary>Reads the independent skill-point budget at a consistent session version.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <returns>The session version and immutable point/rank budget.</returns>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    public (long Version, SkillAdvancement Budget) ReadSkillAdvancement(CombatantId owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        lock (_gate)
        {
            return (_data.Version, _data.SkillAdvancement[owner]);
        }
    }

    /// <summary>Atomically spends one earned skill point on the next secondary rank.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <param name="expectedVersion">The session version of the displayed choice.</param>
    /// <param name="branch">The stable bow, sword or wand skill identity.</param>
    /// <returns>True on publication; false when stale, defeated, unsupported, unaffordable or capped.</returns>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="OverflowException">The session version overflows; no spending is published.</exception>
    public bool TryUpgradeSkill(CombatantId owner, long expectedVersion, string branch)
    {
        ArgumentNullException.ThrowIfNull(owner);
        lock (_gate)
        {
            var budget = _data.SkillAdvancement[owner];
            if (_data.Version != expectedVersion || _data.Actors[owner].IsDefeated || !SkillAdvancement.Supports(branch)
                || budget.AvailablePoints == 0 || budget.GetRank(branch) >= SkillAdvancement.MaximumRank)
            {
                return false;
            }

            _data = _data with
            {
                Version = checked(_data.Version + 1),
                SkillAdvancement = _data.SkillAdvancement.SetItem(owner, budget.Upgrade(branch))
            };

            return true;
        }
    }

    /// <summary>Atomically returns one paid secondary rank and one skill point.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <param name="expectedVersion">The session version of the displayed choice.</param>
    /// <param name="branch">The stable bow, sword or wand skill identity.</param>
    /// <returns>True on publication; false when stale, defeated, unsupported or already at rank one.</returns>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="OverflowException">The version overflows; nothing is published.</exception>
    public bool TryRefundSkill(CombatantId owner, long expectedVersion, string branch)
    {
        ArgumentNullException.ThrowIfNull(owner);
        lock (_gate)
        {
            var budget = _data.SkillAdvancement[owner];
            if (_data.Version != expectedVersion || _data.Actors[owner].IsDefeated || !SkillAdvancement.Supports(branch)
                || budget.GetRank(branch) <= 1)
            {
                return false;
            }

            _data = _data with
            {
                Version = checked(_data.Version + 1),
                SkillAdvancement = _data.SkillAdvancement.SetItem(owner, budget.Refund(branch))
            };

            return true;
        }
    }

    /// <inheritdoc />
    public (long Version, AttributeAdvancement Budget) ReadAttributeAdvancement(CombatantId owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        lock (_gate)
        {
            return (_data.Version, _data.AttributeAdvancement[owner]);
        }
    }

    /// <inheritdoc />
    public bool TryAllocateAttribute(CombatantId owner, long expectedVersion, StatType attribute)
    {
        ArgumentNullException.ThrowIfNull(owner);

        lock (_gate)
        {
            var budget = _data.AttributeAdvancement[owner];

            if (expectedVersion != _data.Version || !AttributeAdvancement.CanAllocate(attribute) || budget.AvailablePoints == 0)
            {
                return false;
            }

            var profile = _data.Equipment[owner].NonEquipmentProfile;
            var key = new StatKey(attribute);
            var updated = new StatProfile(profile.BaseValues.With(key, profile.BaseValues.Get(key) + 1), profile.Modifiers);
            var next = ApplyEquipmentStats(_data, owner, updated, _data.Equipment[owner].Loadout);
            _data = next with { AttributeAdvancement = next.AttributeAdvancement.SetItem(owner, budget.SpendPoint()) };

            return true;
        }
    }
}
