using Godot;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Reference;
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
    private ReferencePanel _reference;
    private InspectionStack _inspector;
    private LoadGameWindow _loadWindow;

    /// <inheritdoc />
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        PreferencesStore.Apply(new PreferencesStore().Load());
        _menu = new MainMenuView { Name = "Menu" };
        AddChild(_menu);
        _settings = new SettingsPanel { Name = "Settings" };
        AddChild(_settings);
        _menu.StartRequested += () => GetTree().ChangeSceneToFile("res://ArenaBootstrap.tscn");
        BuildReference();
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
            _inspector.Hide();
            _settings.Open();
        };
        _menu.ReferenceRequested += () => _reference.Open(ReferenceCatalog.Create());
        _menu.BenchmarkRequested += () => GetTree().ChangeSceneToFile("res://Diagnostics/Benchmark/Benchmark.tscn");
        _menu.ExitRequested += () => GetTree().Quit();
        _settings.Closed += () =>
        {
            _menu.FocusStart();
            _inspector.Visible = _inspector.Count > 0;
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
        else if (!_inspector.CloseLast())
        {
            if (!_reference.Visible)
            {
                return;
            }

            _reference.Close();
        }

        GetViewport().SetInputAsHandled();
    }

    private void BuildReference()
    {
        var root = new Control { Name = "ReferenceRoot", Theme = HonorTheme.Create() };
        AddChild(root);
        var design = UiLayout.Design(root);
        var shade = UiLayout.Place(design, new ColorRect { Name = "Shade", Color = new Color(0.01f, 0.02f, 0.025f, 0.85f), Visible = false }, new Rect2(0, 0, 1920, 1080));
        _reference = UiLayout.Place(design, new ReferencePanel { Name = "Reference" }, new Rect2(460, 90, 1000, 900));
        _reference.VisibilityChanged += () => shade.Visible = _reference.Visible;
        _inspector = new InspectionStack { Name = "Inspections" };
        design.AddChild(_inspector);
        _reference.InspectionRequested += topic => _inspector.Open(topic, design.GetLocalMousePosition() + new Vector2(18, 18));
        _reference.Closed += () =>
        {
            _inspector.Clear();
            _menu.FocusStart();
        };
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
