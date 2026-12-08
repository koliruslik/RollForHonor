using Godot;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Gameplay.Presentation;

/// <summary>Directs texture-free map lighting, drifting ground mist and cosmetic weather.</summary>
public partial class AtmosphereRig : Node3D
{
    private Environment _environment;
    private DirectionalLight3D _key;
    private DirectionalLight3D _rim;
    private OmniLight3D _warmPool;
    private OmniLight3D _coldPool;
    private Vector3 _stageCenter;
    private FogVolume _mist;
    private GpuParticles3D _weather;
    private Node3D _follow;
    private bool _dark;
    private ShaderMaterial _groundMaterial;
    private string _theme = "courtyard";

    internal void Configure(Environment environment, DirectionalLight3D key, Node3D follow, Vector3 stageCenter = default)
    {
        _environment = environment;
        _key = key;
        _follow = follow;
        _stageCenter = stageCenter;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        _rim = new DirectionalLight3D
        {
            Name = "MoonRim",
            RotationDegrees = new(-22, 145, 0),
            LightColor = new("788fae"),
            LightEnergy = 0.35f
        };
        AddChild(_rim);
        _warmPool = new OmniLight3D
        {
            Name = "AmberPool",
            Position = _stageCenter + new Vector3(-8, 3, 8),
            LightColor = new("c8975d"),
            LightEnergy = 1.6f,
            OmniRange = 13
        };
        _coldPool = new OmniLight3D
        {
            Name = "MoonPool",
            Position = _stageCenter + new Vector3(8, 4, -6),
            LightColor = new("688bb5"),
            LightEnergy = 1.4f,
            OmniRange = 12
        };
        AddChild(_warmPool);
        AddChild(_coldPool);
        _mist = new FogVolume
        {
            Name = "DriftingGroundMist",
            Size = new(75, 4, 75),
            Position = Vector3.Up,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/ground-mist.gdshader") }
        };
        AddChild(_mist);
        _weather = new GpuParticles3D
        {
            Name = "Weather",
            Amount = 600,
            Lifetime = 3,
            LocalCoords = false,
            VisibilityAabb = new Aabb(new(-25, -8, -25), new(50, 24, 50)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_weather);
        PresentationState.Changed += Apply;
        Apply();
    }

    /// <inheritdoc />
    public override void _ExitTree() => PresentationState.Changed -= Apply;

    internal void SetMap(string theme, bool dark)
    {
        _theme = theme;
        _dark = dark;
        if (_rim is not null)
        {
            Apply();
        }
    }

    internal void SetGround(MeshInstance3D ground, bool paved = false)
    {
        var color = ground.MaterialOverride is StandardMaterial3D standard ? standard.AlbedoColor : new Color("29312a");
        _groundMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/ground-weather.gdshader") };
        _groundMaterial.SetShaderParameter("ground_color", color);
        _groundMaterial.SetShaderParameter("paved", paved);
        ground.MaterialOverride = _groundMaterial;
        if (_weather is not null)
        {
            Apply();
        }
    }

    private void Apply()
    {
        var options = PresentationState.Current;
        var enabled = options.Atmosphere;
        var weather = options.Weather == 0 ? _theme switch { "crossing" => 3, "barricades" => 2, "boss" => 4, _ => 4 } : options.Weather;
        var rain = weather == 2;
        var snow = weather == 5;
        _groundMaterial?.SetShaderParameter("weather", enabled && options.GroundWeather ? weather : 0);
        _groundMaterial?.SetShaderParameter("coverage", options.WeatherStrength);
        var fogStrength = enabled ? options.Fog * (weather == 4 ? 1.3f : 1) : 0;
        _environment.BackgroundColor = new("0b1018");
        _environment.AmbientLightSource = Environment.AmbientSource.Color;
        _environment.AmbientLightColor = enabled ? new("8b99aa") : new("d6d4c2");
        _environment.AmbientLightEnergy = _dark ? 0.025f : enabled ? 0.22f : 0.35f;
        _environment.TonemapMode = Environment.ToneMapper.Filmic;
        _environment.TonemapExposure = options.Exposure;
        _environment.GlowEnabled = options.Bloom;
        _environment.GlowIntensity = 0.65f;
        _environment.FogEnabled = fogStrength > 0;
        _environment.FogLightColor = new("303c48");
        _environment.FogLightEnergy = 0.35f;
        _environment.FogDensity = fogStrength * 0.004f;
        var volumetric = options.VolumetricFog && RenderingServer.GetCurrentRenderingMethod() == "forward_plus" && fogStrength > 0;
        _environment.VolumetricFogEnabled = volumetric;
        _environment.VolumetricFogDensity = fogStrength * 0.007f;
        _environment.VolumetricFogAlbedo = new("75808c");
        _environment.VolumetricFogLength = options.EffectsDistance;
        _mist.Size = new(options.EffectsDistance * 2, 4, options.EffectsDistance * 2);
        _mist.Visible = volumetric;
        ((ShaderMaterial)_mist.Material).SetShaderParameter("strength", fogStrength * 0.13f);
        _key.RotationDegrees = enabled ? new(-38, -32, 0) : new(-55, -28, 0);
        _key.LightColor = enabled ? _theme == "crossing" ? new("bf9c80") : new("b7bec9") : Colors.White;
        _key.LightEnergy = _dark ? 0.04f : enabled ? rain ? 0.55f : 0.85f : 1.1f;
        _key.ShadowEnabled = options.Shadows;
        _rim.Visible = enabled && !_dark;
        _warmPool.Visible = _coldPool.Visible = enabled && !_dark;
        _weather.Emitting = enabled && weather is 2 or 3 or 5 && options.WeatherStrength > 0;
        var radius = options.WeatherDistance;
        _weather.Amount = Mathf.Clamp((int)(radius * radius * 0.96f), 300, 4000);
        _weather.VisibilityAabb = new Aabb(new(-radius - 5, -12, -radius - 5), new(radius * 2 + 10, 28, radius * 2 + 10));
        _weather.AmountRatio = Mathf.Max(0.01f, options.WeatherStrength);
        EffectDrawDistance.Apply(_weather);
        _weather.ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new(radius, 5, radius),
            Direction = rain ? new(0.18f, -1, 0.05f) : new(0.3f, -0.6f, 0.2f),
            Spread = rain ? 4 : 45,
            InitialVelocityMin = rain ? 13 : 0.5f,
            InitialVelocityMax = rain ? 18 : 1.5f,
            Gravity = rain ? new(0, -5, 0) : new(0.1f, -0.2f, 0),
            ScaleMin = 0.6f,
            ScaleMax = 1.3f
        };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = rain ? new(0.58f, 0.7f, 0.82f, 0.3f) : snow ? new(0.86f, 0.91f, 1, 0.85f) : new(0.7f, 0.65f, 0.56f, 0.48f)
        };
        _weather.DrawPass1 = new BoxMesh
        {
            Size = rain ? new(0.014f, 0.45f, 0.014f) : snow ? new(0.065f, 0.025f, 0.065f) : new(0.035f, 0.035f, 0.035f),
            Material = material
        };
        _weather.Restart();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (GodotObject.IsInstanceValid(_follow))
        {
            _weather.GlobalPosition = _follow.GlobalPosition + Vector3.Up * 8;
            _mist.GlobalPosition = _follow.GlobalPosition + Vector3.Up;
        }
    }
}
