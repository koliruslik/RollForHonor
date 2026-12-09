using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Projectiles;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Infrastructure.Dice;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.UI.Saves;
using RollForHonor.Infrastructure.Persistence;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises disk save/load across fresh native sessions during combat and at map entry.</summary>
public sealed class GodotSaveTest : TestClass
{
    /// <summary>Creates native save checks in the active test host.</summary>
    /// <param name="testScene">The active engine test scene.</param>
    public GodotSaveTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Manual loading preserves the current wave, actors, exact ownership and a projectile already in flight.</summary>
    /// <returns>Completes after a real wave spawns and the restored projectile resumes native delivery.</returns>
    [Test]
    public async Task ManualSaveResumesBattleInFreshSession()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rfh-native-save", Guid.NewGuid().ToString("N"));
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 946;
        arena.SaveDirectory = directory;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        arena.AutoGoldPickupEnabled = false;
        try
        {
            runtime._Process(5.1);
            await Frames(3);
            arena.Enemies.Count.ShouldBeGreaterThan(0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            runtime.CombatState.AddAdminGold(arena.Player.CombatantId, 123);
            var defeated = arena.Enemies[0].CombatantId;
            var old = runtime.CombatState.Read(defeated, defeated).Source;
            runtime.CombatState.UpdateCombatant(new(defeated, 0, old.MaxHealth, old.Armor, old.Evasion, old.Resistances, old.Effects, old.Offense, old.EvasionRating));
            await Frames(2);
            arena.GoldDrops.Count.ShouldBeGreaterThan(0);
            runtime.CombatState.RegisterOwnedItem(arena.Player.CombatantId, GameLootCatalog.CreateItem("warden-helm", "saved-bag-helm",
                ItemRarity.Rare, new RandomDiceRoller(new Random(33)), occupancyPercent: 100));
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            skills.RequestSecondary(arena.Player.AimPoint + Vector3.Forward * 50).Attack.ShouldNotBeNull();
            var before = arena.CaptureRun();
            RunSaveFiles.Write(false, before, directory);
            var saved = RunSaveFiles.Read(false, directory);
            saved.Deliveries.ShouldContain(entry => entry.Kind == "projectile");
            var combat = saved.Combat.GetRawText();
            var player = saved.Player.Id;
            var equipped = runtime.CombatState.ReadEquipment(player).Loadout.GetItem(EquipmentSlot.Weapon).Id;
            TestScene.RemoveChild(runtime);
            runtime.QueueFree();
            runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
            TestScene.AddChild(runtime);
            arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
            arena.PendingRestore = saved;
            runtime.AddChild(arena);
            arena.Player.Controls.HardwareInput = false;

            arena.Player.CombatantId.ShouldBe(player);
            arena.WaveNumber.ShouldBe(saved.Wave);
            arena.Enemies.Count.ShouldBe(saved.Enemies.Count(entry => entry.WaveMember));
            runtime.GameTime.ShouldBe(saved.GameTime);
            runtime.CombatState.CaptureSnapshot().GetRawText().ShouldBe(combat);
            runtime.CombatState.ReadEquipment(player).Loadout.GetItem(EquipmentSlot.Weapon).Id.ShouldBe(equipped);
            var projectile = arena.GetChildren().OfType<AirborneProjectile>().Single(value => value.CaptureDelivery().Source == player);
            projectile.Position.ShouldBe(saved.Deliveries.Single(value => value.Source == player).Position.Value);
            var position = projectile.Position;
            await Frames(2);
            projectile.Position.ShouldNotBe(position);
        }
        finally
        {
            runtime.QueueFree();
            TestScene.GetTree().Paused = false;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>Entry autosaves and paused manual saves use separate slots; map travel replaces only the automatic slot.</summary>
    /// <returns>Completes after the physics-safe transition writes the second map's entry state.</returns>
    [Test]
    public async Task MapEntryAutosaveDoesNotOverwriteManualSlot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rfh-native-save", Guid.NewGuid().ToString("N"));
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 946;
        arena.SavingEnabled = true;
        arena.SaveDirectory = directory;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("strength-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        try
        {
            var automatic = RunSaveFiles.Read(true, directory);
            automatic.Wave.ShouldBe(0);
            automatic.SpawnAt.ShouldBeGreaterThan(automatic.GameTime);
            var owner = arena.Player.CombatantId;
            var actor = runtime.CombatState.Read(owner, owner).Source;
            runtime.CombatState.UpdateCombatant(new(owner, 17, actor.MaxHealth, actor.Armor, actor.Evasion,
                actor.Resistances, actor.Effects, actor.Offense, actor.EvasionRating));
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(arena.Player.AimPoint + Vector3.Forward * 20)
                .Attack.ShouldNotBeNull();
            runtime.CombatState.ReadForStart(owner, "map-entry-mana", Guid.NewGuid()).Resources.Single().Amount
                .ShouldBeLessThan(runtime.CombatState.GetStats(owner).Get(new(RollForHonor.Domain.Stats.StatType.MaxMana)));
            arena.ChooseNextMap(99).ShouldBeFalse();
            runtime.CombatState.Read(owner, owner).Source.Health.ShouldBe(17);
            arena.GetNode<ArenaHud>("Presentation")._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            var pause = arena.GetNode<Panel>("Presentation/Root/Design/Pause");
            pause.Visible.ShouldBeTrue();
            TestScene.GetTree().Paused.ShouldBeTrue();
            pause.GetNode<Button>("SaveGame").EmitSignal(Button.SignalName.Pressed);
            await arena.PendingSavePreview;
            pause.GetNode<Button>("Load").Disabled.ShouldBeFalse();
            System.IO.File.Exists(RunSaveFiles.PathFor(false, directory)).ShouldBeTrue();
            var manualBytes = System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(false, directory));
            await Capture("save-pause.png");
            arena.GetNode<ArenaHud>("Presentation")._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            arena.QueueAdminMapSkip().ShouldBeTrue();
            await Frames(2);
            arena.ChooseNextMap(0).ShouldBeTrue();
            await Frames(2);
            var next = RunSaveFiles.Read(true, directory);
            next.Journey.Visited.Length.ShouldBe(2);
            next.Wave.ShouldBe(0);
            var entered = runtime.CombatState.Read(owner, owner).Source;
            entered.Health.ShouldBe(entered.MaxHealth);
            runtime.CombatState.ReadForStart(owner, "map-entry-mana", Guid.NewGuid()).Resources.Single().Amount
                .ShouldBe(runtime.CombatState.GetStats(owner).Get(new(RollForHonor.Domain.Stats.StatType.MaxMana)));
            System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(false, directory)).ShouldBe(manualBytes);
            var before = arena.CaptureRun().Combat.GetRawText();
            System.IO.File.WriteAllText(RunSaveFiles.PathFor(false, directory), "{broken");
            Should.Throw<System.Text.Json.JsonException>(() => RunSaveFiles.Read(false, directory));
            arena.CaptureRun().Combat.GetRawText().ShouldBe(before);
        }
        finally
        {
            runtime.QueueFree();
            TestScene.GetTree().Paused = false;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>Charge, lightning and boss windup data reconstruct into fresh delivery nodes without relaunching.</summary>
    /// <returns>Completes after each native delivery has been saved, reconstructed and advanced.</returns>
    [Test]
    public async Task CapturedChargeLightningAndBossWindupResume()
    {
        foreach (var branch in new[] { "wand", "sword", "boss" })
        {
            var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
            TestScene.AddChild(runtime);
            var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
            runtime.AddChild(arena);
            arena.SelectStarterWeapon(branch == "wand" ? "intelligence-weapon-travel" : "strength-weapon-travel").ShouldBeTrue();
            arena.Player.Controls.HardwareInput = false;
            try
            {
                var skill = arena.Player.GetRequiredComponent<WeaponSkills>();
                if (branch == "boss")
                {
                    arena.QueueAdminEnemy("boss").ShouldBeTrue();
                    await Frames(2);
                    arena.AdminEnemies.Single().GetRequiredComponent<BossController>().PhysicsStep(2);
                }
                else
                {
                    skill.RequestPrimary(arena.Player.AimPoint + Vector3.Forward * 4);
                    if (branch == "wand")
                    {
                        arena.GetChildren().OfType<ChargedWeaponDelivery>().Single()._PhysicsProcess(0.15);
                        skill.RequestSecondary(arena.Player.AimPoint + Vector3.Forward * 10);
                    }
                }

                var saved = SnapshotJson.Restore<RunSave>(SnapshotJson.Capture(arena.CaptureRun()));
                RunSaveFiles.Validate(saved);
                TestScene.RemoveChild(runtime);
                runtime.QueueFree();
                runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
                TestScene.AddChild(runtime);
                arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
                arena.PendingRestore = saved;
                runtime.AddChild(arena);
                arena.Player.Controls.HardwareInput = false;
                arena.CaptureRun().Combat.GetRawText().ShouldBe(saved.Combat.GetRawText());
                arena.GetChildren().OfType<WeaponSkillDelivery>().Count().ShouldBe(saved.Deliveries.Count(entry => entry.Kind == "weapon"));
                arena.GetChildren().OfType<BossAreaDelivery>().Count().ShouldBe(saved.Deliveries.Count(entry => entry.Kind == "boss"));
                if (branch == "wand")
                {
                    arena.Player.GetRequiredComponent<WeaponSkills>().ChargeProgress.ShouldBeGreaterThan(0);
                    arena.GetChildren().OfType<ChargedWeaponDelivery>().Single().CaptureState().GetRawText().ShouldBe(saved.Player.Charge.State.Value.GetRawText());
                }

                if (branch == "boss")
                {
                    await Capture("restored-boss-windup.png");
                }

                await Frames(2);
            }
            finally
            {
                runtime.QueueFree();
                TestScene.GetTree().Paused = false;
                await Frames(1);
            }
        }
    }

    /// <summary>The normal load navigation constructs a fresh bootstrap and rejects incomplete files without leaving the current session.</summary>
    /// <returns>Completes after native scene replacement and title-menu rendering.</returns>
    [Test]
    public async Task SceneLoadPublishesOnlyACompleteSession()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rfh-native-save", Guid.NewGuid().ToString("N"));
        var tree = TestScene.GetTree();
        var originalScene = tree.CurrentScene;
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("strength-weapon-travel").ShouldBeTrue();
        var saved = arena.CaptureRun();
        RunSaveFiles.Write(false, saved, directory);
        RunSaveFiles.Write(RunSaveSlot.Quick, saved, directory);
        var previous = new Node { Name = "SaveNavigationFixture" };
        tree.Root.AddChild(previous);
        tree.CurrentScene = previous;
        GameBootstrap loaded = null;
        CanvasLayer menuLayer = null;
        try
        {
            RunSaveFiles.Load(tree, RunSaveSlot.Quick, directory);
            loaded = tree.CurrentScene.ShouldBeOfType<GameBootstrap>();
            loaded.RunLoadSucceeded.ShouldBeTrue();
            loaded.CombatState.CaptureSnapshot().GetRawText().ShouldBe(saved.Combat.GetRawText());
            loaded.GetChildren().OfType<GreyboxArena>().Single().NeedsStarterWeapon.ShouldBeFalse();
            System.IO.File.WriteAllText(RunSaveFiles.PathFor(false, directory), "{\"Version\":1,\"Snapshot\":{}}");
            Should.Throw<System.Text.Json.JsonException>(() => RunSaveFiles.Load(tree, false, directory));
            tree.CurrentScene.ShouldBe(loaded);
            loaded.CombatState.CaptureSnapshot().GetRawText().ShouldBe(saved.Combat.GetRawText());
            menuLayer = new CanvasLayer { Layer = 1000 };
            TestScene.AddChild(menuLayer);
            var titleMenu = GD.Load<PackedScene>("res://UI/Menu/MainMenu.tscn").Instantiate<UI.Menu.MainMenuScreen>();
            menuLayer.AddChild(titleMenu);
            await Capture("save-title.png");
            titleMenu.GetNode<Button>("Menu/Design/Load").EmitSignal(Button.SignalName.Pressed);
            titleMenu.GetNode<LoadGameWindow>("Menu/Design/LoadWindow").Visible.ShouldBeTrue();
            titleMenu._Input(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Escape });
            titleMenu.GetNode<LoadGameWindow>("Menu/Design/LoadWindow").Visible.ShouldBeFalse();
        }
        finally
        {
            tree.CurrentScene = originalScene;
            menuLayer?.QueueFree();
            loaded?.QueueFree();
            runtime.QueueFree();
            if (GodotObject.IsInstanceValid(previous) && !previous.IsQueuedForDeletion())
            {
                previous.QueueFree();
            }

            tree.Paused = false;
            Directory.Delete(directory, recursive: true);
            await Frames(1);
        }
    }

