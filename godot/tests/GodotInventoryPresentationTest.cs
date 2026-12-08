using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Regresses oversized hover sources, first-frame placement and material-colored category illustrations.</summary>
/// <param name="testScene">The native test host.</param>
public sealed class GodotInventoryPresentationTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Panel-sized hover sources never pin item cards to the origin or cover the pointer.</summary>
    [Test]
    public void LargeSourcesFallBackToThePointerAcrossAllEdges()
    {
        foreach (var bounds in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1440) })
        {
            var size = new Vector2(400, bounds.Y - 40);
            foreach (var cursor in new[] { new Vector2(20, 20), new Vector2(bounds.X - 20, 20), bounds - new Vector2(20, 20), bounds * 0.7f, bounds / 2 })
            {
                var position = TooltipPlacement.Place(bounds, size, cursor, new Rect2(Vector2.Zero, bounds));
                var card = new Rect2(position, size);
                new Rect2(Vector2.Zero, bounds).Encloses(card).ShouldBeTrue();
                card.Grow(6).HasPoint(cursor).ShouldBeFalse();
                if (cursor.X > bounds.X / 2)
                {
                    position.X.ShouldBeGreaterThan(0);
                    card.End.X.ShouldBeLessThan(cursor.X);
                }
            }
        }
    }

    /// <summary>Occupied categories use detailed assets while empty equipment slots retain their muted symbols.</summary>
    /// <returns>Completes after the real engine renders the category illustrations and a cursor card.</returns>
    [Test]
    public async Task DetailedIconsAndHoverCardsRenderWithoutCoveringTheirSource()
    {
        var host = new Control { Theme = HonorTheme.Create() };
        TestScene.AddChild(host);
        var design = UiLayout.Design(host);
        UiLayout.Place(design, new ColorRect { Color = new("101b23"), MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
        var keys = new[] { "sword", "weapon", "wand", "quiver", "shield", "body-armor", "helmet", "boots", "ring", "amulet" };
        var card = new ItemDetailsPanel();
        design.AddChild(card);
        card.UseAsHover();
        var item = GameLootCatalog.CreateItem("dexterity-weapon-travel", "hover-placement", ItemRarity.Rare,
            new RandomDiceRoller(new Random(43)), occupancyPercent: 100);
        try
        {
            for (var index = 0; index < keys.Length; index++)
            {
                var key = keys[index];
                ItemPresentation.LoadIcon(key).ResourcePath.ShouldContain("/Items/");
                ItemPresentation.LoadIcon(key, false).ResourcePath.ShouldNotContain("/Items/");
                var cell = UiLayout.Place(design, new ItemCell { ItemId = key }, new Rect2(50 + index % 5 * 150, 110 + index / 5 * 190, 120, 150));
                cell.SetAppearance(key, ItemPresentation.RarityColor((ItemRarity)(index % 5)), true, index == 4 ? 7 : 0);
            }

            foreach (var cursor in new[] { new Vector2(1700, 180), new Vector2(1700, 900), new Vector2(30, 30), new Vector2(30, 1030) })
            {
                var point = design.GetGlobalTransformWithCanvas() * cursor;
                TestScene.GetViewport().PushInput(new InputEventMouseMotion { Position = point }, true);
                card.ShowItem(item, EquipmentSlot.Weapon, false, null);
                card.SetDetailed(false);
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                new Rect2(Vector2.Zero, design.Size).Encloses(card.GetRect()).ShouldBeTrue();
                card.GetRect().Grow(6).HasPoint(cursor).ShouldBeFalse();
                card.GetNode<Button>("Card/Action").Visible.ShouldBeFalse();
                card.GetNode<Label>("Card/Price").Text.ShouldNotBeEmpty();
                var directory = OS.GetEnvironment("RFH_INVENTORY_CAPTURE_DIRECTORY");
                if (!string.IsNullOrEmpty(directory) && DisplayServer.GetName() != "headless")
                {
                    await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, $"icons-hover-{cursor.X}-{cursor.Y}.png")).ShouldBe(Error.Ok);
                }
            }
        }
        finally
        {
            host.Free();
        }
    }
}
