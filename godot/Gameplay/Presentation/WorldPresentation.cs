using System.Linq;
using Godot;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Actors;

namespace RollForHonor.Godot.Gameplay.Presentation;

/// <summary>Composes texture-free status auras, local light and map darkness below the HUD.</summary>
public partial class WorldPresentation : Node
{
    private GreyboxArena _arena;
    private GameBootstrap _runtime;
    private ColorRect _veil;
    private ShaderMaterial _darkness;
    private bool _dark;
    private AtmosphereRig _atmosphere;
    private double _refresh;
    private OmniLight3D[] _lights = [];
    private DynamicEntity[] _actors = [];

    /// <inheritdoc />
    public override void _Ready()
    {
        _arena = GetParent<GreyboxArena>();
        _runtime = _arena.GetParent<GameBootstrap>();
        var environmentNode = _arena.GetNode<WorldEnvironment>("WorldEnvironment");
        environmentNode.Environment = (Environment)environmentNode.Environment.Duplicate();
        environmentNode.Environment.GlowEnabled = true;
        environmentNode.Environment.GlowIntensity = 0.65f;
        environmentNode.Environment.TonemapMode = Environment.ToneMapper.Filmic;
        _darkness = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/darkness.gdshader") };
        var layer = new CanvasLayer { Layer = -1 };
        AddChild(layer);
        _veil = new ColorRect { Material = _darkness, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_veil);
        _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _arena.Player.AddChild(new OmniLight3D
        {
            Name = "PlayerLantern",
            Position = Vector3.Up * 2,
            LightColor = new Color("ffd9a1"),
            LightEnergy = 1.8f,
            OmniRange = 9,
            ShadowEnabled = false
        });
        _atmosphere = new AtmosphereRig { Name = "Atmosphere" };
        _atmosphere.Configure(environmentNode.Environment, _arena.GetNode<DirectionalLight3D>("Sun"), _arena.Player, new Vector3(-15, 0, 24));
        _arena.AddChild(_atmosphere);
        SetDarkness(_arena.Journey?.Map.Darkness ?? false);
    }

    internal void SetDarkness(bool enabled)
    {
        _dark = enabled;
        if (_veil is null)
        {
            return;
        }

        _veil.Visible = enabled;
        _atmosphere?.SetMap(_arena.Journey?.Map.Theme ?? "courtyard", enabled);
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _refresh -= delta;
        if (_refresh <= 0)
        {
            _refresh = 0.1;
            _actors = _arena.FindChildren("*", "", true, false)
                .OfType<DynamicEntity>()
                .ToArray();
            foreach (var visual in _arena.GetTree().GetNodesInGroup(EffectDrawDistance.Group).OfType<GeometryInstance3D>())
            {
                EffectDrawDistance.Apply(visual);
            }

            foreach (var actor in _actors)
            {
                RollForHonor.Godot.Experimental.DriveModels.ExperimentalActorModel.Attach(actor);
                RefreshStatus(actor);
            }

            _lights = _arena.FindChildren("*", "OmniLight3D", true, false)
                .OfType<OmniLight3D>()
                .Where(light => light.IsVisibleInTree() && light.LightEnergy > 0.1f)
                .Take(32)
                .ToArray();
        }

        foreach (var light in _lights)
        {
            if (GodotObject.IsInstanceValid(light))
            {
                EffectDrawDistance.Apply(light);
            }
        }

        if (!_dark)
        {
            return;
        }

        var camera = _arena.CameraRig.Camera;
        var sources = new Vector4[32];
        var count = 0;
        foreach (var light in _lights)
        {
            if (!GodotObject.IsInstanceValid(light) || !light.IsVisibleInTree() || light.LightEnergy <= 0.1f)
            {
                continue;
            }

            EffectDrawDistance.Apply(light);
            var center = light.GlobalPosition;
            if (camera.IsPositionBehind(center))
            {
                continue;
            }

            var screen = camera.UnprojectPosition(center);
            var radius = light.OmniRange;
            var right = camera.UnprojectPosition(center + camera.GlobalBasis.X * radius);
            var up = camera.UnprojectPosition(center + camera.GlobalBasis.Y * radius * 0.65f);
            sources[count++] = new(screen.X, screen.Y, screen.DistanceTo(right), screen.DistanceTo(up));
        }

        _darkness.SetShaderParameter("sources", sources);
        _darkness.SetShaderParameter("source_count", count);
        _darkness.SetShaderParameter("viewport_size", GetViewport().GetVisibleRect().Size);
    }

    internal bool IsRevealed(Vector3 position) => !_dark || _lights.Any(light =>
        GodotObject.IsInstanceValid(light) && light.IsVisibleInTree() && light.LightEnergy > 0.1f && light.GlobalPosition.DistanceTo(position) < light.OmniRange * 0.8f);

    private void RefreshStatus(DynamicEntity actor)
    {
        var state = _runtime.CombatState.Read(actor.CombatantId, actor.CombatantId).Source;
        var exposed = !state.IsDefeated && state.Effects.Any(effect => effect.Definition is DamageTakenEffectDefinition definition && definition.Id == DamageTakenEffectDefinition.ExposedId);
        var mark = actor.GetNodeOrNull<MeshInstance3D>("ExposedMark");
        if (mark is null && exposed)
        {
            mark = new MeshInstance3D
            {
                Name = "ExposedMark",
                Position = Vector3.Up * 0.9f,
                Mesh = new CapsuleMesh { Radius = 0.52f, Height = 1.9f },
                MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/exposed-target.gdshader") },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            EffectDrawDistance.Register(mark);
            actor.AddChild(mark);
        }

        if (mark is not null)
        {
            mark.Visible = exposed;
        }

        var weights = state.IsDefeated ? Vector3.Zero : new Vector3(
            state.Effects.Any(effect => effect.Definition.Id == StatusEffectIds.Poison) ? 1 : 0,
            state.Effects.Any(effect => effect.Definition.Id == StatusEffectIds.Ignite) ? 1 : 0,
            state.Effects.Any(effect => effect.Definition.Id == StatusEffectIds.Bleed) ? 1 : 0);
        var aura = actor.GetNodeOrNull<MeshInstance3D>("StatusAura");
        if (aura is null && weights == Vector3.Zero)
        {
            return;
        }

        if (aura is null)
        {
            aura = new MeshInstance3D
            {
                Name = "StatusAura",
                Position = Vector3.Up * 0.9f,
                Mesh = new CapsuleMesh { Radius = 0.48f, Height = 1.8f },
                MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/status-aura.gdshader") },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            EffectDrawDistance.Register(aura);
            actor.AddChild(aura);
            aura.AddChild(new OmniLight3D
            {
                Name = "FireLight",
                LightColor = new Color("ff7826"),
                OmniRange = 4,
                LightEnergy = 1.2f
            });
        }

        aura.Visible = weights != Vector3.Zero;
        ((ShaderMaterial)aura.MaterialOverride).SetShaderParameter("status_weights", weights);
        aura.GetNode<OmniLight3D>("FireLight").Visible = weights.Y > 0;
    }
}
