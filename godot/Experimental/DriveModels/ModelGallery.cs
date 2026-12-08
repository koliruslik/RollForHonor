using System;
using System.Linq;
using Godot;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Common;

namespace RollForHonor.Godot.Experimental.DriveModels;

/// <summary>Runs the three branch-local Drive models and their native clips without starting a game or saving.</summary>
public partial class ModelGallery : Node3D
{
    private AnimationPlayer[] _players = [];
    private string[] _branches = ["sword", "bow", "wand"];
    private double _time;
    private bool _captured;

    /// <inheritdoc />
    public override void _Ready()
    {
        PreferencesStore.InitializeLanguage();
        PreferencesStore.Apply(new PreferencesStore().Load());
        var environment = new global::Godot.Environment { BackgroundMode = global::Godot.Environment.BGMode.Color };
        AddChild(new WorldEnvironment { Environment = environment });
        var sun = new DirectionalLight3D();
        AddChild(sun);
        var ground = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(22, 0.2f, 18) },
            Position = new(0, -0.1f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new("373c3c") }
        };
        AddChild(ground);
        var center = new Node3D();
        AddChild(center);
        var atmosphere = new AtmosphereRig();
        atmosphere.Configure(environment, sun, center);
        AddChild(atmosphere);
        atmosphere.SetGround(ground);
        atmosphere.SetMap("courtyard", false);
        var camera = new Camera3D { Position = new(0, 4, -9), Projection = Camera3D.ProjectionType.Orthogonal, Size = 7, Current = true };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 0.9f, 0));
        var players = new System.Collections.Generic.List<AnimationPlayer>();
        for (var index = 0; index < _branches.Length; index++)
        {
            var model = ExperimentalActorModel.Create(_branches[index]);
            if (model is null)
            {
                continue;
            }

            model.Position = new((index - 1) * 3, 0, 0);
            AddChild(model);
            players.Add(model.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().Single());
            AddChild(new Label3D
            {
                Text = new[] { "Warrior", "Ranger", "Wizard" }[index],
                Position = model.Position + Vector3.Up * 2.5f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 44,
                PixelSize = 0.004f
            });
        }

        _players = players.ToArray();
        var layer = new CanvasLayer();
        AddChild(layer);
        var panel = new PanelContainer { Position = new(20, 20), Theme = HonorTheme.Create() };
        layer.AddChild(panel);
        var rows = new VBoxContainer();
        panel.AddChild(rows);
        rows.AddChild(new Label { Text = "EXPERIMENT / QUATERNIUS DRIVE MODELS" });
        var buttons = new HBoxContainer();
        rows.AddChild(buttons);
        foreach (var clip in new[] { "Idle", "Run", "Attack", "Death" })
        {
            var selected = clip;
            buttons.AddChild(UiLayout.Button(clip, () => Play(selected)));
        }

        rows.AddChild(new Label { Text = "Branch-local model experiment. No gameplay or save changes." });
        Play("Idle");
    }

    private void Play(string clip)
    {
        for (var index = 0; index < _players.Length; index++)
        {
            var name = clip == "Attack" ? _branches[index] switch { "sword" => "Sword_Attack", "bow" => "Bow_Shoot", _ => "Spell1" } : clip;
            var player = _players[index];
            var key = player.GetAnimationList().FirstOrDefault(value => value == name || value.EndsWith("/" + name, StringComparison.Ordinal));
            if (key is not null)
            {
                player.GetAnimation(key).LoopMode = clip == "Death" ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
                player.Stop();
                player.Play(key);
            }
        }
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _time += delta;
        var path = OS.GetEnvironment("RFH_MODEL_CAPTURE");
        if (!_captured && _time > 1.5 && !string.IsNullOrEmpty(path) && DisplayServer.GetName() != "headless")
        {
            _captured = true;
            GetViewport().GetTexture().GetImage().SavePng(path);
        }
    }
}
