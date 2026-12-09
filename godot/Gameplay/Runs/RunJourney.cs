using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace RollForHonor.Godot.Gameplay.Runs;

internal sealed record RunMap
{
    public string Name { get; init; } = "";
    public string Theme { get; init; } = "";
    public bool Darkness { get; init; }
    public int EnemiesPerWave { get; init; }
    public int LevelOffset { get; init; }
    public decimal Health { get; init; } = 1;
    public decimal Damage { get; init; } = 1;
    public decimal Gold { get; init; } = 1;
    public decimal Experience { get; init; } = 1;
    public decimal Loot { get; init; } = 1;
    public string EquipmentRarity { get; init; } = "Common";
    public string Effect { get; init; } = "";
    public decimal Difficulty { get; init; } = 1;
    public decimal DifficultyIncrease { get; init; }
}

internal sealed record RunBoss
{
    public string Name { get; init; } = "";
    public int Health { get; init; }
    public decimal Damage { get; init; }
    public long Experience { get; init; }
    public long Gold { get; init; }
    public decimal Loot { get; init; }
    public int EquipmentRolls { get; init; } = 1;
    public double Windup { get; init; }
    public double Recovery { get; init; }
}

internal sealed record RunRules
{
    public int WaveMaps { get; init; }
    public int WavesPerMap { get; init; }
    public int StartingEnemyLevel { get; init; }
    public double HealthPerLevel { get; init; }
    public double DamagePerLevel { get; init; }
    public decimal EnemyDamageMultiplier { get; init; } = 1;
    public decimal RewardPerLevel { get; init; }
    public decimal EquipmentRarityBonus { get; init; }
    public double PursuitMemorySeconds { get; init; }
    public double EnemySecondaryStartDelaySeconds { get; init; }
    public double CasterSecondaryWindupSeconds { get; init; }
    public decimal CasterSecondaryDamageMultiplier { get; init; } = 1;
    public double MapStartDelaySeconds { get; init; }
    public float MinimumSpawnDistance { get; init; }
    public double WaveDelaySeconds { get; init; }
    public RunMap[] Maps { get; init; } = [];
    public RunBoss Boss { get; init; } = new();
    public AdaptiveDifficultyRules Adaptive { get; init; } = new();

    internal static RunRules Load()
    {
        var rules = JsonSerializer.Deserialize<RunRules>(FileAccess.GetFileAsString("res://Content/Runs/run-rules.json"),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("Missing run rules.");
        if (rules.Adaptive is null || !rules.Adaptive.IsValid || rules.WaveMaps != 5 || rules.WavesPerMap != 10 || rules.StartingEnemyLevel < 1
            || rules.Maps.Length < 2 || rules.HealthPerLevel < 0 || rules.DamagePerLevel < 0
            || !double.IsFinite(rules.HealthPerLevel) || !double.IsFinite(rules.DamagePerLevel)
            || rules.RewardPerLevel < 0 || rules.EquipmentRarityBonus < 0 || rules.EnemyDamageMultiplier <= 0
            || !double.IsFinite(rules.PursuitMemorySeconds) || rules.PursuitMemorySeconds < 0
            || !double.IsFinite(rules.EnemySecondaryStartDelaySeconds) || rules.EnemySecondaryStartDelaySeconds < 0
            || !double.IsFinite(rules.CasterSecondaryWindupSeconds) || rules.CasterSecondaryWindupSeconds < 0
            || rules.CasterSecondaryDamageMultiplier <= 0
            || !double.IsFinite(rules.MapStartDelaySeconds) || rules.MapStartDelaySeconds < 0
            || !float.IsFinite(rules.MinimumSpawnDistance) || rules.MinimumSpawnDistance <= 0 || rules.MinimumSpawnDistance > 30
            || !double.IsFinite(rules.WaveDelaySeconds) || rules.WaveDelaySeconds < 0
            || rules.Boss.Health < 1 || rules.Boss.Damage <= 0 || rules.Boss.Gold < 1 || rules.Boss.Experience < 1
            || rules.Boss.Loot <= 0 || rules.Boss.EquipmentRolls is < 1 or > 20 || !double.IsFinite(rules.Boss.Windup) || rules.Boss.Windup <= 0
            || !double.IsFinite(rules.Boss.Recovery) || rules.Boss.Recovery <= 0
            || rules.Maps.Any(map => string.IsNullOrWhiteSpace(map.Name) || map.EnemiesPerWave is < 1 or > 20
                || map.Health <= 0 || map.Damage <= 0 || map.Gold <= 0 || map.Experience <= 0 || map.Loot <= 0
                || !Enum.TryParse<RollForHonor.Domain.Items.Models.ItemRarity>(map.EquipmentRarity, out _)))
        {
            throw new InvalidOperationException("Invalid run rules.");
        }

        return rules;
    }
}

internal sealed record RunGraphNode(int Id, int Depth, int Lane, RunMap Map);

internal sealed class RunJourney
{
    internal RunRules Rules { get; } = RunRules.Load();
    internal RunMap Map => Nodes[CurrentNodeId].Map;
    internal RunMap[] Choices { get; private set; } = [];
    internal int Depth => Nodes[CurrentNodeId].Depth;
    internal int EnemyLevel { get; private set; }
    internal bool IsBoss => Depth % (Rules.WaveMaps + 1) == 0;
    internal int Cycle => (Depth - 1) / (Rules.WaveMaps + 1) + 1;
    internal decimal RewardFactor => 1 + (RunEncounterValues.ScalingLevel(EnemyLevel) - 1) * Rules.RewardPerLevel;
    internal IReadOnlyList<RunGraphNode> Nodes { get; }
    internal bool Adaptive { get; private set; }
    internal RunPerformance Performance { get; }
    private readonly List<RunGraphNode> _nodes;
    private readonly int _routeSeed;
    private readonly HashSet<int> _tunedDepths = [1];
    internal int CurrentNodeId { get; private set; }
    internal IReadOnlyList<int> Visited => _visited.AsReadOnly();
    private readonly List<int> _visited = [0];
    private readonly Dictionary<int, int> _visitedLevels = new();

