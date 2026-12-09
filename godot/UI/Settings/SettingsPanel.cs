using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Settings;

/// <summary>Edits tabbed presentation, controls and sandbox preferences with explicit Apply and discard-on-close.</summary>
public partial class SettingsPanel : Control
{
    /// <summary>Raised after the settings overlay closes.</summary>
    public event Action Closed;
    /// <summary>Gets or sets the isolated storage path used on open and apply.</summary>
    public string PreferencesPath { get; set; } = "user://presentation.cfg";
    /// <summary>Gets whether the next keyboard or mouse input is being captured for a binding.</summary>
    public bool IsCapturingBinding => _capturing is not null;

    /// <summary>Raised when the title-screen performance benchmark is requested.</summary>
    public event Action BenchmarkRequested;
    /// <summary>Gets or sets whether this settings host permits leaving for the benchmark.</summary>
    public bool BenchmarkAvailable { get; set; }

    private OptionButton _windowMode;
    private CheckButton _vSync;
    private HSlider _volume;
    private CheckButton _enemyBars;
    private CheckButton _playerHealth;
    private CheckButton _playerMana;
    private OptionButton _language;
    private OptionButton _itemCards;
    private OptionButton _style;
    private CheckButton _atmosphere;
    private CheckButton _volumetric;
    private CheckButton _bloom;
    private CheckButton _shadows;
    private CheckButton _cheats;
    private HSlider _fog;
    private HSlider _exposure;
    private HSlider _weatherStrength;
    private OptionButton _weather;
    private HSlider _effectsDistance;
    private HSlider _weatherDistance;
    private HSlider _renderScale;
    private SpinBox _frameLimit;
    private OptionButton _antiAliasing;
    private CheckButton _groundWeather;
    private CheckButton _experimentalModels;
    private CheckButton _autoPauseMenus;
    private Label _message;
    private Label _styleDescription;
    private Control _styleSample;
    private readonly Dictionary<string, Button> _bindingButtons = new();
    private Dictionary<string, string> _bindings = new();
    private string _capturing;

