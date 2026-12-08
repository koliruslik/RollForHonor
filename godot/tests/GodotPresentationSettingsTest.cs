using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Admin;
using RollForHonor.Godot.UI.Menu;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises settings persistence, staged rebinding, cheat gating and catalog filters in the engine.</summary>
public sealed class GodotPresentationSettingsTest : TestClass
{
    /// <summary>Connects the native test host.</summary>
    /// <param name="testScene">The running test scene.</param>
    public GodotPresentationSettingsTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Binding capture rejects conflicts, applies only on save and discards pending edits.</summary>
    [Test]
    public void BindingDraftAndPresentationRoundTrip()
    {
        var path = $"res://.godot/presentation-test-{Guid.NewGuid():N}.cfg";
        var old = PresentationState.Current;
        var oldLocale = TranslationServer.GetLocale();
        var oldBindings = InputMap.ActionGetEvents("arena_forward").ToArray();
        var settings = new SettingsPanel { PreferencesPath = path };
        TestScene.AddChild(settings);
        try
        {
            settings.Open();
            var binding = (Button)settings.FindChild("arena_forward", true, false);
            binding.EmitSignal(BaseButton.SignalName.Pressed);
            settings._Input(new InputEventKey { PhysicalKeycode = Key.A, Pressed = true });
            settings.IsCapturingBinding.ShouldBeTrue();
            settings._Input(new InputEventKey { PhysicalKeycode = Key.J, Pressed = true });
            settings.IsCapturingBinding.ShouldBeFalse();
            InputMap.ActionGetEvents("arena_forward").OfType<InputEventKey>().Any(key => key.PhysicalKeycode == Key.J).ShouldBeFalse();
            settings.Close();
            settings.Open();
            binding.Text.ShouldNotContain("J");
            binding.EmitSignal(BaseButton.SignalName.Pressed);
            settings._Input(new InputEventKey { PhysicalKeycode = Key.J, Pressed = true });
            ((CheckButton)settings.FindChild("CheatMode", true, false)).ButtonPressed = true;
            settings.GetNode<Button>("Design/Settings/Apply").EmitSignal(BaseButton.SignalName.Pressed);
            InputMap.ActionGetEvents("arena_forward").OfType<InputEventKey>().Single().PhysicalKeycode.ShouldBe(Key.J);
            var loaded = new PreferencesStore(path).Load();
            loaded.Presentation.CheatMode.ShouldBeTrue();
            loaded.Bindings.ShouldContain("arena_forward");
            AdminAccess.Allowed.ShouldBeTrue();
            ControlBindings.Decode("invalid-json").ShouldBeEmpty();
            ControlBindings.Decode("{\"arena_forward\":null}").ShouldBeEmpty();
            new PresentationOptions { Fog = float.NaN, Exposure = 20, Weather = 90 }.Validated().Exposure.ShouldBe(1.8f);
        }
        finally
        {
            settings.Free();
            PresentationState.Apply(old);
            TranslationServer.SetLocale(oldLocale);
            ControlBindings.Apply("");
            InputMap.ActionEraseEvents("arena_forward");
            foreach (var input in oldBindings)
            {
                InputMap.ActionAddEvent("arena_forward", input);
            }

            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        }
    }

