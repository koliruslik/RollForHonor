using Godot;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Diagnostics.EffectsPreview;

/// <summary>Shows the four arena environments without combat, inventory or save files.</summary>
public partial class ArenaPreview : Node3D
{
    private Node3D _map;
    private Node3D _focus;
    private Camera3D _camera;
    private AtmosphereRig _atmosphere;
    private Vector3 _offset = new(34, 50, 46);
    internal Node3D Map => _map;

    /// <inheritdoc />
    public override void _Ready()
    {
        PreferencesStore.InitializeLanguage();
        _focus = new Node3D { Position = new(-15, 0, 24) };
        AddChild(_focus);
        var environment = new Environment { BackgroundMode = Environment.BGMode.Color };
        AddChild(new WorldEnvironment { Environment = environment });
        var sun = new DirectionalLight3D();
        AddChild(sun);
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 76, Current = true, Far = 250 };
        AddChild(_camera);
        _atmosphere = new AtmosphereRig { Name = "Atmosphere" };
        _atmosphere.Configure(environment, sun, _focus, new(-15, 0, 24));
        AddChild(_atmosphere);
        var canvas = new CanvasLayer();
        AddChild(canvas);
        var panel = new PanelContainer { Position = new(18, 18) };
        canvas.AddChild(panel);
        var rows = new VBoxContainer();
        panel.AddChild(rows);
        rows.AddChild(new Label { Text = "Arena environments — WASD: pan · Wheel: zoom · R: reset" });
        var buttons = new HBoxContainer();
        rows.AddChild(buttons);
        var names = new[] { "Ruined courtyard", "Ashen crossing", "Iron barricades", "Warden of the Gate" };
        for (var index = 0; index < names.Length; index++)
        {
            var selected = index;
            var button = new Button { Text = names[index] };
            button.Pressed += () => ShowMap(selected);
            buttons.AddChild(button);
        }

        var settings = new SettingsPanel();
        canvas.AddChild(settings);
        var graphics = new Button { Text = "Settings" };
        graphics.Pressed += settings.Open;
        buttons.AddChild(graphics);
        PresentationState.Changed += RefreshLightRanges;
        ShowMap(0);
        ResetCamera();
    }

    /// <inheritdoc />
    public override void _ExitTree() => PresentationState.Changed -= RefreshLightRanges;

    private void RefreshLightRanges()
    {
        if (_map is null)
        {
            return;
        }

        foreach (var node in _map.GetNode<Node3D>("Architecture").GetChildren())
        {
            if (node is Light3D light)
            {
                EffectDrawDistance.Apply(light);
            }
        }
    }

    internal void ShowMap(int index)
    {
        if (_map is not null)
        {
            RemoveChild(_map);
            _map.QueueFree();
        }

        var theme = index switch { 1 => "crossing", 2 => "barricades", 3 => "boss", _ => "courtyard" };
        _map = RunMapBuilder.Build(theme);
        AddChild(_map);
        _atmosphere.SetMap(theme, false);
        _atmosphere.SetGround(_map.GetNode<MeshInstance3D>("Base/Mesh"), paved: true);
    }

    private void ResetCamera()
    {
        _focus.Position = new(-15, 0, 24);
        _offset = new(34, 50, 46);
        _camera.Size = 76;
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        _camera.Position = _focus.Position + _offset;
        _camera.LookAt(_focus.Position);
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or SpinBox)
        {
            return;
        }

        var input = new Vector2((Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0),
            (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0)).LimitLength();
        var right = _camera.Basis.X;
        var forward = _camera.Basis.Z;
        forward.Y = 0;
        _focus.Position += (right * input.X + forward.Normalized() * input.Y) * (float)delta * 20;
        UpdateCamera();
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp)
            {
                _camera.Size = Mathf.Max(14, _camera.Size - 4);
            }
            else if (mouse.ButtonIndex == MouseButton.WheelDown)
            {
                _camera.Size = Mathf.Min(100, _camera.Size + 4);
            }
        }
        else if (@event is InputEventKey { Pressed: true, PhysicalKeycode: Key.R })
        {
            ResetCamera();
        }
    }
}
