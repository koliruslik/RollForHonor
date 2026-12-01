#nullable enable
using System;
using Godot;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Godot.Gameplay.Actors;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Shows a host-owned primary charge before admission, releasing full or partial damage once.</summary>
public partial class ChargedWeaponDelivery : Node3D
{
    /// <summary>Gets normalized visual charge progress in game time.</summary>
    public double Progress => Math.Clamp(_elapsed / _duration, 0, 1);

    /// <summary>Gets whether the captured full-power threshold has been reached.</summary>
    public bool FullPower => Progress + 0.000001 >= _readyFraction;

    private DynamicEntity _source = null!;
    private ICombatStateAdapter _state = null!;
    private Action<bool> _release = null!;
    private Action _closed = null!;
    private MeshInstance3D _orb = null!;
    private double _duration;
    private double _readyFraction;
    private double _elapsed;
    private bool _releaseRequested;
    private bool _completed;

    /// <inheritdoc />
    public override void _Ready()
    {
        _orb = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f },
            MaterialOverride = AttackVisuals.Material(new("a9dfff"))
        };
        AddChild(_orb);
        GlobalPosition = _source.AimPoint;
        _orb.Scale = Vector3.One * (float)(0.4 + Progress * 1.6);
    }

    /// <inheritdoc />
    public override void _PhysicsProcess(double delta)
    {
        if (_completed)
        {
            return;
        }

        if (!GodotObject.IsInstanceValid(_source) || _source.IsQueuedForDeletion()
            || _state.Read(_source.CombatantId, _source.CombatantId).Source.IsDefeated)
        {
            Cancel();
            return;
        }

        GlobalPosition = _source.AimPoint;
        _elapsed += delta;
        _orb.Scale = Vector3.One * (float)(0.4 + Progress * 1.6);

        if (_releaseRequested || Progress >= 1)
        {
            _completed = true;
            _closed();
            _release(FullPower);
            QueueFree();
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (!_completed)
        {
            _completed = true;
            _closed();
        }
    }

    /// <summary>Captures charging behavior before tree entry; no combat launch or resource commitment is made.</summary>
    /// <param name="source">The source carrying the charge visual.</param>
    /// <param name="state">Authoritative reads used to cancel on defeat.</param>
    /// <param name="duration">Positive full visual charge duration in game seconds.</param>
    /// <param name="readyFraction">Normalized threshold granting full damage, greater than zero and at most one.</param>
    /// <param name="release">Receives true for full power or false for partial power and performs actual admission.</param>
    /// <param name="closed">Clears the owning component's pending charge reference.</param>
    /// <exception cref="ArgumentNullException">A required input is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Timing or threshold is nonfinite or outside its valid interval.</exception>
    public void Configure(DynamicEntity source, ICombatStateAdapter state, double duration, double readyFraction, Action<bool> release, Action closed)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(closed);
        if (!double.IsFinite(duration) || duration <= 0 || !double.IsFinite(readyFraction) || readyFraction <= 0 || readyFraction > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        _source = source;
        _state = state;
        _duration = duration;
        _readyFraction = readyFraction;
        _release = release;
        _closed = closed;
    }

    /// <summary>Remembers button release; publication waits for unpaused game physics.</summary>
    public void ReleaseEarly() => _releaseRequested = true;

    /// <summary>Removes an unreleased charge without launching or spending anything.</summary>
    public void Cancel()
    {
        if (!_completed)
        {
            _completed = true;
            _closed();
        }

        SetPhysicsProcess(false);
        QueueFree();
    }
}