    /// <summary>Loading retains the next periodic tick and expiry instead of starting a fresh effect lifetime.</summary>
    /// <returns>Completes after the restored timer crosses its original next tick exactly once.</returns>
    [Test]
    public async Task PeriodicTimersKeepTheirOriginalDeadlines()
    {
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("strength-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        try
        {
            var id = arena.Player.CombatantId;
            var current = runtime.CombatState.Read(id, id).Source;
            var effect = new CombatEffectSnapshot(new(Guid.NewGuid()), new PeriodicDamageEffectDefinition(
                StatusEffectIds.Ignite, [new(new(1, 2), 2, DamageType.Fire)], tickInterval: TimeSpan.FromSeconds(1),
                tickCount: 5, scaleWithSource: false), current);
            runtime.CombatState.UpdateCombatant(new(id, current.Health, current.MaxHealth, current.Armor, current.Evasion,
                current.Resistances, [effect], current.Offense, current.EvasionRating));
            runtime.PeriodicEffects.RestoreSnapshot(new(TimeSpan.Zero, [],
                [new(effect.Id, id, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), false)]));
            runtime._Process(0.6);
            var saved = SnapshotJson.Restore<RunSave>(SnapshotJson.Capture(arena.CaptureRun()));
            RunSaveFiles.Validate(saved);
            TestScene.RemoveChild(runtime);
            runtime.QueueFree();
            runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
            TestScene.AddChild(runtime);
            arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
            arena.PendingRestore = saved;
            runtime.AddChild(arena);
            arena.Player.Controls.HardwareInput = false;
            runtime.PeriodicEffects.CaptureSnapshot().Effects.Single().Next.ShouldBe(TimeSpan.FromSeconds(1));
            runtime._Process(0.3);
            arena._PhysicsProcess(0);
            runtime.CombatState.Read(id, id).Source.Health.ShouldBe(current.Health);
            runtime._Process(0.2);
            arena._PhysicsProcess(0);
            var afterTick = runtime.CombatState.Read(id, id).Source.Health;
            afterTick.ShouldBeInRange(current.Health - 4, current.Health - 3);
            arena._PhysicsProcess(0);
            runtime.CombatState.Read(id, id).Source.Health.ShouldBe(afterTick);
            runtime.PeriodicEffects.CaptureSnapshot().Effects.Single().Next.ShouldBe(TimeSpan.FromSeconds(2));
        }
        finally
        {
            runtime.QueueFree();
            TestScene.GetTree().Paused = false;
            await Frames(1);
        }
    }

