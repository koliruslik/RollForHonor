using Godot;
using RollForHonor.Godot.Content.Items;

namespace RollForHonor.Godot.Gameplay.Combat;

internal partial class WeaponEquipmentVisual : Node3D
{
    private string _branch = "";
    private int _enhancement = -1;
    private Color _glow;
    private Tween _swing;
    private Tween _hop;

    internal void SetBranch(string branch, int enhancement = 0)
    {
        if (_branch == branch && _enhancement == enhancement)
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
        _enhancement = enhancement;
        _glow = ItemEnhancementVisuals.Color(enhancement);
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

        if (_glow.A > 0)
        {
            AddGlow();
        }
    }

    private void AddGlow()
    {
        var glow = new Node3D { Name = "EnhancementGlow" };
        AddChild(glow);
        var texture = new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new(0.5f, 0.5f),
            FillTo = new(1, 0.5f),
            Gradient = new Gradient
            {
                Offsets = [0, 0.3f, 1],
                Colors = [Colors.White, new Color(1, 1, 1, 0.3f), new Color(1, 1, 1, 0)]
            }
        };
        var material = AttackVisuals.Material(new Color(_glow, 0.5f));
        material.AlbedoTexture = texture;
        material.EmissionEnabled = false;
        material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
        Vector3[] points = _branch == "bow" ? [new(0, -0.5f, -0.2f), new(0, 0, -0.35f), new(0, 0.5f, -0.2f)]
            : [new(0, 0, -0.2f), new(0, 0, -0.6f), new(0, 0, _branch == "sword" ? -1 : -0.75f)];
        foreach (var point in points)
        {
            glow.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = Vector2.One * 0.65f },
                MaterialOverride = material,
                Position = point,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        glow.AddChild(new OmniLight3D
        {
            Name = "Light",
            Position = new(0, 0, -0.4f),
            LightColor = _glow,
            LightEnergy = 0.65f,
            OmniRange = 2,
            ShadowEnabled = false
        });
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

    private void AddMesh(Mesh mesh, Vector3 position, Material material)
    {
        if (_glow.A > 0 && material is StandardMaterial3D basis)
        {
            var enhanced = (StandardMaterial3D)basis.Duplicate();
            enhanced.AlbedoColor = basis.AlbedoColor.Lerp(_glow, 0.6f);
            enhanced.Emission = _glow;
            material = enhanced;
        }

        AddChild(new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = material });
    }
}
