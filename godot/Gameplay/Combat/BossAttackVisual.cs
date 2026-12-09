using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Actors;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Adapts Stan's authored stone-golem animation to physics-owned boss attack timing.</summary>
public partial class BossAttackVisual : Node3D
{
    private AnimationPlayer _animation;
    private DynamicEntity _actor;
    private bool _attacking;
    private bool _dead;

    /// <inheritdoc />
    public override void _Ready()
    {
        _actor = GetParent().GetParent<DynamicEntity>();
        foreach (var original in GetParent().GetChildren()
            .OfType<Node3D>()
            .Where(node => node is MeshInstance3D or WeaponEquipmentVisual))
        {
            original.Hide();
        }

        var model = GD.Load<PackedScene>("res://ThirdParty/Stan/Stan.fbx").Instantiate<Node3D>();
        model.Name = "StoneGolem";
        model.Scale = Vector3.One * 0.17f;
        model.Rotation = new Vector3(0, Mathf.Pi / 2, 0);
        AddChild(model);
        foreach (var mesh in model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (mesh.Name.ToString().StartsWith("WGT"))
            {
                mesh.Hide();
                continue;
            }

            mesh.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(mesh.Name == "Chest" ? "454c49" : mesh.Name == "Head2" ? "8a8d7b" : "70776e"),
                Roughness = 1,
                Metallic = 0,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Burley
            };
            mesh.ExtraCullMargin = 12;
        }

        _animation = model.FindChildren("*", "AnimationPlayer", true, false)
            .OfType<AnimationPlayer>()
            .Single();
        foreach (var clip in new[] { "Idle", "Walk" })
        {
            _animation.GetAnimation("Armature|" + clip).LoopMode = Animation.LoopModeEnum.Linear;
        }

        var skeleton = model.FindChildren("*", "Skeleton3D", true, false)
            .OfType<Skeleton3D>()
            .Single();
        var core = new BoneAttachment3D { Name = "Core", BoneName = "Body" };
        skeleton.AddChild(core);
        core.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.0035f, Height = 0.007f },
            Position = new Vector3(0.009f, 0, 0.012f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color("d5aa67"),
                EmissionEnabled = true,
                Emission = new Color("c08b43"),
                EmissionEnergyMultiplier = 2
            }
        });
        _animation.Play("Armature|Idle");
        _animation.AnimationFinished += _ => _attacking = false;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_actor.GetRequiredComponent<ActorState>().IsDefeated)
        {
            if (!_dead)
            {
                _dead = true;
                _animation.SpeedScale = 1;
                _animation.Play("Armature|Death", 0.1);
            }
            return;
        }

        if (_attacking)
        {
            return;
        }

        var clip = _actor.Velocity.LengthSquared() > 0.1f ? "Armature|Walk" : "Armature|Idle";
        if (_animation.CurrentAnimation != clip)
        {
            _animation.SpeedScale = 1;
            _animation.Play(clip, 0.15);
        }
    }

    internal void Windup(int kind, float progress)
    {
        if (_dead)
        {
            return;
        }
        _attacking = true;
        var clip = kind == 1 ? "Armature|RockDrops" : "Armature|Earthquake";
        if (_animation.CurrentAnimation != clip)
        {
            _animation.Play(clip);
        }
        _animation.SpeedScale = 0;
        _animation.Seek(_animation.GetAnimation(clip).Length * 0.6 * progress, true);
    }

    internal void Strike(int kind)
    {
        if (_dead)
        {
            return;
        }
        _attacking = true;
        _animation.SpeedScale = 1.4f;
    }

    internal void Cancel()
    {
        if (_dead)
        {
            return;
        }
        _attacking = false;
        _animation.SpeedScale = 1;
        _animation.Play("Armature|Idle", 0.1);
    }
}
