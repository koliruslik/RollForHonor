using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.Movement;

public partial class MovementMotor
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new MovementMotorSnapshot(
        BurstVelocity: SavedVector.From(_burstVelocity),
        BurstRemainingSeconds: _burstRemaining,
        MovementIntent: SavedVector.From(MovementIntent),
        Velocity: SavedVector.From(Host.Velocity)));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<MovementMotorSnapshot>(snapshot);
        _burstVelocity = saved.BurstVelocity.Value;
        _burstRemaining = saved.BurstRemainingSeconds;
        MovementIntent = saved.MovementIntent.Value;
        Host.Velocity = saved.Velocity.Value;
    }
}
