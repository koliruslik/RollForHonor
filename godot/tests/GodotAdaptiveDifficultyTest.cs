using System;
using System.Linq;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Infrastructure.Persistence;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks performance capture, persisted tuning and monotonic route choices.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotAdaptiveDifficultyTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Active combat uses time-weighted health, excludes waits and survives a mid-wave snapshot.</summary>
    [Test]
    public void PerformanceSurvivesMidWaveSaveWithoutCountingWaits()
    {
        var performance = new RunPerformance();
        var target = new CombatantId(Guid.NewGuid());
        performance.StartWave(TimeSpan.FromSeconds(10), 1);
        performance.Hit(target, TimeSpan.FromSeconds(11));
        performance.Sample(TimeSpan.FromSeconds(12), 0.5);
        var restored = new RunPerformance(SnapshotJson.Restore<RunPerformanceSave>(SnapshotJson.Capture(performance.Capture())));
        restored.Sample(TimeSpan.FromSeconds(14), 0.5);
        restored.Defeated(target, TimeSpan.FromSeconds(14));
        restored.Defeated(target, TimeSpan.FromSeconds(14));
        restored.CompleteWave();
        restored.Sample(TimeSpan.FromSeconds(100), 1);
        restored.CompleteMap(0);
        restored.CompleteMap(0);
        var map = restored.History.Single();
        map.CombatSeconds.ShouldBe(4);
        map.AverageHealth.ShouldBe(0.625);
        map.AverageWaveSeconds.ShouldBe(4);
        map.AverageKillSeconds.ShouldBe(3);
        map.Kills.ShouldBe(1);
        map.Waves.ShouldBe(1);
        performance.History.ShouldBeEmpty();
    }

    /// <summary>Both options increase the previous budget, the harder increment is 1.5 times larger and reopening cannot retune it.</summary>
    [Test]
    public void RouteTuningIsMonotonicAndStableAcrossRestoration()
    {
        var journey = new RunJourney(new Random(41));
        RunMapPreview.Describe(journey, 1, 0, 0).ShouldBeEmpty();
        for (var depth = 1; depth < 5; depth++)
        {
            var before = RunEncounterValues.Create(journey.Rules, journey.Map, journey.EnemyLevel);
            var previous = journey.Map;
            Record(journey.Performance, journey.CurrentNodeId, 0.9, 2);
            journey.OfferChoices();
            var choices = journey.Choices.ToArray();
            choices.Length.ShouldBe(2);
            choices[0].Difficulty.ShouldBeGreaterThan(previous.Difficulty);
            choices[1].DifficultyIncrease.ShouldBe(choices[0].DifficultyIncrease * 1.5m, 0.000001m);
            foreach (var choice in choices)
            {
                var values = RunEncounterValues.Create(journey.Rules, choice, journey.EnemyLevel + choice.LevelOffset);
                values.Health.ShouldBeGreaterThan(before.Health);
                values.Damage.ShouldBeGreaterThan(before.Damage);
                choice.EnemiesPerWave.ShouldBe(previous.EnemiesPerWave);
                choice.EquipmentRarity.ShouldBe(previous.EquipmentRarity);
            }

            journey = new RunJourney(SnapshotJson.Restore<JourneySave>(SnapshotJson.Capture(journey.CaptureSave())));
            journey.Choices.ShouldBe(choices);
            journey.OfferChoices();
            journey.Choices.ShouldBe(choices);
            journey.Choose(depth % 2);
        }

        journey.OfferChoices();
        journey.Choices.Single().Theme.ShouldBe("boss");
    }

    /// <summary>Healthy, fast play raises the target more than struggling play; assisted maps use the default step.</summary>
    [Test]
    public void PerformanceChangesPressureAndAssistedMapsUseFallback()
    {
        var rules = RunRules.Load();
        var previous = rules.Maps[0];
        var fast = new MapPerformance(0, 20, 0.95, 10, 2, 50, 1, false);
        var slow = new MapPerformance(0, 1000, 0.2, 10, 100, 50, 20, false);
        var strong = AdaptiveMapDifficulty.Tune(rules, previous, rules.Maps[1], 1, fast, 0);
        var weak = AdaptiveMapDifficulty.Tune(rules, previous, rules.Maps[1], 1, slow, 0);
        strong.DifficultyIncrease.ShouldBeGreaterThan(weak.DifficultyIncrease);
        weak.DifficultyIncrease.ShouldBeGreaterThan(0);
        var assisted = AdaptiveMapDifficulty.Tune(rules, previous, rules.Maps[1], 1, fast with { Assisted = true }, 0);
        assisted.DifficultyIncrease.ShouldBe((decimal)rules.Adaptive.DefaultIncrease);
        var legacy = new RunJourney(new Random(13)).CaptureSave() with { Adaptive = false, Performance = null, TunedDepths = null };
        var restored = new RunJourney(legacy);
        var templates = restored.Nodes
            .Where(node => node.Depth == 2)
            .Select(node => node.Map)
            .ToArray();
        restored.OfferChoices();
        restored.Choices.ShouldBe(templates);
    }

    private static void Record(RunPerformance performance, int node, double health, double killSeconds)
    {
        var target = new CombatantId(Guid.NewGuid());
        performance.StartWave(TimeSpan.Zero, health);
        performance.Hit(target, TimeSpan.Zero);
        performance.Sample(TimeSpan.FromSeconds(killSeconds), health);
        performance.Defeated(target, TimeSpan.FromSeconds(killSeconds));
        performance.CompleteWave();
        performance.CompleteMap(node);
    }
}
