using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;

namespace RollForHonor.Godot.Gameplay.Combat;

public partial class BossAreaDelivery
{
    private bool _restored;

    internal SavedDelivery CaptureDelivery() => new("boss", _source.CombatantId, _target.CombatantId,
        _attack.CaptureSnapshot(), CaptureState(), SavedVector.From(GlobalPosition), "", null, 0, false, []);

    internal static BossAreaDelivery RestoreDelivery(SavedDelivery saved, DynamicEntity source, DynamicEntity target,
        AttackInstance attack, ICombatStateAdapter state)
    {
        var delivery = new BossAreaDelivery
        {
            _source = source,
            _target = target,
            _launcher = source.GetRequiredComponent<ProjectileAttack>(),
            _attack = attack,
            _state = state,
            _restored = true
        };
        delivery.RestoreState(saved.State);
        delivery.Position = saved.Position.Value;
        return delivery;
    }

    internal JsonElement CaptureState() => SnapshotJson.Capture(new BossAreaDeliverySnapshot(
        Origin: SavedVector.From(_origin),
        Direction: SavedVector.From(_direction),
        AttackKind: _kind,
        WindupSeconds: _windup,
        ElapsedSeconds: _elapsed,
        HasStruck: _struck,
        IsCharging: _charging,
        BombOrigin: SavedVector.From(_bombFrom),
        HasImpacted: _impacted));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<BossAreaDeliverySnapshot>(snapshot);
        _origin = saved.Origin.Value;
        _direction = saved.Direction.Value;
        _kind = saved.AttackKind;
        _windup = saved.WindupSeconds;
        _elapsed = saved.ElapsedSeconds;
        _struck = saved.HasStruck;
        _charging = saved.IsCharging;
        _bombFrom = saved.BombOrigin.Value;
        _impacted = saved.HasImpacted;
    }
}
