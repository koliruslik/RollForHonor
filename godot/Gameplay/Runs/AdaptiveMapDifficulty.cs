using System;

namespace RollForHonor.Godot.Gameplay.Runs;

internal sealed record AdaptiveDifficultyRules
{
    public double MinimumIncrease { get; init; } = 0.06;
    public double MaximumIncrease { get; init; } = 0.20;
    public double DefaultIncrease { get; init; } = 0.10;
    public double HarderChoiceMultiplier { get; init; } = 1.5;
    public double TargetKillSeconds { get; init; } = 4;
    public double TargetWaveSecondsPerEnemy { get; init; } = 5;

    internal bool IsValid => double.IsFinite(MinimumIncrease + MaximumIncrease + DefaultIncrease
        + HarderChoiceMultiplier + TargetKillSeconds + TargetWaveSecondsPerEnemy)
        && MinimumIncrease > 0 && MaximumIncrease >= MinimumIncrease && MaximumIncrease <= 0.5
        && DefaultIncrease >= MinimumIncrease && DefaultIncrease <= MaximumIncrease
        && HarderChoiceMultiplier is >= 1 and <= 2 && TargetKillSeconds > 0 && TargetWaveSecondsPerEnemy > 0;
}

internal static class AdaptiveMapDifficulty
{
    internal static RunMap Tune(RunRules rules, RunMap previous, RunMap template, int level,
        MapPerformance performance, int lane)
    {
        var options = rules.Adaptive;
        var valid = performance is { Assisted: false, Waves: > 0, Kills: > 0, CombatSeconds: > 0 };
        var health = valid ? performance.AverageHealth : 0.5;
        var killSpeed = valid ? Math.Clamp(options.TargetKillSeconds / Math.Max(0.25, performance.AverageKillSeconds) / 2, 0, 1) : 0.5;
        var waveSpeed = valid ? Math.Clamp(previous.EnemiesPerWave * options.TargetWaveSecondsPerEnemy
            / Math.Max(0.25, performance.AverageWaveSeconds) / 2, 0, 1) : 0.5;
        var score = health * 0.5 + killSpeed * 0.25 + waveSpeed * 0.25;
        var increase = valid ? options.MinimumIncrease + (options.MaximumIncrease - options.MinimumIncrease) * score
            : options.DefaultIncrease;
        increase *= lane == 0 ? 1 : options.HarderChoiceMultiplier;
        var healthShare = Math.Clamp(0.75 - health * 0.4, 0.35, 0.7);
        var hpFactor = (decimal)Math.Pow(1 + increase, healthShare);
        var damageFactor = (decimal)Math.Pow(1 + increase, 1 - healthShare);
        var rewardFactor = (decimal)Math.Sqrt(1 + increase);
        return template with
        {
            LevelOffset = 1,
            EnemiesPerWave = previous.EnemiesPerWave,
            EquipmentRarity = previous.EquipmentRarity,
            Health = previous.Health * hpFactor / (decimal)(1 + rules.HealthPerLevel),
            Damage = previous.Damage * damageFactor / (decimal)(1 + rules.DamagePerLevel),
            Gold = previous.Gold * rewardFactor * (1 + (level - 1) * rules.RewardPerLevel) / (1 + level * rules.RewardPerLevel),
            Experience = previous.Experience * rewardFactor * (1 + (level - 1) * rules.RewardPerLevel) / (1 + level * rules.RewardPerLevel),
            Loot = previous.Loot * rewardFactor * (1 + (level - 1) * rules.RewardPerLevel) / (1 + level * rules.RewardPerLevel),
            Difficulty = previous.Difficulty * (decimal)(1 + increase),
            DifficultyIncrease = (decimal)increase,
            Effect = "Stronger foes"
        };
    }
}