    /// <inheritdoc />
    public override void _Ready()
    {
        Theme = HonorTheme.Create();
        var design = UiLayout.Design(this);
        UiLayout.Place(design, new ColorRect { Color = new(0.008f, 0.012f, 0.02f, 0.95f) }, new Rect2(0, 0, 1920, 1080));
        var panel = UiLayout.Panel(design, "Settings", new Rect2(370, 80, 1180, 920));
        UiLayout.Place(panel, UiLayout.Text(L.Text("Settings"), 36, heading: true), new Rect2(38, 22, 960, 60));
        UiLayout.Place(panel, UiLayout.CloseButton(Close), new Rect2(1096, 30, 40, 40));
        var tabs = UiLayout.Place(panel, new TabContainer { Name = "Tabs" }, new Rect2(35, 105, 1110, 650));
        var game = Page(tabs, "Game");
        _language = Choice(game, "Language", 10, "Українська", "English");
        _language.Name = "Language";
        _enemyBars = Toggle(game, "Enemy health bars", 76);
        _playerHealth = Toggle(game, "Player health bar", 142);
        _playerMana = Toggle(game, "Player mana bar", 208);
        _experimentalModels = Toggle(game, "Experimental character models", 274);
        _experimentalModels.Name = "ExperimentalModels";
        _autoPauseMenus = Toggle(game, "Auto-pause inventory and character menus", 340);
        _autoPauseMenus.Name = "AutoPauseMenus";
        var graphics = Page(tabs, "Graphics");
        var sections = UiLayout.Place(graphics, new TabContainer { Name = "GraphicsSections" }, new Rect2(0, 0, 1080, 600));
        var display = Page(sections, "Display");
        _windowMode = Choice(display, "Window mode", 10, "Windowed", "Fullscreen");
        _windowMode.Name = "WindowMode";
        _vSync = Toggle(display, "Vertical synchronization", 76);
        _renderScale = Slider(display, "3D render scale", 142, 50, 150, 5);
        _renderScale.Name = "RenderScale";
        Label(display, "Frame limit (0 = unlimited)", 208);
        _frameLimit = UiLayout.Place(display, new SpinBox { MinValue = 0, MaxValue = 240, Step = 1, Name = "FrameLimit" }, new Rect2(540, 208, 500, 48));
        _antiAliasing = Choice(display, "Anti-aliasing", 274, "Off", "FXAA", "MSAA 2x", "MSAA 4x");
        _shadows = Toggle(display, "Dynamic shadows", 340);
        var benchmark = UiLayout.Place(display, UiLayout.Button(L.Text("Benchmark"), () => BenchmarkRequested?.Invoke()), new Rect2(540, 406, 500, 48));
        benchmark.Name = "Benchmark";
        benchmark.Visible = BenchmarkAvailable;
        var post = Page(sections, "Post-processing");
        _atmosphere = Toggle(post, "Atmospheric lighting", 10);
        _fog = Slider(post, "Fog density", 76, 0, 100, 1);
        _volumetric = Toggle(post, "Volumetric fog (Forward+)", 142);
        _exposure = Slider(post, "Exposure", 208, 50, 180, 1);
        _bloom = Toggle(post, "Bloom", 274);
        var effects = Page(sections, "Effects");
        _effectsDistance = Slider(effects, "Effects draw distance", 10, 20, 150, 5, " m");
        _effectsDistance.Name = "EffectsDistance";
        _weatherDistance = Slider(effects, "Weather coverage radius", 76, 10, 75, 5, " m");
        _weatherDistance.Name = "WeatherDistance";
        _weather = Choice(effects, "Weather", 142, "Map atmosphere", "Clear", "Rain", "Ash", "Mist", "Snow");
        _weather.Name = "Weather";
        _weatherStrength = Slider(effects, "Weather intensity", 208, 0, 100, 1);
        _groundWeather = Toggle(effects, "Weather on the ground", 274);
        _groundWeather.Name = "GroundWeather";
        var sound = Page(tabs, "Sound");
        _volume = Slider(sound, "Master volume", 10, 0, 100, 1);
        _volume.Name = "Volume";
        var appearance = Page(tabs, "Interface");
        _style = Choice(appearance, "Interface style", 10, "Iron and ash", "Ember", "Moonlit");
        _style.Name = "InterfaceStyle";
        _style.ItemSelected += _ => PreviewStyle();
        _itemCards = Choice(appearance, "Item card style", 76, "Field notes", "Armory", "Reliquary");
        _itemCards.Name = "ItemCards";
        _styleDescription = UiLayout.Place(appearance, UiLayout.Text("", 20), new Rect2(20, 150, 1020, 72));
        _styleDescription.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _styleSample = UiLayout.Panel(appearance, "StylePreview", new Rect2(240, 260, 610, 230));
        UiLayout.Place(_styleSample, UiLayout.Text(L.Text("The old frontier"), 32, heading: true), new Rect2(28, 20, 550, 55));
        UiLayout.Place(_styleSample, UiLayout.Text(L.Text("Steel, silence and a fading light."), 20), new Rect2(28, 88, 550, 45));
        UiLayout.Place(_styleSample, UiLayout.Button(L.Text("Continue"), () => { }, true), new Rect2(28, 150, 550, 52));
        BuildControls(Page(tabs, "Controls"));
        var sandbox = Page(tabs, "Sandbox");
        _cheats = Toggle(sandbox, "Cheat mode", 10);
        _cheats.Name = "CheatMode";
        var note = UiLayout.Place(sandbox, UiLayout.Text(L.Text("Enables local admin tools (F3): items, stats, enemies and progression. Changes made there affect the current run and its saves."), 22), new Rect2(24, 96, 1020, 160));
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _message = UiLayout.Place(panel, UiLayout.Text("", 18, HonorTheme.Brass), new Rect2(40, 770, 1100, 52));
        _message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        UiLayout.Place(panel, UiLayout.Button(L.Text("Reset defaults"), () => SetValues(PlayerPreferences.Default)), new Rect2(40, 842, 260, 50));
        UiLayout.Place(panel, UiLayout.Button(L.Text("Back"), Close), new Rect2(700, 842, 180, 50));
        var apply = UiLayout.Place(panel, UiLayout.Button(L.Text("Apply settings"), Save, true), new Rect2(900, 842, 240, 50));
        apply.Name = "Apply";
        Hide();
    }

