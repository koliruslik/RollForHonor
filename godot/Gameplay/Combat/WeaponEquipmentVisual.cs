using Godot;

namespace RollForHonor.Godot.Gameplay.Combat;

internal partial class WeaponEquipmentVisual : Node3D
{
    private string _branch = "";
    private Tween _swing;
    private Tween _hop;

    internal void SetBranch(string branch)
    {
        if (_branch == branch)
        {
            return;
        }

        _swing?.Kill();
        Rotation = Vector3.Zero;
        foreach (var child in GetChildren())
        {
            child.Free();
        }

        _branch = branch;
        Position = new(0.35f, 1, -0.5f);
        var wood = AttackVisuals.Material(new("80684b"));
        var metal = AttackVisuals.Material(new("d3d6d0"));
        if (branch == "sword")
        {
            AddMesh(new BoxMesh { Size = new(0.14f, 0.045f, 1.25f) }, new(0, 0, -0.55f), metal);
            AddMesh(new BoxMesh { Size = new(0.42f, 0.08f, 0.08f) }, Vector3.Zero, wood);
            AddMesh(new BoxMesh { Size = new(0.07f, 0.07f, 0.28f) }, new(0, 0, 0.15f), wood);
        }
        else if (branch == "wand")
        {
            AddMesh(new BoxMesh { Size = new(0.07f, 0.07f, 0.85f) }, new(0, 0, -0.25f), wood);
            AddMesh(new SphereMesh { Radius = 0.13f, Height = 0.26f }, new(0, 0, -0.72f), AttackVisuals.Material(new("9acbdf")));
        }
        else
        {
            for (var index = -3; index <= 3; index++)
            {
                AddMesh(new BoxMesh { Size = new(0.07f, 0.23f, 0.07f) }, new(0, index * 0.2f, -0.35f + index * index * 0.025f), wood);
            }

            AddMesh(new BoxMesh { Size = new(0.018f, 1.3f, 0.018f) }, new(0, 0, -0.08f), metal);
        }
    }

    internal void Play(bool retreat)
    {
        _swing?.Kill();
        Rotation = _branch == "sword" ? new(0, -0.95f, -0.12f) : new(-0.3f, 0, 0);
        _swing = CreateTween();
        if (_branch == "sword")
        {
            _swing.TweenProperty(this, "rotation:y", 1.1f, 0.13);
        }

        _swing.TweenProperty(this, "rotation", Vector3.Zero, 0.16);
        if (retreat)
        {
            _hop?.Kill();
            _hop = CreateTween();
            _hop.TweenProperty(GetParent<Node3D>(), "position:y", 0.45f, 0.12).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            _hop.TweenProperty(GetParent<Node3D>(), "position:y", 0f, 0.16).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        }
    }

    private void AddMesh(Mesh mesh, Vector3 position, Material material) => AddChild(new MeshInstance3D
    {
        Mesh = mesh,
        Position = position,
        MaterialOverride = material
    });
}
