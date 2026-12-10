using System.Collections.Immutable;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <summary>Retires actors no longer represented by the host while preserving compact reward and replay receipts.</summary>
    /// <param name="retained">Registered identities still required by the session's physical actors.</param>
    /// <returns>The number of removed actor records; zero leaves the session version unchanged.</returns>
    /// <exception cref="ArgumentNullException">The collection is null.</exception>
    /// <exception cref="ArgumentException">An identity is null or is not registered.</exception>
    /// <exception cref="OverflowException">The session version cannot advance; no state is published.</exception>
    /// <remarks>The host must end deliveries and remove schedules targeting retired actors before calling this method.
    /// Captured source characteristics in effects on retained actors remain independent of retired live state.</remarks>
    public int RetainCombatants(IEnumerable<CombatantId> retained)
    {
        ArgumentNullException.ThrowIfNull(retained);
        var identities = retained.ToHashSet();
        lock (_gate)
        {
            if (identities.Any(id => id is null || !_data.Actors.ContainsKey(id)))
            {
                throw new ArgumentException("Retained actors must identify registered combatants.", nameof(retained));
            }

            var retired = _data.Actors.Keys
                .Where(id => !identities.Contains(id))
                .ToHashSet();
            if (retired.Count == 0)
            {
                return 0;
            }

            var next = _data with
            {
                Version = checked(_data.Version + 1),
                Actors = _data.Actors.RemoveRange(retired),
                Profiles = _data.Profiles.RemoveRange(retired),
                Stats = _data.Stats.RemoveRange(retired),
                Equipment = _data.Equipment.RemoveRange(retired),
                Resources = _data.Resources.RemoveRange(retired),
                ExperienceTotals = _data.ExperienceTotals.RemoveRange(retired),
                AttributeAdvancement = _data.AttributeAdvancement.RemoveRange(retired),
                SkillAdvancement = _data.SkillAdvancement.RemoveRange(retired),
                GoldBalances = _data.GoldBalances.RemoveRange(retired),
                InfiniteGoldOwners = _data.InfiniteGoldOwners.Except(retired),
                Cooldowns = _data.Cooldowns
                    .Where(entry => !retired.Contains(entry.Key.Item1))
                    .ToImmutableDictionary(),
                Starts = _data.Starts
                    .Where(entry => !retired.Contains(entry.Value.SourceId))
                    .ToImmutableDictionary(),
                RetiredGoldSources = _data.RetiredGoldSources.Union(retired.Where(_data.GoldRewards.ContainsKey))
            };

            _data = next;
            _starterSelections.ExceptWith(retired);
            return retired.Count;
        }
    }
}
