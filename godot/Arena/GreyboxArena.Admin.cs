using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.Gameplay.Targeting;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Arena;

public partial class GreyboxArena
{
    /// <summary>Gets sandbox enemies, excluded from the ten-enemy round counter.</summary>
    public IReadOnlyList<Enemy> AdminEnemies => _adminEnemies.AsReadOnly();

    private readonly List<Enemy> _adminEnemies = [];
    private readonly HashSet<RollForHonor.Domain.Combat.State.Models.CombatantId> _adminDefeated = [];
    private readonly Queue<(string Archetype, int Level, ItemRarity Rarity, string Weapon, string Helmet)> _pendingAdminEnemies = new();
    private bool _pendingAdminMapSkip;

    /// <summary>Queues an administrative map completion without awarding defeat experience or loot.</summary>
    /// <returns>True when a living unfinished run accepted the request; false for stale, duplicate or completed-map requests.</returns>
    public bool QueueAdminMapSkip()
    {
        if (!RunEnabled || RoundComplete || RunComplete || _pendingAdminMapSkip || !PlayerIsAlive())
        {
            return false;
        }

        _pendingAdminMapSkip = true;
        return true;
    }

    /// <summary>Queues a configured enemy for physics-safe sandbox spawning, outside wave completion counters.</summary>
    /// <param name="archetype">sword, bow, wand or boss.</param>
    /// <param name="level">Enemy scaling level from one through fifty.</param>
    /// <param name="rarity">Generated worn-item rarity, ignored by the unequipped boss.</param>
    /// <param name="weaponId">Optional released weapon base; null uses the role's default.</param>
    /// <param name="helmetId">Optional released helmet base; none removes the helmet, null uses the default.</param>
    /// <returns>True when a living session accepts valid settings; false without queuing for invalid settings or defeat.</returns>
    public bool QueueAdminEnemy(string archetype = "bow", int level = 1, ItemRarity rarity = ItemRarity.Common,
        string weaponId = null, string helmetId = null)
    {
        if (!RoundsEnabled || !PlayerIsAlive() || archetype is not ("sword" or "bow" or "wand" or "boss")
            || level is < 1 or > 50 || !Enum.IsDefined(rarity))
        {
            return false;
        }

        if (archetype != "boss" && (weaponId is not null && !ValidAdminBase(weaponId, "weapon", archetype, level)
            || helmetId is not null && helmetId != "none" && !ValidAdminBase(helmetId, "helmet", archetype, level)))
        {
            return false;
        }

        _pendingAdminEnemies.Enqueue((archetype, level, rarity, weaponId, helmetId));
        _run?.Performance.MarkAssisted();
        return true;
    }

    /// <summary>Places or queues a captured admin-created item on free ground near the player.</summary>
    /// <param name="item">The generated immutable instance.</param>
    /// <returns>True when placed; false when retained in the pending placement queue.</returns>
    public bool PlaceAdminItem(ItemInstance item) => CreateDrop(item, Player.Position);

    private void StepAdminMapSkip()
    {
        if (!_pendingAdminMapSkip || !PlayerIsAlive())
        {
            return;
        }

        _pendingAdminMapSkip = false;
        _run.Performance.MarkAssisted();
        _run.Performance.CompleteMap(_run.CurrentNodeId);
        _pendingRound = false;
        ClearRunEnemies();
        ClearAdminEnemies();
        RoundComplete = true;
        RunComplete = _run.IsBoss;
        if (!RunComplete)
        {
            _run.OfferChoices();
        }

        GetNode<ArenaHud>("Presentation").RefreshParticipants();
        GetNode<ArenaHud>("Presentation").RecordAction(L.Text("Admin: skipped current map without rewards."));
    }

    private void StepAdminEnemies()
    {
        if (_pendingAdminEnemies.Count > 0 && PlayerIsAlive())
        {
            var positions = PlanSpawns();

            if (positions.Count > 0)
            {
                var request = _pendingAdminEnemies.Dequeue();
                var enemy = GD.Load<PackedScene>("res://Arena/Enemy.tscn").Instantiate<Enemy>();
                enemy.Name = $"AdminEnemy{_adminEnemies.Count + 1}";
                enemy.WeaponBaseId = request.Weapon;
                enemy.HelmetBaseId = request.Helmet;
                var rules = _run?.Rules ?? RunRules.Load();
                var map = rules.Maps[0] with { Health = 1, Damage = 1, Gold = 1, Experience = 1, Loot = 1, EquipmentRarity = request.Rarity.ToString() };
                if (request.Archetype == "boss")
                {
                    map = map with { Theme = "boss" };
                }

                PrepareEncounterEnemy(enemy, request.Archetype == "boss" ? "sword" : request.Archetype,
                    request.Archetype == "boss", request.Level, map, rules);
                enemy.Position = positions[0];
                AddChild(enemy);
                ConfigureOpponent(enemy);
                _adminEnemies.Add(enemy);
                var hud = GetNode<ArenaHud>("Presentation");
                hud.RefreshParticipants();
                if (_paths is not null)
                {
                    enemy.Controls.ConfigureNavigation(_paths.NextPoint);
                }

                hud.RecordAction(L.Format($"Admin: spawned {L.Text(enemy.MonsterName)} at level {enemy.EncounterLevel}."));
            }
        }

        foreach (var enemy in _adminEnemies)
        {
            if (_runtime.CombatState.Read(enemy.CombatantId, enemy.CombatantId).Source.IsDefeated && _adminDefeated.Add(enemy.CombatantId))
            {
                CreateMonsterLoot(enemy);
                enemy.GetRequiredComponent<ActorState>().PhysicsStep(0);
                enemy.SetPhysicsProcess(false);
                enemy.CollisionLayer = enemy.CollisionMask = 0;
                enemy.Hide();
                GetNode<ArenaHud>("Presentation").RecordAction(L.Format($"Defeated: {L.Text(enemy.MonsterName)} (sandbox)"));
            }
        }
    }
    private void ClearAdminEnemies()
    {
        foreach (var enemy in _adminEnemies)
        {
            enemy.SetPhysicsProcess(false);
            enemy.CollisionLayer = enemy.CollisionMask = 0;
            enemy.Hide();
            enemy.QueueFree();
        }

        _adminEnemies.Clear();
        _adminDefeated.Clear();
        _pendingAdminEnemies.Clear();
    }

    private static bool ValidAdminBase(string id, string slot, string branch, int level) => GameLootCatalog.Bases.Any(entry =>
        entry.GetProperty("id").GetString() == id && entry.GetProperty("slot").GetString() == slot
        && entry.GetProperty("item_level").GetInt32() <= level
        && entry.GetProperty("loot_enabled").GetBoolean()
        && (slot != "weapon" || entry.GetProperty("tags").EnumerateArray().Any(tag => tag.GetString() == branch))
        && (entry.GetProperty("required_attribute_value").GetInt32() == 0
            || entry.GetProperty("branch").GetString() == (branch == "sword" ? "Strength" : branch == "wand" ? "Intelligence" : "Dexterity")));

}
