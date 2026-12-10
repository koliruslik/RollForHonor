using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.AI;

public partial class BossController
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new BossControllerSnapshot(
        AttackDelayRemainingSeconds: _remaining,
        Sequence: _sequence,
        MovementLockRemainingSeconds: _movementLockRemaining));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<BossControllerSnapshot>(snapshot);
        _remaining = saved.AttackDelayRemainingSeconds;
        _sequence = saved.Sequence;
        _movementLockRemaining = saved.MovementLockRemainingSeconds ?? System.Math.Max(0, _remaining);
        _pathRemaining = 0;
    }
}
