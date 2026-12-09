using System;
using System.Linq;
using Godot;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Movement;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.Gameplay.Stats;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Infrastructure.Dice;

namespace RollForHonor.Godot.Arena;

public partial class GreyboxArena
{
    /// <summary>Gets or sets whether this scene hosts a five-map run and final boss instead of legacy paired rounds.</summary>
    [Export]
    public bool RunEnabled { get; set; }

    /// <summary>Gets the one-based wave number on the current map, or zero before its first spawn.</summary>
    public int WaveNumber { get; private set; }

    /// <summary>Gets the current route depth: one through five for waves, six for the final boss.</summary>
    public int MapDepth => _run?.Depth ?? 0;

    /// <summary>Gets the current enemy level, independent of the player's character-level cap.</summary>
    public int EnemyLevel => _run?.EnemyLevel ?? 1;

    /// <summary>Gets whether the living player finished the boss map by defeating it or explicitly skipping it through admin tools.</summary>
    public bool RunComplete { get; private set; }

    /// <summary>Gets the number of currently offered next destinations.</summary>
    public int MapChoiceCount => RoundComplete ? _run?.Choices.Length ?? 0 : 0;

    /// <summary>Gets the localized name of the active run location.</summary>
    public string CurrentMapName => _run is null ? "" : L.Text(_run.Map.Name);

    /// <summary>Gets the remaining game-time wait for an admitted pending wave, or zero when none is pending.</summary>
    public TimeSpan NextWaveDelay => RunEnabled && _pendingRound && _runtime is not null
        ? TimeSpan.FromSeconds(Math.Max(0, (_runSpawnAt - _runtime.GameTime).TotalSeconds)) : TimeSpan.Zero;

    /// <summary>Gets the localized map name and wave progress used by the run HUD.</summary>
    public string RunObjective => _run is null ? "" : RunComplete ? L.Text("Run complete")
        : L.Format($"Map {MapDepth}/6 · Enemy level {EnemyLevel}\nWave {WaveNumber}/{(_run.IsBoss ? 1 : _run.Rules.WavesPerMap)} · Defeated {DefeatedCount}/{_enemies.Count}");

    internal RunJourney Journey => _run;
    internal bool CanFinishMap => RunEnabled && RoundComplete && _pendingMapChoice < 0 && PlayerIsAlive();

    private RunJourney _run;
    private ObstaclePathfinder _paths;
    private Enemy _retiredOpponent;
    private Node3D _runLootCache;
    private TimeSpan _runSpawnAt;
    private int _pendingMapChoice = -1;

    /// <summary>Describes a captured next destination, including enemy count, level, effects and actual reward multipliers.</summary>
    /// <param name="index">The zero-based offered choice.</param>
    /// <returns>Localized preview text, or an empty string for an unavailable choice.</returns>
    public string DescribeMapChoice(int index)
    {
        if (index < 0 || index >= MapChoiceCount)
        {
            return "";
        }

        var map = _run.Choices[index];
        var level = Math.Max(1, EnemyLevel + map.LevelOffset);
        if (map.Theme == "boss")
        {
            return L.Format($"{L.Text(map.Name)}\nFinal boss · Enemy level {level}");
        }

        var factor = 1 + (level - 1) * _run.Rules.RewardPerLevel;
        var rarityBonus = map.EquipmentRarity is "Epic" or "Legendary" ? _run.Rules.EquipmentRarityBonus : 0;
        return L.Format($"{L.Text(map.Name)}\n10 waves · {map.EnemiesPerWave} enemies per wave\nEnemy level {level} ({map.LevelOffset:+#;-#;0}) · {map.EquipmentRarity} equipment\n{L.Text(map.Effect)}{(map.Darkness ? "\n" + L.Text("Darkness: visibility around you and luminous attacks") : "")}\nGold ×{map.Gold * factor:0.##} · XP ×{map.Experience * factor:0.##} · Loot ×{map.Loot * factor:0.##}\nMatching rarity chance +{rarityBonus:0%}");
    }

