using Godot;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Commands;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Movement;

namespace RollForHonor.Godot.Gameplay.Input;

/// <summary>Converts player movement, cursor input and clicks into actor intentions.</summary>
public partial class PlayerInput : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Input;

    /// <summary>Gets or sets whether hardware controls are sampled.</summary>
    [Export]
    public bool HardwareInput { get; set; } = true;

    /// <summary>Gets or sets camera-relative movement axes used when hardware sampling is disabled.</summary>
    public Vector2 MovementIntent { get; set; }

    /// <summary>Gets or sets an optional equipment gate for hardware shooting.</summary>
    public System.Func<bool> CanShoot { get; set; }

    private ActorState _state;

    private MouseFacing _facing;
    private MovementMotor _motor;

    private CommandProcessor _commands;
    private Camera3D _camera;

    /// <inheritdoc />
    public override void OnComponentsInitialized()
    {
        _state = Host.GetRequiredComponent<ActorState>();
        _facing = Host.GetRequiredComponent<MouseFacing>();
        _motor = Host.GetRequiredComponent<MovementMotor>();
        _commands = Host.GetRequiredComponent<CommandProcessor>();
    }

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        if (HardwareInput && Host.GetRequiredComponent<WeaponSkills>().IsCharging && !global::Godot.Input.IsActionPressed("rfh_primary"))
        {
            ReleasePrimaryCharge();
        }

        if (!_state.AllowsMovement)
        {
            _motor.StopHorizontalMotion();
            return;
        }

        var intent = HardwareInput
            ? global::Godot.Input.GetVector("arena_left", "arena_right", "arena_forward", "arena_back")
            : MovementIntent;
        intent = intent.LimitLength();

        var right = _camera.GlobalBasis.X;
        var back = _camera.GlobalBasis.Z;
        right.Y = back.Y = 0;

        _motor.MovementIntent = right.Normalized() * intent.X + back.Normalized() * intent.Y;
    }

    /// <summary>Connects the camera used to convert screen input into world intent.</summary>
    /// <param name="camera">The scene's active camera.</param>
    public void Configure(Camera3D camera) => _camera = camera;

    /// <summary>Reads the current cursor and updates facing and pending charge aim after actor movement.</summary>
    /// <remarks>Called by the player host after its ordered component steps. Disabled hardware input preserves externally supplied aiming.</remarks>
    public void UpdateCursorFacing()
    {
        if (!HardwareInput)
        {
            return;
        }

        var cursor = GetViewport().GetMousePosition();
        _facing.SampleCursor(cursor);
        var skills = Host.GetRequiredComponent<WeaponSkills>();
        if (skills.IsCharging && _facing.TryGetAttackPoint(cursor, out var point))
        {
            skills.UpdatePrimaryAim(point);
        }
    }

    /// <summary>Queues a screen-space shot to be sampled at the next physics command stage.</summary>
    /// <param name="screen">The viewport-space cursor location at the time of the click.</param>
    /// <param name="secondary">True to request the equipped weapon's secondary skill.</param>
    public void ShootAtCursor(Vector2 screen, bool secondary = false)
    {
        if (CanShoot?.Invoke() != false)
        {
            _commands.Enqueue(new CursorShot(screen, _facing, secondary));
        }
    }

    /// <summary>Queues primary button release after any previously queued charge-start command.</summary>
    public void ReleasePrimaryCharge() => _commands.Enqueue(new ReleaseCharge());

    internal static IEntityCommand RestoreCommand(Gameplay.Persistence.SavedCommand command, DynamicEntity actor) => command.Kind switch
    {
        "release" => new ReleaseCharge(),
        "cursor" => new CursorShot(new Vector2(command.Point.X, command.Point.Y), actor.GetRequiredComponent<MouseFacing>(), command.Secondary),
        _ => throw new System.ArgumentException("Unknown saved command.")
    };

    private sealed record ReleaseCharge : IEntityCommand, Gameplay.Persistence.ISavedCommand
    {
        Gameplay.Persistence.SavedCommand Gameplay.Persistence.ISavedCommand.CaptureCommand() => new("release", new(0, 0, 0), false);

        /// <inheritdoc />
        public void Execute(DynamicEntity actor) => actor.GetRequiredComponent<WeaponSkills>().ReleasePrimary();
    }

    private sealed record CursorShot(Vector2 Screen, MouseFacing Facing, bool Secondary) : IEntityCommand, Gameplay.Persistence.ISavedCommand
    {
        Gameplay.Persistence.SavedCommand Gameplay.Persistence.ISavedCommand.CaptureCommand() => new("cursor", new(Screen.X, Screen.Y, 0), Secondary);

        /// <inheritdoc />
        public void Execute(DynamicEntity actor)
        {
            if (actor.GetRequiredComponent<PlayerInput>().CanShoot?.Invoke() != false
                && Facing.TryGetAttackPoint(Screen, out var point)
                && new Vector2(point.X - actor.GlobalPosition.X, point.Z - actor.GlobalPosition.Z).Length() > 0.2f)
            {
                if (Secondary)
                {
                    actor.GetRequiredComponent<WeaponSkills>().RequestSecondary(point);
                }
                else
                {
                    new AttackAt(point).Execute(actor);
                }
            }
        }
    }
}
