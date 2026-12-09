using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Inventory;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks playable resource balance, real sale controls and nested route inspection.</summary>
public sealed class GodotSalesAndResourcesTest : TestClass
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren()
        .OfType<GameBootstrap>()
        .Single();

    /// <summary>Creates native resource and sale checks.</summary>
    /// <param name="testScene">The native host.</param>
    public GodotSalesAndResourcesTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Base HP does not regenerate; mana uses the new pool/rate and item HP recovery still works.</summary>
    /// <returns>Completes after real recovery ticks and equipment changes.</returns>
    [Test]
    public async Task RecoveryUsesBaseTuningAndEquippedBonuses()
    {
        var arena = Create();
        try
        {
            var owner = arena.Player.CombatantId;
            var stats = Runtime.CombatState.GetStats(owner);
            stats.Get(new(StatType.MaxMana)).ShouldBe(200);
            stats.Get(new(StatType.ManaRecovery)).ShouldBe(3);
            stats.Get(new(StatType.HealthRecovery)).ShouldBe(0);
            var actor = Runtime.CombatState.Read(owner, owner).Source;
            Runtime.CombatState.UpdateCombatant(new(owner, 50, 100, actor.Armor, actor.Evasion, actor.Resistances, actor.Effects, actor.Offense));
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(arena.Player.AimPoint + Vector3.Right * 5);
            Runtime._Process(2);
            arena._PhysicsProcess(0);
            Health(arena).ShouldBe(50);
            Mana(arena).ShouldBe(166);
            var ring = Factory().Create("regeneration-ring", new("ring", "Recovery ring", ["ring"],
                [new(new(StatType.HealthRecovery), StatOperation.Flat, 2)]), ItemRarity.Common);
            Runtime.CombatState.RegisterOwnedItem(owner, ring);
            var equipment = new EquipmentService(Runtime.CombatState);
            equipment.EquipItem(owner, ring.Id, EquipmentSlot.RingLeft);
            Runtime._Process(2);
            arena._PhysicsProcess(0);
            Health(arena).ShouldBe(54);
            equipment.UnequipItem(owner, EquipmentSlot.RingLeft);
            Runtime._Process(2);
            arena._PhysicsProcess(0);
            Health(arena).ShouldBe(54);
            await Capture("resource-balance-uk.png");
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>A tap picks up one item; holding G sells remaining nearby items once and pausing cancels the gesture.</summary>
    /// <returns>Completes after real HUD key events, wallet publication and ground cleanup.</returns>
    [Test]
    public async Task TapPickupAndHoldSaleDoNotOverlap()
    {
        var arena = Create();
        try
        {
            var hud = arena.GetNode<ArenaHud>("Presentation");
            var first = Item("ground-first");
            var second = Item("ground-second");
            arena.PlaceAdminItem(first).ShouldBeTrue();
            arena.PlaceAdminItem(second).ShouldBeTrue();
            hud._Process(0);
            hud._Input(KeyEvent(true));
            hud._Process(0.2);
            Gold(arena).ShouldBe(0);
            arena.Drops.Count.ShouldBe(2);
            hud._Input(KeyEvent(false));
            arena.Drops.Count.ShouldBe(1);
            Runtime.CombatState.ReadEquipment(arena.Player.CombatantId).OwnedItems.Count.ShouldBe(2);
            hud._Process(0);
            await Capture("nearby-sale-value-uk.png");
            hud._Input(KeyEvent(true));
            hud._Process(0.7);
            Gold(arena).ShouldBe(5);
            arena.Drops.Count.ShouldBe(0);
            hud._Process(0.7);
            hud._Input(KeyEvent(false));
            Gold(arena).ShouldBe(5);
            var third = Item("paused-ground");
            arena.PlaceAdminItem(third).ShouldBeTrue();
            hud._Process(0);
            hud._Input(KeyEvent(true));
            TestScene.GetTree().Paused = true;
            hud._Process(2);
            TestScene.GetTree().Paused = false;
            hud._Input(KeyEvent(false));
            Gold(arena).ShouldBe(5);
            arena.Drops.Count.ShouldBe(1);
            hud._Input(new InputEventKey { PhysicalKeycode = Key.G, CtrlPressed = true, Pressed = true });
            hud._Input(new InputEventKey { PhysicalKeycode = Key.G, CtrlPressed = true, Pressed = false });
            hud._Process(1);
            arena.Drops.Count.ShouldBe(1);
            Gold(arena).ShouldBe(5);
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    /// <summary>The native inventory card displays the quoted price and selling removes the item/credits once.</summary>
    /// <returns>Completes after dispatching real pointer motion and the inventory sale shortcut.</returns>
    [Test]
    public async Task InventoryCardSellsCanonicalItem() => await CheckInventorySale(false);

    /// <summary>The actual sale shortcut works while inventory owns auto-pause and keeps the world paused.</summary>
    /// <returns>Completes after the hovered item receives the native sale input.</returns>
    [Test]
    public async Task AutoPausedInventorySaleShortcut() => await CheckInventorySale(true);

    /// <summary>Map rarity links open real nested cards; Escape dismisses the branch before closing the route.</summary>
    /// <returns>Completes after three inspection levels and preserved route pause ownership.</returns>
    [Test]
    public async Task RouteColoursAndRarityLinksSupportNestedInspection()
    {
        var arena = Create();
        try
        {
            arena.QueueAdminMapSkip().ShouldBeTrue();
            arena._PhysicsProcess(0);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            hud.GetNode<Button>("Root/Design/FinishMap").EmitSignal(Button.SignalName.Pressed);
            var route = hud.GetNode<RunRouteWindow>("Root/Design/RunRoute");
            var node = arena.Journey.Nodes.First(value => value.Map.EquipmentRarity == "Epic");
            route.GetNode<Button>($"RouteGraph/Node{node.Id}").EmitSignal(Button.SignalName.Pressed);
            var text = route.GetNode<RichTextLabel>("MapDetails/Scroll/Details");
            text.Text.ShouldContain("[url=rarity:Epic]");
            text.Text.ShouldContain("[color=#");
            await Capture("route-coloured-details-uk.png");
            text.EmitSignal(RichTextLabel.SignalName.MetaClicked, "rarity:Epic");
            var stack = route.GetNode<InspectionStack>("MapInspections");
            stack.Count.ShouldBe(1);
            stack.GetChildren()
                .OfType<InspectionPane>()
                .Last()
                .GetNode<RichTextLabel>("Card/Body")
                .EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            stack.Count.ShouldBe(2);
            stack.GetChildren()
                .OfType<InspectionPane>()
                .Last()
                .GetNode<RichTextLabel>("Card/Body")
                .EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            stack.Count.ShouldBe(3);
            await Capture("route-rarity-nested-uk.png");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            stack.Count.ShouldBe(2);
            route.Visible.ShouldBeTrue();
            TestScene.GetTree().Paused.ShouldBeTrue();
        }
        finally
        {
            arena.Free();
            TestScene.GetTree().Paused = false;
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 401;
        arena.AutoGoldPickupEnabled = false;
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        return arena;
    }

    private long Gold(GreyboxArena arena) => Runtime.CombatState.ReadGoldWallet(arena.Player.CombatantId).Balance;

    private decimal Mana(GreyboxArena arena) => Runtime.CombatState.ReadForStart(arena.Player.CombatantId, "arena-shot", Guid.NewGuid()).Resources.Single().Amount;

    private int Health(GreyboxArena arena) => Runtime.CombatState.Read(arena.Player.CombatantId, arena.Player.CombatantId).Source.Health;

    private static InputEventKey KeyEvent(bool pressed) => new() { PhysicalKeycode = Key.G, Pressed = pressed };

    private static ItemFactory Factory() => new(ItemRarityRules.Default, ItemStatRules.Default);

    private static ItemInstance Item(string id) => Factory().Create(id, new("ring", "Ground ring", ["ring"]), ItemRarity.Common);

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_RUN_CAPTURE_DIRECTORY");
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
    private async Task CheckInventorySale(bool autoPause)
    {
        var previous = RollForHonor.Godot.UI.Settings.PresentationState.Current;
        var arena = Create();
        try
        {
            var item = Factory().Create($"inventory-sale-{Guid.NewGuid():N}", new("ring", "Sale ring", ["ring"]), ItemRarity.Rare);
            Runtime.CombatState.RegisterOwnedItem(arena.Player.CombatantId, item);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            RollForHonor.Godot.UI.Settings.PresentationState.Apply(previous with { AutoPauseMenus = autoPause });
            hud.ToggleInventory();
            TestScene.GetTree().Paused.ShouldBe(autoPause);
            hud._Process(0);
            var cell = hud.FindChildren("*", "", true, false)
                .OfType<ItemCell>()
                .First(value => value.ItemId == item.Id);
            cell.EmitSignal(Button.SignalName.Pressed);
            var sell = hud.GetNode<Button>("Root/Design/InventoryOverlay/ItemDetails/Card/Sell");
            sell.Visible.ShouldBeFalse();
            hud.GetNode<Label>("Root/Design/InventoryOverlay/ItemDetails/Card/Price").Text.ShouldContain("20");
            var point = cell.GetGlobalTransformWithCanvas() * (cell.Size / 2);
            TestScene.GetViewport().PushInput(new InputEventMouseMotion { Position = point }, true);
            await Capture("inventory-sale-uk.png");
            hud._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, ShiftPressed = true, Pressed = true });
            Runtime.CombatState.ReadEquipment(arena.Player.CombatantId).OwnedItems.ContainsKey(item.Id).ShouldBeFalse();
            Gold(arena).ShouldBe(20);
            TestScene.GetTree().Paused.ShouldBe(autoPause);
            hud._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, ShiftPressed = true, Pressed = true });
            Gold(arena).ShouldBe(20);
            arena.SellGroundItem(item.Id).ShouldBe(0);
        }
        finally
        {
            arena.Free();
            RollForHonor.Godot.UI.Settings.PresentationState.Apply(previous);
        }
    }

}
