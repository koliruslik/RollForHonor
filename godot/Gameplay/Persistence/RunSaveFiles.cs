using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using RollForHonor.Domain.Items.Inventory.Models;
using RollForHonor.Domain.Items.Inventory.Services;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Persistence;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Godot.Gameplay.Persistence;

internal static class RunSaveFiles
{
    internal static string PathFor(bool automatic, string directory = "") => PathFor(automatic ? RunSaveSlot.Auto : RunSaveSlot.Manual, directory);

    internal static string PathFor(RunSaveSlot slot, string directory = "") => System.IO.Path.Combine(
        string.IsNullOrEmpty(directory) ? ProjectSettings.GlobalizePath("user://saves") : directory, slot switch
        {
            RunSaveSlot.Auto => "autosave.json",
            RunSaveSlot.Manual => "manual.json",
            RunSaveSlot.Quick => "quick.json",
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        });

    internal static bool Exists(bool automatic, string directory = "") => System.IO.File.Exists(PathFor(automatic, directory));

    internal static bool Exists(RunSaveSlot slot, string directory = "") => System.IO.File.Exists(PathFor(slot, directory));

    internal static void Write(bool automatic, RunSave save, string directory = "") =>
        Write(automatic ? RunSaveSlot.Auto : RunSaveSlot.Manual, save, directory);

    internal static void Write(RunSaveSlot slot, RunSave save, string directory = "") =>
        new JsonSaveStore(PathFor(slot, directory), 1).Write(SnapshotJson.Capture(save));

    internal static RunSave Read(bool automatic, string directory = "") => Read(automatic ? RunSaveSlot.Auto : RunSaveSlot.Manual, directory);

    internal static RunSave Read(RunSaveSlot slot, string directory = "")
    {
        try
        {
            var save = SnapshotJson.Restore<RunSave>(new JsonSaveStore(PathFor(slot, directory), 1).Read<JsonElement>());
            Validate(save);
            return save;
        }
        catch (Exception error) when (error is NullReferenceException or IndexOutOfRangeException)
        {
            throw new JsonException("The saved snapshot is incomplete or invalid.", error);
        }
    }

    internal static void Load(SceneTree tree, bool automatic, string directory = "") => Load(tree, automatic ? RunSaveSlot.Auto : RunSaveSlot.Manual, directory);

    internal static void Load(SceneTree tree, RunSaveSlot slot, string directory = "")
    {
        var save = Read(slot, directory);
        var bootstrap = GD.Load<PackedScene>("res://ArenaBootstrap.tscn").Instantiate<GameBootstrap>();
        bootstrap.PendingRunSave = save;
        bootstrap.SkipTestDiscovery = true;
        var previous = tree.CurrentScene;
        var previousPause = tree.Paused;
        try
        {
            tree.Root.AddChild(bootstrap);
            if (!bootstrap.RunLoadSucceeded)
            {
                throw new JsonException("The saved scene could not be reconstructed.");
            }

            tree.CurrentScene = bootstrap;
            tree.Paused = false;
            previous.QueueFree();
        }
        catch
        {
            if (bootstrap.IsInsideTree())
            {
                tree.Root.RemoveChild(bootstrap);
            }

            bootstrap.QueueFree();
            tree.Paused = previousPause;
            throw;
        }
    }

    internal static LatestRunSave FindLatest(string directory = "")
    {
        var saves = new List<LatestRunSave>();
        foreach (var slot in Enum.GetValues<RunSaveSlot>())
        {
            if (!Exists(slot, directory))
            {
                continue;
            }

            try
            {
                var save = Read(slot, directory);
                var node = save.Journey.Nodes[save.Journey.CurrentNodeId];
                saves.Add(new(slot, save.SavedAt, node.Map.Name, node.Map.Theme, node.Map.Darkness, node.Depth, save.Wave, node.Depth > save.Journey.Rules.WaveMaps ? 1 : save.Journey.Rules.WavesPerMap));
            }
            catch (Exception error) when (IsSaveError(error))
            {
            }
        }

        return saves
            .OrderByDescending(save => save.SavedAt)
            .ThenByDescending(save => save.Slot)
            .FirstOrDefault();
    }

    internal static bool IsSaveError(Exception error) => error is IOException or UnauthorizedAccessException
        or JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or OverflowException or NotSupportedException;

    internal static int PlayerLevel(RunSave save)
    {
        if (save.Presentation is { } presentation)
        {
            return presentation.PlayerLevel;
        }

        var state = new InMemoryCombatState();
        state.RestoreSnapshot(save.Combat);
        return (int)state.GetStats(save.Player.Id).Get(new(StatType.CharacterLevel));
    }

    internal static SaveSummary ReadSummary(RunSaveSlot slot, string directory)
    {
        try
        {
            var data = new JsonSaveStore(PathFor(slot, directory), 1).Read<JsonElement>();
            var journey = data.GetProperty("Journey");
            var nodes = journey.GetProperty("Nodes");
            var index = journey.GetProperty("CurrentNodeId").GetInt32();
            if (index < 0 || index >= nodes.GetArrayLength())
            {
                throw new JsonException("Invalid saved map reference.");
            }

            var node = nodes[index];
            var presentation = data.TryGetProperty("Presentation", out var captured) && captured.ValueKind != JsonValueKind.Null
                ? SnapshotJson.Restore<SavedRunPresentation>(captured) : null;
            var level = presentation?.PlayerLevel ?? PlayerLevel(SnapshotJson.Restore<RunSave>(data));
            if (level is < 1 or > 10)
            {
                throw new JsonException("Invalid saved character level.");
            }

            return new(data.GetProperty("SavedAt").GetDateTimeOffset(), level, node.GetProperty("Map").GetProperty("Name").GetString() ?? "",
                node.GetProperty("Depth").GetInt32(), journey.GetProperty("EnemyLevel").GetInt32(), presentation?.PreviewPng);
        }
        catch (Exception error) when (error is FormatException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new JsonException("Invalid saved listing metadata.", error);
        }
    }

