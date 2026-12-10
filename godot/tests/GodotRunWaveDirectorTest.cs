using System;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Gameplay.Runs;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks wave admission and continuation without relying on physical spawn geometry.</summary>
/// <param name="testScene">The native test host providing authored run content.</param>
public sealed class GodotRunWaveDirectorTest(Node testScene) : TestClass(testScene)
{
    /// <summary>A scene configured for runs rejects travel before its runtime and director are initialized.</summary>
    [Test]
    public void UninitializedSceneDoesNotAcceptMapTravel()
    {
        var arena = new Arena.GreyboxArena { RunEnabled = true };
        try
        {
            arena.ChooseNextMap(0).ShouldBeFalse();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Preparation, failed placement and duplicate requests never consume a wave prematurely.</summary>
    [Test]
    public void SpawnRetriesPreserveCountersAndDeadlines()
    {
        var journey = new RunJourney(new Random(946));
        var director = new RunWaveDirector(journey, TimeSpan.FromSeconds(10));
        var deadline = director.SpawnAt;
        director.CanSpawn(true, deadline - TimeSpan.FromTicks(1)).ShouldBeFalse();
        director.CanSpawn(false, deadline).ShouldBeFalse();
        director.TryStartWave(director.EnemyCount, deadline - TimeSpan.FromTicks(1)).ShouldBeFalse();
        director.TryStartWave(director.EnemyCount - 1, deadline).ShouldBeFalse();
        director.WaveNumber.ShouldBe(0);
        director.RoundNumber.ShouldBe(0);
        director.SpawnAt.ShouldBe(deadline + TimeSpan.FromSeconds(0.5));

        var restored = new RunWaveDirector(new RunJourney(journey.CaptureSave()), director.Capture());
        restored.CanSpawn(true, deadline).ShouldBeFalse();
        restored.TryStartWave(restored.EnemyCount, restored.SpawnAt).ShouldBeTrue();
        restored.TryStartWave(restored.EnemyCount, restored.SpawnAt).ShouldBeFalse();
        restored.WaveNumber.ShouldBe(1);
        restored.RoundNumber.ShouldBe(1);
    }

    /// <summary>Only full living-player victories complete a map, and a saved queued choice travels once.</summary>
    [Test]
    public void CompletedMapAndQueuedTravelSurviveRestoration()
    {
        var journey = new RunJourney(new Random(946));
        var director = new RunWaveDirector(journey, TimeSpan.Zero);
        var now = director.SpawnAt;
        for (var wave = 1; wave <= journey.Rules.WavesPerMap; wave++)
        {
            now = director.SpawnAt;
            var count = director.EnemyCount;
            director.TryStartWave(count, now).ShouldBeTrue();
            journey.Performance.StartWave(now, 0.75);
            director.TryCompleteWave(count, count - 1, true, now).ShouldBeFalse();
            director.TryCompleteWave(count, count, false, now).ShouldBeFalse();
            director.TryCompleteWave(count, count, true, now).ShouldBeTrue();
            director.TryCompleteWave(count, count, true, now).ShouldBeFalse();
            director.WaveNumber.ShouldBe(wave);
        }

        director.MapComplete.ShouldBeTrue();
        director.BossComplete.ShouldBeFalse();
        director.QueueMapChoice(-1, true).ShouldBeFalse();
        director.QueueMapChoice(journey.Choices.Length, true).ShouldBeFalse();
        director.QueueMapChoice(0, false).ShouldBeFalse();
        director.QueueMapChoice(0, true).ShouldBeTrue();
        director.QueueMapChoice(0, true).ShouldBeFalse();

        var restoredJourney = new RunJourney(journey.CaptureSave());
        var restored = new RunWaveDirector(restoredJourney, director.Capture());
        restored.Capture().ShouldBe(director.Capture());
        restored.TryTravel(false, now).ShouldBeFalse();
        restored.TryTravel(true, now).ShouldBeTrue();
        restored.TryTravel(true, now).ShouldBeFalse();
        restoredJourney.Depth.ShouldBe(2);
        restored.WaveNumber.ShouldBe(0);
        restored.RoundNumber.ShouldBe(journey.Rules.WavesPerMap);
        restored.MapComplete.ShouldBeFalse();
        restored.PendingWave.ShouldBeTrue();
        restored.SpawnAt.ShouldBe(now + TimeSpan.FromSeconds(journey.Rules.MapStartDelaySeconds));
    }

    /// <summary>Administrative skips mark assistance, while the boss still completes after exactly one admitted wave.</summary>
    [Test]
    public void AdministrativeTravelAndBossCompletionKeepDistinctProgress()
    {
        var journey = new RunJourney(new Random(946));
        var director = new RunWaveDirector(journey, TimeSpan.Zero);
        for (var depth = 1; depth <= journey.Rules.WaveMaps; depth++)
        {
            director.SkipMap();
            director.PendingWave.ShouldBeFalse();
            journey.Performance.Latest.Assisted.ShouldBeTrue();
            director.RoundNumber.ShouldBe(0);
            director.QueueMapChoice(0, true).ShouldBeTrue();
            director.TryTravel(true, TimeSpan.Zero).ShouldBeTrue();
        }

        journey.IsBoss.ShouldBeTrue();
        director.EnemyCount.ShouldBe(1);
        var now = director.SpawnAt;
        director.TryStartWave(1, now).ShouldBeTrue();
        journey.Performance.StartWave(now, 1);
        director.TryCompleteWave(1, 1, true, now).ShouldBeTrue();
        director.MapComplete.ShouldBeTrue();
        director.BossComplete.ShouldBeTrue();
        director.RoundNumber.ShouldBe(1);
        director.QueueMapChoice(0, true).ShouldBeTrue();
        director.TryTravel(true, now).ShouldBeTrue();
        director.BossComplete.ShouldBeFalse();
        journey.Depth.ShouldBe(7);
    }
}
