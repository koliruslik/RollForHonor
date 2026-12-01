using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

namespace RollForHonor.Godot.Gameplay.Combat;

public partial class ChargedWeaponDelivery
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(_duration, _readyFraction, _elapsed, _releaseRequested, _completed));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _duration = saved.Value0;
        _readyFraction = saved.Value1;
        _elapsed = saved.Value2;
        _releaseRequested = saved.Value3;
        _completed = saved.Value4;
    }

    private sealed record SavedState(double Value0, double Value1, double Value2, bool Value3, bool Value4);
}
