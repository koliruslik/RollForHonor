using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Domain.Combat.Effects.Models;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks configurable menu pause ownership and ranked sword recovery content.</summary>
public sealed class GodotAutoPauseLungeTest : TestClass
{
    /// <summary>Connects the native test host.</summary>
    /// <param name="testScene">The active engine test scene.</param>
    public GodotAutoPauseLungeTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Auto-pause freezes game time, handles multiple windows and preserves an external pause.</summary>
    /// <returns>Completes after observing physics frames with inventory menus open.</returns>
    [Test]
    public async Task MenuPauseOwnsOnlyItsPause()
    {
        var old = PresentationState.Current;
        var tree = TestScene.GetTree();
        var previousPause = tree.Paused;
        var runtime = tree.Root.GetChildren()
            .OfType<GameBootstrap>()
            .Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        var hud = arena.GetNode<ArenaHud>("Presentation");
        try
        {
            PresentationState.Apply(old with { AutoPauseMenus = false });
            hud.ToggleInventory();
            tree.Paused.ShouldBeFalse();
            PresentationState.Apply(old with { AutoPauseMenus = true });
            tree.Paused.ShouldBeTrue();
            var frozen = runtime.GameTime;
            await Frames();
            runtime.GameTime.ShouldBe(frozen);
            hud.ToggleCharacter();
            hud.ToggleInventory();
            tree.Paused.ShouldBeTrue();
            hud.ToggleCharacter();
            tree.Paused.ShouldBeFalse();
            hud.ToggleUpgrades();
            tree.Paused.ShouldBeTrue();
            var owner = arena.Player.CombatantId;
            var item = runtime.CombatState.ReadEquipment(owner).Loadout.GetItem(RollForHonor.Domain.Items.Equipment.Models.EquipmentSlot.Weapon);
            var reward = new RollForHonor.Domain.Combat.State.Models.CombatantId(Guid.NewGuid());
            runtime.CombatState.AddCombatant(new(reward, 0, 1, 0, 0, [], []));
            runtime.CombatState.CaptureGoldReward(reward, 1000);
            new RollForHonor.Application.Rewards.GoldPickupService(runtime.CombatState).Collect(owner, reward);
            var upgrade = hud.GetNode<RollForHonor.Godot.UI.Inventory.ItemUpgradeWindow>("Root/Design/ItemUpgrades");
            upgrade.SelectItem(item.Id);
            upgrade._Process(0);
            var enhance = (Button)upgrade.FindChild("Enhance", true, false);
            enhance.Disabled.ShouldBeFalse();
            enhance.EmitSignal(BaseButton.SignalName.Pressed);
            runtime.CombatState.ReadEquipment(owner).Loadout.GetItem(RollForHonor.Domain.Items.Equipment.Models.EquipmentSlot.Weapon).Progression.Enhancement.ShouldBe(1);
            arena.SellOwnedItem(item.Id).ShouldBeGreaterThan(0);
            hud.ToggleInventory();
            tree.Paused.ShouldBeFalse();
            hud.ToggleInventory();
            PresentationState.Apply(old with { AutoPauseMenus = false });
            tree.Paused.ShouldBeFalse();
            hud.ToggleInventory();
            tree.Paused = true;
            PresentationState.Apply(old with { AutoPauseMenus = true });
            hud.ToggleInventory();
            hud.ToggleInventory();
            tree.Paused.ShouldBeTrue();
        }
        finally
        {
            arena.Free();
            tree.Paused = previousPause;
            PresentationState.Apply(old);
        }
    }

    /// <summary>Apply persists auto-pause, while closing without applying discards its draft.</summary>
    [Test]
    public void SettingsPersistAutoPause()
    {
        var old = PresentationState.Current;
        var oldLocale = TranslationServer.GetLocale();
        var path = $"res://.godot/auto-pause-{Guid.NewGuid():N}.cfg";
        var settings = new SettingsPanel { PreferencesPath = path };
        TestScene.AddChild(settings);
        try
        {
            settings.Open();
            var toggle = (CheckButton)settings.FindChild("AutoPauseMenus", true, false);
            toggle.ButtonPressed.ShouldBeFalse();
            toggle.ButtonPressed = true;
            settings.Close();
            settings.Open();
            toggle.ButtonPressed.ShouldBeFalse();
            toggle.ButtonPressed = true;
            settings.GetNode<Button>("Design/Settings/Apply").EmitSignal(BaseButton.SignalName.Pressed);
            new PreferencesStore(path).Load().Presentation.AutoPauseMenus.ShouldBeTrue();
            PresentationState.Current.AutoPauseMenus.ShouldBeTrue();
            settings.Close();
            settings.Open();
            toggle.ButtonPressed.ShouldBeTrue();
        }
        finally
        {
            settings.Free();
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
            PresentationState.Apply(old);
            TranslationServer.SetLocale(oldLocale);
        }
    }

    /// <summary>Only sword secondaries capture the configured rank-scaled skill life steal.</summary>
    [Test]
    public void SwordRecoveryMatchesEveryRank()
    {
        for (var rank = 1; rank <= 5; rank++)
        {
            var template = WeaponSkillCatalog.Get("sword", rank);
            var secondary = template.CreateAttack(null, 1, true);
            var recovery = secondary.Attack.Behaviors
                .OfType<SkillLifestealDefinition>()
                .Single();
            recovery.Fraction.ShouldBe(2m + (rank - 1) * 0.2m);
            template.CreateAttack(null, 1, false).Attack.Behaviors.ShouldBeEmpty();
        }
        WeaponSkillCatalog.Get("bow").CreateAttack(null, 1, true).Attack.Behaviors.ShouldBeEmpty();
        WeaponSkillCatalog.Get("wand").CreateAttack(null, 1, true).Attack.Behaviors.ShouldBeEmpty();
    }

    private async Task Frames()
    {
        for (var i = 0; i < 4; i++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }
}
