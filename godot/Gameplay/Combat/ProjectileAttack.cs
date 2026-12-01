#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Projectiles;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Starts attacks through Application and forwards contacts from the selected physical delivery.</summary>
public partial class ProjectileAttack : EntityComponent
{
    /// <summary>Gets the projectile launch height above the actor's feet in world units.</summary>
    public const float ShotHeight = 1;

    /// <summary>Gets the latest accepted attack, or null before a successful launch.</summary>
    public AttackInstance? LastAttack { get; private set; }

    /// <summary>Raised for actual launch responses, including refusals.</summary>
    public event Action<AttackStartResult>? LaunchCompleted;

    /// <summary>Raised for physical contact results and their observed input views.</summary>
    public event Action<AttackContactResult, CombatStateRead, string>? ContactCompleted;

    /// <summary>Gets or sets an optional launch-time content provider, such as the currently equipped weapon.</summary>
    public Func<AttackDefinition>? AttackProvider { get; set; }

    /// <summary>Gets or sets a host primary-request handler, allowing charge before launch admission.</summary>
    public Func<Vector3, AttackStartResult>? PrimaryRequestProvider { get; set; }

    /// <summary>Gets or sets the actor's optional faction/target eligibility filter.</summary>
    public Func<Node3D, bool>? CanHit { get; set; }

    private AttackInitiationService? _attacks;

    private ICombatStateAdapter _state = null!;
    private AttackDefinition _attack = null!;

    private PackedScene _projectile = null!;
    private readonly Dictionary<string, AttackInstance> _latestByKey = new();

    /// <summary>Supplies scene-owned combat services, attack content and delivery scene.</summary>
    /// <param name="attacks">The current session's launch service.</param>
    /// <param name="state">The adapter supplying consistent combat views for contact presentation.</param>
    /// <param name="attack">The attack definition selected by the scene.</param>
    /// <param name="projectile">The physical projectile scene instantiated after launch acceptance.</param>
    /// <remarks>Explicit reconfiguration clears a previous host primary-request handler; weapon composition may attach a new one afterward.</remarks>
    public void Configure(AttackInitiationService attacks, ICombatStateAdapter state, AttackDefinition attack, PackedScene projectile)
    {
        _attacks = attacks;
        _state = state;
        _attack = attack;
        _projectile = projectile;
        PrimaryRequestProvider = null;
    }

    /// <summary>Requests the current primary attack, creating its selected delivery only after acceptance.</summary>
    /// <param name="point">World-space aim point, including the desired flight height.</param>
    /// <returns>The Application launch response, or Charging while a host-owned wind-up awaits release.</returns>
    /// <exception cref="InvalidOperationException">The actor has not been connected to its session.</exception>
    /// <exception cref="ArgumentException">The aim point cannot produce a finite nonzero flight direction.</exception>
    public AttackStartResult RequestAttack(Vector3 point) => PrimaryRequestProvider?.Invoke(point)
        ?? RequestAttack(point, AttackProvider?.Invoke() ?? _attack, null);

    /// <summary>Reads the latest accepted instance for one cooldown key, independently of later weapon changes.</summary>
    /// <param name="key">The source-local cooldown key.</param>
    /// <returns>The latest accepted attack, or null before that skill has launched.</returns>
    public AttackInstance? LatestAttack(string key) => _latestByKey.GetValueOrDefault(key);

    /// <summary>Starts a selected skill once and creates its delivery only after admission.</summary>
    /// <param name="point">Finite world-space aim point distinct from the launch origin.</param>
    /// <param name="definition">Captured skill costs, damage, cooldown and contact rules.</param>
    /// <param name="delivery">Accepted delivery callback, or null for the configured projectile.</param>
    /// <returns>The actual launch response, including cost or cooldown rejection.</returns>
    /// <exception cref="InvalidOperationException">The component has not been configured.</exception>
    /// <exception cref="ArgumentException">The aim direction is zero or nonfinite.</exception>
    public AttackStartResult RequestAttack(Vector3 point, AttackDefinition definition, Action<AttackInstance, Vector3>? delivery)
    {
        if (_attacks is null)
        {
            throw new InvalidOperationException("Attack component is not configured.");
        }

        var origin = Host.GlobalPosition + Vector3.Up * ShotHeight;
        var direction = point - origin;
        if (!direction.IsFinite() || direction.IsZeroApprox())
        {
            throw new ArgumentException("Aim must define a finite nonzero flight direction.", nameof(point));
        }

        var started = _attacks.Start(Guid.NewGuid(), Host.CombatantId, definition);
        if (started.Attack is { } accepted)
        {
            LastAttack = accepted;
            _latestByKey[definition.Key] = accepted;
        }
        LaunchCompleted?.Invoke(started);
        if (started.Attack is not { } attack)
        {
            return started;
        }

        if (delivery is not null)
        {
            delivery(attack, point);
            return started;
        }

        SpawnProjectile(attack, point);

        return started;
    }

    /// <summary>Spawns the configured straight projectile for an already accepted launch.</summary>
    /// <param name="attack">The accepted Application instance.</param>
    /// <param name="point">World-space destination used to capture direction.</param>
    /// <returns>The spawned projectile, allowing presentation to attach a matching visual.</returns>
    public AirborneProjectile SpawnProjectile(AttackInstance attack, Vector3 point)
    {
        var origin = Host.GlobalPosition + Vector3.Up * ShotHeight;
        var projectile = _projectile.Instantiate<AirborneProjectile>();
        projectile.Initialize(attack, Host, point - origin, body => ResolveBody(attack, body));
        Host.GetParent().AddChild(projectile);
        projectile.GlobalPosition = origin;

        return projectile;
    }

    /// <summary>Forwards an observed physical contact and publishes the actual result to presentation.</summary>
    /// <param name="attack">The accepted instance shared by this delivery's contacts.</param>
    /// <param name="body">The physically observed recipient or environment body.</param>
    public void ResolveBody(AttackInstance attack, Node3D body)
    {
        if (body is ICombatBody && CanHit?.Invoke(body) == false)
        {
            return;
        }

        var target = body is ICombatBody combatant ? combatant.CombatantId : Host.CombatantId;
        var input = _state.Read(Host.CombatantId, target);
        var contact = body is ICombatBody ? attack.ResolveContact(target) : attack.ContactEnvironment();
        ContactCompleted?.Invoke(contact, input, body.Name);
    }

    internal KeyValuePair<string, AttackInstanceSnapshot>[] CaptureLatest() => _latestByKey
        .Select(entry => KeyValuePair.Create(entry.Key, entry.Value.CaptureSnapshot()))
        .ToArray();

    internal void RestoreLatest(KeyValuePair<string, AttackInstanceSnapshot>[] saved, Guid? last,
        Func<AttackInstanceSnapshot, AttackInstance> restore)
    {
        _latestByKey.Clear();
        foreach (var entry in saved)
        {
            _latestByKey.Add(entry.Key, restore(entry.Value));
        }

        LastAttack = last is null ? null : _latestByKey.Values.Single(attack => attack.Id == last);
    }
}
