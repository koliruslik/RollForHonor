using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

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

    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(SavedVector.From(_origin), SavedVector.From(_direction), _kind, _windup, _elapsed, _struck, _charging, SavedVector.From(_bombFrom), _impacted));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _origin = saved.Value0.Value;
        _direction = saved.Value1.Value;
        _kind = saved.Value2;
        _windup = saved.Value3;
        _elapsed = saved.Value4;
        _struck = saved.Value5;
        _charging = saved.Value6;
        _bombFrom = saved.Value7.Value;
        _impacted = saved.Value8;
    }

    private sealed record SavedState(SavedVector Value0, SavedVector Value1, int Value2, double Value3, double Value4, bool Value5, bool Value6, SavedVector Value7, bool Value8);
}
