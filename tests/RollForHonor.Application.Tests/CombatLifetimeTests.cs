using System.Text.Json;
using System.Text.Json.Nodes;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Application.Rewards;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Damage.Services;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Effects.Services;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Resolution.Services;
using RollForHonor.Domain.Combat.Resolution.Services.Steps;
using RollForHonor.Domain.Combat.State.Changes;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.State.Services;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Dice;
using RollForHonor.Infrastructure.Persistence;

namespace RollForHonor.Application.Tests;

/// <summary>Protects bounded effect capture, actor retirement and retained rewards across persistence boundaries.</summary>
public sealed class CombatLifetimeTests
{
    /// <summary>Repeated reciprocal effects retain source characteristics without nesting prior effects or exhausting JSON depth.</summary>
    [Fact]
    public void ReciprocalEffectsRemainBoundedAfterOneHundredApplications()
    {
        var state = new InMemoryCombatState();
        var first = new CombatantId(Guid.NewGuid());
        var second = new CombatantId(Guid.NewGuid());
        state.AddCombatant(new(first, 100, 100, 7, 9, [], []));
        state.AddCombatant(new(second, 100, 100, 11, 13, [], []));
        var definition = PeriodicDefinition();
        var payload = new AttackPayload(new(1, 20), 0, NaturalOutcomeShiftRules.Standard, [], [definition], AttackTags.None);
        var resolver = new CombatEffectResolver(new ResolutionEffectInstanceIdFactory());
        for (var index = 0; index < 100; index++)
        {
            var read = state.Read(index % 2 == 0 ? first : second, index % 2 == 0 ? second : first);
            var request = new CombatRequest(Guid.NewGuid(), read.Source.Id, read.Target.Id, payload,
                new(read.Version, read.Source, read.Target));
            var changes = resolver.Resolve(new CombatContext(request));
            var effect = changes.StateChanges.OfType<EffectApplied>().Single().Effect;
            Assert.Empty(effect.SourceSnapshot!.Effects);
            Assert.Equal(read.Source.Armor, effect.SourceSnapshot.Armor);
            Assert.Equal(read.Source.EvasionRating, effect.SourceSnapshot.EvasionRating);
            Assert.Same(read.Source.Offense, effect.SourceSnapshot.Offense);
            var target = read.Target;
            state.UpdateCombatant(new(target.Id, target.Health, target.MaxHealth, target.Armor, target.Evasion,
                target.Resistances, [effect], target.Offense));
        }

        var captured = state.CaptureSnapshot();
        Assert.True(captured.GetRawText().Length < 20_000);
        var path = Path.Combine(Path.GetTempPath(), "rfh-effects-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new JsonSaveStore(path, 1);
            store.Write(captured);
            var restored = new InMemoryCombatState();
            restored.RestoreSnapshot(store.Read<JsonElement>());
            Assert.Single(restored.Read(first, second).Source.Effects);
            Assert.Empty(restored.Read(first, second).Target.Effects.Single().SourceSnapshot!.Effects);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Retiring a defeated source removes its gear while preserving once-only rewards and independently captured periodic damage.</summary>
    [Fact]
    public void RetiredSourceRewardsAndTicksSurviveFreshSessionRestoration()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        var enemy = new CombatantId(Guid.NewGuid());
        var profile = new StatProfile(new StatBlock().With(new(StatType.MaxHealth), 100).With(new(StatType.MaxMana), 200));
        state.AddStatCombatant(owner, profile);
        state.AddStatCombatant(enemy, profile);
        var gear = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default)
            .Create("retired-enemy-equipment", new("retired-base", "Retired equipment"), ItemRarity.Common);
        state.RegisterOwnedItem(enemy, gear);
        var read = state.Read(enemy, owner);
        var effect = new CombatEffectSnapshot(new(Guid.NewGuid()), PeriodicDefinition(), read.Source);
        var request = new CombatRequest(Guid.NewGuid(), enemy, owner,
            new(new(1, 20), 0, NaturalOutcomeShiftRules.Standard, [], [], AttackTags.None),
            new(read.Version, read.Source, read.Target));
        var resolution = new CombatResolutionBuilder(new HealthStateProjector()).Build(
            new CombatContext(request) { StateChanges = [new EffectApplied(owner, effect)] }, new([]));
        Assert.Equal(CombatCommitStatus.Applied, state.TryCommit(resolution));
        var scheduler = Scheduler(state);
        scheduler.Observe(resolution, TimeSpan.Zero);
        var source = state.Read(enemy, enemy).Source;
        state.UpdateCombatant(new(enemy, 0, source.MaxHealth, source.Armor, source.Evasion, source.Resistances, source.Effects, source.Offense));
        var curve = new ExperienceCurve(Enumerable.Range(0, 10).Select(level => (long)level * 100));
        state.TryAwardExperience(owner, enemy, 10, curve);
        state.CaptureGoldReward(enemy, 25);
        scheduler.RetainTargets([owner]);
        Assert.Equal(1, state.RetainCombatants([owner]));
        Assert.Throws<KeyNotFoundException>(() => state.Read(enemy, enemy));
        var captured = state.CaptureSnapshot();
        Assert.Single(captured.GetProperty("Actors").EnumerateArray());
        Assert.DoesNotContain("retired-enemy-equipment", captured.GetRawText());

        var restored = new InMemoryCombatState();
        restored.RestoreSnapshot(captured);
        var missingReceipt = JsonNode.Parse(captured.GetRawText())!.AsObject();
        missingReceipt.Remove("RetiredGoldSources");
        var beforeInvalidRestore = restored.CaptureSnapshot().GetRawText();
        Assert.Throws<ArgumentException>(() => restored.RestoreSnapshot(JsonSerializer.SerializeToElement(missingReceipt)));
        Assert.Equal(beforeInvalidRestore, restored.CaptureSnapshot().GetRawText());
        Assert.Equal(25, restored.CaptureGoldReward(enemy, 999).Amount);
        Assert.Null(restored.TryAwardExperience(owner, enemy, 10, curve));
        var restoredScheduler = Scheduler(restored);
        restoredScheduler.RestoreSnapshot(scheduler.CaptureSnapshot());
        Assert.True(restoredScheduler.Advance(TimeSpan.FromSeconds(1)).Single().IsCommitted);
        Assert.True(restored.Read(owner, owner).Source.Health < 100);
        restoredScheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(restored.Read(owner, owner).Source.Effects);
        var pickup = new GoldPickupService(restored);
        Assert.Equal(GoldPickupStatus.Collected, pickup.Collect(owner, enemy));
        Assert.Equal(GoldPickupStatus.AlreadyCollected, pickup.Collect(owner, enemy));
        Assert.Equal(25, restored.ReadGoldWallet(owner).Balance);
        var finalSession = new InMemoryCombatState();
        finalSession.RestoreSnapshot(restored.CaptureSnapshot());
        Assert.Equal(GoldPickupStatus.AlreadyCollected, new GoldPickupService(finalSession).Collect(owner, enemy));
    }

