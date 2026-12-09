#nullable enable
using System;
using Godot;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Commands;
using RollForHonor.Godot.Gameplay.Movement;
using RollForHonor.Godot.Gameplay.Targeting;

namespace RollForHonor.Godot.Gameplay.AI;

/// <summary>Detects a living target and chooses movement and shared weapon attacks, with optional pursuit memory and navigation.</summary>
/// <remarks>The basic fixture retains direct pursuit. Tactical mode uses observed positions and supplied terrain waypoints; actor mode and Application remain authoritative.</remarks>
public partial class EnemyController : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Input;

    /// <summary>Gets or sets whether ordinary enemy decisions run; disabling clears their movement on the next physics step. Bosses use their own controller.</summary>
    [Export]
    public bool ThinkingEnabled { get; set; } = true;

    /// <summary>Gets or sets the three-dimensional detection radius in world units; bow users can acquire any visible target.</summary>
    [Export]
    public float DetectionRange { get; set; } = 18;

    /// <summary>Gets or sets the attack distance for non-bow weapons; bow firing has no AI distance cutoff.</summary>
    [Export]
    public float AttackRange { get; set; } = 7;

    /// <summary>Gets or sets the shared weapon template used by unequipped enemy instances.</summary>
    [Export(PropertyHint.Enum, "bow,sword,wand")]
    public string WeaponBranch { get; set; } = "bow";

    /// <summary>Gets or sets whether the controller chooses ready, affordable secondary skills.</summary>
    [Export]
    public bool UseSecondarySkills { get; set; }

    /// <summary>Gets or sets whether role-aware movement and skill choices supplement the basic fixture behavior.</summary>
    [Export]
    public bool TacticalEnabled { get; set; }

    /// <summary>Gets or sets how long the last visible position may be pursued, in game seconds.</summary>
    [Export]
    public double PursuitMemorySeconds { get; set; } = 4;

    /// <summary>Gets whether the latest decision observed a visible living target in detection range.</summary>
    public bool HasVisibleTarget { get; private set; }

    /// <summary>Gets whether decisions currently pursue only a remembered position after losing sight.</summary>
    public bool IsPursuingMemory => TacticalEnabled && !HasVisibleTarget && _memoryRemaining > 0;

    internal double SecondaryStartDelaySeconds { get; set; }
    internal double SecondaryWindupSeconds { get; set; }
    internal bool IsPreparingSecondary => _secondaryWindupRemaining > 0;

    private double _secondaryStartRemaining;
    private double _secondaryWindupRemaining;
    private Vector3 _secondaryAim;
    private ActorState _mode = null!;
    private MovementMotor _motor = null!;
    private CommandProcessor _commands = null!;
    private Node3D _visual = null!;
    private DynamicEntity? _target;
    private ICombatStateAdapter _state = null!;
    private Func<bool> _canAttack = null!;
    private Func<bool>? _canSecondary;
    private Func<Vector3, Vector3, Vector3>? _nextPoint;
    private Vector3 _lastSeen;
    private double _memoryRemaining;
    private double _decisionDelay;
    private double _pathDelay;
    private Vector3 _waypoint;

    /// <inheritdoc />
    public override void OnComponentsInitialized()
    {
        _secondaryStartRemaining = SecondaryStartDelaySeconds;
        _mode = Host.GetRequiredComponent<ActorState>();
        _motor = Host.GetRequiredComponent<MovementMotor>();
        _commands = Host.GetRequiredComponent<CommandProcessor>();
        _visual = Host.GetNode<Node3D>("Visual");
    }

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        HasVisibleTarget = false;

        if (Host is Enemy { IsBoss: true })
        {
            return;
        }

        if (!ThinkingEnabled || !_mode.AllowsMovement || !GodotObject.IsInstanceValid(_target) || !_target!.IsInsideTree())
        {
            _motor.StopHorizontalMotion();
            return;
        }

        _secondaryStartRemaining = Math.Max(0, _secondaryStartRemaining - delta);
        var targetState = _state.Read(Host.CombatantId, _target.CombatantId).Target;
        var offset = _target.GlobalPosition - Host.GlobalPosition;
        var distance = offset.Length();

        var skills = Host.GetRequiredComponent<WeaponSkills>();
        var visible = !targetState.IsDefeated && (skills.Branch == "bow" || distance <= DetectionRange) && CanSeeTarget();
        if (TacticalEnabled && !targetState.IsDefeated)
        {
            if (visible)
            {
                _lastSeen = _target.GlobalPosition;
                _memoryRemaining = PursuitMemorySeconds;
            }
            else
            {
                _memoryRemaining = Math.Max(0, _memoryRemaining - delta);
            }
        }

        if (targetState.IsDefeated || !visible && (!TacticalEnabled || _memoryRemaining <= 0))
        {
            _motor.StopHorizontalMotion();
            return;
        }

        HasVisibleTarget = visible;
        if (_motor.IsBursting)
        {
            return;
        }

        Host.GetRequiredComponent<CombatAwareness>().Selection.Select(_target.CombatantId);
        var horizontal = new Vector3(offset.X, 0, offset.Z);

        if (!horizontal.IsZeroApprox() && (!TacticalEnabled || visible))
        {
            _visual.Rotation = new Vector3(0, Mathf.Atan2(-horizontal.X, -horizontal.Z), 0);
        }

        if (TacticalEnabled)
        {
            StepTactics(skills, visible, delta);
            return;
        }

        var range = skills.Branch == "bow" ? float.PositiveInfinity : skills.Branch == "sword" ? Math.Min(AttackRange, skills.Template.Parameters.GetProperty("primaryRange").GetSingle()) : AttackRange;
        if (distance > range)
        {
            _motor.MovementIntent = horizontal.Normalized();
            return;
        }

        _motor.StopHorizontalMotion();

        if (UseSecondarySkills && _canSecondary?.Invoke() == true)
        {
            _commands.Enqueue(new SecondaryAttackAt(_target.AimPoint));
        }
        else if (_canAttack())
        {
            _commands.Enqueue(new AttackAt(_target.AimPoint));
        }
    }

    /// <summary>Connects an explicit target, current combat views and an authoritative launch-readiness query.</summary>
    /// <param name="target">The actor to detect and attack.</param>
    /// <param name="state">The current session's combat-state reader.</param>
    /// <param name="canAttack">Checks the configured attack cooldown against the shared game clock.</param>
    /// <param name="canSecondary">Optional authoritative secondary readiness and affordability query.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Ranges are nonfinite, nonpositive or firing range exceeds detection range.</exception>
    public void Configure(DynamicEntity target, ICombatStateAdapter state, Func<bool> canAttack, Func<bool>? canSecondary = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(canAttack);

        if (!float.IsFinite(DetectionRange) || !float.IsFinite(AttackRange)
            || AttackRange <= 0 || DetectionRange < AttackRange)
        {
            throw new ArgumentOutOfRangeException(nameof(AttackRange), "Require 0 < attack range <= detection range.");
        }

        _target = target;
        _state = state;
        _canAttack = canAttack;
        _canSecondary = canSecondary;
    }

    /// <summary>Connects an obstacle-aware waypoint provider for remembered-position pursuit.</summary>
    /// <param name="nextPoint">Returns a reachable next waypoint from the actor toward an observed destination.</param>
    public void ConfigureNavigation(Func<Vector3, Vector3, Vector3> nextPoint) => _nextPoint = nextPoint;

    private void StepTactics(WeaponSkills skills, bool visible, double delta)
    {
        _decisionDelay = Math.Max(0, _decisionDelay - delta);
        _pathDelay -= delta;
        var destination = visible ? _target!.GlobalPosition : _lastSeen;
        var toward = destination - Host.GlobalPosition;
        toward.Y = 0;
        var distance = toward.Length();
        var primaryRange = skills.Branch == "bow" ? float.PositiveInfinity : skills.Branch == "sword" ? 2.2f : AttackRange;
        var pursuit = !visible || distance > primaryRange;
        if (_secondaryWindupRemaining > 0)
        {
            _motor.StopHorizontalMotion();
            if (!visible)
            {
                _secondaryWindupRemaining = 0;
                return;
            }

            _secondaryWindupRemaining = Math.Max(0, _secondaryWindupRemaining - delta);
            if (_secondaryWindupRemaining == 0)
            {
                _commands.Enqueue(new SecondaryAttackAt(_secondaryAim));
                _decisionDelay = 0.4;
            }

            return;
        }

        if (pursuit)
        {
            if (_pathDelay <= 0)
            {
                _waypoint = _nextPoint?.Invoke(Host.GlobalPosition, destination) ?? destination;
                _pathDelay = 0.25;
            }

            toward = _waypoint - Host.GlobalPosition;
            toward.Y = 0;
            if (distance < 0.8f)
            {
                _memoryRemaining = 0;
                _motor.StopHorizontalMotion();
                return;
            }

            _motor.MovementIntent = toward.Normalized();
        }
        else
        {
            _motor.StopHorizontalMotion();
        }

        if (!toward.IsZeroApprox())
        {
            _visual.Rotation = new(0, Mathf.Atan2(-toward.X, -toward.Z), 0);
        }

        if (skills.IsCharging)
        {
            if (visible)
            {
                skills.UpdatePrimaryAim(_target!.AimPoint);
            }

            return;
        }

        if (_decisionDelay > 0)
        {
            return;
        }

        var secondary = UseSecondarySkills && _secondaryStartRemaining <= 0 && _canSecondary?.Invoke() == true;
        if (secondary && (skills.Branch == "sword" && distance > 3 && distance < 12
            || skills.Branch == "bow" && pursuit && distance > 5 && toward.Length() > 1.4f))
        {
            var movement = toward.Normalized();
            var aim = Host.AimPoint + movement * 8 * (skills.Branch == "bow" ? -1 : 1);
            _commands.Enqueue(new SecondaryAttackAt(aim));
            _decisionDelay = 0.4;
        }
        else if (visible && secondary && (skills.Branch == "bow" && distance < 3.5f || skills.Branch == "wand" && distance < 13))
        {
            if (skills.Branch == "wand" && SecondaryWindupSeconds > 0)
            {
                _secondaryAim = _target!.AimPoint;
                _secondaryWindupRemaining = SecondaryWindupSeconds;
                _motor.StopHorizontalMotion();
                AttackVisuals.Ring(Host.GetParent<Node3D>(), new(_secondaryAim.X, Host.GlobalPosition.Y + 0.08f, _secondaryAim.Z),
                    new("85b8e6"), 2.5f, SecondaryWindupSeconds);
            }
            else
            {
                _commands.Enqueue(new SecondaryAttackAt(_target!.AimPoint));
                _decisionDelay = 0.4;
            }
        }
        else if (visible && !pursuit && _canAttack())
        {
            _commands.Enqueue(new AttackAt(_target!.AimPoint));
            _decisionDelay = 0.2;
        }
    }

    private bool CanSeeTarget()
    {
        var origin = Host.GlobalPosition + Vector3.Up * ProjectileAttack.ShotHeight;
        var query = PhysicsRayQueryParameters3D.Create(origin, _target!.AimPoint, 22);
        query.Exclude = [Host.GetRid()];
        var hit = Host.GetWorld3D().DirectSpaceState.IntersectRay(query);

        return hit.Count != 0 && hit["collider"].AsGodotObject() == _target;
    }
}
