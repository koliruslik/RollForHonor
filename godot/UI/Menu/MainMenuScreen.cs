using Godot;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Godot.UI.Common;
using System;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Godot.UI.Saves;

namespace RollForHonor.Godot.UI.Menu;

/// <summary>Connects title navigation to game sessions, settings, the performance benchmark and application exit.</summary>
public partial class MainMenuScreen : Control
{
    /// <summary>Gets or sets an isolated save directory before tree entry; empty uses the player's save folder.</summary>
    public string SavesDirectory { get; set; } = "";

    private MainMenuView _menu;
    private SettingsPanel _settings;
    private CreditsPanel _credits;
    private LoadGameWindow _loadWindow;

    /// <inheritdoc />
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        PreferencesStore.Apply(new PreferencesStore().Load());
        _menu = new MainMenuView { Name = "Menu" };
        AddChild(_menu);
        _settings = new SettingsPanel { Name = "Settings", BenchmarkAvailable = true };
        AddChild(_settings);
        _menu.StartRequested += () => GetTree().ChangeSceneToFile("res://ArenaBootstrap.tscn");
        _credits = new CreditsPanel { Name = "Credits" };
        AddChild(_credits);
        _credits.Closed += () => _menu.GetNode<Button>("Design/Credits").GrabFocus();
        _loadWindow = new LoadGameWindow { Name = "LoadWindow" };
        _menu.GetNode<Control>("Design").AddChild(_loadWindow);
        _menu.LoadRequested += () => _loadWindow.Open(SavesDirectory);
        _menu.ContinueRequested += ContinueLatest;
        _menu.SetLatestSave(RunSaveFiles.FindLatest(SavesDirectory));
        _menu.FocusStart();
        _loadWindow.LoadRequested += LoadSavedRun;
        _loadWindow.Closed += () =>
        {
            _menu.SetLatestSave(RunSaveFiles.FindLatest(SavesDirectory));
            _menu.GetNode<Button>("Design/Load").GrabFocus();
        };
        _menu.SettingsRequested += () =>
        {
            _settings.Open();
        };
        _menu.CreditsRequested += () => _credits.Open();
        _settings.BenchmarkRequested += () => GetTree().ChangeSceneToFile("res://Diagnostics/Benchmark/Benchmark.tscn");
        _menu.ExitRequested += () => GetTree().Quit();
        _settings.Closed += () =>
        {
            _menu.FocusStart();
        };
    }

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        if (_settings?.IsCapturingBinding == true)
        {
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
        {
            return;
        }

        if (_loadWindow.Visible)
        {
            _loadWindow.Close();
        }
        else if (_settings.Visible)
        {
            _settings.Close();
        }
        else if (_credits.Visible)
        {
            _credits.Close();
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    private void ContinueLatest()
    {
        var latest = RunSaveFiles.FindLatest(SavesDirectory);
        _menu.SetLatestSave(latest);
        if (latest is not null)
        {
            LoadSavedRun(latest.Slot);
        }
    }

    private void LoadSavedRun(RunSaveSlot slot)
    {
        try
        {
            RunSaveFiles.Load(GetTree(), slot, SavesDirectory);
        }
        catch (Exception error) when (RunSaveFiles.IsSaveError(error))
        {
            GD.PushWarning("Game load failed: " + error.Message);
            _loadWindow.Open(SavesDirectory);
            _loadWindow.ShowLoadError();
        }
    }
}
