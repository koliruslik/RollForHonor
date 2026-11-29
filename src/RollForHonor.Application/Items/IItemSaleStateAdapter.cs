using RollForHonor.Application.Equipment.Ports;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Application.Items;

/// <summary>Atomically retires sold item identities and credits the owning wallet within the same session version.</summary>
public interface IItemSaleStateAdapter : IEquipmentStateAdapter
{
    /// <summary>Removes canonical ownership/equipment contributions and credits the calculated value once.</summary>
    /// <param name="owner">The living registered seller.</param>
    /// <param name="itemId">The canonical owned instance.</param>
    /// <param name="expectedVersion">The version used for dependent-equipment capacity validation.</param>
    /// <returns>The gold credited, or zero for stale, absent, sold or defeated requests.</returns>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="ArgumentException">The identity is blank.</exception>
    /// <exception cref="KeyNotFoundException">The owner is not registered.</exception>
    /// <exception cref="OverflowException">Wallet or version arithmetic overflows; nothing is published.</exception>
    /// <remarks>The caller validates space for equipment returned to the bag.</remarks>
    long TrySellOwnedItem(CombatantId owner, string itemId, long expectedVersion);

    /// <summary>Retires an unowned captured ground item and credits its value without using bag capacity.</summary>
    /// <param name="owner">The living registered seller.</param>
    /// <param name="item">The scene-authorized nearby ground snapshot.</param>
    /// <param name="expectedVersion">The captured session version.</param>
    /// <returns>The gold credited, or zero for stale, already owned/sold or defeated requests.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="KeyNotFoundException">The owner is not registered.</exception>
    /// <exception cref="OverflowException">Wallet or version arithmetic overflows; nothing is published.</exception>
    long TrySellGroundItem(CombatantId owner, ItemInstance item, long expectedVersion);
}
