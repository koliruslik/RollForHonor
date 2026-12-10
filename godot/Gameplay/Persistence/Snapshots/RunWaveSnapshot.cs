using System;

namespace RollForHonor.Godot.Gameplay.Persistence.Snapshots;

/// <summary>Captures run-wave progress independently of physical enemies and scene composition.</summary>
/// <param name="WaveNumber">The current map's wave, zero before its first spawn.</param>
/// <param name="RoundNumber">The cumulative number of admitted waves in this run.</param>
/// <param name="MapComplete">Whether the current map awaits a destination choice.</param>
/// <param name="BossComplete">Whether the completed map is a boss milestone.</param>
/// <param name="PendingWave">Whether a wave is waiting for its game-time deadline.</param>
/// <param name="PendingMapChoice">The queued destination index, or minus one when none is queued.</param>
/// <param name="SpawnAt">The next spawn deadline on the shared game clock.</param>
internal sealed record RunWaveSnapshot(int WaveNumber, int RoundNumber, bool MapComplete, bool BossComplete,
    bool PendingWave, int PendingMapChoice, TimeSpan SpawnAt);