    internal RunJourney(JourneySave saved)
    {
        if (saved.Nodes.Length < 10 || saved.Nodes[^1].Depth % 6 != 0
            || saved.Nodes.Length != saved.Nodes[^1].Depth / 6 * 11 - 1
            || saved.Nodes
                .GroupBy(node => node.Depth)
                .Where((group, index) => group.Key != index + 1
                    || group.Count() != (group.Key == 1 || group.Key % 6 == 0 ? 1 : 2)
                    || group.Any(node => (node.Map.Theme == "boss") != (node.Depth % 6 == 0)))
                .Any()
            || saved.Nodes.Where((node, index) => node.Id != index).Any()
            || saved.CurrentNodeId < 0 || saved.CurrentNodeId >= saved.Nodes.Length || saved.EnemyLevel < 1
            || saved.Visited.Length == 0 || saved.Visited[0] != 0 || saved.Visited[^1] != saved.CurrentNodeId
            || saved.Visited.Distinct().Count() != saved.Visited.Length
            || saved.Visited.Where((id, index) => id < 0 || id >= saved.Nodes.Length || saved.Nodes[id].Depth != index + 1).Any()
            || saved.Rules.WaveMaps != 5 || saved.Rules.WavesPerMap != 10)
        {
            throw new ArgumentException("Invalid saved route.", nameof(saved));
        }

        Rules = saved.Rules;
        _routeSeed = saved.RouteSeed;
        _nodes = saved.Nodes.ToList();
        Nodes = _nodes.AsReadOnly();
        Adaptive = saved.Adaptive;
        if (Adaptive && (Rules.Adaptive is null || !Rules.Adaptive.IsValid
            || saved.TunedDepths is null || saved.TunedDepths.Any(depth => depth < 1 || depth > saved.Nodes[^1].Depth)))
        {
            throw new ArgumentException("Invalid saved difficulty rules.", nameof(saved));
        }

        Performance = new(saved.Performance);
        var visited = saved.Visited.ToHashSet();
        if (Performance.History.Any(entry => !visited.Contains(entry.NodeId)))
        {
            throw new ArgumentException("Saved performance refers to an unvisited map.", nameof(saved));
        }

        _tunedDepths.UnionWith(saved.TunedDepths ?? []);
        CurrentNodeId = saved.CurrentNodeId;
        EnemyLevel = saved.EnemyLevel;
        _visited.Clear();
        _visited.AddRange(saved.Visited);
        foreach (var pair in saved.VisitedLevels)
        {
            _visitedLevels.Add(pair.Key, pair.Value);
        }

        if (saved.Offered)
        {
            OfferChoices();
        }
    }

