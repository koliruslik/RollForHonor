using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Godot.Content.Items;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Verifies persistent card appearance, live Apply/discard behavior and independent enhancement glow.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotItemCardStyleTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Legacy, missing, unknown and incorrectly typed settings retain a supported default; every style round-trips.</summary>
    [Test]
    public void AppearancePreferencesRemainBackwardCompatible()
    {
        var path = $"user://card-style-{Guid.NewGuid():N}.cfg";
        var store = new PreferencesStore(path);
        try
        {
            store.Load().ItemCards.ShouldBe(ItemCardStyle.Armory);
            foreach (var style in Enum.GetValues<ItemCardStyle>())
            {
                var values = new PlayerPreferences(false, true, 0.8f, language: "en", itemCards: style);
                store.Save(values).ShouldBe(Error.Ok);
                new PreferencesStore(path).Load().ShouldBe(values);
            }

            using var config = new ConfigFile();
            config.SetValue("presentation", "language", "en");
            config.Save(path).ShouldBe(Error.Ok);
            store.Load().ItemCards.ShouldBe(ItemCardStyle.Armory);
            foreach (var value in new Variant[] { "unknown", "999", 1 })
            {
                config.SetValue("presentation", "itemCards", value);
                config.Save(path).ShouldBe(Error.Ok);
                store.Load().ItemCards.ShouldBe(ItemCardStyle.Armory);
                store.Load().Language.ShouldBe("en");
            }

            Should.Throw<ArgumentOutOfRangeException>(() => new PlayerPreferences(false, true, 0.8f, itemCards: (ItemCardStyle)99));
        }
        finally
        {
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        }
    }

    /// <summary>Only successful Apply changes existing cards; closing a draft or failing to save leaves the active style unchanged.</summary>
    /// <returns>Completes after the existing native card receives appearance changes.</returns>
    [Test]
    public async Task SettingsApplyChangesExistingCardsAndCancelDiscardsTheDraft()
    {
        var previousStyle = ItemCardAppearance.Current;
        var previousLocale = TranslationServer.GetLocale();
        var preferences = new PreferencesStore().Load();
        var path = $"user://card-apply-{Guid.NewGuid():N}.cfg";
        var host = new Control { Size = new(1920, 1080), Theme = HonorTheme.Create() };
        TestScene.AddChild(host);
        var card = new ItemDetailsPanel { Position = new(20, 20) };
        host.AddChild(card);
        var settings = new SettingsPanel { PreferencesPath = path };
        host.AddChild(settings);
        var item = GameLootCatalog.CreateItem("dexterity-weapon-travel", "style-owned", ItemRarity.Rare, new RandomDiceRoller(new Random(1)));
        card.ShowComparison(item, EquipmentSlot.Weapon);

        try
        {
            ItemCardAppearance.Apply(ItemCardStyle.Armory);
            settings.Open();
            var choice = settings.GetNode<OptionButton>("Design/Settings/Tabs/Interface/ItemCards");
            choice.Select((int)ItemCardStyle.FieldNotes);
            settings.Close();
            ItemCardAppearance.Current.ShouldBe(ItemCardStyle.Armory);
            settings.Open();
            choice.Selected.ShouldBe((int)ItemCardStyle.Armory);
            var position = card.Position;
            var text = card.GetNode<RichTextLabel>("Card/Properties").GetParsedText();
            choice.Select((int)ItemCardStyle.Reliquary);
            settings.GetNode<Button>("Design/Settings/Apply").EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            ItemCardAppearance.Current.ShouldBe(ItemCardStyle.Reliquary);
            new PreferencesStore(path).Load().ItemCards.ShouldBe(ItemCardStyle.Reliquary);
            card.Position.ShouldBe(position);
            card.GetNode<Button>("Card/Action").Visible.ShouldBeFalse();
            card.GetNode<RichTextLabel>("Card/Properties").GetParsedText().ShouldBe(text);
            var style = (StyleBoxFlat)card.GetNode<Panel>("Card").GetThemeStylebox("panel");
            style.BgColor.ShouldBe(new Color("211d2a"));
            var failing = new PreferencesStore($"user://missing-{Guid.NewGuid():N}/preferences.cfg");
            failing.SaveAndApply(new PlayerPreferences(false, true, 0.8f, itemCards: ItemCardStyle.FieldNotes)).ShouldNotBe(Error.Ok);
            ItemCardAppearance.Current.ShouldBe(ItemCardStyle.Reliquary);
        }
        finally
        {
            host.Free();
            PreferencesStore.Apply(preferences);
            ItemCardAppearance.Apply(previousStyle);
            TranslationServer.SetLocale(previousLocale);
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        }
    }

    /// <summary>Every style retains captured item facts, rarity outlines and all enhancement glow thresholds in both languages.</summary>
    /// <returns>Completes after native cards and the settings form render at 1080p and 720p.</returns>
    [Test]
    [Timeout(30_000)]
    public async Task StylesKeepRarityAndEnhancementIndependent()
    {
        var previousStyle = ItemCardAppearance.Current;
        var previousLocale = TranslationServer.GetLocale();
        var host = new Control { Theme = HonorTheme.Create() };
        TestScene.AddChild(host);
        var design = UiLayout.Design(host);
        var shade = UiLayout.Place(design, new ColorRect { Color = new("0c141b"), MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
        var card = new ItemDetailsPanel { Position = new(730, 24) };
        design.AddChild(card);
        var item = GameLootCatalog.CreateItem("dexterity-weapon-travel", "style-capture", ItemRarity.Rare,
            new RandomDiceRoller(new Random(20261204)), occupancyPercent: 100);
        var factory = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default);
        var settings = new SettingsPanel { PreferencesPath = $"user://unwritten-{Guid.NewGuid():N}.cfg" };
        host.AddChild(settings);

        try
        {
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                foreach (var appearance in Enum.GetValues<ItemCardStyle>())
                {
                    ItemCardAppearance.Apply(appearance);
                    foreach (var level in new[] { 0, 2, 3, 5, 7, 10 })
                    {
                        var enhanced = factory.Create(item.Id, item.Base, item.Rarity, item.Affixes, item.GenerationLevel,
                            new ItemProgression(level, item.Progression.RarityMultiplier, item.Progression.Step));
                        card.ShowItem(enhanced, EquipmentSlot.Weapon, false, null);
                        card.SetDetailed(true);
                        await Frames(2);
                        var frame = (StyleBoxFlat)card.GetNode<Panel>("Card").GetThemeStylebox("panel");
                        frame.BorderColor.ShouldBe(ItemPresentation.RarityColor(item.Rarity));
                        frame.ShadowColor.ShouldBe(ItemEnhancementVisuals.Color(level));
                        frame.ShadowSize.ShouldBe(level >= 3 ? 8 : 0);
                        card.GetNode<RichTextLabel>("Card/Properties").GetParsedText().ShouldNotContain("[color=");
                        if (level == 7)
                        {
                            await Capture(locale + "-" + appearance);
                        }
                    }
                }

                settings.Open();
                var options = settings.GetNode<OptionButton>("Design/Settings/Tabs/Interface/ItemCards");
                options.ItemCount.ShouldBe(3);
                options.GetItemText(1).ShouldBe(locale == "uk" ? "Зброярня" : "Armory");
                await Capture(locale + "-settings");
                settings.Close();
            }
        }
        finally
        {
            host.Free();
            ItemCardAppearance.Apply(previousStyle);
            TranslationServer.SetLocale(previousLocale);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_CARD_STYLE_CAPTURE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var window = TestScene.GetWindow();
        var previousSize = window.Size;
        try
        {
            foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 720) })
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
