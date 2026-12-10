using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Reference;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks release-facing localization formats and native card bounds using real content and optional rendered evidence.</summary>
public sealed class GodotReleasePresentationTest : TestClass
{
    /// <summary>Creates presentation checks within the native test host.</summary>
    /// <param name="testScene">The engine-owned test scene.</param>
    public GodotReleasePresentationTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Every translated message preserves the complete source composite-format tokens, including decimal precision.</summary>
    [Test]
    public void CatalogPreservesNumericFormats()
    {
        var catalog = global::Godot.FileAccess.GetFileAsString("res://Content/Localization/uk.po");
        var entries = Regex.Matches(catalog, "^msgid (\".*\")\\r?\\nmsgstr (\".*\")", RegexOptions.Multiline);
        entries.Count.ShouldBeGreaterThan(1600);
        foreach (Match entry in entries)
        {
            var source = JsonSerializer.Deserialize<string>(entry.Groups[1].Value);
            var target = JsonSerializer.Deserialize<string>(entry.Groups[2].Value);
            var sourceTokens = Regex.Matches(source, @"\{[^}]+\}")
                .Select(match => match.Value)
                .Order()
                .ToArray();
            var targetTokens = Regex.Matches(target, @"\{[^}]+\}")
                .Select(match => match.Value)
                .Order()
                .ToArray();
            targetTokens.ShouldBe(sourceTokens, source);
        }
    }

    /// <summary>All released bases and rarities retain native item names and action bounds in both languages; long reference titles stay above the body.</summary>
    /// <returns>Completes after each native text layout settles.</returns>
    [Test]
    [Timeout(60_000)]
    public async Task RealItemAndReferenceHeadersFitBothLanguages()
    {
        var previous = TranslationServer.GetLocale();
        var host = new Control { Size = new(1920, 1080), Theme = HonorTheme.Create() };
        TestScene.AddChild(host);
        var card = new ItemDetailsPanel { Position = new(16, 16) };
        var pane = new InspectionPane { Position = new(440, 16) };
        host.AddChild(card);
        host.AddChild(pane);

        try
        {
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                foreach (var basis in GameLootCatalog.Bases.Where(entry => !entry.TryGetProperty("released", out var released) || released.GetBoolean()))
                {
                    foreach (var rarity in Enum.GetValues<ItemRarity>())
                    {
                        var item = GameLootCatalog.CreateItem(basis.GetProperty("id").GetString(), "release-card", rarity,
                            new RandomDiceRoller(new Random(20261204)), occupancyPercent: 100);
                        card.ShowItem(item, null, false, null);
                        card.SetDetailed(true);
                        await Frames(2);
                        var header = card.GetNode<Panel>("Card/Header");
                        var name = header.GetChildren().OfType<Label>().Single(label => label.GetThemeFontSize("font_size") == 21);
                        name.GetRect().End.Y.ShouldBeLessThanOrEqualTo(header.Size.Y, $"{locale}: {item.Base.Name}");
                        (card.Position.Y + card.Size.Y).ShouldBeLessThanOrEqualTo(host.Size.Y - 16);
                    }
                }

                foreach (var entry in ReferenceCatalog.Create())
                {
                    pane.ShowTopic(entry.Topic);
                    await Frames(2);
                    var title = pane.GetNode<Label>("Card/Title");
                    var body = pane.GetNode<RichTextLabel>("Card/Body");
                    title.GetRect().End.Y.ShouldBeLessThanOrEqualTo(body.Position.Y - 8, $"{locale}: {title.Text}");
                    if (title.Size.Y > 48)
                    {
                        card.Hide();
                        await Capture(locale + "-long-title-" + entry.Id);
                        card.Show();
                    }
                }
            }
        }
        finally
        {
            host.Free();
            TranslationServer.SetLocale(previous);
        }
    }

    /// <summary>Captures real gameplay overlays in both locales using isolated, non-saving fixtures and retained authored equipment.</summary>
    /// <returns>Completes after inventory, item details, skills and upgrades have rendered.</returns>
    [Test]
    [Timeout(30_000)]
    public async Task GameplayWindowsRenderInBothLanguages()
    {
        var previous = TranslationServer.GetLocale();
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.SavingEnabled = false;
        ArenaItemFixtures.UseAuthoredKit(arena);
        var replacedItems = runtime.CombatState.ReadEquipment(arena.Player.CombatantId).OwnedItems.Values
            .Where(item => item.Base.Id is "iron-bow" or "ember-vest")
            .Select(item => item.Id)
            .ToArray();
        foreach (var id in replacedItems)
        {
            arena.DiscardItem(id).ShouldBeTrue();
        }

        var upgradeItem = GameLootCatalog.CreateItem("dexterity-weapon-travel", "release-upgrade-item", ItemRarity.Rare,
            new RandomDiceRoller(new Random(20261204)), occupancyPercent: 100);
        runtime.CombatState.RegisterOwnedItem(arena.Player.CombatantId, upgradeItem);
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;
        var hud = arena.GetNode<ArenaHud>("Presentation");

        try
        {
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                await Frames(3);
                await Capture(locale + "-hud");
                hud.ToggleInventory();
                hud.ToggleCharacter();
                var bow = (ItemCell)hud.FindChild("ashen-longbow", true, false);
                bow.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(3);
                await Capture(locale + "-inventory-item");
                hud.FindChild("ItemDetails", true, false).GetNode<Button>("Card/Header/Close").EmitSignal(BaseButton.SignalName.Pressed);
                hud.ToggleInventory();
                hud.ToggleCharacter();
                hud.ToggleSkills();
                await Frames(3);
                await Capture(locale + "-skills");
                hud.ToggleSkills();
                hud.ToggleUpgrades();
                var upgrades = (ItemUpgradeWindow)hud.FindChild("ItemUpgrades", true, false);
                upgrades.SelectItem(upgradeItem.Id);
                upgrades.GetNode<ItemCell>("UpgradeDrop").ItemId.ShouldBe(upgradeItem.Id);
                var speed = upgrades.GetNode<VBoxContainer>("ItemProperties/Content/BaseProperties")
                    .GetChildren()
                    .OfType<RichTextLabel>()
                    .First()
                    .GetParsedText();
                speed.ShouldStartWith(locale == "uk" ? "Швидкість атаки" : "Attack speed");
                await Frames(3);
                await Capture(locale + "-upgrades");
                hud.ToggleUpgrades();
                if (hud.FindChild("Inventory", true, false) is Control { Visible: true })
                {
                    hud.ToggleInventory();
                }
            }
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
            TranslationServer.SetLocale(previous);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_RELEASE_CAPTURE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var window = TestScene.GetWindow();
        var previousSize = window.Size;
        try
        {
            foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(1920, 1080), new Vector2I(2560, 1080) })
            {
                window.Size = size;
                await Frames(3);
                await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, $"{name}-{size.X}x{size.Y}.png")).ShouldBe(Error.Ok);
            }
        }
        finally
        {
            window.Size = previousSize;
        }
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
