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
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.Experimental.DriveModels;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

internal sealed record BenchmarkCombatSummary(int Actors, int ShadowedLights, int Contacts,
    Dictionary<string, int> AcceptedAttacks, string MapTheme, int AnimatedActors);

/// <summary>Hosts isolated duels using the game's actors, AI, weapon skills and combat services.</summary>
public partial class BenchmarkWorld : Node3D
{
    internal int BodyCount => _actors.Length;
    internal IReadOnlyList<Enemy> Actors => _actors;
    internal const string MapTheme = "courtyard";
    internal const float CameraSize = 24;
    internal static readonly Rect2 PlayBounds = new(-32, -30, 64, 60);
    internal BenchmarkCombatSummary Summary => new(BodyCount,
        FindChildren("*", "", true, false).OfType<Light3D>().Count(light => light.IsVisibleInTree() && light.ShadowEnabled),
        _contacts, new(_accepted), MapTheme,
        _actors.Count(actor => actor.GetNode<ExperimentalActorModel>("Visual/ExperimentalModel").HasActiveModel));

    private GameBootstrap _runtime;
    private Node3D _combat;
    private Node3D _map;
    private ObstaclePathfinder _paths;
    private Camera3D _camera;
    private Node3D _weatherAnchor;
    private Enemy[] _actors = [];
    private readonly Dictionary<string, int> _accepted = [];
    private int _contacts;
    private TimeSpan[] _nextSecondary = [];

    /// <inheritdoc />
    public override void _Ready()
    {
        var environment = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color
        };
        AddChild(new WorldEnvironment { Environment = environment });
        var sun = new DirectionalLight3D { Name = "Sun" };
        AddChild(sun);
        _map = RunMapBuilder.Build(MapTheme);
        _map.Position = new(15, 0, -24);
        AddChild(_map);
        _weatherAnchor = new Node3D { Name = "WeatherAnchor" };
        AddChild(_weatherAnchor);
        var atmosphere = new AtmosphereRig { Name = "Atmosphere" };
        atmosphere.Configure(environment, sun, _weatherAnchor);
        AddChild(atmosphere);
        atmosphere.SetMap(MapTheme, false);
        atmosphere.SetGround(_map.GetNode<MeshInstance3D>("Base/Mesh"), paved: true);
        _paths = new ObstaclePathfinder(GetWorld3D(), new Rect2I(-15, -14, 31, 29));
        _camera = new Camera3D
        {
            Name = "Camera",
            Position = new Vector3(18, 24, 18),
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = CameraSize,
            HOffset = 7,
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(Vector3.Zero);
    }

    /// <inheritdoc />
    public override void _ExitTree() => _paths?.Dispose();

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        var phase = (float)(_runtime?.GameTime.TotalSeconds ?? 0) * Mathf.Tau / 15;
        var focus = new Vector3(Mathf.Sin(phase) * 6, 0, Mathf.Cos(phase) * 4);
        _camera.Position = focus + new Vector3(18, 24, 18);
        _camera.LookAt(focus);
        _weatherAnchor.Position = focus;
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
        var centers = PlanDuels(pairs);

        for (var index = 0; index < count; index++)
        {
            var pair = index / 2;
            var branch = Branch(pair);
            var center = centers[pair];
            var distance = DuelDistance(branch);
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
            actor.Controls.ConfigureNavigation(_paths.NextPoint);
            actor.CompleteConfiguration();
            ExperimentalActorModel.Attach(actor, enabledOverride: true);
        }
    }

    private Vector3[] PlanDuels(int pairs)
    {
        var candidates = Enumerable.Range(-4, 9)
            .SelectMany(x => Enumerable.Range(-4, 9).Select(z => new Vector3(x * 6, 0.05f, z * 6)))
            .OrderBy(point => point.LengthSquared())
            .ThenBy(point => point.X)
            .ThenBy(point => point.Z);
        var centers = new List<Vector3>(pairs);
        foreach (var center in candidates)
        {
            var halfLength = DuelDistance(Branch(centers.Count)) / 2 + 1;
            var blocked = _map.GetChildren()
                .OfType<StaticBody3D>()
                .Skip(1)
                .Any(body =>
                {
                    var size = ((BoxShape3D)body.GetChild<CollisionShape3D>(0).Shape).Size;
                    var position = body.Position + _map.Position;
                    return Math.Abs(center.X - position.X) < size.X / 2 + 1
                        && Math.Abs(center.Z - position.Z) < size.Z / 2 + halfLength;
                });
            if (!blocked)
            {
                centers.Add(center);
                if (centers.Count == pairs)
                {
                    return centers.ToArray();
                }
            }
        }

        throw new InvalidOperationException("The current map cannot fit the requested benchmark duels.");
    }

    private static float DuelDistance(string branch) => branch == "sword" ? 2.2f : branch == "bow" ? 3.2f : 5;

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
