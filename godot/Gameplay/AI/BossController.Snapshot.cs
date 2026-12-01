using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

namespace RollForHonor.Godot.Gameplay.AI;

public partial class BossController
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(_remaining, _sequence));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _remaining = saved.Value0;
        _sequence = saved.Value1;
    }

    private sealed record SavedState(double Value0, int Value1);
}
