using System;
using System.Linq;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Infrastructure.Persistence;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks periodic bosses, continuing difficulty and exact route restoration across multiple cycles.</summary>
/// <param name="testScene">The native test host.</param>
public sealed class GodotEndlessRunTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Bosses recur every six maps, get stronger, and offer two ordinary destinations without resetting the route.</summary>
    [Test]
    public void RepeatedCyclesRemainPlayableAndPersisted()
    {
        var journey = new RunJourney(new Random(501));
        RunEncounterValues previousBoss = null;
        for (var depth = 1; depth <= 120; depth++)
        {
            journey.Depth.ShouldBe(depth);
            journey.IsBoss.ShouldBe(depth % 6 == 0);
            if (journey.IsBoss)
            {
                var boss = RunEncounterValues.Create(journey.Rules, journey.Map, journey.EnemyLevel);
                if (previousBoss is not null)
                {
                    boss.Health.ShouldBeGreaterThan(previousBoss.Health);
                    boss.Damage.ShouldBeGreaterThan(previousBoss.Damage);
                }

                previousBoss = boss;
            }

            journey.Performance.MarkAssisted();
            journey.Performance.CompleteMap(journey.CurrentNodeId);
            journey.OfferChoices();
            journey.Choices.Length.ShouldBe(depth % 6 == 5 ? 1 : 2);
            var captured = SnapshotJson.Capture(journey.CaptureSave());
            var restored = new RunJourney(SnapshotJson.Restore<JourneySave>(captured));
            restored.Choices.ShouldBe(journey.Choices);
            restored.Performance.History.Count.ShouldBe(depth);
            restored.OfferChoices();
            restored.Choices.ShouldBe(journey.Choices);
            restored.Choose(restored.Choices.Length - 1);
            journey = restored;
        }

        journey.Depth.ShouldBe(121);
    }
}