    /// <summary>F5 replaces only the quick slot, and one browser shows previews and metadata for all three save types.</summary>
    /// <returns>Completes after each preview is rendered and the paused browser has been exercised.</returns>
    [Test]
    public async Task QuickSaveAndBrowserRetainIndependentSlots()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rfh-native-save", Guid.NewGuid().ToString("N"));
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SavingEnabled = true;
        arena.SaveDirectory = directory;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("strength-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        try
        {
            await arena.PendingSavePreview;
            var curve = Content.Progression.ExperienceContent.Curve;
            runtime.CombatState.RaiseAdminLevel(arena.Player.CombatantId, curve);
            arena.SaveRun(false).ShouldBeTrue();
            await arena.PendingSavePreview;
            var manualBytes = System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(false, directory));
            runtime.CombatState.RaiseAdminLevel(arena.Player.CombatantId, curve);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.F5, Pressed = true });
            await arena.PendingSavePreview;
            var quick = RunSaveFiles.Read(RunSaveSlot.Quick, directory);
            RunSaveFiles.PlayerLevel(quick).ShouldBe(3);
            RunSaveFiles.PlayerLevel(RunSaveFiles.Read(false, directory)).ShouldBe(2);
            RunSaveFiles.PlayerLevel(RunSaveFiles.Read(true, directory)).ShouldBe(1);
            System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(false, directory)).ShouldBe(manualBytes);
            var quickBytes = System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(RunSaveSlot.Quick, directory));
            hud._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            var pause = arena.GetNode<Panel>("Presentation/Root/Design/Pause");
            pause.GetNode<Button>("Load").EmitSignal(Button.SignalName.Pressed);
            var browser = arena.GetNode<LoadGameWindow>("Presentation/Root/Design/LoadWindow");
            browser.Visible.ShouldBeTrue();
            TestScene.GetTree().Paused.ShouldBeTrue();
            var rows = browser.GetNode<Control>("SaveList/Slots");
            rows.GetChildren()
                .OfType<Button>()
                .Select(button => button.Name.ToString())
                .ShouldBe(new[] { "Manual", "Auto", "Quick" });
            foreach (var row in rows.GetChildren().OfType<Button>())
            {
                row.Disabled.ShouldBeFalse();
                row.GetNode<Label>("SavedAt").Text.ShouldNotBeNullOrWhiteSpace();
                row.GetNode<Label>("Map").Text.ShouldNotBeNullOrWhiteSpace();
                if (DisplayServer.GetName() != "headless")
                {
                    row.GetNode<TextureRect>("Preview").Texture.ShouldNotBeNull();
                    row.GetNode<TextureRect>("Preview").Texture.GetSize().ShouldBe(new Vector2(384, 216));
                }
            }

            await Capture("load-browser.png");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.F5, Pressed = true });
            System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(RunSaveSlot.Quick, directory)).ShouldBe(quickBytes);
            hud._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            browser.Visible.ShouldBeFalse();
            pause.Visible.ShouldBeTrue();
            TestScene.GetTree().Paused.ShouldBeTrue();
            hud._Input(new InputEventKey { PhysicalKeycode = Key.F5, Pressed = true, Echo = true });
            System.IO.File.ReadAllBytes(RunSaveFiles.PathFor(RunSaveSlot.Quick, directory)).ShouldBe(quickBytes);
            var standalone = new LoadGameWindow();
            TestScene.AddChild(standalone);
            standalone.Open(directory);
            RunSaveSlot? selected = null;
            standalone.LoadRequested += slot => selected = slot;
            standalone.GetNode<Button>("SaveList/Slots/Quick").EmitSignal(Button.SignalName.Pressed);
            selected.ShouldBe(RunSaveSlot.Quick);
            RunSaveFiles.Write(RunSaveSlot.Manual, RunSaveFiles.Read(false, directory) with { Presentation = null }, directory);
            RunSaveFiles.ReadSummary(RunSaveSlot.Manual, directory).PlayerLevel.ShouldBe(2);
            standalone.Open(directory);
            standalone.GetNode<Button>("SaveList/Slots/Manual").Disabled.ShouldBeFalse();
            System.IO.File.WriteAllText(RunSaveFiles.PathFor(true, directory), "{broken");
            standalone.Open(directory);
            standalone.GetNode<Button>("SaveList/Slots/Auto").Disabled.ShouldBeTrue();
            standalone.GetNode<Button>("SaveList/Slots/Quick").Disabled.ShouldBeFalse();
            standalone.Open(Path.Combine(directory, "empty"));
            standalone.GetNode<Control>("SaveList/Slots").GetChildCount().ShouldBe(0);
            standalone.GetNode<Label>("SaveList/Status").Text.ShouldNotBeNullOrWhiteSpace();
            standalone.QueueFree();
        }
        finally
        {
            runtime.QueueFree();
            TestScene.GetTree().Paused = false;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            await Frames(1);
        }
    }

    private async Task Frames(int count)
    {
        for (var index = 0; index < count; index++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_RUN_CAPTURE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
