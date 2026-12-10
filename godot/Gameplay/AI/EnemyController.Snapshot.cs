using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.AI;

public partial class EnemyController
{
    internal JsonElement CaptureState() => SnapshotJson.Capture(new EnemyControllerSnapshot(
        SecondaryStartRemainingSeconds: _secondaryStartRemaining,
        SecondaryWindupRemainingSeconds: _secondaryWindupRemaining,
        SecondaryAim: SavedVector.From(_secondaryAim),
        LastSeenPosition: SavedVector.From(_lastSeen),
        PursuitMemoryRemainingSeconds: _memoryRemaining,
        DecisionDelaySeconds: _decisionDelay,
        PathDelaySeconds: _pathDelay,
        Waypoint: SavedVector.From(_waypoint),
        ThinkingEnabled: ThinkingEnabled,
        HasVisibleTarget: HasVisibleTarget,
        UseSecondarySkills: UseSecondarySkills,
        TacticalEnabled: TacticalEnabled,
        DetectionRange: DetectionRange,
        AttackRange: AttackRange,
        PursuitMemorySeconds: PursuitMemorySeconds,
        SecondaryStartDelaySeconds: SecondaryStartDelaySeconds,
        SecondaryWindupSeconds: SecondaryWindupSeconds));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<EnemyControllerSnapshot>(snapshot);
        _secondaryStartRemaining = saved.SecondaryStartRemainingSeconds;
        _secondaryWindupRemaining = saved.SecondaryWindupRemainingSeconds;
        _secondaryAim = saved.SecondaryAim.Value;
        _lastSeen = saved.LastSeenPosition.Value;
        _memoryRemaining = saved.PursuitMemoryRemainingSeconds;
        _decisionDelay = saved.DecisionDelaySeconds;
        _pathDelay = saved.PathDelaySeconds;
        _waypoint = saved.Waypoint.Value;
        ThinkingEnabled = saved.ThinkingEnabled;
        HasVisibleTarget = saved.HasVisibleTarget;
        UseSecondarySkills = saved.UseSecondarySkills;
        TacticalEnabled = saved.TacticalEnabled;
        DetectionRange = saved.DetectionRange;
        AttackRange = saved.AttackRange;
        PursuitMemorySeconds = saved.PursuitMemorySeconds;
        SecondaryStartDelaySeconds = saved.SecondaryStartDelaySeconds;
        SecondaryWindupSeconds = saved.SecondaryWindupSeconds;
    }
}