    /// <summary>Queues one offered destination for the next physics-safe map transition; player state is retained.</summary>
    /// <param name="index">The zero-based offered destination.</param>
    /// <returns>True when the living player accepted a current choice; false for stale or duplicate requests.</returns>
    public bool ChooseNextMap(int index)
    {
        if (!RunEnabled || !RoundComplete || RunComplete || !PlayerIsAlive() || _pendingMapChoice >= 0
            || index < 0 || index >= MapChoiceCount)
        {
            return false;
        }

        _pendingMapChoice = index;
        return true;
    }

    private void InitializeRun()
    {
        _run = new RunJourney(new Random(_roundRandom.Next()));
        Opponent.CollisionLayer = Opponent.CollisionMask = 0;
        Opponent.SetPhysicsProcess(false);
        Opponent.Hide();
        _enemies.Clear();
        _retiredOpponent = Opponent;
        foreach (var target in GetTargets())
        {
            target.CollisionLayer = target.CollisionMask = 0;
            target.Hide();
        }

        ReplaceRunMap();
        Player.Position = new(-15, 0.05f, 37);
        RestoreMapEntryResources();
        _runSpawnAt = _runtime.GameTime + TimeSpan.FromSeconds(_run.Rules.MapStartDelaySeconds);
        GetNode<ArenaHud>("Presentation").RefreshParticipants();
    }

    private void StepRunTransition()
    {
        if (_pendingMapChoice < 0 || !PlayerIsAlive())
        {
            return;
        }

        _run.Choose(_pendingMapChoice);
        _pendingMapChoice = -1;
        RoundComplete = false;
        WaveNumber = 0;
        ClearRunEnemies();
        ClearAdminEnemies();
        ReplaceRunMap();
        foreach (var drop in Drops)
        {
            drop.Position = RunMapBuilder.LootCachePosition;
            drop.Hide();
        }

        foreach (var gold in GoldDrops)
        {
            gold.Position = RunMapBuilder.LootCachePosition;
            gold.Hide();
        }

        Player.GetRequiredComponent<MovementMotor>().StopHorizontalMotion();
        Player.Position = new(-15, 0.05f, 37);
        RestoreMapEntryResources();
        _pendingRound = true;
        _runSpawnAt = _runtime.GameTime + TimeSpan.FromSeconds(_run.Rules.MapStartDelaySeconds);
        GetNode<ArenaHud>("Presentation").RefreshParticipants();
        SaveRun(automatic: true);
    }

    private void RestoreMapEntryResources()
    {
        var owner = Player.CombatantId;
        var state = _runtime.CombatState;
        state.RestoreHealth(owner, state.Read(owner, owner).Source.MaxHealth);
        state.RestoreMana(owner, state.GetStats(owner).Get(new(StatType.MaxMana)));
    }

    private void ReplaceRunMap()
    {
        var container = GetNode<Node3D>("Map");
        foreach (var child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }

        GetNodeOrNull<RollForHonor.Godot.Gameplay.Presentation.WorldPresentation>("WorldPresentation")?.SetDarkness(_run.Map.Darkness);
        var map = RunMapBuilder.Build(_run.Map.Theme);
        container.AddChild(map);
        GetNode<RollForHonor.Godot.Gameplay.Presentation.AtmosphereRig>("Atmosphere").SetGround(map.GetNode<MeshInstance3D>("Base/Mesh"), paved: true);
        _runLootCache = RunMapBuilder.BuildLootCache();
        container.AddChild(_runLootCache);
        _paths?.Dispose();
        _paths = new ObstaclePathfinder(GetWorld3D(), RunMapBuilder.NavigationRegion);
    }

    private void ClearRunEnemies()
    {
        StopProjectiles();
        Player.GetRequiredComponent<RollForHonor.Godot.Gameplay.Targeting.CombatAwareness>().Selection.Reset();
        foreach (var enemy in _enemies)
        {
            enemy.CollisionLayer = enemy.CollisionMask = 0;
            enemy.SetPhysicsProcess(false);
            if (enemy == Opponent)
            {
                _retiredOpponent = enemy;
                enemy.Hide();
            }
            else
            {
                enemy.QueueFree();
            }
        }

        _enemies.Clear();
        _defeated.Clear();
    }

