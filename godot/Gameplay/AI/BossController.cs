using System;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Runs;

namespace RollForHonor.Godot.Gameplay.AI;

/// <summary>Chooses telegraphed boss attacks independently of ordinary weapon equipment.</summary>
public partial class BossController : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Input;

    private DynamicEntity _target;
    private ICombatStateAdapter _state;
    private RunBoss _rules;
    private double _remaining;
    private int _sequence;

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        if (_target is null || !GodotObject.IsInstanceValid(_target)
            || _state.Read(Host.CombatantId, _target.CombatantId).Source.IsDefeated
            || _state.Read(Host.CombatantId, _target.CombatantId).Target.IsDefeated)
        {
            return;
        }

        _remaining -= delta;
        if (_remaining > 0)
        {
            return;
        }

        var distance = Host.GlobalPosition.DistanceTo(_target.GlobalPosition);
        var kind = _sequence++ % 3;
        if (kind == 0 && distance > 7)
        {
            kind = 2;
        }

        var direction = (_target.GlobalPosition - Host.GlobalPosition).Normalized();
        Host.GetNode<Node3D>("Visual").Rotation = new(0, Mathf.Atan2(-direction.X, -direction.Z), 0);
        var definition = new AttackDefinition($"boss-area-{kind}",
            new(new DiceFormula(1, 20), 6, NaturalOutcomeShiftRules.Standard,
                [new DamageComponent(new(2, 8), 4, kind == 0 ? DamageType.Slashing : kind == 1 ? DamageType.Fire : DamageType.Bludgeoning)], [], AttackTags.None),
            TimeSpan.FromSeconds(_rules.Windup + _rules.Recovery + 0.5), [],
            new(AttackRepeatPolicy.OncePerTarget, AttackStopCondition.None, TimeSpan.FromSeconds(_rules.Windup + 2)));
        var launcher = Host.GetRequiredComponent<ProjectileAttack>();
        var started = launcher.RequestAttack(_target.AimPoint, definition, (attack, _) =>
        {
            var area = new BossAreaDelivery();
            area.Configure(Host, _target, launcher, _state, attack, kind, _rules.Windup);
            Host.GetParent().AddChild(area);
        });
        _remaining = started.Attack is null ? 0.25 : _rules.Windup + _rules.Recovery + 0.5;
    }

    internal void Configure(DynamicEntity target, ICombatStateAdapter state, RunBoss rules)
    {
        _target = target;
        _state = state;
        _rules = rules;
        _remaining = 1.5;
    }
}
