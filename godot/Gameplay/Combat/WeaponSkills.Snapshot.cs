#nullable enable
using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Persistence;

namespace RollForHonor.Godot.Gameplay.Combat;

public partial class WeaponSkills
{
    private ChargeSave? _chargeSave;

    internal ChargeSave? CaptureCharge() => IsCharging ? _chargeSave! with
    {
        Aim = SavedVector.From(_chargeAim),
        State = _charge!.CaptureState()
    } : null;

    internal void BeginCapturedCharge(ChargeSave saved)
    {
        _chargeSave = saved;
        var template = new WeaponSkillTemplate(saved.Branch, saved.Parameters, saved.Rank);
        _chargeAim = saved.Aim.Value;
        _charge = new ChargedWeaponDelivery();
        _charge.Configure(Host, _state, saved.Duration, saved.ReadyFraction,
            full =>
            {
                var origin = Host.GlobalPosition + global::Godot.Vector3.Up * ProjectileAttack.ShotHeight;
                var currentDirection = _chargeAim - origin;
                var aim = currentDirection.IsFinite() && !currentDirection.IsZeroApprox() ? _chargeAim : origin + saved.Direction.Value;
                _launcher.RequestAttack(aim, full ? saved.Definition : saved.Partial,
                    (attack, point) => Deliver(attack, point, template, false, saved.ProjectileSpeed, saved.UseTemplateSpeed));
            }, () => _charge = null);
        if (saved.State is { } state)
        {
            _charge.RestoreState(state);
        }

        Host.GetParent().AddChild(_charge);
    }

    internal sealed record ChargeSave(AttackDefinition Definition, AttackDefinition Partial, string Branch, JsonElement Parameters,
        int Rank, decimal ProjectileSpeed, bool UseTemplateSpeed, SavedVector Aim, SavedVector Direction,
        double Duration, double ReadyFraction, JsonElement? State);
}
