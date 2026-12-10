using System.Collections.Immutable;
using System.Text.Json;
using RollForHonor.Application.Rewards;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Resources.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Persistence;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <summary>Captures authoritative actors, ownership, progression, resource balances, deadlines and consumption receipts under one lock.</summary>
    /// <returns>Self-contained value data; no adapter, service or random source is serialized.</returns>
    public JsonElement CaptureSnapshot()
    {
        lock (_gate)
        {
            return SnapshotJson.Capture(new StateSave(_data.Version, _data.Actors.Values.Select(actor =>
            {
                var equipment = _data.Equipment.GetValueOrDefault(actor.Id);
                return new ActorSave(actor, equipment?.NonEquipmentProfile, equipment?.OwnedItems.Values.ToArray() ?? [],
                    equipment?.Loadout.Slots.Select(slot => KeyValuePair.Create(slot.Key, slot.Value.Id)).ToArray() ?? [],
                    _data.Resources[actor.Id].Select(pool => KeyValuePair.Create(pool.Key.Value, pool.Value)).ToArray(),
                    _data.ExperienceTotals.GetValueOrDefault(actor.Id), _data.AttributeAdvancement.GetValueOrDefault(actor.Id),
                    _data.SkillAdvancement.GetValueOrDefault(actor.Id), _data.GoldBalances.GetValueOrDefault(actor.Id),
                    _data.InfiniteGoldOwners.Contains(actor.Id));
            }).ToArray(), _data.Cooldowns.Select(entry => new CooldownSave(entry.Key.Item1, entry.Key.Item2, entry.Value)).ToArray(),
                _data.Starts.Select(entry => new StartSave(entry.Key, entry.Value.SourceId, entry.Value.Key, entry.Value.AttackId)).ToArray(),
                _data.Applied.ToArray(), _data.ExperienceReceipts.ToArray(), _data.UpgradeReceipts.ToArray(), _data.GoldRewards.Values.ToArray(),
                _data.SoldItems.ToArray(), _data.CollectedGold.ToArray(), _data.RetiredGoldSources.ToArray()));
        }
    }

    /// <summary>Validates a captured session in isolation and publishes it in one replacement.</summary>
    /// <param name="snapshot">Value data previously produced by CaptureSnapshot.</param>
    /// <exception cref="JsonException">The snapshot is malformed.</exception>
    /// <exception cref="ArgumentException">A captured domain invariant or identity relationship is invalid.</exception>
    /// <exception cref="InvalidOperationException">An equipment or resource invariant is invalid.</exception>
    public void RestoreSnapshot(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<StateSave>(snapshot);
        var staging = new InMemoryCombatState(_equipmentRules);
        foreach (var entry in saved.Actors)
        {
            var id = entry.Actor.Id;
            if (entry.Profile is null)
            {
                staging.AddCombatant(entry.Actor, entry.Resources.Select(pool => new ResourceAmount(new(pool.Key), pool.Value)).ToArray());
            }
            else
            {
                staging.AddStatCombatant(id, entry.Profile);
                foreach (var item in entry.Items)
                {
                    staging.RegisterOwnedItem(id, item);
                }

                var owned = staging._data.Equipment[id].OwnedItems;
                var loadout = new EquipmentLoadout(entry.Slots.Select(slot => KeyValuePair.Create(slot.Key, owned[slot.Value])));
                staging.ValidateLoadout(staging._data.Equipment[id], loadout);
                staging._data = ApplyEquipmentStats(staging._data, id, entry.Profile, loadout);
                var projected = staging._data.Actors[id];
                if (projected.MaxHealth != entry.Actor.MaxHealth || projected.Armor != entry.Actor.Armor
                    || projected.EvasionRating != entry.Actor.EvasionRating || entry.Attributes is null || entry.Skills is null
                    || entry.Experience < 0 || entry.Gold < 0
                    || entry.Resources.Any(pool => pool.Value < 0 || pool.Key == "mana" && pool.Value > staging._data.Stats[id].Get(new(StatType.MaxMana))))
                {
                    throw new ArgumentException("Saved actor projection, progression or resource balance is invalid.");
                }

                staging._data = staging._data with
                {
                    Actors = staging._data.Actors.SetItem(id, entry.Actor),
                    Resources = staging._data.Resources.SetItem(id, entry.Resources.ToImmutableDictionary(pool => new ResourceId(pool.Key), pool => pool.Value)),
                    ExperienceTotals = staging._data.ExperienceTotals.SetItem(id, entry.Experience),
                    AttributeAdvancement = staging._data.AttributeAdvancement.SetItem(id, entry.Attributes),
                    SkillAdvancement = staging._data.SkillAdvancement.SetItem(id, entry.Skills),
                    GoldBalances = staging._data.GoldBalances.SetItem(id, entry.Gold),
                    InfiniteGoldOwners = entry.InfiniteGold ? staging._data.InfiniteGoldOwners.Add(id) : staging._data.InfiniteGoldOwners
                };
            }
        }

        var retiredGoldSources = (saved.RetiredGoldSources ?? []).ToImmutableHashSet();
        if (saved.Version < 0 || retiredGoldSources.Any(id => id is null || staging._data.Actors.ContainsKey(id)
                || !saved.GoldRewards.Any(reward => reward.SourceId == id))
            || saved.Cooldowns.Any(value => !staging._data.Actors.ContainsKey(value.Owner) || string.IsNullOrWhiteSpace(value.Key))
            || saved.Starts.Any(value => !staging._data.Actors.ContainsKey(value.Owner) || value.Request == Guid.Empty || value.Attack == Guid.Empty)
            || saved.GoldRewards.Any(value => staging._data.Actors.TryGetValue(value.SourceId, out var actor)
                ? !actor.IsDefeated : !retiredGoldSources.Contains(value.SourceId))
            || saved.SoldItems.Any(value => staging._data.Equipment.Values.Any(owner => owner.OwnedItems.ContainsKey(value))))
        {
            throw new ArgumentException("Saved session relationships are invalid.");
        }

        var restored = staging._data with
        {
            Version = saved.Version,
            Cooldowns = saved.Cooldowns.ToImmutableDictionary(value => (value.Owner, value.Key), value => value.ReadyAt),
            Starts = saved.Starts.ToImmutableDictionary(value => value.Request, value => new StartReceipt(value.Owner, value.Key, value.Attack)),
            Applied = saved.Applied.ToImmutableHashSet(),
            ExperienceReceipts = saved.ExperienceReceipts.ToImmutableHashSet(),
            UpgradeReceipts = saved.UpgradeReceipts.ToImmutableHashSet(),
            GoldRewards = saved.GoldRewards.ToImmutableDictionary(value => value.SourceId),
            RetiredGoldSources = retiredGoldSources,
            SoldItems = saved.SoldItems.ToImmutableHashSet(StringComparer.Ordinal),
            CollectedGold = saved.CollectedGold.ToImmutableHashSet()
        };
        lock (_gate)
        {
            _data = restored;
        }
    }

    private sealed record ActorSave(CombatantSnapshot Actor, StatProfile? Profile, ItemInstance[] Items,
        KeyValuePair<EquipmentSlot, string>[] Slots, KeyValuePair<string, decimal>[] Resources, long Experience,
        AttributeAdvancement? Attributes, SkillAdvancement? Skills, long Gold, bool InfiniteGold);
    private sealed record CooldownSave(CombatantId Owner, string Key, TimeSpan ReadyAt);
    private sealed record StartSave(Guid Request, CombatantId Owner, string Key, Guid Attack);
    private sealed record StateSave(long Version, ActorSave[] Actors, CooldownSave[] Cooldowns, StartSave[] Starts,
        Guid[] Applied, CombatantId[] ExperienceReceipts, Guid[] UpgradeReceipts, GoldReward[] GoldRewards, string[] SoldItems,
        CombatantId[] CollectedGold, CombatantId[]? RetiredGoldSources = null);
}