    internal RunJourney(Random random = null)
    {
        random ??= new Random(0);
        _routeSeed = random.Next();
        var nodes = new List<RunGraphNode> { new(0, 1, 0, Rules.Maps[0] with { LevelOffset = 0 }) };
        for (var depth = 2; depth <= Rules.WaveMaps; depth++)
        {
            var first = random.Next(Rules.Maps.Length);
            var second = (first + 1 + random.Next(Rules.Maps.Length - 1)) % Rules.Maps.Length;
            nodes.Add(new(nodes.Count, depth, 0, Rules.Maps[first]));
            nodes.Add(new(nodes.Count, depth, 1, Rules.Maps[second]));
        }

        nodes.Add(new(nodes.Count, Rules.WaveMaps + 1, 0,
            new RunMap { Name = Rules.Boss.Name, Theme = "boss", EnemiesPerWave = 1, LevelOffset = 1 }));
        _nodes = nodes;
        Nodes = _nodes.AsReadOnly();
        Adaptive = true;
        Performance = new();
        EnemyLevel = Rules.StartingEnemyLevel;
        _visitedLevels[0] = EnemyLevel;
    }

    internal JourneySave CaptureSave() => new(Rules, Nodes.ToArray(), CurrentNodeId, EnemyLevel,
        _visited.ToArray(), _visitedLevels.ToArray(), Choices.Length > 0, Adaptive, Performance.Capture(), _tunedDepths.ToArray(), _routeSeed);

    internal bool IsMapRevealed(int nodeId) => _visited.Contains(nodeId)
        || Choices.Length > 0 && Nodes[nodeId].Depth == Depth + 1;

    internal void OfferChoices()
    {
        if (IsBoss && !Nodes.Any(node => node.Depth == Depth + 1))
        {
            AppendCycle();
            Adaptive = true;
        }

        if (Adaptive && _tunedDepths.Add(Depth + 1))
        {
            var previous = Map;
            if (IsBoss)
            {
                var normal = _visited
                    .Select(id => Nodes[id])
                    .Last(node => node.Map.Theme != "boss");
                var normalLevel = RunEncounterValues.ScalingLevel(_visitedLevels[normal.Id]);
                var level = RunEncounterValues.ScalingLevel(EnemyLevel);
                var reward = (1 + (normalLevel - 1) * Rules.RewardPerLevel) / (1 + (level - 1) * Rules.RewardPerLevel);
                previous = normal.Map with
                {
                    Health = normal.Map.Health / (decimal)Math.Pow(1 + Rules.HealthPerLevel, level - normalLevel),
                    Damage = normal.Map.Damage / (decimal)Math.Pow(1 + Rules.DamagePerLevel, level - normalLevel),
                    Gold = normal.Map.Gold * reward,
                    Experience = normal.Map.Experience * reward,
                    Loot = normal.Map.Loot * reward,
                    Difficulty = Map.Difficulty
                };
            }

            var targets = Nodes
                .Where(node => node.Depth == Depth + 1)
                .ToArray();
            foreach (var node in targets)
            {
                var tuned = AdaptiveMapDifficulty.Tune(Rules, previous, node.Map,
                    EnemyLevel, Performance.Latest, node.Lane);
                if (node.Map.Theme == "boss")
                {
                    tuned = TuneBoss(node.Map, tuned);
                }

                _nodes[node.Id] = node with { Map = tuned };
            }
        }

        Choices = Nodes
            .Where(node => node.Depth == Depth + 1)
            .Select(node => node.Map)
            .ToArray();
    }

    private void AppendCycle()
    {
        var random = new Random(unchecked(_routeSeed * 397 ^ (Depth + 1) * 7919));
        for (var depth = Depth + 1; depth <= Depth + Rules.WaveMaps; depth++)
        {
            var first = random.Next(Rules.Maps.Length);
            var second = (first + 1 + random.Next(Rules.Maps.Length - 1)) % Rules.Maps.Length;
            _nodes.Add(new(_nodes.Count, depth, 0, Rules.Maps[first]));
            _nodes.Add(new(_nodes.Count, depth, 1, Rules.Maps[second]));
        }

        _nodes.Add(new(_nodes.Count, Depth + Rules.WaveMaps + 1, 0,
            new RunMap { Name = Rules.Boss.Name, Theme = "boss", EnemiesPerWave = 1, LevelOffset = 1 }));
    }

