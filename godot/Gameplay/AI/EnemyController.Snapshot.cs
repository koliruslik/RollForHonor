using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

namespace RollForHonor.Godot.Gameplay.AI;

public partial class EnemyController
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(_secondaryStartRemaining, _secondaryWindupRemaining, SavedVector.From(_secondaryAim), SavedVector.From(_lastSeen), _memoryRemaining, _decisionDelay, _pathDelay, SavedVector.From(_waypoint), ThinkingEnabled, HasVisibleTarget, UseSecondarySkills, TacticalEnabled, DetectionRange, AttackRange, PursuitMemorySeconds, SecondaryStartDelaySeconds, SecondaryWindupSeconds));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _secondaryStartRemaining = saved.Value0;
        _secondaryWindupRemaining = saved.Value1;
        _secondaryAim = saved.Value2.Value;
        _lastSeen = saved.Value3.Value;
        _memoryRemaining = saved.Value4;
        _decisionDelay = saved.Value5;
        _pathDelay = saved.Value6;
        _waypoint = saved.Value7.Value;
        ThinkingEnabled = saved.Value8;
        HasVisibleTarget = saved.Value9;
        UseSecondarySkills = saved.Value10;
        TacticalEnabled = saved.Value11;
        DetectionRange = saved.Value12;
        AttackRange = saved.Value13;
        PursuitMemorySeconds = saved.Value14;
        SecondaryStartDelaySeconds = saved.Value15;
        SecondaryWindupSeconds = saved.Value16;
    }

    private sealed record SavedState(double Value0, double Value1, SavedVector Value2, SavedVector Value3, double Value4, double Value5, double Value6, SavedVector Value7, bool Value8, bool Value9, bool Value10, bool Value11, float Value12, float Value13, double Value14, double Value15, double Value16);
}
