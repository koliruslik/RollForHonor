using System;
using Godot;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Menu;

/// <summary>Draws the styled title screen and exposes navigation intent without changing scenes itself.</summary>
public partial class MainMenuView : Control
{
    /// <summary>Raised when the player resumes the most recent valid save.</summary>
    public event Action ContinueRequested;

    private Button _continue;
    private Label _lastJourney;
    private ShaderMaterial _background;
    internal string BackgroundTheme { get; private set; } = "courtyard";

    /// <summary>Raised when the player starts a fresh arena session.</summary>
    public event Action StartRequested;

    /// <summary>Raised when the player opens the shared list of saved sessions.</summary>
    public event Action LoadRequested;

    /// <summary>Raised when presentation settings are requested.</summary>
    public event Action SettingsRequested;

    /// <summary>Raised when the shared game reference is requested.</summary>
    public event Action ReferenceRequested;

    /// <summary>Raised when the player opens the isolated performance benchmark.</summary>
    public event Action BenchmarkRequested;

    /// <summary>Raised when the player requests application exit.</summary>
    public event Action ExitRequested;

    /// <inheritdoc />
    public override void _Ready()
    {
        Theme = HonorTheme.Create();
        var design = UiLayout.Design(this);
        _background = new ShaderMaterial { Shader = GD.Load<Shader>("res://UI/Common/menu-atmosphere.gdshader") };
        var backdrop = new ColorRect
        {
            Material = _background,
            MouseFilter = MouseFilterEnum.Ignore
        };
        UiLayout.Place(design, backdrop, new Rect2(0, 0, 1920, 1080));
        BuildIdentity(design);
        UiLayout.Place(design, UiLayout.Text(L.Text("Beyond the last light."), 22, HonorTheme.Muted, true), new Rect2(130, 452, 750, 50));
        BuildNavigation(design);
        BuildFooter(design);
        SetLatestSave(null);
    }

    /// <summary>Restores keyboard focus after a child overlay closes.</summary>
    public void FocusStart()
    {
        if (_continue is { Disabled: false })
        {
            _continue.GrabFocus();
        }
        else
        {
            GetNode<Button>("Design/Start").GrabFocus();
        }
    }

    internal void SetLatestSave(LatestRunSave latest)
    {
        _continue.Disabled = latest is null;
        BackgroundTheme = latest?.Theme ?? "courtyard";
        _background.SetShaderParameter("map_theme", BackgroundTheme switch { "crossing" => 1, "barricades" => 2, "boss" => 3, _ => 0 });
        _background.SetShaderParameter("darkness", latest?.Darkness ?? false);
        if (latest is not null)
        {
            var text = L.Format($"{L.Text(latest.MapName)}\nMap {latest.Depth}/6 · Wave {latest.Wave}/{latest.WaveCount}");
            L.SetText(_lastJourney, text);
            _continue.TooltipText = text;
        }
        else
        {
            L.SetText(_lastJourney, L.Text("THE ASHEN COURT"));
            _continue.TooltipText = L.Text("No saved runs yet.");
        }
    }

    private static void BuildIdentity(Control design)
    {
        UiLayout.Place(design, UiLayout.Text("ROLL FOR HONOR", 16, HonorTheme.Muted), new Rect2(128, 96, 560, 32));

        UiLayout.Divider(design, new Rect2(128, 160, 496, 1));
        UiLayout.Place(design, UiLayout.Text("ROLL", 88, heading: true), new Rect2(122, 225, 650, 112));
        UiLayout.Place(design, UiLayout.Text("FOR HONOR", 64, heading: true), new Rect2(126, 337, 800, 96));
    }

    private void BuildNavigation(Control design)
    {
        _continue = UiLayout.Button(L.Text("Continue"), () => ContinueRequested?.Invoke(), true);
        _continue.Name = "Continue";
        UiLayout.Place(design, _continue, new Rect2(128, 506, 496, 54));
        var start = UiLayout.Button(L.Text("Start game"), () => StartRequested?.Invoke(), true);
        start.Name = "Start";
        UiLayout.Place(design, start, new Rect2(128, 574, 496, 54));
        var load = UiLayout.Button(L.Text("Load"), () => LoadRequested?.Invoke());
        load.Name = "Load";
        UiLayout.Place(design, load, new Rect2(128, 642, 496, 54));
        var settings = UiLayout.Button(L.Text("Settings"), () => SettingsRequested?.Invoke());
        settings.Name = "Settings";
        UiLayout.Place(design, settings, new Rect2(128, 710, 496, 54));
        var reference = UiLayout.Button(L.Text("Reference"), () => ReferenceRequested?.Invoke());
        reference.Name = "Reference";
        UiLayout.Place(design, reference, new Rect2(128, 778, 496, 54));
        var benchmark = UiLayout.Button(L.Text("Benchmark"), () => BenchmarkRequested?.Invoke());
        benchmark.Name = "Benchmark";
        UiLayout.Place(design, benchmark, new Rect2(128, 846, 496, 54));
        var exit = UiLayout.Button(L.Text("Exit"), () => ExitRequested?.Invoke());
        exit.Name = "Exit";
        UiLayout.Place(design, exit, new Rect2(128, 914, 496, 54));
        start.GrabFocus();
    }

    private void BuildFooter(Control design)
    {
        UiLayout.Divider(design, new Rect2(128, 1000, 496, 1));
        _lastJourney = UiLayout.Place(design, UiLayout.Text("", 16, HonorTheme.Muted), new Rect2(128, 1010, 496, 62));
        _lastJourney.Name = "LastJourney";
        _lastJourney.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }
}
