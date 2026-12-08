using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Diagnostics.EffectsPreview;

/// <summary>Provides standalone interactive status, attack and darkness previews without a combat session or saves.</summary>
public partial class EffectsPreview : Node3D
{
    /// <summary>Gets or sets the opening preview: zero for statuses, one for attacks, two for darkness, three for atmosphere.</summary>
    [Export(PropertyHint.Range, "0,3,1")]
    public int Preview { get; set; }

    private Camera3D _camera;
    private Node3D _samples;
    private Node3D _bolt;
    private Node3D _lantern;
    private Environment _environment;
    private DirectionalLight3D _sun;
    private ShaderMaterial _mask;
    private ColorRect _veil;
    private Label _caption;
    private CheckButton _darknessToggle;
    private bool _captured;
    private double _time;
    private double _attackTime;
    private bool _automatic = true;
    private bool _dark;
    private AtmosphereRig _atmosphere;
    private SettingsPanel _settings;

    /// <inheritdoc />
    public override void _Ready()
    {
        PreferencesStore.InitializeLanguage();
        PreferencesStore.Apply(new PreferencesStore().Load());
        _environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = new("101720"),
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = new("aebed2"),
            AmbientLightEnergy = 0.35f,
            GlowEnabled = true,
            GlowIntensity = 0.65f,
            TonemapMode = Environment.ToneMapper.Filmic
        };
        AddChild(new WorldEnvironment { Environment = _environment });
        _sun = new DirectionalLight3D { RotationDegrees = new(-55, -28, 0), LightEnergy = 1.1f, ShadowEnabled = true };
        AddChild(_sun);
        _camera = new Camera3D { Position = new(0, 16, 19), Projection = Camera3D.ProjectionType.Orthogonal, Size = 23, Current = true };
        AddChild(_camera);
        _camera.LookAt(Vector3.Zero);
        var ground = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(40, 0.3f, 30) },
            Position = new(0, -0.2f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new("343c42"), Roughness = 0.8f }
        };
        AddChild(ground);
        for (var index = -4; index <= 4; index++)
        {
            AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new(0.6f, 2.4f, 0.6f) },
                Position = new(index * 3, 1.2f, -5),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new("68717d") }
            });
        }

        _samples = new Node3D();
        AddChild(_samples);
        _lantern = new Node3D { Position = new(-5, 0, 2) };
        AddChild(_lantern);
        _lantern.AddChild(new MeshInstance3D
        {
            Position = Vector3.Up * 0.9f,
            Mesh = new CapsuleMesh { Radius = 0.4f, Height = 1.8f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new("d1b67d") }
        });
        _lantern.AddChild(new OmniLight3D
        {
            Position = Vector3.Up * 2,
            LightColor = new("ffd9a1"),
            LightEnergy = 1.8f,
            OmniRange = 9,
            ShadowEnabled = false
        });
        _bolt = WeaponProjectileVisual.CreateArcaneBolt();
        AddChild(_bolt);
        _mask = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/darkness.gdshader") };
        var darknessLayer = new CanvasLayer { Layer = -1 };
        AddChild(darknessLayer);
        _veil = new ColorRect { Material = _mask, MouseFilter = Control.MouseFilterEnum.Ignore };
        darknessLayer.AddChild(_veil);
        _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _atmosphere = new AtmosphereRig();
        _atmosphere.Configure(_environment, _sun, _lantern);
        AddChild(_atmosphere);
        _atmosphere.SetGround(ground);
        BuildControls();
        SelectPreview(Preview);
    }

    private void BuildControls()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        var panel = new PanelContainer { Position = new(18, 18) };
        layer.AddChild(panel);
        var rows = new VBoxContainer();
        panel.AddChild(rows);
        _caption = new Label();
        rows.AddChild(_caption);
        var tabs = new HBoxContainer();
        rows.AddChild(tabs);
        var names = new[] { "Statuses", "Attacks", "Darkness", "Atmosphere" };
        for (var index = 0; index < names.Length; index++)
        {
            var selected = index;
            var button = new Button { Text = names[index] };
            button.Pressed += () => SelectPreview(selected);
            tabs.AddChild(button);
        }

        _settings = new SettingsPanel();
        layer.AddChild(_settings);
        var settingsButton = new Button { Text = "Atmosphere / UI settings" };
        settingsButton.Pressed += () => _settings.Open();
        rows.AddChild(settingsButton);
        var dark = new CheckButton { Text = "Darkness", Name = "DarknessToggle" };
        _darknessToggle = dark;
        dark.Toggled += enabled => SetDarkness(enabled);
        rows.AddChild(dark);
        var automatic = new CheckButton { Text = "Repeat attacks", ButtonPressed = true };
        automatic.Toggled += enabled => _automatic = enabled;
        rows.AddChild(automatic);
        var replay = new Button { Text = "Lightning + impact" };
        replay.Pressed += Replay;
        rows.AddChild(replay);
        var glow = new CheckButton { Text = "Bloom", ButtonPressed = true };
        glow.Toggled += enabled => _environment.GlowEnabled = enabled;
        rows.AddChild(glow);
        rows.AddChild(new Label { Text = "WASD / arrows: move lantern\nMouse wheel: zoom\n1 / 2 / 3: switch preview | Space: lightning\nNo combat, damage, progression or saves" });
    }

    private void SelectPreview(int selected)
    {
        Preview = selected;
        foreach (var child in _samples.GetChildren())
        {
            _samples.RemoveChild(child);
            child.QueueFree();
        }

        var weights = new[] { Vector3.Zero, Vector3.Right, Vector3.Up, Vector3.Back, Vector3.One, Vector3.Zero };
        var labels = new[] { "Clean", "Poison", "Ignite", "Bleed", "Combined", "Exposed" };
        for (var index = 0; index < weights.Length; index++)
        {
            var actor = new Node3D { Position = new((index - 2.5f) * 2.9f, 0, -0.7f) };
            _samples.AddChild(actor);
            actor.AddChild(new MeshInstance3D
            {
                Position = Vector3.Up * 0.9f,
                Mesh = new CapsuleMesh { Radius = 0.4f, Height = 1.8f },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new("738798") }
            });
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/status-aura.gdshader") };
            material.SetShaderParameter("status_weights", weights[index]);
            actor.AddChild(new MeshInstance3D
            {
                Position = Vector3.Up * 0.9f,
                Mesh = new CapsuleMesh { Radius = 0.48f, Height = 1.8f },
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = selected != 1
            });
            if (index == 5 && selected != 1)
            {
                actor.AddChild(new MeshInstance3D
                {
                    Position = Vector3.Up * 0.9f,
                    Mesh = new CapsuleMesh { Radius = 0.52f, Height = 1.9f },
                    MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Gameplay/Presentation/exposed-target.gdshader") },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }

            if (weights[index].Y > 0 && selected != 1)
            {
                actor.AddChild(new OmniLight3D { Position = Vector3.Up, LightColor = new("ff7826"), LightEnergy = 1.2f, OmniRange = 4 });
            }

            actor.AddChild(new Label3D
            {
                Text = selected == 1 ? "Target" : labels[index],
                Position = Vector3.Up * 2.4f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 36,
                PixelSize = 0.006f
            });
        }

        _caption.Text = "ROLL FOR HONOR / " + new[] { "STATUS SHADERS", "ATTACK LIGHTING", "DARKNESS MODIFIER", "ATMOSPHERE" }[selected];
        _darknessToggle.ButtonPressed = selected == 2;
        SetDarkness(selected == 2);
        _bolt.Visible = selected != 0;
        _attackTime = 0;
    }

    private void SetDarkness(bool enabled)
    {
        _dark = enabled;
        _veil.Visible = enabled;
        _atmosphere?.SetMap(Preview == 3 ? "barricades" : "courtyard", enabled);
    }

    private void Replay() => AttackVisuals.Lightning(this, _lantern.Position + Vector3.Up, new(5, 1, -1));

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _time += delta;
        var direction = new Vector3(
            (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left) ? 1 : 0), 0,
            (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up) ? 1 : 0));
        _lantern.Position = (_lantern.Position + direction.Normalized() * (float)delta * 6).Clamp(new Vector3(-12, 0, -7), new Vector3(12, 0, 7));
        var previous = _bolt.Position;
        _bolt.Position = new(Mathf.Sin((float)_time) * 9, 1, 3);
        if (_automatic && Preview != 0)
        {
            if (previous.DistanceSquaredTo(_bolt.Position) < 4)
            {
                AttackVisuals.Ribbon(this, [previous, _bolt.Position], new("7cbbe8"), 0.1f, 0.24);
            }

            _attackTime -= delta;
            if (_attackTime <= 0)
            {
                _attackTime = 2;
                Replay();
            }
        }

        if (_dark)
        {
            var sources = new Vector4[32];
            var count = 0;
            var lights = FindChildren("*", "OmniLight3D", true, false)
                .OfType<OmniLight3D>()
                .Where(light => light.IsVisibleInTree() && light.LightEnergy > 0.1f)
                .Take(32);
            foreach (var light in lights)
            {
                var center = light.GlobalPosition;
                var screen = _camera.UnprojectPosition(center);
                sources[count++] = new(screen.X, screen.Y,
                    screen.DistanceTo(_camera.UnprojectPosition(center + _camera.GlobalBasis.X * light.OmniRange)),
                    screen.DistanceTo(_camera.UnprojectPosition(center + _camera.GlobalBasis.Y * light.OmniRange * 0.65f)));
            }

            _mask.SetShaderParameter("sources", sources);
            _mask.SetShaderParameter("source_count", count);
            _mask.SetShaderParameter("viewport_size", GetViewport().GetVisibleRect().Size);
        }

        var capture = OS.GetEnvironment("RFH_PREVIEW_CAPTURE");
        if (!_captured && _time > 1.5 && !string.IsNullOrEmpty(capture) && DisplayServer.GetName() != "headless")
        {
            _captured = true;
            GetViewport().GetTexture().GetImage().SavePng(capture);
        }
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.PhysicalKeycode)
            {
                case Key.Key1: SelectPreview(0); break;
                case Key.Key2: SelectPreview(1); break;
                case Key.Key3: SelectPreview(2); break;
                case Key.Key4: SelectPreview(3); break;
                case Key.Space: Replay(); break;
            }
        }

        if (input is InputEventMouseButton { Pressed: true } mouse)
        {
            _camera.Size = Mathf.Clamp(_camera.Size + (mouse.ButtonIndex == MouseButton.WheelUp ? -1 : mouse.ButtonIndex == MouseButton.WheelDown ? 1 : 0), 12, 35);
        }
    }
}
