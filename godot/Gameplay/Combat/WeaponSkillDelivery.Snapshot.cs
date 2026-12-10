using System.Text.Json;
using System.Linq;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.Combat;

public partial class WeaponSkillDelivery
{
    private bool _restored;

    internal SavedDelivery CaptureDelivery() => new("weapon", _source.CombatantId, null, _attack.CaptureSnapshot(),
        CaptureState(), SavedVector.From(GlobalPosition), "", null, 0, false, _visited.ToArray());

    internal static WeaponSkillDelivery RestoreDelivery(SavedDelivery saved, DynamicEntity source,
        AttackInstance attack, ICombatStateAdapter state)
    {
        var delivery = new WeaponSkillDelivery
        {
            _source = source,
            _launcher = source.GetRequiredComponent<ProjectileAttack>(),
            _attack = attack,
            _state = state,
            _restored = true
        };
        delivery.RestoreState(saved.State);
        delivery._visited.UnionWith(saved.Visited);
        delivery.Position = saved.Position.Value;
        return delivery;
    }

    internal JsonElement CaptureState() => SnapshotJson.Capture(new WeaponSkillDeliverySnapshot(
        Tuning: _tuning,
        Direction: SavedVector.From(_direction),
        Aim: SavedVector.From(_aim),
        ChainOrigin: SavedVector.From(_chainOrigin),
        Branch: _branch,
        Secondary: _secondary,
        ElapsedSeconds: _elapsed,
        NextJumpSeconds: _nextJump,
        NextSlashSeconds: _nextSlash,
        JumpCount: _jumps));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<WeaponSkillDeliverySnapshot>(snapshot);
        _tuning = saved.Tuning;
        _direction = saved.Direction.Value;
        _aim = saved.Aim.Value;
        _chainOrigin = saved.ChainOrigin.Value;
        _branch = saved.Branch;
        _secondary = saved.Secondary;
        _elapsed = saved.ElapsedSeconds;
        _nextJump = saved.NextJumpSeconds;
        _nextSlash = saved.NextSlashSeconds;
        _jumps = saved.JumpCount;
    }
}
