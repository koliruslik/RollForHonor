using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Movement;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Telegraphs a captured sword rectangle, bomb circle or charge corridor before resolving real player contacts.</summary>
public partial class BossAreaDelivery : Node3D
{
    internal float WindupProgress => Mathf.Clamp((float)(_elapsed / _windup), 0, 1);

    private DynamicEntity _source;
    private DynamicEntity _target;
    private ProjectileAttack _launcher;
    private ICombatStateAdapter _state;
    private AttackInstance _attack;
    private Vector3 _origin;
    private Vector3 _direction;
    private int _kind;
    private double _windup;
    private double _elapsed;
    private bool _struck;
    private bool _charging;
    private MeshInstance3D _warning;
    private MeshInstance3D _fill;
    private MeshInstance3D _bomb;
    private Vector3 _bombFrom;
    private BossAttackVisual _pose;
    private bool _impacted;

    internal void Configure(DynamicEntity source, DynamicEntity target, ProjectileAttack launcher,
        ICombatStateAdapter state, AttackInstance attack, int kind, double windup)
    {
        _source = source;
        _target = target;
        _launcher = launcher;
        _state = state;
        _attack = attack;
        _kind = kind;
        _windup = windup;
        _origin = kind == 1 ? target.GlobalPosition : source.GlobalPosition;
        _direction = target.GlobalPosition - source.GlobalPosition;
        _direction.Y = 0;
        _direction = _direction.Normalized();
        if (_direction.IsZeroApprox())
        {
            _direction = Vector3.Forward;
        }
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        if (_kind != 1)
        {
            var end = Vector3.Forward * (_kind == 0 ? 6 : 10);
            var left = Vector3.Left * 1.8f;
            var right = Vector3.Right * 1.8f;
            Triangle(mesh, left, right, end + right);
            Triangle(mesh, left, end + right, end + left);
        }
        else
        {
            for (var index = 0; index < 64; index++)
            {
                Triangle(mesh, Vector3.Zero, Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * index / 64) * 4,
                    Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * (index + 1) / 64) * 4);
            }
        }

        mesh.SurfaceEnd();
        _warning = new MeshInstance3D
        {
            Mesh = mesh,
            Name = "DangerBoundary",
            Position = _origin + Vector3.Up * 0.08f,
            Rotation = new(0, Mathf.Atan2(-_direction.X, -_direction.Z), 0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.9f, 0.22f, 0.07f, 0.16f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }
        };
        AddChild(_warning);
        _fill = new MeshInstance3D
        {
            Name = "WindupFill",
            Mesh = mesh,
            Position = Vector3.Up * 0.015f,
            Scale = new(_kind == 1 ? Mathf.Max(0.001f, WindupProgress) : 1, 1, Mathf.Max(0.001f, WindupProgress)),
            MaterialOverride = AttackVisuals.Material(new Color(1, 0.32f, 0.08f, 0.65f))
        };
        _warning.AddChild(_fill);
        _pose = _source.GetNodeOrNull<BossAttackVisual>("Visual/BossAttackVisual");
        if (_kind == 1)
        {
            if (!_restored)
            {
                _bombFrom = _source.AimPoint + Vector3.Up * 0.8f;
            }
            _bomb = new MeshInstance3D
            {
                Name = "ThrownBomb",
                Mesh = new SphereMesh { Radius = 0.5f, Height = 1 },
                MaterialOverride = AttackVisuals.Material(new("885338")),
                Position = _bombFrom
            };
            _bomb.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.13f, Height = 0.26f },
                Position = Vector3.Up * 0.5f,
                MaterialOverride = AttackVisuals.Material(new("ffbd58"))
            });
            AddChild(_bomb);
        }

        _pose?.Windup(_kind, WindupProgress);
        if (_impacted)
        {
            _warning.Hide();
            _bomb?.Hide();
            _pose?.Strike(_kind);
        }
    }

    /// <inheritdoc />
    public override void _PhysicsProcess(double delta)
    {
        if (!GodotObject.IsInstanceValid(_source) || !GodotObject.IsInstanceValid(_target)
            || _source.IsQueuedForDeletion() || !_attack.UpdateLifetime()
            || _state.Read(_source.CombatantId, _target.CombatantId).Source.IsDefeated)
        {
            QueueFree();
            return;
        }

        _elapsed += delta;
        var progress = WindupProgress;
        _fill.Scale = new(_kind == 1 ? Mathf.Max(0.001f, progress) : 1, 1, Mathf.Max(0.001f, progress));
        if (!_impacted)
        {
            _pose?.Windup(_kind, progress);
            if (_bomb is not null)
            {
                var flight = Mathf.Clamp((progress - 0.2f) / 0.8f, 0, 1);
                _bomb.Position = _bombFrom.Lerp(_origin + Vector3.Up * 0.35f, flight)
                    + Vector3.Up * Mathf.Sin(flight * Mathf.Pi) * 4;
                _bomb.RotateY((float)delta * 5);
            }
        }

        if (_elapsed < _windup)
        {
            return;
        }

        if (!_impacted)
        {
            _impacted = true;
            _pose?.Strike(_kind);
            _warning.Hide();
            if (_kind == 1)
            {
                _bomb.Hide();
                AttackVisuals.Ring(GetParent<Node3D>(), _origin + Vector3.Up * 0.12f, new("ffae55"), 4);
                AttackVisuals.Impact(GetParent<Node3D>(), _origin + Vector3.Up * 0.5f, new("ff783a"));
            }
            else if (_kind == 0)
            {
                AttackVisuals.Slash(GetParent<Node3D>(), _source.AimPoint, _direction, true, 3.6f, 0.1f);
            }
        }

        if (_kind == 2 && !_charging)
        {
            _charging = true;
            _source.GetRequiredComponent<MovementMotor>().BeginBurst(_direction, 10, 0.5f);
        }

        var offset = _target.GlobalPosition - (_kind == 2 ? _source.GlobalPosition : _origin);
        offset.Y = 0;
        var hits = _kind switch
        {
            0 => offset.Dot(_direction) >= 0 && offset.Dot(_direction) <= 6
                && Mathf.Abs(offset.Dot(new Vector3(-_direction.Z, 0, _direction.X))) <= 1.8f,
            1 => offset.Length() <= 4,
            _ => offset.Length() <= 2
        };
        if (!_struck && hits && !_state.Read(_source.CombatantId, _target.CombatantId).Target.IsDefeated && HasLineOfSight())
        {
            _struck = true;
            _launcher.ResolveBody(_attack, _target);
            AttackVisuals.Impact(GetParent<Node3D>(), _target.AimPoint, new Color("ee7744"));
        }

        if (_kind != 2 || _elapsed >= _windup + 0.5)
        {
            QueueFree();
        }
    }

    /// <summary>Ends the accepted attack immediately before deferred scene removal, preventing contacts during map travel.</summary>
    public void Cancel()
    {
        _attack?.End();
        SetPhysicsProcess(false);
        Hide();
        QueueFree();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        _attack?.End();
        if (!_impacted && GodotObject.IsInstanceValid(_pose))
        {
            _pose.Cancel();
        }
    }

    private bool HasLineOfSight()
    {
        using var query = PhysicsRayQueryParameters3D.Create(_source.AimPoint, _target.AimPoint, 16);
        return GetWorld3D().DirectSpaceState.IntersectRay(query).Count == 0;
    }

    private static void Triangle(ImmediateMesh mesh, Vector3 first, Vector3 second, Vector3 third)
    {
        mesh.SurfaceAddVertex(first);
        mesh.SurfaceAddVertex(second);
        mesh.SurfaceAddVertex(third);
    }
}