    internal static void AttachPreview(RunSaveSlot slot, RunSave saved, byte[] png, string directory)
    {
        if (!Exists(slot, directory))
        {
            return;
        }

        var current = new JsonSaveStore(PathFor(slot, directory), 1).Read<JsonElement>();
        if (current.GetProperty("SavedAt").GetDateTimeOffset() != saved.SavedAt)
        {
            return;
        }

        Write(slot, saved with { Presentation = new(PlayerLevel(saved), png) }, directory);
    }

    internal static void Validate(RunSave save)
    {
        var journey = new RunJourney(save.Journey);
        var state = new InMemoryCombatState();
        state.RestoreSnapshot(save.Combat);
        var actors = save.Enemies.Select(entry => entry.Actor).Append(save.Player).ToDictionary(actor => actor.Id);
        var references = save.TargetIds.Select(entry => entry.Value).Concat(actors.Keys).ToHashSet();
        if (save.GameTime < TimeSpan.Zero || save.Scheduler.Time > save.GameTime || save.Scheduler.Time < TimeSpan.Zero
            || save.Wave is < 0 or > 10 || save.Round < 0 || save.HealthFraction is < 0 or >= 1
            || save.CameraSize <= 0 || save.LastRecovery > save.GameTime || !actors.ContainsKey(save.Opponent)
            || save.RetiredOpponent is not null && !actors.ContainsKey(save.RetiredOpponent)
            || save.PendingMapChoice < -1 || save.PendingMapChoice >= journey.Choices.Length
            || save.Enemies.Any(entry => entry.Level < 1 || entry.Branch is not ("bow" or "sword" or "wand"))
            || save.Deliveries.Any(entry => !actors.ContainsKey(entry.Source) || entry.Source != entry.Attack.SourceId
                || entry.Target is not null && !actors.ContainsKey(entry.Target)
                || entry.Attack.StartedAt > save.GameTime || entry.Attack.Id == Guid.Empty
                || entry.Kind is not ("projectile" or "weapon" or "boss")
                || entry.Kind == "projectile" && (entry.Scene is not ("res://Gameplay/Projectiles/AirborneProjectile.tscn" or "res://Arena/EnemyProjectile.tscn")
                    || entry.Speed <= 0 || entry.Direction is null || entry.Direction.Value.IsZeroApprox())
                || entry.Kind == "boss" && entry.Target is null)
            || actors.Values.Any(actor => actor.Target is not null && !references.Contains(actor.Target))
            || save.Defeated.Any(id => !save.Enemies.Any(entry => entry.WaveMember && entry.Actor.Id == id))
            || save.AdminDefeated.Any(id => !save.Enemies.Any(entry => entry.AdminMember && entry.Actor.Id == id)))
        {
            throw new JsonException("Invalid saved run relationships or timing.");
        }

        foreach (var actor in actors.Values)
        {
            state.Read(actor.Id, actor.Id);
            if (!actor.Position.Value.IsFinite() || !actor.Velocity.Value.IsFinite())
            {
                throw new JsonException("Invalid saved actor transform.");
            }
        }

        foreach (var effect in save.Scheduler.Effects)
        {
            if (effect.Interval < TimeSpan.Zero || effect.Duration <= TimeSpan.Zero || effect.ExpiresAt < TimeSpan.Zero
                || !state.Read(effect.Target, effect.Target).Target.Effects.Any(value => value.Id == effect.Id))
            {
                throw new JsonException("Invalid saved effect timer.");
            }
        }

        var equipment = state.ReadEquipment(save.Player.Id);
        var positions = save.BagPositions.ToDictionary(entry => entry.Key, entry => entry.Value);
        var items = equipment.OwnedItems.Values.Where(item => !equipment.Loadout.Slots.Values.Any(worn => worn.Id == item.Id)).ToArray();
        if (!new InventoryLayoutService().TryReconcile(new InventoryGridLayout(12, 5), items, out var layout, positions)
            || layout.Placements.Count != positions.Count
            || layout.Placements.Any(entry => !positions.TryGetValue(entry.Key, out var position) || position != entry.Value.Position))
        {
            throw new JsonException("Invalid saved inventory layout.");
        }

        var itemIds = equipment.OwnedItems.Values.Select(item => item.Id)
            .Concat(save.Items.Select(drop => drop.Item.Id)).Concat(save.PendingItems.Select(drop => drop.Item.Id)).ToArray();
        if (itemIds.Distinct(StringComparer.Ordinal).Count() != itemIds.Length
            || save.Gold.Any(drop => state.ReadGoldReward(drop.Reward.SourceId)?.Amount != drop.Reward.Amount)
            || save.PendingGold.Any(drop => state.ReadGoldReward(drop.Reward.SourceId)?.Amount != drop.Reward.Amount))
        {
            throw new JsonException("Invalid saved world loot.");
        }
    }
}

internal sealed record SaveSummary(DateTimeOffset SavedAt, int PlayerLevel, string MapName, int MapDepth, int EnemyLevel, byte[] PreviewPng);

internal sealed record LatestRunSave(RunSaveSlot Slot, DateTimeOffset SavedAt, string MapName, string Theme,
    bool Darkness, int Depth, int Wave, int WaveCount);
