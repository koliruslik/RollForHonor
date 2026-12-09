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
using RollForHonor.Godot.Gameplay.Movement;

namespace RollForHonor.Godot.Gameplay.AI;

/// <summary>Pursues arena waypoints and chooses telegraphed boss attacks independently of ordinary weapon equipment.</summary>
public partial class BossController : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Input;

    private DynamicEntity _target;
    private ICombatStateAdapter _state;
    private RunBoss _rules;
    private double _remaining;
    private int _sequence;
    private double _movementLockRemaining;
    private Func<Vector3, Vector3, Vector3> _nextPoint;
    private Vector3 _waypoint;
    private double _pathRemaining;

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        var motor = Host.GetRequiredComponent<MovementMotor>();
        if (!Host.GetRequiredComponent<ActorState>().AllowsMovement)
        {
            motor.StopHorizontalMotion();
            return;
        }

        if (_target is null || !GodotObject.IsInstanceValid(_target) || _target.IsQueuedForDeletion()
            || _state.Read(Host.CombatantId, _target.CombatantId).Source.IsDefeated
            || _state.Read(Host.CombatantId, _target.CombatantId).Target.IsDefeated)
        {
            if (_target is not null || !motor.IsBursting)
            {
                motor.StopHorizontalMotion();
            }
            return;
        }

        _remaining -= delta;
        _movementLockRemaining = Math.Max(0, _movementLockRemaining - delta);
        if (!motor.IsBursting)
        {
            if (_movementLockRemaining > 0)
            {
                motor.StopHorizontalMotion();
            }
            else
            {
                Pursue(motor, delta);
            }
        }
        if (_remaining > 0 || motor.IsBursting)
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
            new(new DiceFormula(1, 20), 8, NaturalOutcomeShiftRules.Standard,
                [new DamageComponent(new(3, 10), 6, DamageType.Bludgeoning)], [], AttackTags.None),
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
        if (started.Attack is not null)
        {
            motor.StopHorizontalMotion();
            _movementLockRemaining = _rules.Windup + _rules.Recovery + (kind == 2 ? 0.5 : 0);
        }
    }

    private void Pursue(MovementMotor motor, double delta)
    {
        var offset = _target.GlobalPosition - Host.GlobalPosition;
        offset.Y = 0;
        if (offset.Length() <= 3.5f)
        {
            motor.StopHorizontalMotion();
            return;
        }

        _pathRemaining -= delta;
        if (_pathRemaining <= 0 || Host.GlobalPosition.DistanceTo(_waypoint) < 0.6f)
        {
            _waypoint = _nextPoint?.Invoke(Host.GlobalPosition, _target.GlobalPosition) ?? _target.GlobalPosition;
            _pathRemaining = 0.25;
        }

        var direction = _waypoint - Host.GlobalPosition;
        direction.Y = 0;
        motor.MovementIntent = direction.Normalized();
        if (!direction.IsZeroApprox())
        {
            Host.GetNode<Node3D>("Visual").Rotation = new(0, Mathf.Atan2(-direction.X, -direction.Z), 0);
        }
    }

    internal void Configure(DynamicEntity target, ICombatStateAdapter state, RunBoss rules,
        Func<Vector3, Vector3, Vector3> nextPoint = null)
    {
        _target = target;
        _state = state;
        _rules = rules;
        _remaining = 1.5;
        _movementLockRemaining = 0;
        _nextPoint = nextPoint;
        _pathRemaining = 0;
        Host.GetRequiredComponent<MovementMotor>().StopHorizontalMotion();
    }
}
