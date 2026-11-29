using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Configuration;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Resources.Models;
using RollForHonor.Domain.Resources.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks enabled real loot, equipped combat and localized leech presentation in the engine.</summary>
/// <param name="testScene">The active native test host.</param>
public sealed class GodotLeechTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Actual generated prefixes contribute to the same atomic hit as target damage.</summary>
    [Test]
    public void GeneratedLeechEquipmentRestoresBothResources()
    {
        var item = GeneratedRing();
        foreach (var affix in item.Affixes.Where(value => value.DefinitionId is "life-leech" or "mana-leech"))
        {
            var text = ItemInspectionTopics.FormatModifier(affix, affix.Modifiers[0], 0, true);
            var range = affix.Ranges[0];
            text.ShouldContain(FormattableString.Invariant($"[{range.Minimum * 100:0.##}/{range.Maximum * 100:0.##}]"));
        }

        var state = new InMemoryCombatState();
        var source = new CombatantId(Guid.NewGuid());
        var target = new CombatantId(Guid.NewGuid());
        state.AddStatCombatant(source, new(new StatBlock([new(new(StatType.MaxHealth), 100), new(new(StatType.MaxMana), 100)])));
        state.AddCombatant(new(target, 3, 100, 0, 0, [], []));
        state.RegisterOwnedItem(source, item);
        new EquipmentService(state).EquipItem(source, item.Id, EquipmentSlot.RingLeft);
        var actor = state.Read(source, target).Source;
        state.UpdateCombatant(new(source, 50, actor.MaxHealth, actor.Armor, actor.Evasion, actor.Resistances, [], actor.Offense));
        var impacts = new CombatImpactService(state, new CombatSnapshotBuilder(),
            new BasicAttackPipelineFactory(new DamageMultipliers(0, 1, 1, 1)), () => new RandomDiceRoller(new HitRandom()));
        var starts = new AttackInitiationService(state, new ResourceCostResolver(new AdditiveResourceCostPolicy()), new NoResourceCostModifiers(), impacts, () => TimeSpan.Zero);
        var definition = new AttackDefinition("leech-native", new(new(1, 20), 30, NaturalOutcomeShiftRules.Standard,
            [new(new(1, 2), 30, DamageType.Fire)], [], AttackTags.Melee), TimeSpan.Zero, [new(new("mana"), 50)]);
        var attack = starts.Start(Guid.NewGuid(), source, definition).Attack;
        attack.ShouldNotBeNull();
        var before = state.Read(source, target);
        attack.Resolve(target).IsCommitted.ShouldBeTrue();
        var after = state.Read(source, target);
        after.Source.Health.ShouldBe(50 + (int)Math.Ceiling(3 * before.Source.Offense.LifeLeech));
        after.SourceMana.Current.ShouldBe(before.SourceMana.Current + 3 * before.Source.Offense.ManaLeech);
        after.Target.Health.ShouldBe(0);
        after.Version.ShouldBe(before.Version + 1);
    }

    /// <summary>Small leech fractions remain visible as percentages in both UI languages with nested resource links.</summary>
    /// <returns>Completes after optional rendered proof is captured.</returns>
    [Test]
    public async Task PercentagesAndNestedTipsAreLocalized()
    {
        var locale = TranslationServer.GetLocale();
        var root = new Control { Size = new(1280, 1080) };
        TestScene.AddChild(root);
        var panel = new CharacterPanel();
        root.AddChild(panel);
        var stack = new InspectionStack();
        root.AddChild(stack);
        var stats = new StatBlock([new(new(StatType.MaxHealth), 100), new(new(StatType.MaxMana), 100), new(new(StatType.AttackSpeed), 1), new(new(StatType.LifeLeech), 0.0013m), new(new(StatType.ManaLeech), 0.01m)]);
        var actor = new CombatantSnapshot(new(Guid.NewGuid()), 100, 100, 0, 0, [], []);
        try
        {
            foreach (var language in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(language);
                panel.Refresh(stats, stats, actor, 50);
                panel.Show();
                panel.FindChild("LifeLeechValue", true, false).ShouldBeOfType<Label>().Text.ShouldBe("0.13%");
                panel.FindChild("ManaLeechValue", true, false).ShouldBeOfType<Label>().Text.ShouldBe("1%");
                ItemPresentation.Modifier(new(new(StatType.LifeLeech), StatOperation.Flat, 0.0013m)).ShouldContain("0.13%");
                ItemPresentation.CompactModifier(new(new(StatType.ManaLeech), StatOperation.Flat, 0.01m)).ShouldContain("1%");
                var life = CombatGlossary.Stat(new(StatType.LifeLeech));
                var mana = CombatGlossary.Stat(new(StatType.ManaLeech));
                life.Title.ShouldBe(language == "en" ? "Life leech" : "Викрадення здоров’я");
                mana.Title.ShouldBe(language == "en" ? "Mana leech" : "Викрадення мани");
                life.Links.Single().Open().Title.ShouldNotBe(life.Title);
                mana.Links.Single().Open().Title.ShouldNotBe(mana.Title);
                stack.Open(life, new(400, 80));
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                var directory = System.Environment.GetEnvironmentVariable("RFH_RUN_CAPTURE_DIRECTORY");
                if (!string.IsNullOrEmpty(directory) && DisplayServer.GetName() != "headless")
                {
                    await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, $"leech-{language}.png")).ShouldBe(Error.Ok);
                }
            }
        }
        finally
        {
            TranslationServer.SetLocale(locale);
            root.QueueFree();
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private static ItemInstance GeneratedRing()
    {
        var basis = GameLootCatalog.Bases.First(entry => entry.GetProperty("slot").GetString() == "ring").GetProperty("id").GetString();
        foreach (var seed in Enumerable.Range(0, 500))
        {
            var item = GameLootCatalog.CreateItem(basis, $"leech-{seed}", ItemRarity.Legendary,
                new RandomDiceRoller(new Random(seed)), occupancyPercent: 100);
            if (item.Affixes.Any(affix => affix.DefinitionId == "life-leech") && item.Affixes.Any(affix => affix.DefinitionId == "mana-leech"))
            {
                return item;
            }
        }

        throw new InvalidOperationException("Real enabled loot did not produce both leech prefixes in the deterministic seed set.");
    }

    private sealed class HitRandom : Random
    {
        /// <inheritdoc />
        public override long NextInt64(long minValue, long maxValue) => maxValue == 21 ? 10 : minValue;
    }
}