    private void SpawnRunWave()
    {
        _pendingRound = false;
        ClearRunEnemies();
        WaveNumber++;
        RoundNumber++;
        var count = _run.IsBoss ? 1 : _run.Map.EnemiesPerWave;
        var positions = PlanSpawns(count);
        if (positions.Count < count)
        {
            _pendingRound = true;
            WaveNumber--;
            RoundNumber--;
            _runSpawnAt = _runtime.GameTime + TimeSpan.FromSeconds(0.5);
            return;
        }

        for (var index = 0; index < count; index++)
        {
            var enemy = GD.Load<PackedScene>("res://Arena/Enemy.tscn").Instantiate<Enemy>();
            enemy.Name = $"Run{MapDepth}Wave{WaveNumber}Enemy{index + 1}";
            enemy.Position = positions[index];
            PrepareRunEnemy(enemy, index);
            AddChild(enemy);
            ConfigureOpponent(enemy);
            enemy.Controls.ConfigureNavigation(_paths.NextPoint);
            _enemies.Add(enemy);
        }

        Opponent = _enemies[0];
        _run.Performance.StartWave(_runtime.GameTime, PlayerHealthRatio());
        if (GodotObject.IsInstanceValid(_retiredOpponent))
        {
            _retiredOpponent.QueueFree();
            _retiredOpponent = null;
        }

        GetNode<ArenaHud>("Presentation").RefreshParticipants();
    }

    private void PrepareRunEnemy(Enemy enemy, int index)
    {
        var branch = new[] { "sword", "bow", "wand" }[(index + WaveNumber - 1) % 3];
        PrepareEncounterEnemy(enemy, branch, _run.IsBoss, EnemyLevel, _run.Map, _run.Rules);
    }

    private void PrepareEncounterEnemy(Enemy enemy, string branch, bool boss, int level, RunMap map, RunRules rules)
    {
        enemy.IsRunEnemy = true;
        enemy.IsBoss = boss;
        enemy.EncounterLevel = level;
        enemy.MonsterName = boss ? rules.Boss.Name : branch switch
        {
            "sword" => "Raider",
            "wand" => "Invoker",
            _ => "Sentinel"
        };
        enemy.GetNode<EnemyController>("Input").WeaponBranch = branch;
        enemy.GetNode<EnemyController>("Input").UseSecondarySkills = !enemy.IsBoss;
        enemy.GetNode<EnemyController>("Input").TacticalEnabled = true;
        enemy.GetNode<EnemyController>("Input").SecondaryStartDelaySeconds = rules.EnemySecondaryStartDelaySeconds;
        enemy.GetNode<EnemyController>("Input").SecondaryWindupSeconds = branch == "wand" ? rules.CasterSecondaryWindupSeconds : 0;
        enemy.GetNode<WeaponSkills>("WeaponSkills").SecondaryDamageMultiplier = branch == "wand" ? rules.CasterSecondaryDamageMultiplier : 1;
        enemy.GetNode<EnemyController>("Input").ThinkingEnabled = !enemy.IsBoss;
        enemy.GetNode<EnemyController>("Input").DetectionRange = 55;
        enemy.GetNode<EnemyController>("Input").PursuitMemorySeconds = rules.PursuitMemorySeconds;
        enemy.GetNode<EnemyController>("Input").AttackRange = branch == "sword" ? 3 : 9;
        var values = RunEncounterValues.Create(rules, map, level);
        enemy.GetNode<ActorStats>("Stats").Definition = new ActorStatDefinition
        {
            CharacterLevel = Math.Clamp(level, 1, 10),
            Strength = branch == "sword" ? Math.Clamp((level - 1) / 2, 0, 4) * 3 : 0,
            Dexterity = branch == "bow" ? Math.Clamp((level - 1) / 2, 0, 4) * 3 : 0,
            Intelligence = branch == "wand" ? Math.Clamp((level - 1) / 2, 0, 4) * 3 : 0,
            MaxHealth = values.Health,
            MaxMana = 500,
            Armor = enemy.IsBoss ? 40 : 0,
            Evasion = enemy.IsBoss ? 50 : 30,
            MovementSpeed = enemy.IsBoss ? 3 : branch == "sword" ? 3.5f : 3,
            Modifiers =
            [
                new StatModifierDefinition { Type = StatType.DamageMultiplier, Operation = StatOperation.More, Amount = (float)(values.Damage - 1), Source = "map-level" },
                new StatModifierDefinition { Type = StatType.AttackSpeed, Operation = StatOperation.More, Amount = -0.8f, Source = "enemy-cadence" }
            ]
        };
        enemy.GoldFactor = values.Gold;
        enemy.ExperienceFactor = values.Experience;
        enemy.LootFactor = values.Loot;
        enemy.EquipmentRarity = values.Rarity;
        enemy.RarityChanceMultiplier = values.RarityMultiplier;
        var tint = enemy.IsBoss ? new Color("9b527d") : branch == "sword" ? new Color("b77f44")
            : branch == "wand" ? new Color("657fc3") : new Color("6d9b69");
        enemy.GetNode<MeshInstance3D>("Visual/Body").MaterialOverride = new StandardMaterial3D { AlbedoColor = tint };
        enemy.GetNode<Label3D>("Status").Text = L.Format($"{L.Text(enemy.MonsterName)} · Level {level}");
        if (enemy.IsBoss)
        {
            enemy.AddChild(new BossController { Name = "BossAI" });
            enemy.GetNode<Node3D>("Visual").Scale = Vector3.One * 1.7f;
        }
    }