    /// <summary>Reloads persisted preferences; unapplied changes are discarded.</summary>
    public void Open()
    {
        SetValues(new PreferencesStore(PreferencesPath).Load());
        _language.Select(TranslationServer.GetLocale().StartsWith("uk", StringComparison.Ordinal) ? 0 : 1);
        _message.Text = "";
        Show();
    }

    /// <summary>Discards binding capture and closes without applying pending changes.</summary>
    public void Close()
    {
        _capturing = null;
        Hide();
        Closed?.Invoke();
    }

    private static Control Page(TabContainer tabs, string title)
    {
        var page = new Control { Name = title };
        tabs.AddChild(page);
        L.OnChanged(page, () => tabs.SetTabTitle(page.GetIndex(), L.Text(title)));
        return page;
    }

    private static void Label(Control page, string text, int y) =>
        UiLayout.Place(page, UiLayout.Text(L.Text(text), 22), new Rect2(24, y, 470, 48));

    private static CheckButton Toggle(Control page, string text, int y)
    {
        Label(page, text, y);
        return UiLayout.Place(page, new CheckButton(), new Rect2(540, y, 500, 48));
    }

    private static OptionButton Choice(Control page, string text, int y, params string[] choices)
    {
        Label(page, text, y);
        var option = UiLayout.Place(page, new OptionButton(), new Rect2(540, y, 500, 48));
        foreach (var choice in choices)
        {
            option.AddItem(L.Text(choice));
        }

        L.OnChanged(option, () =>
        {
            for (var index = 0; index < choices.Length; index++)
            {
                option.SetItemText(index, L.Text(choices[index]));
            }
        });
        return option;
    }

