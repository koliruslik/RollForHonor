using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Commands;
using RollForHonor.Godot.Gameplay.Stats;
using RollForHonor.Godot.Gameplay.Targeting;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

internal sealed record BenchmarkCombatSummary(int Actors, int ShadowedLights, int Contacts,
    Dictionary<string, int> AcceptedAttacks);

/// <summary>Hosts isolated duels using the game's actors, AI, weapon skills and combat services.</summary>
public partial class BenchmarkWorld : Node3D
{
    internal int BodyCount => _actors.Length;
    internal IReadOnlyList<Enemy> Actors => _actors;
    internal BenchmarkCombatSummary Summary => new(BodyCount, 3, _contacts, new(_accepted));

    private GameBootstrap _runtime;
    private Node3D _combat;
    private Enemy[] _actors = [];
    private readonly Dictionary<string, int> _accepted = [];
    private int _contacts;
    private TimeSpan[] _nextSecondary = [];

    /// <inheritdoc />
    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color("10191e"),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("a6b7bf"),
                AmbientLightEnergy = 0.3f,
                TonemapMode = global::Godot.Environment.ToneMapper.Filmic
            }
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-42, -35, 0), ShadowEnabled = true, LightEnergy = 1.6f });
        AddBox(new Vector3(0, -0.25f, 0), new Vector3(44, 0.5f, 38), new Color("4c5150"));
        var boundaryColor = new Color("5a6262");
        AddBox(new Vector3(-22, 1, 0), new Vector3(1, 2, 39), boundaryColor).Name = "BoundaryWest";
        AddBox(new Vector3(22, 1, 0), new Vector3(1, 2, 39), boundaryColor).Name = "BoundaryEast";
        AddBox(new Vector3(0, 1, -19), new Vector3(45, 2, 1), boundaryColor).Name = "BoundaryNorth";
        AddBox(new Vector3(0, 1, 19), new Vector3(45, 2, 1), boundaryColor).Name = "BoundarySouth";

        foreach (var x in new[] { -19f, 19f })
        {
            foreach (var z in new[] { -13f, 0f, 13f })
            {
                AddBox(new Vector3(x, 3, z), new Vector3(1.4f, 6, 1.4f), new Color("727a7a"));
            }
        }

        foreach (var position in new[] { new Vector3(-13, 7, -8), new Vector3(13, 7, 8) })
        {
            AddChild(new OmniLight3D { Position = position, OmniRange = 30, LightColor = new Color("dab47e"), LightEnergy = 3, ShadowEnabled = true });
        }

        var camera = new Camera3D { Position = new Vector3(0, 36, 32), Projection = Camera3D.ProjectionType.Orthogonal, Size = 47, HOffset = 14, Current = true };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 0, -1));
    }

    /// <inheritdoc />
    public override void _PhysicsProcess(double delta)
    {
        for (var index = 0; index < _actors.Length; index++)
        {
            if (_runtime.GameTime < _nextSecondary[index])
            {
                continue;
            }

            var actor = _actors[index];
            actor.GetRequiredComponent<CommandProcessor>().Enqueue(new SecondaryAttackAt(_actors[index ^ 1].AimPoint));
            _nextSecondary[index] = _runtime.GameTime + TimeSpan.FromSeconds(actor.GetRequiredComponent<WeaponSkills>().SecondaryCooldown + 0.5);
        }
    }

    internal void SetLoad(int count)
    {
        if (count < 6 || count % 6 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        _runtime?.Free();
        _accepted.Clear();
        _contacts = 0;
        _runtime = new GameBootstrap { Name = "CombatSession", StartupScenePath = "", SkipTestDiscovery = true };
        AddChild(_runtime);
        _combat = new Node3D { Name = "Duels" };
        _runtime.AddChild(_combat);
        _actors = new Enemy[count];
        _nextSecondary = new TimeSpan[count];
        var scene = GD.Load<PackedScene>("res://Arena/Enemy.tscn");
        var pairs = count / 2;
        var columns = (int)Math.Ceiling(Math.Sqrt(pairs * 1.5));
        var rows = (int)Math.Ceiling(pairs / (double)columns);

        for (var index = 0; index < count; index++)
        {
            var pair = index / 2;
            var branch = Branch(pair);
            var center = new Vector3((pair % columns - (columns - 1) / 2f) * Math.Min(10, 32f / columns),
                0.05f, (pair / columns - (rows - 1) / 2f) * Math.Min(10, 26f / rows));
            var rowSpacing = Math.Min(10, 26f / rows);
            var distance = Math.Min(branch == "sword" ? 2.2f : branch == "bow" ? 3.2f : 5, rowSpacing - 1);
            var actor = scene.Instantiate<Enemy>();
            actor.Name = $"Combatant{index}";
            actor.Position = center + new Vector3(0, 0, index % 2 == 0 ? -distance / 2 : distance / 2);
            actor.RestoreIdentity(new(new Guid(index + 1, 0, 0, new byte[8])));
            var controls = actor.GetNode<EnemyController>("Input");
            controls.WeaponBranch = branch;
            controls.DetectionRange = 40;
            controls.AttackRange = 8;
            controls.UseSecondarySkills = false;
            controls.TacticalEnabled = true;
            var definition = new ActorStatDefinition
            {
                MaxHealth = 1_000_000,
                MaxMana = 1_000_000,
                Armor = 5,
                Evasion = 10,
                MovementSpeed = 3,
                AttackModifier = 8
            };
            actor.GetNode<ActorStats>("Stats").Definition = definition;
            _combat.AddChild(actor);
            _actors[index] = actor;
            _nextSecondary[index] = TimeSpan.FromSeconds(0.5 + index % 6 * 0.1);
            ConfigureActor(actor, definition, branch);
        }

        for (var index = 0; index < count; index++)
        {
            var actor = _actors[index];
            var target = _actors[index ^ 1];
            var skills = actor.GetRequiredComponent<WeaponSkills>();
            actor.Controls.Configure(target, _runtime.CombatState,
                () => _runtime.CombatState.ReadForStart(actor.CombatantId, skills.CreateDefinition(false).Key, Guid.NewGuid()).ReadyAt <= _runtime.GameTime,
                () => _runtime.CombatState.ReadForStart(actor.CombatantId, WeaponSkills.SecondaryKey, Guid.NewGuid()).ReadyAt <= _runtime.GameTime);
            actor.CompleteConfiguration();
        }
    }

    private StaticBody3D AddBox(Vector3 position, Vector3 size, Color color)
    {
        var body = new StaticBody3D { Position = position, CollisionLayer = 2, CollisionMask = 4 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.85f }
        });
        AddChild(body);

        return body;
    }

    private static string Branch(int pair) => (pair % 3) switch { 0 => "sword", 1 => "bow", _ => "wand" };

    private void ConfigureActor(Enemy actor, ActorStatDefinition definition, string branch)
    {
        _runtime.CombatState.AddStatCombatant(actor.CombatantId, definition.CreateProfile());
        actor.GetRequiredComponent<ActorStats>().Configure(() => _runtime.CombatState.GetStats(actor.CombatantId));
        actor.GetRequiredComponent<CombatAwareness>().Configure(_runtime.CombatState, () => _runtime.GameTime);
        actor.GetRequiredComponent<ActorState>().Configure(() => _runtime.CombatState.Read(actor.CombatantId, actor.CombatantId).Source.IsDefeated);
        var launcher = actor.GetRequiredComponent<ProjectileAttack>();
        launcher.Configure(_runtime.Attacks, _runtime.CombatState, SentinelAttackContent.Create(),
            GD.Load<PackedScene>("res://Gameplay/Projectiles/AirborneProjectile.tscn"));
        actor.GetRequiredComponent<WeaponSkills>().Configure(() => null, () => 1, _runtime.CombatState,
            fallbackBranch: branch, canHit: body => body is Enemy && body != actor);
        launcher.LaunchCompleted += result =>
        {
            if (result.Attack is null)
            {
                return;
            }

            var secondary = ReferenceEquals(launcher.LatestAttack(WeaponSkills.SecondaryKey), result.Attack);
            var key = branch + (secondary ? "-secondary" : "-primary");
            _accepted[key] = _accepted.GetValueOrDefault(key) + 1;
        };
        launcher.ContactCompleted += (_, _, _) => _contacts++;
        actor.GetNode<Label3D>("Status").Hide();
    }
}
