using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Content.Progression;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Admin;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Skills;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises live administrative progression, localized level notices and versioned skill spending.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotSkillProgressionTest(Node testScene) : TestClass(testScene)
{
    private UI.Settings.PresentationOptions _previousPresentation;

    /// <summary>Enables explicitly requested sandbox access for this suite.</summary>
    [SetupAll]
    public void EnableSandboxTools()
    {
        _previousPresentation = UI.Settings.PresentationState.Current;
        UI.Settings.PresentationState.Apply(_previousPresentation with { CheatMode = true });
    }

    /// <summary>Restores the prior sandbox permission after the suite.</summary>
    [CleanupAll]
    public void RestoreSandboxAccess() => UI.Settings.PresentationState.Apply(_previousPresentation);

    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>Administrative buttons change their own resource and ordinary level awards drive a localized banner.</summary>
    /// <returns>Completes after EN/UK admin and level-up layouts are rendered.</returns>
    [Test]
    public async Task AdminActionsStaySeparateAndAnnounceLevelAwards()
    {
        var arena = Create();
        try
        {
            await Frames(3);
            var state = Runtime.CombatState;
            var owner = arena.Player.CombatantId;
            var hud = arena.GetNode<ArenaHud>("Presentation");
            var notice = hud.GetNode<LevelUpNotice>("Root/Design/LevelUpNotice");
            notice.Visible.ShouldBeFalse();
            var admin = hud.GetNode<AdminPanel>("Root/Design/Admin");
            admin.Open();
            admin.GetNode<TabContainer>("Panel/Tabs").CurrentTab = 4;
            var page = admin.GetNode<Control>("Panel/Tabs/Progression");
            var balance = state.ReadGoldWallet(owner).Balance;
            page.GetNode<SpinBox>("GoldAmount").Value = 250;
            page.GetNode<Button>("AddGold").EmitSignal(Button.SignalName.Pressed);
            state.ReadGoldWallet(owner).Balance.ShouldBe(balance + 250);
            state.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(0);
            page.GetNode<SpinBox>("ExperienceAmount").Value = 50;
            page.GetNode<Button>("AddExperience").EmitSignal(Button.SignalName.Pressed);
            state.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(50);
            state.ReadGoldWallet(owner).Balance.ShouldBe(balance + 250);
            var toggle = page.GetNode<CheckButton>("InfiniteGold");
            toggle.ButtonPressed = true;
            state.ReadGoldWallet(owner).Infinite.ShouldBeTrue();
            page.GetNode<Button>("RaiseLevel").EmitSignal(Button.SignalName.Pressed);
            state.ReadExperience(owner, ExperienceContent.Curve).Level.ShouldBe(2);
            state.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(100);
            state.ReadAttributeAdvancement(owner).Budget.AvailablePoints.ShouldBe(2);
            state.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(1);
            hud._Process(0);
            notice.Visible.ShouldBeFalse();
            TestScene.GetTree().Paused.ShouldBeTrue();
            notice.GetNode<Label>("Level").Text.ShouldBe("Level 2");
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                await Frames(2);
                notice.GetNode<Label>("Level").Text.ShouldBe(locale == "en" ? "Level 2" : "Рівень 2");
                await Capture($"admin-{locale}");
                admin.Hide();
                hud._Process(0);
                notice.Visible.ShouldBeTrue();
                TestScene.GetTree().Paused.ShouldBeFalse();
                await Capture($"level-up-{locale}");
                admin.Show();
            }

            toggle.ButtonPressed = false;
            state.ReadGoldWallet(owner).Infinite.ShouldBeFalse();
            state.ReadGoldWallet(owner).Balance.ShouldBe(balance + 250);
            state.AddAdminExperience(owner, 10_000, ExperienceContent.Curve);
            await Frames(2);
            admin._Process(0);
            hud._Process(0);
            page.GetNode<Button>("RaiseLevel").Disabled.ShouldBeTrue();
            notice.GetNode<Label>("Level").Text.ShouldBe("Рівень 10");
            hud.ToggleSkills();
            await Frames(2);
            hud._Process(0);
            notice.Visible.ShouldBeFalse();
            var now = Runtime.GameTime;
            Runtime._Process(10);
            Runtime.GameTime.ShouldBe(now);
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            TranslationServer.SetLocale("en");
            arena.Free();
        }
    }

    /// <summary>Buttons reject stale views, spend one point, cap ranks and expose actual upgraded execution templates.</summary>
    /// <returns>Completes after all three rank paths and localized browser layouts are inspected.</returns>
    [Test]
    public async Task SkillButtonsSpendPointsAndRankTheExecutionTemplates()
    {
        var arena = Create();
        try
        {
            await Frames(3);
            var state = Runtime.CombatState;
            var owner = arena.Player.CombatantId;
            state.AddAdminExperience(owner, 4500, ExperienceContent.Curve);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud.ToggleSkills();
            var window = hud.GetNode<WeaponSkillsWindow>("Root/Design/Skills");
            state.AddAdminGold(owner, 1);
            Upgrade().EmitSignal(Button.SignalName.Pressed);
            state.ReadSkillAdvancement(owner).Budget.GetRank("bow").ShouldBe(1);
            for (var rank = 2; rank <= 5; rank++)
            {
                Upgrade().Disabled.ShouldBeFalse();
                Upgrade().EmitSignal(Button.SignalName.Pressed);
                state.ReadSkillAdvancement(owner).Budget.GetRank("bow").ShouldBe(rank);
            }

            Upgrade().Disabled.ShouldBeTrue();
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            skills.Template.Parameters.GetProperty("damageTakenIncrease").GetDecimal().ShouldBe(0.4m);
            skills.Template.Parameters.GetProperty("distance").GetDouble().ShouldBe(4.2);
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                await Frames(2);
                await Capture($"skill-rank-{locale}");
            }

            window.SelectBranch("sword");
            for (var rank = 2; rank <= 5; rank++)
            {
                Upgrade().EmitSignal(Button.SignalName.Pressed);
            }

            WeaponSkillCatalog.Get("sword", 5).Parameters.GetProperty("distance").GetDouble().ShouldBe(6);
            window.SelectBranch("wand");
            Upgrade().EmitSignal(Button.SignalName.Pressed);
            state.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(0);
            state.ReadSkillAdvancement(owner).Budget.GetRank("wand").ShouldBe(2);
            WeaponSkillCatalog.Get("wand", 2).Parameters.GetProperty("targets").GetInt32().ShouldBe(5);
            WeaponSkillCatalog.Get("wand", 2).Parameters.GetProperty("range").GetDouble().ShouldBe(14.5);
            WeaponSkillCatalog.Get("wand", 2).Parameters.GetProperty("jumpRange").GetDouble().ShouldBe(5.25);
            var wandMaximum = WeaponSkillCatalog.Get("wand", 5);
            wandMaximum.Parameters.GetProperty("range").GetDouble().ShouldBe(16);
            wandMaximum.Parameters.GetProperty("jumpRange").GetDouble().ShouldBe(6);
            var rows = window.GetNode<VBoxContainer>("SkillScroll/Cards/Secondary/Rows");
            foreach (var name in new[] { "InitialRange", "JumpRange", "Jumps" })
            {
                rows.GetNode<Label>(name).GetThemeColor("font_color").ShouldBe(new Color("91cba5"));
            }

            window.GetNode<ScrollContainer>("SkillScroll").ScrollVertical = 180;
            await Frames(2);
            await Capture("wand-scaled-uk");
            Upgrade().Disabled.ShouldBeTrue();
            window.GetNode<Button>("SkillScroll/Cards/Secondary/Rows/Refund").EmitSignal(Button.SignalName.Pressed);
            state.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(1);
            state.ReadSkillAdvancement(owner).Budget.GetRank("wand").ShouldBe(1);
            window.GetNode<Button>("SkillScroll/Cards/Secondary/Rows/Refund").Disabled.ShouldBeTrue();
            window.SelectBranch("bow");
            state.AddAdminGold(owner, 1);
            window.GetNode<Button>("SkillScroll/Cards/Secondary/Rows/Refund").EmitSignal(Button.SignalName.Pressed);
            state.ReadSkillAdvancement(owner).Budget.GetRank("bow").ShouldBe(5);
            window.GetNode<Button>("SkillScroll/Cards/Secondary/Rows/Refund").EmitSignal(Button.SignalName.Pressed);
            state.ReadSkillAdvancement(owner).Budget.GetRank("bow").ShouldBe(4);
            state.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(2);
            state.ReadAttributeAdvancement(owner).Budget.AvailablePoints.ShouldBe(18);
            window.Close();
            hud.ToggleSkills();
            state.ReadSkillAdvancement(owner).Budget.GetRank("bow").ShouldBe(4);

            Button Upgrade() => window.GetNode<Button>("SkillScroll/Cards/Secondary/Rows/Upgrade");
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            TranslationServer.SetLocale("en");
            arena.Free();
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RoundArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.RoundsEnabled = false;
        arena.Player.Controls.HardwareInput = false;
        foreach (var enemy in arena.Enemies)
        {
            enemy.Controls.ThinkingEnabled = false;
        }

        return arena;
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_SKILL_PROGRESSION_CAPTURE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name + ".png")).ShouldBe(Error.Ok);
        }
    }
}
