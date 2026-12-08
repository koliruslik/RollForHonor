using Godot;
using RollForHonor.Godot.Gameplay.Actors;

namespace RollForHonor.Godot.Gameplay.Movement;

/// <summary>Executes world-space movement, braking, gravity and collision without knowing actor modes or controllers.</summary>
public partial class MovementMotor : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Movement;

    /// <summary>Gets or sets maximum intentional horizontal speed in world units per second.</summary>
    [Export]
    public float Speed { get; set; } = 6;

    /// <summary>Gets or sets horizontal world-space intent, clamped to unit length during physics.</summary>
    /// <remarks>Zero intent requests braking, not an immediate stop.</remarks>
    public Vector3 MovementIntent { get; set; }

    /// <summary>Gets the actual velocity after collision response, in world units per second.</summary>
    public Vector3 Velocity => Host.Velocity;

    /// <summary>Gets whether the last native movement step observed floor contact.</summary>
    public bool IsGrounded => Host.IsOnFloor();

    /// <summary>Gets actual horizontal speed after collision response, in world units per second.</summary>
    public float HorizontalSpeed => new Vector2(Velocity.X, Velocity.Z).Length();

    /// <summary>Gets whether a collision-aware skill burst currently overrides walking intent.</summary>
    public bool IsBursting => _burstRemaining > 0;

    private Vector3 _burstVelocity;
    private double _burstRemaining;

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        if (_burstRemaining > 0)
        {
            var step = System.Math.Min(delta, _burstRemaining);
            _burstRemaining -= step;
            var fraction = delta > 0 ? (float)(step / delta) : 0;
            var falling = IsGrounded && Host.Velocity.Y < 0 ? 0 : Host.Velocity.Y - 24 * (float)delta;
            Host.Velocity = new(_burstVelocity.X * fraction, falling, _burstVelocity.Z * fraction);
            Host.MoveAndSlide();
            for (var index = 0; index < Host.GetSlideCollisionCount(); index++)
            {
                if (Mathf.Abs(Host.GetSlideCollision(index).GetNormal().Y) < 0.7f)
                {
                    _burstRemaining = 0;
                }
            }

            if (_burstRemaining <= 0)
            {
                Host.Velocity = new(0, Host.Velocity.Y, 0);
            }

            return;
        }

        var intent = new Vector3(MovementIntent.X, 0, MovementIntent.Z).LimitLength();
        var desired = intent * Speed;
        var velocity = Host.Velocity;
        var horizontal = new Vector3(velocity.X, 0, velocity.Z);
        var acceleration = intent.IsZeroApprox() ? 96 : horizontal.Dot(desired) < 0 ? 120 : 72;
        horizontal = horizontal.MoveToward(desired, acceleration * (float)delta);
        velocity.X = horizontal.X;
        velocity.Z = horizontal.Z;
        velocity.Y = IsGrounded && velocity.Y < 0 ? 0 : velocity.Y - 24 * (float)delta;
        Host.Velocity = velocity;
        Host.MoveAndSlide();
    }

    /// <summary>Immediately removes horizontal velocity and intent while preserving vertical motion and gravity.</summary>
    /// <remarks>The caller chooses when a forced stop is required. This motor does not infer defeat, stun or other actor modes.</remarks>
    public void StopHorizontalMotion()
    {
        _burstRemaining = 0;
        MovementIntent = Vector3.Zero;
        Host.Velocity = new Vector3(0, Host.Velocity.Y, 0);
    }

    /// <summary>Starts a horizontal skill displacement using swept native collision on each physics frame.</summary>
    /// <param name="direction">Nonzero horizontal world direction; vertical input is ignored.</param>
    /// <param name="distance">Positive maximum travel distance in world units.</param>
    /// <param name="duration">Positive duration in unpaused game seconds.</param>
    /// <exception cref="System.ArgumentOutOfRangeException">Direction, distance or duration is invalid.</exception>
    public void BeginBurst(Vector3 direction, float distance, float duration)
    {
        direction.Y = 0;
        if (!direction.IsFinite() || direction.IsZeroApprox() || !float.IsFinite(distance) || distance <= 0 || !float.IsFinite(duration) || duration <= 0)
        {
            throw new System.ArgumentOutOfRangeException(nameof(direction));
        }

        _burstVelocity = direction.Normalized() * (distance / duration);
        _burstRemaining = duration;
    }
}
