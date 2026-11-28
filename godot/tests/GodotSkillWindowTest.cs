using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.CombatDemo;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Stats;
using RollForHonor.Godot.Gameplay.Targeting;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Skills;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises the skill browser, received-damage status presentation and shared enemy weapon execution.</summary>
/// <param name="testScene">Running engine test host.</param>
public sealed class GodotSkillWindowTest(Node testScene) : TestClass(testScene)
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>The browser opens from K, shows data-driven descriptions and unaffordable upgrades, and restores pause on close.</summary>
    /// <returns>Completes after EN/UK browser layouts are rendered when capture is enabled.</returns>
    [Test]
    public async Task BrowserShowsAllTemplatesAndFutureUpgradeDirections()
    {
        var arena = Create();
        try
        {
            await Frames(3);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            var design = hud.GetNode<Control>("Root/Design");
            var bar = design.GetNode<Control>("ActionBar");
            var opener = design.GetNode<Button>("SkillsButton");
            var names = new[] { "InventoryButton", "CharacterButton", "SkillsButton", "UpgradeItemsButton", "ReferenceButton", "MenuButton" };
            var navigation = names.Select(name => design.GetNode<Button>(name)).ToArray();
            navigation.All(button => button.Size == new Vector2(64, 64)).ShouldBeTrue();
            navigation.Select(button => button.Position.Y).Distinct().Count().ShouldBe(1);
            navigation.Select(button => button.GetNode<TextureRect>("Icon").Texture.ResourcePath).Distinct().Count().ShouldBe(names.Length);
            navigation.All(button => button.Text.Length == 0 && button.GetNode<Label>("Binding").Text.Length > 0).ShouldBeTrue();
            navigation.Where(button => button.GetGlobalRect().Intersects(bar.GetGlobalRect())).ShouldBeEmpty(
                $"Viewport {TestScene.GetViewport().GetVisibleRect()}; design {design.Size}; bar {bar.GetGlobalRect()}; navigation {string.Join(", ", navigation.Select(button => $"{button.Name}: {button.GetGlobalRect()}"))}");
            design.GetNode<Label>("InventoryButton/Binding").Text.ShouldBe("I");
            design.GetNode<Label>("CharacterButton/Binding").Text.ShouldBe("C");
            design.GetNode<Label>("SkillsButton/Binding").Text.ShouldBe("K");
            design.GetNode<Label>("UpgradeItemsButton/Binding").Text.ShouldBe("U");
            design.GetNode<Label>("ReferenceButton/Binding").Text.ShouldBe("H");
            design.GetNode<Label>("MenuButton/Binding").Text.ShouldBe("Esc");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.U, Pressed = true });
            design.GetNode<Control>("ItemUpgrades").Visible.ShouldBeTrue();
            hud._Input(new InputEventKey { PhysicalKeycode = Key.U, Pressed = true });
            design.GetNode<Control>("ItemUpgrades").Visible.ShouldBeFalse();
            hud.ToggleInventory();
            opener.GetGlobalRect().Intersects(bar.GetGlobalRect()).ShouldBeFalse();
            bar.GetNodeOrNull<Button>("SkillsButton").ShouldBeNull();
            foreach (var index in new[] { 2, 3 })
            {
                var locked = bar.GetNode<Button>($"LockedSkill{index}");
                locked.Disabled.ShouldBeTrue();
                locked.GetNode<TextureRect>("Icon").Texture.ResourcePath.ShouldBe("res://UI/Assets/lock.svg");
            }

            opener.EmitSignal(Button.SignalName.Pressed);
            var browser = design.GetNode<WeaponSkillsWindow>("Skills");
            browser.Visible.ShouldBeTrue();
            browser.Close();
            hud._Input(new InputEventKey { PhysicalKeycode = Key.K, Pressed = true });
            var window = hud.GetNode<WeaponSkillsWindow>("Root/Design/Skills");
            window.Visible.ShouldBeTrue();
            TestScene.GetTree().Paused.ShouldBeTrue();
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                foreach (var template in WeaponSkillCatalog.All)
                {
                    window.SelectBranch(template.Branch);
                    await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                    var labels = Text(window);
                    labels.ShouldContain(locale == "en" ? template.SecondaryName : template.Branch == "bow"
                        ? "Відскок із пострілом" : template.Branch == "sword" ? "Ривок з ударом" : "Ланцюгова блискавка");
                    var upgrades = window.FindChildren("Upgrade", "Button", true, false)
                        .Cast<Button>()
                        .ToArray();
                    upgrades.Length.ShouldBe(2);
                    upgrades.All(button => button.Disabled).ShouldBeTrue();
                    if (template.Branch == "bow")
                    {
                        labels.ShouldContain("20");
                        labels.ShouldContain(locale == "en" ? "5 percentage points" : "5 відсоткових пунктів");
                    }

                    await Capture($"skills-{template.Branch}-{locale}.png");
                }
            }

            hud._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            window.Visible.ShouldBeFalse();
            TestScene.GetTree().Paused.ShouldBeFalse();
            TestScene.GetTree().Paused = true;
            hud.ToggleSkills();
            window.Close();
            TestScene.GetTree().Paused.ShouldBeTrue();
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            TranslationServer.SetLocale("en");
            arena.Free();
        }
    }

    /// <summary>The browser shows independent earned skill points after attribute allocation, localization and reopening.</summary>
    /// <returns>Completes after both localized skill-point headers have been rendered.</returns>
    [Test]
    public async Task BrowserShowsIndependentSkillPoints()
    {
        var arena = Create();
        var previousLocale = TranslationServer.GetLocale();

        try
        {
            await Frames(3);
            var owner = arena.Player.CombatantId;
            var state = Runtime.CombatState;
            var profile = state.ReadEquipment(owner).NonEquipmentProfile;
            state.UpdateNonEquipmentStats(owner, new(profile.BaseValues.With(new(StatType.CharacterLevel), 10), profile.Modifiers));
            state.TryAllocateAttribute(owner, state.ReadAttributeAdvancement(owner).Version, StatType.Strength).ShouldBeTrue();
            var hud = arena.GetNode<ArenaHud>("Presentation");
            var window = hud.GetNode<WeaponSkillsWindow>("Root/Design/Skills");
            hud.ToggleSkills();

            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                window.GetNode<Label>("SkillPoints").Text.ShouldBe(locale == "en" ? "Skill points: 9" : "Очки навичок: 9");
                await Capture($"skill-points-{locale}.png");
            }

            window.Close();
            hud.ToggleSkills();
            state.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(9);
            state.ReadAttributeAdvancement(owner).Budget.AvailablePoints.ShouldBe(17);
            window.Close();
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            TranslationServer.SetLocale(previousLocale);
            arena.Free();
        }
    }

    /// <summary>Bow, sword and wand primaries execute on the enemy actor with the same templates used by the player.</summary>
    /// <returns>Completes after all three enemy weapons produce a committed physical contact.</returns>
    [Test]
    public async Task EnemyActorsReuseEveryWeaponTemplate()
    {
        foreach (var template in WeaponSkillCatalog.All)
        {
            var arena = Create();
            try
            {
                var enemy = arena.Opponent;
                enemy.GlobalPosition = arena.Player.GlobalPosition + Vector3.Forward * 2;
                var skills = enemy.GetRequiredComponent<WeaponSkills>();
                skills.Configure(() => null, () => 1, Runtime.CombatState, template.Branch, canHit: body => body is Player);
                ReferenceEquals(skills.Template, template).ShouldBeTrue();
                if (template.Branch == "sword")
                {
                    enemy.GetRequiredComponent<ProjectileAttack>().LaunchCompleted += _ => skills.Configure(() => null,
                        () => 1, Runtime.CombatState, "wand", canHit: body => body is Player);
                }

                var commits = 0;
                enemy.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, _, _) => commits += contact.Impact?.IsCommitted == true ? 1 : 0;
                await Frames(3);
                enemy.GetRequiredComponent<ProjectileAttack>().RequestAttack(arena.Player.AimPoint).Status.ShouldBe(template.Branch == "wand" ? AttackStartStatus.Charging : AttackStartStatus.Started);
                await Frames(template.Branch == "wand" ? 100 : 35);
                commits.ShouldBe(1);
            }
            finally
            {
                arena.Free();
            }
        }
    }

    /// <summary>An opted-in enemy controller casts the shared lightning skill without hitting an excluded nearby body.</summary>
    /// <returns>Completes after native enemy decisions launch secondary and primary attacks.</returns>
    [Test]
    public async Task EnemyControllerCanChooseSharedSecondaryWithTargetFilter()
    {
        var arena = Create();
        try
        {
            var enemy = arena.Opponent;
            enemy.GlobalPosition = arena.Player.GlobalPosition + Vector3.Forward * 3;
            var neutral = GD.Load<PackedScene>("res://Arena/TrainingTarget.tscn").Instantiate<DemoCombatant>();
            neutral.Position = arena.Player.GlobalPosition + Vector3.Right * 2;
            arena.AddChild(neutral);
            Runtime.CombatState.AddCombatant(new(neutral.CombatantId, 100, 100, 0, 0, [], []));
            var skills = enemy.GetRequiredComponent<WeaponSkills>();
            skills.Configure(() => null, () => 1, Runtime.CombatState, "wand", canHit: body => body is Player);
            var casts = 0;
            enemy.GetRequiredComponent<ProjectileAttack>().LaunchCompleted += result =>
            {
                if (result.Attack is { } attack && !attack.Attack.Tags.HasFlag(AttackTags.Projectile))
                {
                    casts++;
                }
            };
            enemy.Controls.UseSecondarySkills = true;
            enemy.Controls.ThinkingEnabled = true;
            await Frames(20);
            casts.ShouldBe(1);
            Runtime.CombatState.ReadForStart(enemy.CombatantId, WeaponSkills.SecondaryKey, Guid.NewGuid()).Resources.Single().Amount.ShouldBe(0);
            Runtime.CombatState.Read(enemy.CombatantId, neutral.CombatantId).Target.Health.ShouldBe(100);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Actual retreating-shot hits expose the target, pause freezes expiry, and unpaused game time removes the icon and status.</summary>
    /// <returns>Completes after a real hit, browser pause and five-second game-time expiry.</returns>
    [Test]
    public async Task RetreatingShotShowsAndExpiresExposedStatus()
    {
        var arena = Create();
        try
        {
            var target = arena.GetNode<DemoCombatant>("Targets/CourtyardTarget");
            target.Position = arena.Player.Position + Vector3.Forward * 5;
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            await Frames(3);
            for (var attempt = 0; attempt < 8 && !Effects().Any(effect => effect.Definition is DamageTakenEffectDefinition); attempt++)
            {
                Runtime._Process(4.1);
                var start = skills.RequestSecondary(target.AimPoint);
                start.Status.ShouldBe(AttackStartStatus.Started);
                for (var frame = 0; frame < 150 && start.Attack.IsActive; frame++)
                {
                    await Frames(1);
                }
            }

            var effect = Effects().Single(effect => effect.Definition is DamageTakenEffectDefinition);
            var definition = (DamageTakenEffectDefinition)effect.Definition;
            definition.Increase.ShouldBe(0.2m);
            definition.Duration.ShouldBe(TimeSpan.FromSeconds(5));
            arena.Player.GetRequiredComponent<CombatAwareness>().Selection.Select(target.CombatantId);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            var icon = hud.GetNode<Button>("Root/Design/Enemy/Statuses/Exposed");
            icon.Visible.ShouldBeTrue();
            icon.TooltipText.ShouldContain("20");
            await Capture("exposed-target.png");
            hud.ToggleSkills();
            var time = Runtime.GameTime;
            Runtime._Process(10);
            Runtime.GameTime.ShouldBe(time);
            arena._PhysicsProcess(0);
            Effects().ShouldContain(effect);
            hud.GetNode<WeaponSkillsWindow>("Root/Design/Skills").Close();
            var hp = Runtime.CombatState.Read(arena.Player.CombatantId, target.CombatantId).Target.Health;
            Runtime._Process(5.1);
            arena._PhysicsProcess(0);
            Effects().ShouldNotContain(effect);
            Runtime.CombatState.Read(arena.Player.CombatantId, target.CombatantId).Target.Health.ShouldBe(hp);
            hud._Process(0);
            icon.Visible.ShouldBeFalse();

            System.Collections.Generic.IReadOnlyList<CombatEffectSnapshot> Effects() => Runtime.CombatState.Read(arena.Player.CombatantId, target.CombatantId).Target.Effects;
        }
        finally
        {
            arena.Free();
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena.tscn").Instantiate<GreyboxArena>();
        arena.GetNode<Enemy>("Sentinel").GetNode<ActorStats>("Stats").Definition = new ActorStatDefinition { MaxHealth = 100, MaxMana = 100 };
        Runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;
        return arena;
    }

    private static string Text(Node window) => string.Join("\n", window.FindChildren("*", "Label", true, false)
        .Cast<Label>()
        .Select(label => label.Text));

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_SKILL_WINDOW_CAPTURE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name)).ShouldBe(Error.Ok);
        }
    }
}