    private RunMap TuneBoss(RunMap template, RunMap tuned)
    {
        var previous = _visited
            .Select(id => Nodes[id])
            .LastOrDefault(node => node.Map.Theme == "boss");
        var ratio = previous is null ? 1 : tuned.Difficulty / previous.Map.Difficulty;
        var levelGrowth = previous is null ? 1m : (decimal)Math.Pow(1 + Rules.DamagePerLevel,
            RunEncounterValues.ScalingLevel(EnemyLevel + 1) - RunEncounterValues.ScalingLevel(_visitedLevels[previous.Id]));
        var rewardGrowth = previous is null ? 1m
            : (1 + (RunEncounterValues.ScalingLevel(_visitedLevels[previous.Id]) - 1) * Rules.RewardPerLevel)
                / (1 + (RunEncounterValues.ScalingLevel(EnemyLevel + 1) - 1) * Rules.RewardPerLevel);
        var reward = (decimal)Math.Sqrt((double)ratio) * rewardGrowth;
        return template with
        {
            Health = Math.Min(1_000_000_000_000m, (previous?.Map.Health ?? 1) * (decimal)Math.Pow((double)ratio, 0.6)),
            Damage = Math.Min(1_000_000_000_000m, (previous?.Map.Damage ?? 1) * (decimal)Math.Pow((double)ratio, 0.4) / levelGrowth),
            Gold = Math.Min(1_000_000_000m, (previous?.Map.Gold ?? 1) * reward),
            Experience = Math.Min(1_000_000_000m, (previous?.Map.Experience ?? 1) * reward),
            Loot = Math.Min(1_000_000_000m, (previous?.Map.Loot ?? 1) * reward),
            Difficulty = tuned.Difficulty,
            DifficultyIncrease = tuned.DifficultyIncrease
        };
    }

    internal void Choose(int index)
    {
        if (index < 0 || index >= Choices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var next = Nodes
            .Where(node => node.Depth == Depth + 1)
            .ElementAt(index);
        EnemyLevel = Math.Max(1, checked(EnemyLevel + next.Map.LevelOffset));
        CurrentNodeId = next.Id;
        _visited.Add(next.Id);
        _visitedLevels[next.Id] = EnemyLevel;
        Choices = [];
        Performance.BeginMap();
    }

    internal (int Minimum, int Maximum) PreviewLevels(int nodeId)
    {
        if (_visitedLevels.TryGetValue(nodeId, out var visitedLevel))
        {
            return (visitedLevel, visitedLevel);
        }

        var target = Nodes[nodeId];
        var bounds = new Dictionary<int, (int Minimum, int Maximum)>();
        var start = target.Depth > Depth ? Nodes[CurrentNodeId] : Nodes[0];
        var initial = target.Depth > Depth ? EnemyLevel : Rules.StartingEnemyLevel;
        bounds[start.Id] = (initial, initial);
        for (var depth = start.Depth + 1; depth <= target.Depth; depth++)
        {
            var parents = Nodes
                .Where(node => node.Depth == depth - 1 && bounds.ContainsKey(node.Id))
                .Select(node => bounds[node.Id])
                .ToArray();
            foreach (var node in Nodes.Where(node => node.Depth == depth))
            {
                bounds[node.Id] = (Math.Max(1, checked(parents.Min(parent => parent.Minimum) + node.Map.LevelOffset)),
                    Math.Max(1, checked(parents.Max(parent => parent.Maximum) + node.Map.LevelOffset)));
            }
        }

        return bounds[target.Id];
    }
}

internal sealed record JourneySave(RunRules Rules, RunGraphNode[] Nodes, int CurrentNodeId, int EnemyLevel,
    int[] Visited, KeyValuePair<int, int>[] VisitedLevels, bool Offered, bool Adaptive = false,
    RunPerformanceSave Performance = null, int[] TunedDepths = null, int RouteSeed = 0);
