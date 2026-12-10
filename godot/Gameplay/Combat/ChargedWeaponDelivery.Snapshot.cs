using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.Combat;

public partial class ChargedWeaponDelivery
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new ChargedWeaponDeliverySnapshot(
        DurationSeconds: _duration,
        ReadyFraction: _readyFraction,
        ElapsedSeconds: _elapsed,
        ReleaseRequested: _releaseRequested,
        Completed: _completed,
        Releasing: _releasing,
        ReleaseFullPower: _releaseFullPower,
        ReleaseElapsedSeconds: _releaseElapsed,
        ReleaseStartFrame: _releaseStartFrame));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<ChargedWeaponDeliverySnapshot>(snapshot);
        _duration = saved.DurationSeconds;
        _readyFraction = saved.ReadyFraction;
        _elapsed = saved.ElapsedSeconds;
        _releaseRequested = saved.ReleaseRequested;
        _completed = saved.Completed;
        _releasing = saved.Releasing;
        _releaseFullPower = saved.ReleaseFullPower;
        _releaseElapsed = saved.ReleaseElapsedSeconds;
        _releaseStartFrame = saved.ReleaseStartFrame;
    }
}
