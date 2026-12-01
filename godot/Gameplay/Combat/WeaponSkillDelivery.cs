#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Movement;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Delivers melee sectors and sequential lightning contacts using native overlap and visibility queries.</summary>
public partial class WeaponSkillDelivery : Node3D
{
    private DynamicEntity _source = null!;
    private ProjectileAttack _launcher = null!;
    private ICombatStateAdapter _state = null!;
    private AttackInstance _attack = null!;
    private JsonElement _tuning;
    private Vector3 _direction;
    private Vector3 _aim;
    private Vector3 _chainOrigin;
    private string _branch = "";
    private bool _secondary;
    private double _elapsed;
    private double _nextJump;
    private double _nextSlash = 0.08;
    private readonly HashSet<CombatantId> _visited = [];
    private int _jumps;

    /// <inheritdoc />
    public override void _Ready()
    {
        if (_branch == "sword")
        {
            if (_secondary && !_restored)
            {
                _source.GetRequiredComponent<MovementMotor>().BeginBurst(_direction,
                    _tuning.GetProperty("distance").GetSingle(), _tuning.GetProperty("duration").GetSingle());
            }

            ShowSlash();
        }
    }

    /// <inheritdoc />
    public override void _PhysicsProcess(double delta)
    {
        if (!GodotObject.IsInstanceValid(_source) || _source.IsQueuedForDeletion()
            || !_attack.UpdateLifetime() || _state.Read(_source.CombatantId, _source.CombatantId).Source.IsDefeated)
        {
            QueueFree();
            return;
        }

        _elapsed += delta;
        if (_branch == "sword")
        {
            if (_secondary && _elapsed >= _nextSlash && _elapsed < 0.26)
            {
                ShowSlash();
                _nextSlash = _elapsed + 0.08;
            }

            if (_elapsed >= 0.05)
            {
                StrikeSector();
            }

            if (_elapsed >= _tuning.GetProperty(_secondary ? "secondaryWindow" : "primaryWindow").GetDouble())
            {
                QueueFree();
            }
        }
        else if (_elapsed >= _nextJump)
        {
            JumpLightning();
            _nextJump = _elapsed + _tuning.GetProperty("jumpDelay").GetDouble();
        }
    }

    /// <summary>Ends the accepted attack immediately before deferred scene removal, preventing contacts during map travel.</summary>
    public void Cancel()
    {
        _attack?.End();
        SetPhysicsProcess(false);
        Hide();
        QueueFree();
    }

    /// <inheritdoc />
    public override void _ExitTree() => _attack?.End();

    /// <summary>Captures delivery inputs before entering the scene tree.</summary>
    /// <param name="source">Living actor owning the accepted attack.</param>
    /// <param name="launcher">Shared contact/result publisher.</param>
    /// <param name="state">Authoritative participant reads.</param>
    /// <param name="attack">One accepted launch reused across recipients.</param>
    /// <param name="point">Captured world-space aim.</param>
    /// <param name="branch">The sword or wand equipment branch.</param>
    /// <param name="secondary">Whether this is the secondary attack.</param>
    /// <param name="tuning">Captured immutable runtime skill parameters.</param>
    public void Configure(DynamicEntity source, ProjectileAttack launcher, ICombatStateAdapter state, AttackInstance attack,
        Vector3 point, string branch, bool secondary, JsonElement tuning)
    {
        _source = source;
        _launcher = launcher;
        _state = state;
        _attack = attack;
        _aim = point;
        _chainOrigin = source.AimPoint;
        _direction = point - source.AimPoint;
        _direction.Y = 0;
        _direction = _direction.IsZeroApprox() ? Vector3.Forward : _direction.Normalized();
        _branch = branch;
        _secondary = secondary;
        _tuning = tuning;
    }

    private void ShowSlash() => AttackVisuals.Slash(GetParent<Node3D>(), _source.AimPoint, _direction, _secondary,
        _tuning.GetProperty(_secondary ? "strikeRange" : "primaryRange").GetSingle(), _tuning.GetProperty("sectorDot").GetSingle());

    private void StrikeSector()
    {
        var origin = _source.AimPoint;
        foreach (var body in Candidates(origin, _tuning.GetProperty(_secondary ? "strikeRange" : "primaryRange").GetSingle()))
        {
            var target = (ICombatBody)body;
            var toward = target.AimPoint - origin;
            toward.Y = 0;
            if (_visited.Contains(target.CombatantId) || toward.Normalized().Dot(_direction) < _tuning.GetProperty("sectorDot").GetSingle()
                || !HasLineOfSight(origin, target.AimPoint, body))
            {
                continue;
            }

            _visited.Add(target.CombatantId);
            _launcher.ResolveBody(_attack, body);
            AttackVisuals.Impact(GetParent<Node3D>(), target.AimPoint, new("e6d6aa"));
        }
    }

    private void JumpLightning()
    {
        var range = _jumps == 0 ? _tuning.GetProperty("range").GetSingle() : _tuning.GetProperty("jumpRange").GetSingle();
        var target = Candidates(_chainOrigin, range)
            .Where(body => !_visited.Contains(((ICombatBody)body).CombatantId))
            .Where(body => _jumps > 0 || ((ICombatBody)body).AimPoint.DistanceTo(_aim) <= 2.5f)
            .Where(body => HasLineOfSight(_chainOrigin, ((ICombatBody)body).AimPoint, body))
            .OrderBy(body => ((ICombatBody)body).AimPoint.DistanceSquaredTo(_jumps == 0 ? _aim : _chainOrigin))
            .ThenBy(body => body.GetInstanceId())
            .FirstOrDefault();
        if (target is null)
        {
            if (_jumps == 0)
            {
                var end = _chainOrigin + (_aim - _chainOrigin).LimitLength(range);
                using var ray = PhysicsRayQueryParameters3D.Create(_chainOrigin, end, 22, [_source.GetRid()]);
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
                AttackVisuals.Lightning(GetParent<Node3D>(), _chainOrigin, hit.Count > 0 ? hit["position"].AsVector3() : end);
            }

            QueueFree();
            return;
        }

        var combatant = (ICombatBody)target;
        _visited.Add(combatant.CombatantId);
        AttackVisuals.Lightning(GetParent<Node3D>(), _chainOrigin, combatant.AimPoint);
        _launcher.ResolveBody(_attack, target);
        _chainOrigin = combatant.AimPoint;
        _jumps++;
        if (_jumps >= _tuning.GetProperty("targets").GetInt32())
        {
            QueueFree();
        }
    }

    private IEnumerable<Node3D> Candidates(Vector3 origin, float range)
    {
        using var shape = new SphereShape3D { Radius = range };
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = shape,
            Transform = new(Basis.Identity, origin),
            CollisionMask = 6,
            Exclude = [_source.GetRid()]
        };
        return GetWorld3D().DirectSpaceState.IntersectShape(query, 128)
            .Select(hit => hit["collider"].AsGodotObject())
            .OfType<Node3D>()
            .Where(body => _launcher.CanHit?.Invoke(body) != false)
            .Where(body => body is ICombatBody target && target.CombatantId != _source.CombatantId
                && !_state.Read(_source.CombatantId, target.CombatantId).Target.IsDefeated
                && target.AimPoint.DistanceTo(origin) <= range)
            .Distinct()
            .ToArray();
    }

    private bool HasLineOfSight(Vector3 from, Vector3 to, Node3D target)
    {
        using var query = PhysicsRayQueryParameters3D.Create(from, to, 22, [_source.GetRid()]);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 || hit["collider"].AsGodotObject() == target;
    }
}
