using System.Text.Json;
using System.Linq;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Godot.Gameplay.Persistence;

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

    internal JsonElement CaptureState() => SnapshotJson.Capture(new SavedState(_tuning, SavedVector.From(_direction), SavedVector.From(_aim), SavedVector.From(_chainOrigin), _branch, _secondary, _elapsed, _nextJump, _nextSlash, _jumps));

    internal void RestoreState(JsonElement snapshot)
    {
        var saved = SnapshotJson.Restore<SavedState>(snapshot);
        _tuning = saved.Value0;
        _direction = saved.Value1.Value;
        _aim = saved.Value2.Value;
        _chainOrigin = saved.Value3.Value;
        _branch = saved.Value4;
        _secondary = saved.Value5;
        _elapsed = saved.Value6;
        _nextJump = saved.Value7;
        _nextSlash = saved.Value8;
        _jumps = saved.Value9;
    }

    private sealed record SavedState(JsonElement Value0, SavedVector Value1, SavedVector Value2, SavedVector Value3, string Value4, bool Value5, double Value6, double Value7, double Value8, int Value9);
}
