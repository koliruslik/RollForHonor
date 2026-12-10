#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Commands;
using RollForHonor.Godot.Gameplay.Items;
using RollForHonor.Godot.Gameplay.Movement;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;
using RollForHonor.Godot.Gameplay.Projectiles;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.Gameplay.Targeting;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Infrastructure.Persistence;

namespace RollForHonor.Godot.Arena;

public partial class GreyboxArena
{
    internal bool SavingEnabled { get; set; }
    internal string SaveDirectory { get; set; } = "";
    internal RunSave? PendingRestore { get; set; }
    internal bool PlayerIsAliveForSave => PlayerIsAlive();
    internal Task PendingSavePreview { get; private set; } = Task.CompletedTask;
    private bool _restoringActors;

    /// <inheritdoc />
    public override void _EnterTree()
    {
        if (PendingRestore is not { } saved)
        {
            return;
        }

        GetNode<Player>("Player").RestoreIdentity(saved.Player.Id);
        foreach (var entry in saved.TargetIds)
        {
            GetNode<RollForHonor.Godot.CombatDemo.DemoCombatant>("Targets/" + entry.Key).RestoreIdentity(entry.Value);
        }
    }

    internal bool SaveRun(bool automatic) => SaveRun(automatic ? RunSaveSlot.Auto : RunSaveSlot.Manual);

    internal bool SaveRun(RunSaveSlot slot)
    {
        if (!SavingEnabled || !RunEnabled || NeedsStarterWeapon || !PlayerIsAlive())
        {
            return false;
        }

        try
        {
            var saved = CaptureRun();
            RunSaveFiles.Write(slot, saved, SaveDirectory);
            PendingSavePreview = SavePreviewCapture.Attach(this, CameraRig.Camera, slot, saved, SaveDirectory);
            GetNode<ArenaHud>("Presentation").RecordAction(L.Text(slot switch
            {
                RunSaveSlot.Auto => "Game autosaved.",
                RunSaveSlot.Quick => "Quick save created.",
                _ => "Game saved."
            }));
            return true;
        }
        catch (Exception error) when (RunSaveFiles.IsSaveError(error))
        {
            GD.PushWarning("Game save failed: " + error.Message);
            GetNode<ArenaHud>("Presentation").RecordAction(L.Text("Could not save the game."));
            return false;
        }
    }

    internal RunSave CaptureRun()
    {
        var enemies = GetChildren().OfType<Enemy>().Where(enemy => !enemy.IsQueuedForDeletion()).ToArray();
        var hud = GetNode<ArenaHud>("Presentation");
        var bag = hud.ReadBagLayout();
        var waves = _waves.Capture();
        var deliveries = GetChildren().Where(node => !node.IsQueuedForDeletion()).Select(node => node switch
        {
            AirborneProjectile projectile => projectile.CaptureDelivery(),
            WeaponSkillDelivery weapon => weapon.CaptureDelivery(),
            BossAreaDelivery boss => boss.CaptureDelivery(),
            _ => null
        }).Where(saved => saved is not null).Cast<SavedDelivery>().ToArray();
        return new(DateTimeOffset.UtcNow, _runtime.GameTime, _runtime.CombatState.CaptureSnapshot(),
            _runtime.PeriodicEffects.CaptureSnapshot(), _run.CaptureSave(), CaptureActor(Player), enemies.Select(enemy => new SavedEnemy(
                CaptureActor(enemy), enemy.Name, enemy.MonsterName, enemy.EncounterLevel, enemy.Controls.WeaponBranch,
                enemy.IsBoss, enemy.IsRunEnemy, _enemies.Contains(enemy), _adminEnemies.Contains(enemy), enemy.GoldFactor,
                enemy.ExperienceFactor, enemy.LootFactor, enemy.RarityChanceMultiplier, enemy.EquipmentRarity,
                enemy.GetRequiredComponent<WeaponSkills>().SecondaryDamageMultiplier, enemy.Controls.CaptureState(),
                enemy.IsBoss ? enemy.GetRequiredComponent<BossController>().CaptureState() : null)).ToArray(),
            GetTargets().Select(target => KeyValuePair.Create(target.Name.ToString(), target.CombatantId)).ToArray(),
            Opponent.CombatantId, IsInstanceValid(_retiredOpponent) && !_retiredOpponent.IsQueuedForDeletion() ? _retiredOpponent.CombatantId : null,
            waves.WaveNumber, waves.RoundNumber, waves.MapComplete, waves.BossComplete, waves.PendingWave, waves.PendingMapChoice, waves.SpawnAt, _defeated.ToArray(), _adminDefeated.ToArray(),
            Drops.Select(drop => new SavedItemDrop(drop.Item, SavedVector.From(drop.Position), drop.Visible)).ToArray(),
            GoldDrops.Select(drop => new SavedGoldDrop(drop.Reward, SavedVector.From(drop.Position), drop.Visible)).ToArray(),
            _pendingDrops.Select(drop => new SavedPendingItem(drop.Item, SavedVector.From(drop.Origin))).ToArray(),
            _pendingGold.Select(drop => new SavedPendingGold(drop.Reward, SavedVector.From(drop.Origin))).ToArray(),
            _nextDropPlacement, _nextGoldPlacement, _lastManaRecovery, _healthRecoveryFraction,
            bag.Placements.Values.Select(entry => KeyValuePair.Create(entry.ItemId, entry.Position)).ToArray(), deliveries,
            _pendingAdminEnemies.Select(entry => new SavedAdminSpawn(entry.Archetype, entry.Level, entry.Rarity, entry.Weapon, entry.Helmet)).ToArray(),
            _pendingAdminMapSkip, AutoGoldPickupEnabled, SavedVector.From(CameraRig.Position), CameraRig.Camera.Size, _nextAutoPickup,
            new((int)_runtime.CombatState.GetStats(Player.CombatantId).Get(new(RollForHonor.Domain.Stats.StatType.CharacterLevel)), null));
    }

