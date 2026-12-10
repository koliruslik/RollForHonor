using System;
using System.Linq;
using System.Text.Json;
using RollForHonor.Godot.Gameplay.Input;
using Godot;
using RollForHonor.Godot.UI.Inventory;

namespace RollForHonor.Godot.UI.Settings;

/// <summary>Persists supported presentation preferences in user storage, separately from run saves.</summary>
public sealed class PreferencesStore
{
    private static bool _languageInitialized;
    private static readonly string TestPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
        "RollForHonor-tests-" + Guid.NewGuid().ToString("N") + ".cfg").Replace('\\', '/');
    private readonly string _path;

    /// <summary>Uses an isolated preference file; tests can supply a separate user path.</summary>
    /// <param name="path">The Godot configuration path; the default uses a process-local temporary file during native test runs.</param>
    public PreferencesStore(string path = "user://presentation.cfg")
    {
        var testRun = OS.GetCmdlineArgs().Any(value => value == "--run-tests"
            || value.StartsWith("--run-tests=", StringComparison.Ordinal));
        _path = path == "user://presentation.cfg" && testRun ? TestPath : path;
    }

    /// <summary>Reads validated settings, falling back safely when the file or individual values are invalid.</summary>
    /// <returns>Supported preferences without applying them.</returns>
    public PlayerPreferences Load()
    {
        using var config = new ConfigFile();

        if (config.Load(_path) != Error.Ok)
        {
            return PlayerPreferences.Default;
        }

        var volume = (float)Read(config, "volume", 0.8).AsDouble();
        var language = Read(config, "language", "uk").AsString();
        var cardValue = Read(config, "itemCards", "Armory").AsString();
        var cards = Enum.TryParse<ItemCardStyle>(cardValue, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : PlayerPreferences.Default.ItemCards;

        return new PlayerPreferences(Read(config, "fullscreen", false).AsBool(), Read(config, "vsync", true).AsBool(),
            float.IsFinite(volume) ? Mathf.Clamp(volume, 0, 1) : PlayerPreferences.Default.MasterVolume,
            Read(config, "enemyHealthBars", true).AsBool(), Read(config, "playerHealthBar", false).AsBool(), Read(config, "playerManaBar", false).AsBool(),
            language is "uk" or "en" ? language : PlayerPreferences.Default.Language, cards)
        {
            Presentation = ReadPresentation(Read(config, "atmosphere", "").AsString()),
            Bindings = Read(config, "bindings", "").AsString()
        };
    }

    /// <summary>Saves preferences without changing display, audio, language or item-card appearance.</summary>
    /// <param name="preferences">The validated requested values.</param>
    /// <returns>Godot's configuration save result.</returns>
    public Error Save(PlayerPreferences preferences)
    {
        using var config = new ConfigFile();
        config.SetValue("presentation", "fullscreen", preferences.Fullscreen);
        config.SetValue("presentation", "vsync", preferences.VSync);
        config.SetValue("presentation", "volume", preferences.MasterVolume);

        config.SetValue("presentation", "enemyHealthBars", preferences.EnemyHealthBars);
        config.SetValue("presentation", "playerHealthBar", preferences.PlayerHealthBar);
        config.SetValue("presentation", "playerManaBar", preferences.PlayerManaBar);
        config.SetValue("presentation", "language", preferences.Language);
        config.SetValue("presentation", "itemCards", preferences.ItemCards.ToString());

        config.SetValue("presentation", "atmosphere", JsonSerializer.Serialize(preferences.Presentation.Validated()));
        config.SetValue("presentation", "bindings", preferences.Bindings);
        return config.Save(_path);
    }

    /// <summary>Saves preferences before applying display, audio, language and cards; an unsuccessful save leaves the runtime unchanged.</summary>
    /// <param name="preferences">The validated requested values.</param>
    /// <returns>Godot's save result; Ok means both persistence and runtime application completed.</returns>
    public Error SaveAndApply(PlayerPreferences preferences)
    {
        var result = Save(preferences);

        if (result == Error.Ok)
        {
            Apply(preferences);
            TranslationServer.SetLocale(preferences.Language);
        }

        return result;
    }

    /// <summary>Initializes saved card appearance and locale once per process, preserving an explicit command-line or test locale.</summary>
    public static void InitializeLanguage()
    {
        if (_languageInitialized)
        {
            return;
        }

        _languageInitialized = true;
        var preferences = new PreferencesStore().Load();
        ItemCardAppearance.Apply(preferences.ItemCards);
        ControlBindings.Apply(preferences.Bindings);
        PresentationState.Apply(preferences.Presentation);
        var arguments = OS.GetCmdlineArgs();

        if (arguments.Any(value => value is "--language" or "-l" or "--run-tests"
            || value.StartsWith("--language=", StringComparison.Ordinal) || value.StartsWith("--run-tests=", StringComparison.Ordinal)))
        {
            return;
        }

        TranslationServer.SetLocale(preferences.Language);
    }

    /// <summary>Applies display, audio and item-card appearance without changing the locale; headless processes omit display changes.</summary>
    /// <param name="preferences">The validated settings.</param>
    public static void Apply(PlayerPreferences preferences)
    {
        ItemCardAppearance.Apply(preferences.ItemCards);
        ControlBindings.Apply(preferences.Bindings);
        PresentationState.Apply(preferences.Presentation);
        if (DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetMode(preferences.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetVsyncMode(preferences.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }

        AudioServer.SetBusVolumeDb(0, preferences.MasterVolume == 0 ? -80 : Mathf.LinearToDb(preferences.MasterVolume));
        AudioServer.SetBusMute(0, preferences.MasterVolume == 0);
    }

    private static PresentationOptions ReadPresentation(string json)
    {
        try
        {
            return (string.IsNullOrEmpty(json) ? new PresentationOptions() : JsonSerializer.Deserialize<PresentationOptions>(json) ?? new()).Validated();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static Variant Read(ConfigFile config, string key, Variant fallback)
    {
        var value = config.GetValue("presentation", key, fallback);

        return value.VariantType == fallback.VariantType ? value : fallback;
    }
}
