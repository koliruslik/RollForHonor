using System;
using System.Collections.Generic;
using System.Linq;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Godot.Gameplay.Runs;

internal sealed record MapPerformance(int NodeId, double CombatSeconds, double AverageHealth,
    int Waves, double AverageWaveSeconds, int Kills, double AverageKillSeconds, bool Assisted);

internal sealed record RunPerformanceSave(MapPerformance[] History, double CombatSeconds, double HealthArea,
    int Waves, double KillSeconds, int Kills, bool Assisted, bool Active, double LastSample,
    double LastHealth, KeyValuePair<CombatantId, double>[] FirstHits);

internal sealed class RunPerformance
{
    private readonly List<MapPerformance> _history = [];
    private readonly Dictionary<CombatantId, double> _firstHits = [];
    private double _combatSeconds;
    private double _healthArea;
    private int _waves;
    private double _killSeconds;
    private int _kills;
    private bool _assisted;
    private bool _active;
    private double _lastSample;
    private double _lastHealth;

    internal IReadOnlyList<MapPerformance> History => _history.AsReadOnly();
    internal MapPerformance Latest => _history.LastOrDefault();

    internal RunPerformance(RunPerformanceSave saved = null)
    {
        if (saved is null)
        {
            return;
        }

        if (saved.History is null || saved.FirstHits is null || saved.CombatSeconds < 0 || saved.Waves < 0
            || saved.Kills < 0 || saved.KillSeconds < 0 || saved.HealthArea < 0 || saved.HealthArea > saved.CombatSeconds
            || !double.IsFinite(saved.CombatSeconds + saved.HealthArea + saved.KillSeconds + saved.LastSample)
            || !double.IsFinite(saved.LastHealth) || saved.LastHealth is < 0 or > 1
            || saved.LastSample < 0
            || saved.FirstHits.Any(pair => pair.Key is null || !double.IsFinite(pair.Value) || pair.Value < 0)
            || saved.FirstHits
                .Select(pair => pair.Key)
                .Distinct()
                .Count() != saved.FirstHits.Length
            || saved.History
                .Select(entry => entry.NodeId)
                .Distinct()
                .Count() != saved.History.Length
            || saved.History.Any(entry => entry.NodeId is < 0 or > 9 || entry.Waves < 0 || entry.Kills < 0
                || entry.CombatSeconds < 0 || entry.AverageWaveSeconds < 0 || entry.AverageKillSeconds < 0
                || entry.AverageHealth is < 0 or > 1
                || !double.IsFinite(entry.CombatSeconds + entry.AverageHealth + entry.AverageWaveSeconds + entry.AverageKillSeconds)))
        {
            throw new ArgumentException("Invalid run performance snapshot.", nameof(saved));
        }

        _history.AddRange(saved.History);
        _combatSeconds = saved.CombatSeconds;
        _healthArea = saved.HealthArea;
        _waves = saved.Waves;
        _killSeconds = saved.KillSeconds;
        _kills = saved.Kills;
        _assisted = saved.Assisted;
        _active = saved.Active;
        _lastSample = saved.LastSample;
        _lastHealth = saved.LastHealth;
        foreach (var pair in saved.FirstHits)
        {
            _firstHits.Add(pair.Key, pair.Value);
        }
    }

    internal RunPerformanceSave Capture() => new(_history.ToArray(), _combatSeconds, _healthArea,
        _waves, _killSeconds, _kills, _assisted, _active, _lastSample, _lastHealth, _firstHits.ToArray());

    internal void StartWave(TimeSpan time, double health)
    {
        _active = true;
        _lastSample = time.TotalSeconds;
        _lastHealth = Math.Clamp(health, 0, 1);
        _firstHits.Clear();
    }

    internal void Sample(TimeSpan time, double health)
    {
        if (!_active)
        {
            return;
        }

        var now = time.TotalSeconds;
        var elapsed = Math.Max(0, now - _lastSample);
        var ratio = Math.Clamp(health, 0, 1);
        _combatSeconds += elapsed;
        _healthArea += elapsed * (_lastHealth + ratio) / 2;
        _lastSample = now;
        _lastHealth = ratio;
    }

    internal void Hit(CombatantId target, TimeSpan time)
    {
        if (_active)
        {
            _firstHits.TryAdd(target, time.TotalSeconds);
        }
    }

    internal void Defeated(CombatantId target, TimeSpan time)
    {
        if (_active && _firstHits.Remove(target, out var start))
        {
            _killSeconds += Math.Max(0, time.TotalSeconds - start);
            _kills++;
        }
    }

    internal void CompleteWave()
    {
        if (_active)
        {
            _waves++;
            _active = false;
            _firstHits.Clear();
        }
    }

    internal void MarkAssisted() => _assisted = true;

    internal void CompleteMap(int nodeId)
    {
        if (_history.Any(entry => entry.NodeId == nodeId))
        {
            return;
        }

        _history.Add(new(nodeId, _combatSeconds, _combatSeconds > 0 ? _healthArea / _combatSeconds : 0,
            _waves, _waves > 0 ? _combatSeconds / _waves : 0, _kills,
            _kills > 0 ? _killSeconds / _kills : 0, _assisted));
        _active = false;
    }

    internal void BeginMap()
    {
        _combatSeconds = _healthArea = _killSeconds = 0;
        _waves = _kills = 0;
        _active = _assisted = false;
        _firstHits.Clear();
    }
}