    private static SavedActor CaptureActor(DynamicEntity actor)
    {
        var selection = actor.GetRequiredComponent<CombatAwareness>().Selection;
        return new(actor.CombatantId, SavedVector.From(actor.Position), SavedVector.From(actor.Rotation), SavedVector.From(actor.Velocity),
            SavedVector.From(actor.GetNode<Node3D>("Visual").Rotation), actor.GetRequiredComponent<MovementMotor>().CaptureState(),
            selection.TargetId, selection.IsManual, selection.CombatUntil, actor.GetRequiredComponent<WeaponSkills>().CaptureCharge(),
            actor.Visible, actor.CollisionLayer, actor.CollisionMask, actor.IsPhysicsProcessing(),
            actor.GetRequiredComponent<CommandProcessor>().CaptureCommands(), actor.GetRequiredComponent<ProjectileAttack>().CaptureLatest(),
            actor.GetRequiredComponent<ProjectileAttack>().LastAttack?.Id);
    }

    private void RestoreRun(RunSave saved)
    {
        _runtime.RestoreTimeline(saved.GameTime);
        _runtime.CombatState.RestoreSnapshot(saved.Combat);
        _runtime.PeriodicEffects.RestoreSnapshot(saved.Scheduler);
        _run = new RunJourney(saved.Journey);
        foreach (var enemy in GetChildren().OfType<Enemy>().ToArray())
        {
            RemoveChild(enemy);
            enemy.QueueFree();
        }

        _enemies.Clear();
        _adminEnemies.Clear();
        ReplaceRunMap();
        var actors = new Dictionary<CombatantId, DynamicEntity> { [Player.CombatantId] = Player };
        var attacks = new Dictionary<Guid, AttackInstance>();
        AttackInstance RestoreAttack(AttackInstanceSnapshot snapshot)
        {
            if (!attacks.TryGetValue(snapshot.Id, out var attack))
            {
                attack = _runtime.Attacks.RestoreAttack(snapshot);
                attacks.Add(attack.Id, attack);
            }

            return attack;
        }
        _restoringActors = true;
        foreach (var entry in saved.Enemies)
        {
            var enemy = GD.Load<PackedScene>("res://Arena/Enemy.tscn").Instantiate<Enemy>();
            enemy.RestoreIdentity(entry.Actor.Id);
            enemy.Name = entry.Name;
            PrepareEncounterEnemy(enemy, entry.Branch, entry.Boss, entry.Level, _run.Map, _run.Rules);
            enemy.MonsterName = entry.Monster;
            enemy.IsRunEnemy = entry.RunEnemy;
            enemy.GoldFactor = entry.Gold;
            enemy.ExperienceFactor = entry.Experience;
            enemy.LootFactor = entry.Loot;
            enemy.RarityChanceMultiplier = entry.RarityMultiplier;
            enemy.EquipmentRarity = entry.Rarity;
            AddChild(enemy);
            ConfigureOpponent(enemy);
            enemy.Controls.ConfigureNavigation(_paths.NextPoint);
            enemy.Controls.RestoreState(entry.Ai);
            enemy.GetRequiredComponent<WeaponSkills>().SecondaryDamageMultiplier = entry.SecondaryDamage;
            if (entry.BossAi is { } boss)
            {
                enemy.GetRequiredComponent<BossController>().RestoreState(boss);
            }

            if (entry.WaveMember)
            {
                _enemies.Add(enemy);
            }

            if (entry.AdminMember)
            {
                _adminEnemies.Add(enemy);
            }

            actors.Add(enemy.CombatantId, enemy);
            RestoreActor(enemy, entry.Actor, RestoreAttack);
        }

        _restoringActors = false;
        Opponent = (Enemy)actors[saved.Opponent];
        _retiredOpponent = saved.RetiredOpponent is null ? null : (Enemy)actors[saved.RetiredOpponent];
        RestoreActor(Player, saved.Player, RestoreAttack);
        _waves = new RunWaveDirector(_run, new RunWaveSnapshot(
            WaveNumber: saved.Wave, RoundNumber: saved.Round, MapComplete: saved.RoundComplete,
            BossComplete: saved.RunComplete, PendingWave: saved.PendingRound,
            PendingMapChoice: saved.PendingMapChoice, SpawnAt: saved.SpawnAt));
        _defeated.UnionWith(saved.Defeated);
        _adminDefeated.UnionWith(saved.AdminDefeated);
        foreach (var drop in saved.Items)
        {
            AddDropAt(drop.Item, drop.Position.Value);
            _drops[^1].Visible = drop.Visible;
        }

        foreach (var entry in saved.Gold)
        {
            var drop = new WorldGoldDrop { Position = entry.Position.Value, Visible = entry.Visible };
            drop.Configure(entry.Reward);
            AddChild(drop);
            _goldDrops.Add(drop);
            _representedGold.Add(entry.Reward.SourceId);
        }

        foreach (var entry in saved.PendingItems)
        {
            _pendingDrops.Enqueue((entry.Item, entry.Origin.Value));
        }

        foreach (var entry in saved.PendingGold)
        {
            _pendingGold.Enqueue((entry.Reward, entry.Origin.Value));
            _representedGold.Add(entry.Reward.SourceId);
        }

        _nextDropPlacement = saved.NextItemPlacement;
        _nextGoldPlacement = saved.NextGoldPlacement;
        _lastManaRecovery = saved.LastRecovery;
        _healthRecoveryFraction = saved.HealthFraction;
        foreach (var entry in saved.AdminSpawns)
        {
            _pendingAdminEnemies.Enqueue((entry.Archetype, entry.Level, entry.Rarity, entry.Weapon, entry.Helmet));
        }

        _pendingAdminMapSkip = saved.PendingAdminMapSkip;
        AutoGoldPickupEnabled = saved.AutoGoldPickup;
        _nextAutoPickup = saved.NextAutoPickup;
        _starterSelected = true;
        _starterOverlay.Hide();
        GetTree().Paused = false;
        var hud = GetNode<ArenaHud>("Presentation");
        hud.RestoreBagPositions(saved.BagPositions.ToDictionary(entry => entry.Key, entry => entry.Value));
        foreach (var entry in saved.Deliveries)
        {
            var attack = RestoreAttack(entry.Attack);
            var source = actors[entry.Source];
            Node3D delivery = entry.Kind switch
            {
                "projectile" => AirborneProjectile.RestoreDelivery(entry, source, attack),
                "weapon" => WeaponSkillDelivery.RestoreDelivery(entry, source, attack, _runtime.CombatState),
                "boss" => BossAreaDelivery.RestoreDelivery(entry, source, actors[entry.Target!], attack, _runtime.CombatState),
                _ => throw new JsonException("Unknown saved delivery kind.")
            };
            AddChild(delivery);
        }

        foreach (var actor in saved.Enemies.Select(entry => entry.Actor).Append(saved.Player))
        {
            if (actor.Charge is { } charge)
            {
                actors[actor.Id].GetRequiredComponent<WeaponSkills>().BeginCapturedCharge(charge);
            }
        }

        CameraRig.Position = saved.CameraPosition.Value;
        CameraRig.Camera.Size = saved.CameraSize;
        hud.RefreshParticipants();
        CompactRetiredCombatants();
    }

    private static void RestoreActor(DynamicEntity actor, SavedActor saved, Func<AttackInstanceSnapshot, AttackInstance> restoreAttack)
    {
        actor.Position = saved.Position.Value;
        actor.Rotation = saved.Rotation.Value;
        actor.Velocity = saved.Velocity.Value;
        actor.GetNode<Node3D>("Visual").Rotation = saved.VisualRotation.Value;
        actor.GetRequiredComponent<MovementMotor>().RestoreState(saved.Motor);
        actor.GetRequiredComponent<CombatAwareness>().Selection.Restore(saved.Target, saved.ManualTarget, saved.CombatUntil);
        actor.GetRequiredComponent<ActorState>().PhysicsStep(0);
        actor.Visible = saved.Visible;
        actor.CollisionLayer = saved.Layer;
        actor.CollisionMask = saved.Mask;
        actor.SetPhysicsProcess(saved.Physics);
        actor.GetRequiredComponent<CommandProcessor>().RestoreCommands(saved.Commands);
        actor.GetRequiredComponent<ProjectileAttack>().RestoreLatest(saved.LatestAttacks, saved.LastAttack, restoreAttack);
    }
}
