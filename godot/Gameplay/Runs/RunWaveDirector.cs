using System;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.Runs;

/// <summary>Owns wave admission, map completion and queued route transitions on the run's game clock.</summary>
internal sealed class RunWaveDirector
{
    internal int WaveNumber { get; private set; }
    internal int RoundNumber { get; private set; }
    internal bool MapComplete { get; private set; }
    internal bool BossComplete { get; private set; }
    internal bool PendingWave { get; private set; }
    internal int PendingMapChoice { get; private set; } = -1;
    internal TimeSpan SpawnAt { get; private set; }
    internal int EnemyCount => _journey.IsBoss ? 1 : _journey.Map.EnemiesPerWave;

    private readonly RunJourney _journey;

    internal RunWaveDirector(RunJourney journey, TimeSpan now)
    {
        _journey = journey;
        PendingWave = true;
        SpawnAt = now + TimeSpan.FromSeconds(journey.Rules.MapStartDelaySeconds);
    }

    internal RunWaveDirector(RunJourney journey, RunWaveSnapshot saved)
    {
        _journey = journey;
        WaveNumber = saved.WaveNumber;
        RoundNumber = saved.RoundNumber;
        MapComplete = saved.MapComplete;
        BossComplete = saved.BossComplete;
        PendingWave = saved.PendingWave;
        PendingMapChoice = saved.PendingMapChoice;
        SpawnAt = saved.SpawnAt;
        if (MapComplete && journey.Choices.Length == 0)
        {
            journey.OfferChoices();
        }
    }

    internal RunWaveSnapshot Capture() => new(
        WaveNumber: WaveNumber, RoundNumber: RoundNumber, MapComplete: MapComplete, BossComplete: BossComplete,
        PendingWave: PendingWave, PendingMapChoice: PendingMapChoice, SpawnAt: SpawnAt);

    internal bool QueueMapChoice(int index, bool playerAlive)
    {
        if (!MapComplete || !playerAlive || PendingMapChoice >= 0 || index < 0 || index >= _journey.Choices.Length)
        {
            return false;
        }

        PendingMapChoice = index;
        return true;
    }

    internal bool TryTravel(bool playerAlive, TimeSpan now)
    {
        if (PendingMapChoice < 0 || !playerAlive)
        {
            return false;
        }

        _journey.Choose(PendingMapChoice);
        PendingMapChoice = -1;
        MapComplete = false;
        BossComplete = false;
        WaveNumber = 0;
        PendingWave = true;
        SpawnAt = now + TimeSpan.FromSeconds(_journey.Rules.MapStartDelaySeconds);
        return true;
    }

    internal bool CanSpawn(bool playerAlive, TimeSpan now) => PendingWave && playerAlive && now >= SpawnAt;

    internal bool TryStartWave(int availableSpawns, TimeSpan now)
    {
        if (!CanSpawn(true, now))
        {
            return false;
        }

        if (availableSpawns < EnemyCount)
        {
            SpawnAt = now + TimeSpan.FromSeconds(0.5);
            return false;
        }

        PendingWave = false;
        WaveNumber++;
        RoundNumber++;
        return true;
    }

    internal bool TryCompleteWave(int enemyCount, int defeatedCount, bool playerAlive, TimeSpan now)
    {
        if (MapComplete || PendingWave || enemyCount == 0 || defeatedCount != enemyCount || !playerAlive)
        {
            return false;
        }

        _journey.Performance.CompleteWave();
        if (_journey.IsBoss || WaveNumber == _journey.Rules.WavesPerMap)
        {
            CompleteMap();
        }
        else
        {
            PendingWave = true;
            SpawnAt = now + TimeSpan.FromSeconds(_journey.Rules.WaveDelaySeconds);
        }

        return true;
    }

    internal void SkipMap()
    {
        _journey.Performance.MarkAssisted();
        PendingWave = false;
        CompleteMap();
    }

    private void CompleteMap()
    {
        _journey.Performance.CompleteMap(_journey.CurrentNodeId);
        MapComplete = true;
        BossComplete = _journey.IsBoss;
        _journey.OfferChoices();
    }
}
