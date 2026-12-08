using Godot;
using RollForHonor.Godot.Gameplay.Projectiles;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Replaces the fixture sphere with an oriented arrow or an elongated arcane bolt and fading trail.</summary>
public partial class WeaponProjectileVisual : Node3D
{
    /// <summary>Gets or sets whether this projectile uses the arcane-bolt presentation.</summary>
    public bool IsMagic { get; set; }

    private AirborneProjectile _projectile;
    private Vector3 _previous;
    private double _trailTime;

    /// <inheritdoc />
    public override void _Ready()
    {
        _projectile = GetParent<AirborneProjectile>();
        _projectile.GetNode<MeshInstance3D>("Mesh").Hide();
        _projectile.Collided += point => AttackVisuals.Impact(_projectile.GetParent<Node3D>(), point,
            IsMagic ? new("a3dfff") : new("e1cf9c"));
        _previous = _projectile.GlobalPosition;
        var direction = _projectile.Direction;
        Basis = Basis.LookingAt(direction, Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up);
        if (IsMagic)
        {
            AddChild(CreateArcaneBolt());
        }
        else
        {
            var shaft = TransientAttackMesh.Create(new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.85f },
                AttackVisuals.Material(new("b69260")));
            shaft.Rotation = new(Mathf.Pi / 2, 0, 0);
            AddChild(shaft);
            var tip = TransientAttackMesh.Create(new CylinderMesh { TopRadius = 0, BottomRadius = 0.11f, Height = 0.24f },
                AttackVisuals.Material(new("e7e2ce")));
            tip.Rotation = new(-Mathf.Pi / 2, 0, 0);
            tip.Position = new(0, 0, -0.5f);
            AddChild(tip);
            foreach (var rotation in new[] { 0f, Mathf.Pi / 2 })
            {
                var feather = TransientAttackMesh.Create(new BoxMesh { Size = new(0.19f, 0.015f, 0.24f) },
                    AttackVisuals.Material(new("c5d6bd")));
                feather.Position = new(0, 0, 0.32f);
                feather.Rotation = new(0, 0, rotation);
                AddChild(feather);
            }
        }
    }

    internal static Node3D CreateArcaneBolt()
    {
        var root = new Node3D();
        root.AddChild(new OmniLight3D { LightColor = new("8dcfff"), LightEnergy = 1.8f, OmniRange = 5 });
        var bolt = TransientAttackMesh.Create(new SphereMesh { Radius = 0.11f, Height = 0.22f },
            AttackVisuals.Material(new("b8dfff")));
        bolt.Scale = new(1, 1, 3.5f);
        Gameplay.Presentation.EffectDrawDistance.Register(bolt);
        root.AddChild(bolt);
        return root;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _trailTime += delta;
        if (_trailTime < 0.025 || _projectile.GlobalPosition.DistanceSquaredTo(_previous) < 0.01f)
        {
            return;
        }

        AttackVisuals.Ribbon(_projectile.GetParent<Node3D>(), [_previous, _projectile.GlobalPosition],
            IsMagic ? new("7cbbe8") : new("c4d4ac"), IsMagic ? 0.10f : 0.035f, IsMagic ? 0.24 : 0.10);
        _previous = _projectile.GlobalPosition;
        _trailTime = 0;
    }
}