    private static HSlider Slider(Control page, string text, int y, double min, double max, double step, string suffix = "%")
    {
        Label(page, text, y);
        var slider = UiLayout.Place(page, new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step
        }, new Rect2(540, y + 6, 405, 36));
        var value = UiLayout.Place(page, UiLayout.Text("", 20, HonorTheme.Brass), new Rect2(962, y, 80, 48));
        slider.ValueChanged += number => value.Text = $"{number:0}{suffix}";
        return slider;
    }

    private void BuildControls(Control page)
    {
        var scroll = UiLayout.Place(page, new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, new Rect2(20, 10, 1050, 585));
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(rows);
        foreach (var entry in ControlBindings.Actions)
        {
            var row = new HBoxContainer();
            rows.AddChild(row);
            var label = new Label
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new(450, 48)
            };
            L.SetText(label, entry.Label);
            row.AddChild(label);
            var button = new Button
            {
                CustomMinimumSize = new(430, 48),
                Name = entry.Action
            };
            _bindingButtons[entry.Action] = button;
            button.Pressed += () =>
            {
                _capturing = entry.Action;
                _message.Text = L.Text("Press a key or mouse button. Escape cancels. Conflicts are rejected.");
            };
            row.AddChild(button);
        }
    }

    /// <inheritdoc />
    public override void _Input(InputEvent input)
    {
        if (!Visible || _capturing is null)
        {
            return;
        }

        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.PhysicalKeycode == Key.Escape)
            {
                _capturing = null;
                _message.Text = "";
                GetViewport().SetInputAsHandled();
                return;
            }

            if (key.PhysicalKeycode is Key.Ctrl or Key.Shift or Key.Alt or Key.Meta)
            {
                return;
            }

            if (key.PhysicalKeycode is Key.F3 or Key.F5 or Key.F2)
            {
                _message.Text = L.Text("This key is reserved for system commands.");
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        else if (input is not InputEventMouseButton { Pressed: true })
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        var encoded = ControlBindings.Encode(input);
        var conflict = ControlBindings.Actions.FirstOrDefault(entry => entry.Action != _capturing
            && (_bindings.TryGetValue(entry.Action, out var binding) ? binding : ControlBindings.DefaultBinding(entry.Action)) == encoded);
        if (conflict.Action is not null)
        {
            _message.Text = L.Format($"Already assigned: {L.Text(conflict.Label)}");
            return;
        }

        _bindings[_capturing] = encoded;
        _capturing = null;
        _message.Text = "";
        RefreshBindings();
    }

    private void RefreshBindings()
    {
        foreach (var entry in ControlBindings.Actions)
        {
            var encoded = _bindings.TryGetValue(entry.Action, out var value) ? value : ControlBindings.DefaultBinding(entry.Action);
            _bindingButtons[entry.Action].Text = ControlBindings.Event(encoded)?.AsText() ?? "—";
        }
    }

    private void SetValues(PlayerPreferences values)
    {
        _capturing = null;
        _bindings = ControlBindings.Decode(values.Bindings);
        RefreshBindings();
        _windowMode.Select(values.Fullscreen ? 1 : 0);
        _vSync.ButtonPressed = values.VSync;
        _volume.Value = values.MasterVolume * 100;
        _language.Select(values.Language == "uk" ? 0 : 1);
        _enemyBars.ButtonPressed = values.EnemyHealthBars;
        _playerHealth.ButtonPressed = values.PlayerHealthBar;
        _playerMana.ButtonPressed = values.PlayerManaBar;
        _itemCards.Select((int)values.ItemCards);
        var options = values.Presentation;
        _experimentalModels.ButtonPressed = options.ExperimentalModels;
        _autoPauseMenus.ButtonPressed = options.AutoPauseMenus;
        _effectsDistance.Value = options.EffectsDistance;
        _weatherDistance.Value = options.WeatherDistance;
        _renderScale.Value = options.RenderScale * 100;
        _frameLimit.Value = options.FrameLimit;
        _antiAliasing.Select(options.AntiAliasing);
        _groundWeather.ButtonPressed = options.GroundWeather;
        _atmosphere.ButtonPressed = options.Atmosphere;
        _fog.Value = options.Fog * 100;
        _volumetric.ButtonPressed = options.VolumetricFog;
        _weather.Select(options.Weather);
        _weatherStrength.Value = options.WeatherStrength * 100;
        _exposure.Value = options.Exposure * 100;
        _bloom.ButtonPressed = options.Bloom;
        _shadows.ButtonPressed = options.Shadows;
        _cheats.ButtonPressed = options.CheatMode;
        _style.Select(options.InterfaceStyle);
        PreviewStyle();
    }

    private void PreviewStyle()
    {
        _styleSample.Theme = HonorTheme.Create(_style.Selected);
        _styleDescription.Text = L.Text(new[]
        {
            "Iron and ash: neutral charcoal, aged metal, restrained serif headings.",
            "Ember: warmer stone, copper edges and softly cut corners.",
            "Moonlit: blue-black panels, silver accents and sharp borders."
        }[_style.Selected]);
        ((Panel)_styleSample).AddThemeStyleboxOverride("panel", HonorTheme.Panel(HonorTheme.StyleInk(_style.Selected), HonorTheme.StyleAccent(_style.Selected), 0));
    }

    private void Save()
    {
        _capturing = null;
        var values = new PlayerPreferences(_windowMode.Selected == 1, _vSync.ButtonPressed, (float)_volume.Value / 100,
            _enemyBars.ButtonPressed, _playerHealth.ButtonPressed, _playerMana.ButtonPressed,
            _language.Selected == 0 ? "uk" : "en", (ItemCardStyle)_itemCards.Selected)
        {
            Bindings = _bindings.Count == 0 ? "" : JsonSerializer.Serialize(_bindings),
            Presentation = new PresentationOptions
            {
                ExperimentalModels = _experimentalModels.ButtonPressed,
                AutoPauseMenus = _autoPauseMenus.ButtonPressed,
                EffectsDistance = (float)_effectsDistance.Value,
                WeatherDistance = (float)_weatherDistance.Value,
                RenderScale = (float)_renderScale.Value / 100,
                FrameLimit = (int)_frameLimit.Value,
                AntiAliasing = _antiAliasing.Selected,
                GroundWeather = _groundWeather.ButtonPressed,
                Atmosphere = _atmosphere.ButtonPressed,
                Fog = (float)_fog.Value / 100,
                VolumetricFog = _volumetric.ButtonPressed,
                Weather = _weather.Selected,
                WeatherStrength = (float)_weatherStrength.Value / 100,
                Exposure = (float)_exposure.Value / 100,
                Bloom = _bloom.ButtonPressed,
                Shadows = _shadows.ButtonPressed,
                CheatMode = _cheats.ButtonPressed,
                InterfaceStyle = _style.Selected
            }
        };
        L.SetText(_message, new PreferencesStore(PreferencesPath).SaveAndApply(values) == Error.Ok
            ? L.Text("Settings saved.") : L.Text("Settings could not be saved. Please try again."));
    }
}
