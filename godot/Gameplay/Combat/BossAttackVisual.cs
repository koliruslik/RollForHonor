using Godot;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Animates a decorative boss sword and throwing arm without adding equipped combat items.</summary>
public partial class BossAttackVisual : Node3D
{
    private WeaponEquipmentVisual _sword;
    private Node3D _arm;
    private Tween _recovery;

    /// <inheritdoc />
    public override void _Ready()
    {
        _arm = new Node3D { Name = "ThrowingArm", Position = new(-0.48f, 1.2f, 0) };
        AddChild(_arm);
        _arm.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(0.24f, 0.26f, 0.7f) },
            Position = new(0, 0, -0.25f),
            MaterialOverride = AttackVisuals.Material(new("725b55"))
        });
        _sword = new WeaponEquipmentVisual { Name = "BossSword" };
        AddChild(_sword);
        _sword.SetBranch("sword");
        _sword.Scale = Vector3.One * 1.7f;
        _sword.Position = new(0.52f, 1.1f, -0.3f);
    }

    internal void Windup(int kind, float progress)
    {
        _recovery?.Kill();
        _sword.Visible = kind != 1;
        _arm.Rotation = kind == 1 ? new(-Mathf.Sin(progress * Mathf.Pi) * 1.6f, 0, 0) : Vector3.Zero;
        _sword.Rotation = kind == 0 ? new(-0.7f * progress, -1.2f * progress, -0.2f * progress)
            : new(-0.2f * progress, 0, 0);
        Position = new(0, 0.08f * Mathf.Sin(progress * Mathf.Pi), 0);
    }

    internal void Strike(int kind)
    {
        if (kind != 1)
        {
            _sword.Play(false);
        }

        _recovery = CreateTween();
        _recovery.TweenProperty(_arm, "rotation", Vector3.Zero, 0.25);
        _recovery.Parallel().TweenProperty(this, "position", Vector3.Zero, 0.25);
        _recovery.TweenCallback(Callable.From(() => _sword.Show()));
    }

    internal void Cancel()
    {
        _recovery?.Kill();
        _arm.Rotation = Vector3.Zero;
        _sword.Rotation = Vector3.Zero;
        _sword.Show();
        Position = Vector3.Zero;
    }
}