    private void EquipRunEnemy(Enemy enemy)
    {
        var state = _runtime.CombatState;
        var equipment = new EquipmentService(state);
        var items = Content.Items.EnemyEquipmentCatalog.Create(enemy.Controls.WeaponBranch, enemy.EncounterLevel,
            enemy.CombatantId, enemy.EquipmentRarity.Value, new RandomDiceRoller(_roundRandom), enemy.WeaponBaseId, enemy.HelmetBaseId);
        foreach (var (slot, item) in items)
        {
            state.RegisterOwnedItem(enemy.CombatantId, item);
            if (equipment.EquipItem(enemy.CombatantId, item.Id, slot) != RollForHonor.Application.Equipment.Models.EquipmentChangeStatus.Applied)
            {
                throw new InvalidOperationException("Run equipment must satisfy the enemy's actual slot and attribute requirements.");
            }
        }

        var actor = state.Read(enemy.CombatantId, enemy.CombatantId).Source;
        state.UpdateCombatant(new(actor.Id, actor.MaxHealth, actor.MaxHealth, actor.Armor, actor.Evasion,
            actor.Resistances, actor.Effects, actor.Offense, actor.EvasionRating));
        state.RestoreMana(enemy.CombatantId, state.GetStats(enemy.CombatantId).Get(new(StatType.MaxMana)));

    }

    private void StepRunWaves()
    {
        _runLootCache.Visible = Drops.Any(drop => !drop.Visible) || GoldDrops.Any(drop => !drop.Visible);
        if (RoundComplete || _pendingRound || _enemies.Count == 0 || _defeated.Count != _enemies.Count || !PlayerIsAlive())
        {
            return;
        }

        StopProjectiles();
        _run.Performance.CompleteWave();
        if (_run.IsBoss || WaveNumber == _run.Rules.WavesPerMap)
        {
            _run.Performance.CompleteMap(_run.CurrentNodeId);
            RoundComplete = true;
            RunComplete = _run.IsBoss;
            if (!RunComplete)
            {
                _run.OfferChoices();
            }

            return;
        }

        _pendingRound = true;
        _runSpawnAt = _runtime.GameTime + TimeSpan.FromSeconds(_run.Rules.WaveDelaySeconds);
    }

    private double PlayerHealthRatio()
    {
        var player = _runtime.CombatState.Read(Player.CombatantId, Player.CombatantId).Source;
        return (double)player.Health / player.MaxHealth;
    }
}