    /// <summary>Invalid retention requests cannot remove live state or change its version.</summary>
    [Fact]
    public void UnknownRetainedIdentityLeavesTheSessionIntact()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        state.AddCombatant(new(owner, 100, 100, 0, 0, [], []));
        var before = state.CaptureSnapshot().GetRawText();
        Assert.Throws<ArgumentException>(() => state.RetainCombatants([new(Guid.NewGuid())]));
        Assert.Equal(before, state.CaptureSnapshot().GetRawText());
        Assert.Equal(0, state.RetainCombatants([owner]));
        Assert.Equal(before, state.CaptureSnapshot().GetRawText());
    }

    /// <summary>Version-one snapshots written before retirement metadata was added remain readable.</summary>
    [Fact]
    public void LegacySnapshotWithoutRetirementMetadataLoads()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        state.AddCombatant(new(owner, 100, 100, 0, 0, [], []));
        var defeated = new CombatantId(Guid.NewGuid());
        state.AddCombatant(new(defeated, 0, 100, 0, 0, [], []));
        state.CaptureGoldReward(defeated, 17);
        var legacy = JsonNode.Parse(state.CaptureSnapshot().GetRawText())!.AsObject();
        legacy.Remove("RetiredGoldSources");
        var restored = new InMemoryCombatState();
        restored.RestoreSnapshot(JsonSerializer.SerializeToElement(legacy));
        Assert.Equal(100, restored.Read(owner, owner).Source.Health);
        Assert.Equal(17, restored.ReadGoldReward(defeated)!.Amount);
    }

    private static PeriodicDamageEffectDefinition PeriodicDefinition() => new(new(Guid.NewGuid()),
        [new(new(1, 2), 0, DamageType.Pure)], tickInterval: TimeSpan.FromSeconds(1), tickCount: 2);

    private static PeriodicEffectScheduler Scheduler(InMemoryCombatState state) => new(state,
        new PeriodicEffectService(state, new CombatPipeline([new RawDamageStep(new RawDamageResolver()),
            new DefenseStep(new DefenseResolver(new HitMagnitudeArmorFormula()))]),
            () => new RandomDiceRoller(new Random(42))));
}
