using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Experimental.DriveModels;

/// <summary>Adapts optional branch-local Quaternius visuals to existing actor movement, launch and defeat state.</summary>
public partial class ExperimentalActorModel : Node3D
{
    private static readonly Dictionary<string, PackedScene> Models = new();
    private DynamicEntity _actor;
    private Node3D _visual;
    private Node3D _model;
    private LayeredModelAnimation _layers;
    private Marker3D _chargeOrigin;
    internal LayeredModelAnimation AnimationLayers => _layers;
    private ProjectileAttack _launcher;
    private string _branch = "";
    private bool? _enabledOverride;
    internal bool HasActiveModel => _model is not null && _model.IsVisibleInTree();
    private readonly Dictionary<Node3D, bool> _original = new();

    internal bool TryGetChargeOrigin(out Vector3 position)
    {
        position = GlobalPosition;
        if (_branch != "wand" || _model is null || !_model.Visible || _chargeOrigin is null)
        {
            return false;
        }

        position = _chargeOrigin.GlobalPosition;
        return true;
    }

    internal static void Attach(DynamicEntity actor, bool? enabledOverride = null)
    {
        if (actor is Enemy { IsBoss: true })
        {
            return;
        }

        var visual = actor.GetNode<Node3D>("Visual");
        if (visual.GetNodeOrNull<ExperimentalActorModel>("ExperimentalModel") is null)
        {
            visual.AddChild(new ExperimentalActorModel
            {
                Name = "ExperimentalModel",
                _actor = actor,
                _visual = visual,
                _enabledOverride = enabledOverride
            });
        }
    }

    internal static Node3D Create(string branch)
    {
        var name = branch switch { "sword" => "Warrior", "wand" => "Wizard", _ => "Ranger" };
        if (!Models.TryGetValue(name, out var packed))
        {
            var path = $"res://Experimental/DriveModels/Models/{name}.gltf";
            if (ResourceLoader.Exists(path))
            {
                packed = GD.Load<PackedScene>(path);
            }
            else if (FileAccess.FileExists(path))
            {
                using var document = new GltfDocument();
                using var state = new GltfState();
                if (document.AppendFromFile(path, state) != Error.Ok)
                {
                    return null;
                }

                var source = document.GenerateScene(state);
                foreach (var node in source.FindChildren("*", "", true, false))
                {
                    node.Owner = source;
                }

                packed = new PackedScene();
                var result = packed.Pack(source);
                source.Free();
                if (result != Error.Ok)
                {
                    packed.Dispose();
                    return null;
                }
            }

            if (packed is null)
            {
                return null;
            }

            Models[name] = packed;
        }

        var model = packed.Instantiate<Node3D>();
        model.Scale = Vector3.One * 0.6f;
        model.Rotation = new(0, Mathf.Pi, 0);
        return model;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        _launcher = _actor.GetRequiredComponent<ProjectileAttack>();
        _launcher.LaunchCompleted += OnLaunch;
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_launcher))
        {
            _launcher.LaunchCompleted -= OnLaunch;
        }
    }

    private void OnLaunch(AttackStartResult result)
    {
        if (result.Attack is not null && _layers is not null && _model.Visible)
        {
            _layers.Attack(_branch == "wand" && result.Attack != _launcher.LatestAttack(WeaponSkills.SecondaryKey));
        }
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        var branch = _actor.GetRequiredComponent<WeaponSkills>().Branch;
        var enabled = _enabledOverride ?? PresentationState.Current.ExperimentalModels;
        if (enabled && (_model is null || branch != _branch))
        {
            var next = Create(branch);
            if (next is not null)
            {
                if (_model is not null)
                {
                    RemoveChild(_model);
                    _model.QueueFree();
                }

                _branch = branch;
                _model = next;
                AddChild(_model);
                _layers = new LayeredModelAnimation(_model, branch);
                _chargeOrigin = null;
                if (branch == "wand" && _model.FindChild("Wizard_Staff", true, false) is MeshInstance3D staff)
                {
                    var bounds = staff.GetAabb();
                    _chargeOrigin = new Marker3D
                    {
                        Name = "ChargeOrigin",
                        Position = new(0, 0, bounds.End.Z - bounds.Size.X * 0.5f)
                    };
                    staff.AddChild(_chargeOrigin);
                }
            }
        }

        var active = enabled && _model is not null;
        var primitives = _visual.GetChildren()
            .OfType<Node3D>()
            .Where(node => node is MeshInstance3D or WeaponEquipmentVisual);
        foreach (var node in primitives)
        {
            if (!_original.ContainsKey(node))
            {
                _original[node] = node.Visible;
            }

            node.Visible = active ? false : _original[node];
        }

        if (_model is null)
        {
            return;
        }

        _model.Visible = active;
        _layers?.SetEnabled(active);
        if (!active || _layers is null)
        {
            return;
        }

        var dead = _actor.GetRequiredComponent<ActorState>().IsDefeated;
        var horizontal = new Vector3(_actor.Velocity.X, 0, _actor.Velocity.Z);
        var speed = horizontal.Length();
        var backwards = false;
        if (!dead)
        {
            var local = _visual.GlobalBasis.Inverse() * horizontal;
            var yaw = speed > 0.12f ? Mathf.Atan2(-local.X, -local.Z) : 0;
            backwards = speed > 0.12f && local.Normalized().Dot(Vector3.Forward) < -0.35f;
            if (backwards)
            {
                yaw = Mathf.Wrap(yaw + Mathf.Pi, -Mathf.Pi, Mathf.Pi);
            }

            Rotation = new(0, Mathf.LerpAngle(Rotation.Y, yaw, (float)(1 - Math.Exp(-32 * delta))), 0);
        }

        var skills = _actor.GetRequiredComponent<WeaponSkills>();
        _layers.AimDirection = -_visual.GlobalBasis.Z;
        _layers.Step(delta, speed, _actor.GlobalBasis.Scale.X, backwards, -Rotation.Y, dead,
            skills.IsCharging, skills.PrimaryCastTime, skills.PrimaryCastSpeed);
    }
}
