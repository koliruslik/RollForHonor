using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <summary>Adds an exact administrative gold quantity without creating a world pickup.</summary>
    /// <param name="owner">The registered stat-managed wallet owner.</param>
    /// <param name="amount">The positive integer gold quantity.</param>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The quantity is not positive.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="OverflowException">The balance or version overflows; nothing is published.</exception>
    public void AddAdminGold(CombatantId owner, long amount)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        lock (_gate)
        {
            _ = _data.Equipment[owner];
            _data = _data with
            {
                Version = checked(_data.Version + 1),
                GoldBalances = _data.GoldBalances.SetItem(owner, checked(_data.GoldBalances.GetValueOrDefault(owner) + amount))
            };
        }
    }

    /// <summary>Enables or disables administrative free-gold payments without rewriting the saved exact balance.</summary>
    /// <param name="owner">The registered stat-managed wallet owner.</param>
    /// <param name="enabled">True to bypass gold payments; false to restore normal payment checks.</param>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="OverflowException">The session version overflows.</exception>
    public void SetInfiniteGold(CombatantId owner, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(owner);
        lock (_gate)
        {
            _ = _data.Equipment[owner];
            if (_data.InfiniteGoldOwners.Contains(owner) == enabled)
            {
                return;
            }

            _data = _data with
            {
                Version = checked(_data.Version + 1),
                InfiniteGoldOwners = enabled ? _data.InfiniteGoldOwners.Add(owner) : _data.InfiniteGoldOwners.Remove(owner)
            };
        }
    }
}
