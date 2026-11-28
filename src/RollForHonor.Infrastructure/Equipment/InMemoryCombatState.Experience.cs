using RollForHonor.Application.Stats;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <summary>Reads experience and current level without changing either point budget.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <param name="curve">The session's configured cumulative level thresholds.</param>
    /// <returns>One consistent experience view; current and required are zero at the level cap.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    public ExperienceRead ReadExperience(CombatantId owner, ExperienceCurve curve)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(curve);

        lock (_gate)
        {
            var level = (int)_data.Stats[owner].Get(new(StatType.CharacterLevel));
            var total = _data.ExperienceTotals[owner];
            var progress = curve.Progress(total, level);

            return new(_data.Version, total, level, progress.Current, progress.Required);
        }
    }

    /// <summary>Credits one confirmed defeat directly, atomically updating level and both advancement budgets without healing.</summary>
    /// <param name="owner">The registered stat-managed reward recipient.</param>
    /// <param name="defeated">The registered defeated actor, unique across experience rewards in this session.</param>
    /// <param name="baseAmount">The positive configured monster reward before the recipient's ExperienceGain coefficient.</param>
    /// <param name="curve">The session's immutable cumulative level thresholds.</param>
    /// <returns>The newly credited reward, or null when this defeat was already credited.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The base reward is not positive.</exception>
    /// <exception cref="ArgumentException">The recipient is the defeated actor or recomposition invalidates equipment.</exception>
    /// <exception cref="KeyNotFoundException">A participant is absent or the recipient is not stat-managed.</exception>
    /// <exception cref="InvalidOperationException">The reward source is still alive.</exception>
    /// <exception cref="OverflowException">Reward, stat or version arithmetic overflows; nothing is published.</exception>
    public ExperienceAward? TryAwardExperience(CombatantId owner, CombatantId defeated, long baseAmount, ExperienceCurve curve)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(defeated);
        ArgumentNullException.ThrowIfNull(curve);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseAmount);

        if (owner == defeated)
        {
            throw new ArgumentException("A combatant cannot award experience for its own defeat.", nameof(defeated));
        }

        lock (_gate)
        {
            if (_data.ExperienceReceipts.Contains(defeated))
            {
                return null;
            }

            if (!_data.Actors[defeated].IsDefeated)
            {
                throw new InvalidOperationException("Experience requires a confirmed defeat.");
            }

            var amount = checked((long)decimal.Ceiling(baseAmount * _data.Stats[owner].Get(new(StatType.ExperienceGain))));
            var total = checked(_data.ExperienceTotals[owner] + amount);
            var before = (int)_data.Stats[owner].Get(new(StatType.CharacterLevel));
            var level = Math.Max(before, curve.LevelFor(total));
            var next = StageExperience(_data, owner, total, level);
            _data = next with
            {
                ExperienceTotals = next.ExperienceTotals.SetItem(owner, total),
                ExperienceReceipts = next.ExperienceReceipts.Add(defeated)
            };

            return new(amount, before, level);
        }
    }

    /// <summary>Adds exact administrative experience, applying ordinary thresholds and point awards without reward bonuses.</summary>
    /// <param name="owner">The registered stat-managed recipient.</param>
    /// <param name="amount">The positive integer experience quantity.</param>
    /// <param name="curve">The active cumulative level thresholds.</param>
    /// <returns>The exact award and resulting level transition.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The quantity is not positive.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="ArgumentException">Recomposition would invalidate equipment.</exception>
    /// <exception cref="OverflowException">XP, stats or version overflow; nothing is published.</exception>
    public ExperienceAward AddAdminExperience(CombatantId owner, long amount, ExperienceCurve curve)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(curve);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        lock (_gate)
        {
            var before = (int)_data.Stats[owner].Get(new(StatType.CharacterLevel));
            var total = checked(_data.ExperienceTotals[owner] + amount);
            var level = Math.Max(before, curve.LevelFor(total));
            _data = StageExperience(_data, owner, total, level);

            return new(amount, before, level);
        }
    }

    /// <summary>Raises the administrative character level by exactly one, synchronizing its XP floor and normal point awards.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <param name="curve">The active cumulative level thresholds.</param>
    /// <returns>The level transition, or null when the actor is already level ten.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="ArgumentException">Recomposition would invalidate equipment.</exception>
    /// <exception cref="OverflowException">Stat or version arithmetic overflows; nothing is published.</exception>
    public ExperienceAward? RaiseAdminLevel(CombatantId owner, ExperienceCurve curve)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(curve);
        lock (_gate)
        {
            var before = (int)_data.Stats[owner].Get(new(StatType.CharacterLevel));
            if (before >= 10)
            {
                return null;
            }

            var current = _data.ExperienceTotals[owner];
            var total = Math.Max(current, curve.TotalForLevel(before + 1));
            _data = StageExperience(_data, owner, total, before + 1);

            return new(total - current, before, before + 1);
        }
    }

    private static SessionData StageExperience(SessionData data, CombatantId owner, long total, int level)
    {
        var equipment = data.Equipment[owner];
        var profile = equipment.NonEquipmentProfile;
        var next = ApplyEquipmentStats(data, owner,
            new(profile.BaseValues.With(new(StatType.CharacterLevel), level), profile.Modifiers), equipment.Loadout);

        return next with { ExperienceTotals = next.ExperienceTotals.SetItem(owner, total) };
    }

}
