using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Reference;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks configurable bestiary probabilities and native enemy-preview controls.</summary>
/// <param name="testScene">The engine test host.</param>
public sealed class GodotBestiaryTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Boss rows combine four independent opportunities instead of multiplying single-roll probabilities.</summary>
    [Test]
    public void BossPreviewReportsAtLeastOneCopyAcrossFourRolls()
    {
        var boss = LootReference.Monster("boss", 0);
        var bow = boss.Table.Rows.Single(row => row.Id == "Common.dexterity-weapon-travel");
        Chance(bow).ShouldBe(17.2718m);
        bow.Cells[3].ShouldBe("1–4");
        boss.Table.Rows.Single(row => row.Id == "gold").Cells[3].ShouldBe("500–500");
        boss.Topic.Description.ShouldContain("Equipment rolls: 4");
    }

    /// <summary>Equipment rarity changes its matching drop chance and level admits the same released bases as live rolls.</summary>
    [Test]
    public void PreviewMatchesLiveRarityAndLevelGates()
    {
        var entries = LootReference.Create();
        entries.Count(entry => entry.Id.StartsWith("loot.monster.", StringComparison.Ordinal)).ShouldBe(5);
        var baseline = LootReference.Monster("raider", 0).Table;
        var epic = LootReference.Monster("raider", 0, equipmentRarity: ItemRarity.Epic).Table;
        var rowId = "Epic.strength-weapon-travel";
        Chance(epic.Rows.Single(row => row.Id == rowId)).ShouldBe(2 * Chance(baseline.Rows.Single(row => row.Id == rowId)));
        var high = LootReference.Monster("invoker", 25, 9, ItemRarity.Legendary, 3).Table;
        var eligibleBases = GameLootCatalog.Bases.Count(entry => entry.GetProperty("loot_enabled").GetBoolean()
            && entry.GetProperty("item_level").GetInt32() <= 9);
        high.Rows.Count.ShouldBe(1 + eligibleBases * Enum.GetValues<ItemRarity>().Length);
        var rules = RunRules.Load();
        var values = RunEncounterValues.Create(rules, rules.Maps[3], 9);
        var source = new RollForHonor.Domain.Combat.State.Models.CombatantId(Guid.NewGuid());
        var dice = new RandomDiceRoller(new Random(732));
        for (var index = 0; index < 40; index++)
        {
            var loot = GameLootCatalog.Roll("sentinel", source, dice, 25, values.Gold, values.Loot,
                values.Rarity, values.RarityMultiplier, 9, index);
            loot.Item.ShouldNotBeNull();
            high.Rows.Any(row => row.Id == $"{loot.Item.Rarity}.{loot.Item.Base.Id}").ShouldBeTrue();
        }

        var gold = high.Rows.Single(row => row.Id == "gold");
        gold.Cells[3].ShouldBe("46–80");
    }

    /// <summary>Native selectors refresh tables, retain choices across language changes and disable irrelevant boss equipment.</summary>
    /// <returns>Completes after optional rendered English and Ukrainian captures.</returns>
    [Test]
    public async Task NativeSelectorsRefreshWithoutChangingCatalogSnapshots()
    {
        var panel = new ReferencePanel();
        TestScene.AddChild(panel);
        var previousLocale = TranslationServer.GetLocale();
        var entries = LootReference.Create(100);
        var originalRows = entries.Single(entry => entry.Id == "loot.monster.sentinel").Table.Rows.Count;
        try
        {
            panel.Open(entries);
            var level = panel.GetNode<SpinBox>("Book/EnemyLevel");
            var equipment = panel.GetNode<OptionButton>("Book/EnemyEquipment");
            var map = panel.GetNode<OptionButton>("Book/EnemyMap");
            level.Value = 9;
            map.Select(4);
            map.EmitSignal(OptionButton.SignalName.ItemSelected, 4);
            equipment.Selected.ShouldBe(5);
            var expectedRows = 1 + GameLootCatalog.Bases.Count(entry => entry.GetProperty("loot_enabled").GetBoolean()
                && entry.GetProperty("item_level").GetInt32() <= 9) * Enum.GetValues<ItemRarity>().Length;
            panel.GetNode<ReferenceTableView>("Book/Table").VisibleRowCount.ShouldBe(expectedRows);
            panel.GetNode<RichTextLabel>("Book/Article").GetParsedText().ShouldContain("Enemy level: 9");
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                level.Value.ShouldBe(9);
                equipment.Selected.ShouldBe(5);
                map.Selected.ShouldBe(4);
                await Capture($"bestiary-{locale}.png");
            }

            panel.ShowEntry("loot.monster.boss");
            equipment.Disabled.ShouldBeTrue();
            map.Disabled.ShouldBeTrue();
            panel.GetNode<RichTextLabel>("Book/Article").GetParsedText().ShouldContain(RunRules.Load().Boss.Health.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await Capture("bestiary-boss-uk.png");
            panel.ShowEntry("loot.monster.training");
            level.Visible.ShouldBeFalse();
            entries.Single(entry => entry.Id == "loot.monster.sentinel").Table.Rows.Count.ShouldBe(originalRows);
        }
        finally
        {
            panel.Free();
            TranslationServer.SetLocale(previousLocale);
        }
    }

    private static decimal Chance(ReferenceTableRow row) => decimal.Parse(row.Cells[2].TrimEnd('%'), CultureInfo.InvariantCulture);

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_BESTIARY_CAPTURE_DIRECTORY");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