    /// <summary>Admin access follows cheat mode; search and slot filters keep the creator selection valid.</summary>
    [Test]
    public void CheatGateAndCatalogFiltering()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var previous = PresentationState.Current;
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        try
        {
            var admin = (AdminPanel)arena.FindChild("Admin", true, false);
            PresentationState.Apply(previous with { CheatMode = false });
            admin.Open();
            admin.Visible.ShouldBeFalse();
            PresentationState.Apply(previous with { CheatMode = true });
            admin.Open();
            admin.Visible.ShouldBeTrue();
            var editor = admin.GetNode<AdminItemEditor>("Panel/Tabs/Items/ItemBuilder");
            var choices = editor.GetNode<OptionButton>("Item");
            var total = choices.ItemCount;
            var wanted = GameLootCatalog.Bases.First(entry => entry.GetProperty("catalog_visible").GetBoolean() && entry.GetProperty("released").GetBoolean()).GetProperty("id").GetString();
            editor.GetNode<LineEdit>("Search").Text = wanted;
            editor.GetNode<LineEdit>("Search").EmitSignal(LineEdit.SignalName.TextChanged, wanted);
            choices.ItemCount.ShouldBe(1);
            editor.GetNode<LineEdit>("Search").Text = "no-such-item";
            editor.GetNode<LineEdit>("Search").EmitSignal(LineEdit.SignalName.TextChanged, "no-such-item");
            choices.ItemCount.ShouldBe(0);
            editor.GetNode<Button>("Apply").Disabled.ShouldBeTrue();
            editor.GetNode<LineEdit>("Search").Text = "";
            editor.GetNode<LineEdit>("Search").EmitSignal(LineEdit.SignalName.TextChanged, "");
            choices.ItemCount.ShouldBe(total);
            var filter = editor.GetNode<OptionButton>("SlotFilter");
            filter.Select(1);
            filter.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
            choices.ItemCount.ShouldBeLessThan(total);
            choices.ItemCount.ShouldBeGreaterThan(0);
            PresentationState.Apply(previous with { CheatMode = false });
            admin.Visible.ShouldBeFalse();
            arena.GetNode<WorldEnvironment>("WorldEnvironment").Environment.GlowEnabled.ShouldBe(previous.Bloom);
        }
        finally
        {
            arena.Free();
            PresentationState.Apply(previous);
        }
    }

    /// <summary>Atmosphere switches affect native fog and lights while the player lantern avoids self-shadowing.</summary>
    /// <returns>Completes after native environment updates and an optional arena capture.</returns>
    [Test]
    public async Task AtmosphereOptionsUpdateNativeEnvironment()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var previous = PresentationState.Current;
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        try
        {
            var environment = arena.GetNode<WorldEnvironment>("WorldEnvironment").Environment;
            PresentationState.Apply(previous with { Fog = 0, Bloom = false, Shadows = false });
            environment.FogEnabled.ShouldBeFalse();
            environment.VolumetricFogEnabled.ShouldBeFalse();
            environment.GlowEnabled.ShouldBeFalse();
            arena.GetNode<DirectionalLight3D>("Sun").ShadowEnabled.ShouldBeFalse();
            PresentationState.Apply(previous with { Weather = 2, Fog = 0.65f });
            environment.FogEnabled.ShouldBeTrue();
            arena.GetNode<AtmosphereRig>("Atmosphere").GetNode<GpuParticles3D>("Weather").Emitting.ShouldBeTrue();
            arena.Player.GetNode<OmniLight3D>("PlayerLantern").ShadowEnabled.ShouldBeFalse();
            var before = PresentationState.Current;
            new PreferencesStore("res://.godot/nonexistent-directory/preferences.cfg").SaveAndApply(PlayerPreferences.Default).ShouldNotBe(Error.Ok);
            PresentationState.Current.ShouldBe(before);
            await Capture("arena-staged.png");
        }
        finally
        {
            arena.Free();
            PresentationState.Apply(previous);
        }
    }

    /// <summary>Captures the new menu and tabbed appearance previews when a local screenshot directory is supplied.</summary>
    /// <returns>Completes after the rendered frames and optional captures.</returns>
    [Test]
    [Timeout(30_000)]
    public async Task MenuAndSettingsFitTheViewport()
    {
        var previous = PresentationState.Current;
        var menu = new MainMenuView();
        TestScene.AddChild(menu);
        var settings = new SettingsPanel { PreferencesPath = "res://.godot/preview-unsaved.cfg" };
        TestScene.AddChild(settings);
        try
        {
            await Capture("menu.png");
            settings.Open();
            await Capture("settings-game.png");
            var tabs = settings.GetNode<TabContainer>("Design/Settings/Tabs");
            tabs.CurrentTab = 1;
            await Capture("settings-graphics.png");
            var sections = settings.GetNode<TabContainer>("Design/Settings/Tabs/Graphics/GraphicsSections");
            sections.CurrentTab = 1;
            await Capture("settings-post-processing.png");
            sections.CurrentTab = 2;
            await Capture("settings-effects.png");
            tabs.CurrentTab = 3;
            var styles = (OptionButton)settings.FindChild("InterfaceStyle", true, false);
            for (var index = 0; index < 3; index++)
            {
                styles.Select(index);
                styles.EmitSignal(OptionButton.SignalName.ItemSelected, (long)index);
                await Capture($"style-{index}.png");
            }

            settings.GetNode<Control>("Design/Settings").GetRect().End.Y.ShouldBeLessThanOrEqualTo(1080);
        }
        finally
        {
            settings.Free();
            menu.Free();
            PresentationState.Apply(previous);
        }
    }

    private async Task Capture(string name)
    {
        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        var folder = OS.GetEnvironment("RFH_ATMOSPHERE_CAPTURES");
        if (!string.IsNullOrEmpty(folder) && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(folder.PathJoin(name));
        }
    }
}
