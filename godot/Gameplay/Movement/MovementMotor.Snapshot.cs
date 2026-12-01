using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

namespace RollForHonor.Godot.Gameplay.Movement;

public partial class MovementMotor
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(SavedVector.From(_burstVelocity), _burstRemaining, SavedVector.From(MovementIntent), SavedVector.From(Host.Velocity)));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _burstVelocity = saved.Value0.Value;
        _burstRemaining = saved.Value1;
        MovementIntent = saved.Value2.Value;
        Host.Velocity = saved.Value3.Value;
    }

    private sealed record SavedState(SavedVector Value0, double Value1, SavedVector Value2, SavedVector Value3);
}
