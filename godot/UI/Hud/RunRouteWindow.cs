using System;
using System.Linq;
using Godot;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Hosts a full-screen route graph, read-only map inspection and explicit next-map admission.</summary>
public partial class RunRouteWindow : Control
{
    private GreyboxArena _arena;
    private GameBootstrap _runtime;
    private Action _restart;
    private RunRouteCanvas _graph;
    private Panel _sidebar;
    private Label _title;
    private Label _status;
    private Label _selectedName;
    private Label _availability;
    private RichTextLabel _details;
    private ScrollContainer _scroll;
    private Button _travel;
    private Button _close;
    private InspectionStack _inspections;
    private int _selected;
    private string _snapshot = "";

    /// <inheritdoc />
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        UiLayout.Place(this, new ColorRect { Name = "Backdrop", Color = new Color("0b1216"), MouseFilter = MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
        _title = UiLayout.Place(this, UiLayout.Text(L.Text("Choose your route"), 40, HonorTheme.Brass, true), new Rect2(48, 30, 1040, 64));
        _status = UiLayout.Place(this, UiLayout.Text("", 19, HonorTheme.Muted), new Rect2(50, 101, 1200, 42));
        _close = UiLayout.Place(this, UiLayout.Button(L.Text("Return to battlefield"), Close), new Rect2(1550, 42, 320, 50));
        _close.Name = "CloseRoute";
        _graph = UiLayout.Place(this, new RunRouteCanvas { Name = "RouteGraph", Selected = SelectNode }, new Rect2(40, 190, 1320, 710));
        _sidebar = UiLayout.Panel(this, "MapDetails", new Rect2(1390, 160, 480, 850));
        _selectedName = UiLayout.Place(_sidebar, UiLayout.Text("", 28, HonorTheme.Brass, true), new Rect2(24, 18, 432, 72));
        _selectedName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _availability = UiLayout.Place(_sidebar, UiLayout.Text("", 16, HonorTheme.Muted), new Rect2(24, 94, 432, 32));
        _scroll = UiLayout.Place(_sidebar, new ScrollContainer
        {
            Name = "Scroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        }, new Rect2(24, 140, 432, 590));
        _details = new RichTextLabel
        {
            Name = "Details",
            BbcodeEnabled = true,
            MetaUnderlined = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(410, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass
        };
        _details.AddThemeFontSizeOverride("normal_font_size", 18);
        _scroll.AddChild(_details);
        _details.MetaClicked += key =>
        {
            _inspections.Open(RunMapTopics.Resolve(key.AsString(), _arena.Journey.Rules), new Vector2(48, 180));
            _inspections.MoveToFront();
        };
        _travel = UiLayout.Place(_sidebar, UiLayout.Button(L.Text("Enter selected map"), Travel, true), new Rect2(24, 756, 432, 58));
        _travel.Name = "EnterMap";
        var hint = UiLayout.Place(this, UiLayout.Text(L.Text("Inspect visited maps and available next choices. Other maps remain locked."), 18, HonorTheme.Muted), new Rect2(48, 924, 1280, 56));
        hint.Name = "InspectionHint";
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        UiLayout.Place(this, UiLayout.Text(L.Text("Current  ·  Visited  ·  Available next  ·  Locked"), 16, HonorTheme.Brass), new Rect2(48, 1005, 1280, 32)).Name = "Legend";
        _inspections = UiLayout.Place(this, new InspectionStack { Name = "MapInspections" }, new Rect2(0, 0, 1920, 1080));
        Hide();
    }

    internal void Open(GreyboxArena arena, GameBootstrap runtime, Action restart)
    {
        _arena = arena;
        _runtime = runtime;
        _restart = restart;
        _selected = arena.Journey.CurrentNodeId;
        _snapshot = "";
        _graph.Configure(arena.Journey);
        Show();
        MoveToFront();
        Refresh();
        _close.GrabFocus();
    }

    internal void Close()
    {
        _inspections.Clear();
        Hide();
    }

    internal bool CloseInspection() => _inspections.CloseLast();

    internal void SelectNode(int nodeId)
    {
        if (_arena is null || nodeId < 0 || nodeId >= _arena.Journey.Nodes.Count || !_arena.Journey.IsMapRevealed(nodeId))
        {
            return;
        }

        _inspections.Clear();
        _selected = nodeId;
        _scroll.ScrollVertical = 0;
        _snapshot = "";
        Refresh();
    }

    internal void Refresh()
    {
        if (!Visible || _arena is null)
        {
            return;
        }

        var size = GetParent<Control>().Size;
        var resized = Size != size;
        Size = size;
        _inspections.Size = size;
        GetNode<ColorRect>("Backdrop").Size = size;
        _graph.Size = new Vector2(Math.Max(850, size.X - 600), size.Y - 350);
        _sidebar.Position = new Vector2(size.X - 530, 160);
        _sidebar.Size = new Vector2(480, size.Y - 230);
        _scroll.Size = new Vector2(432, _sidebar.Size.Y - 260);
        _travel.Position = new Vector2(24, _sidebar.Size.Y - 82);
        _close.Position = new Vector2(size.X - 370, 42);
        GetNode<Label>("InspectionHint").Position = new Vector2(48, size.Y - 156);
        GetNode<Label>("Legend").Position = new Vector2(48, size.Y - 75);
        var stats = _runtime.CombatState.GetStats(_arena.Player.CombatantId);
        var luck = stats.Get(new(StatType.Luck));
        var experience = stats.Get(new(StatType.ExperienceGain));
        var snapshot = $"{_selected}:{_arena.MapDepth}:{_arena.RunComplete}:{luck}:{experience}:{TranslationServer.GetLocale()}";
        if (snapshot == _snapshot && !resized)
        {
            return;
        }

        _snapshot = snapshot;
        var journey = _arena.Journey;
        var node = journey.Nodes[_selected];
        var next = node.Depth == journey.Depth + 1 && _arena.MapChoiceCount > 0;
        L.SetText(_title, _arena.RunComplete ? L.Text("Run complete") : L.Text("Choose your route"));
        L.SetText(_status, L.Format($"Stage {_arena.MapDepth}/6 · {L.Text(journey.Map.Name)} · Enemy level {_arena.EnemyLevel}"));
        L.SetText(_selectedName, L.Text(node.Map.Name));
        L.SetText(_availability, node.Id == journey.CurrentNodeId ? L.Text("Current map")
            : journey.Visited.Contains(node.Id) ? L.Text("Visited") : next ? L.Text("Available next")
                : node.Depth <= journey.Depth ? L.Text("Route not taken") : L.Text("Future map"));
        _details.Text = RunMapPreview.Describe(journey, _selected, luck, experience);
        _travel.Disabled = !next && !_arena.RunComplete;
        if (_arena.RunComplete)
        {
            L.SetText(_travel, L.Text("New run"));
        }
        else
        {
            L.SetText(_travel, L.Text("Enter selected map"));
        }

        _graph.Refresh(_selected, _arena.RoundComplete);
    }

    private void Travel()
    {
        if (_arena.RunComplete)
        {
            Close();
            _restart();
            return;
        }

        var node = _arena.Journey.Nodes[_selected];
        if (node.Depth != _arena.MapDepth + 1)
        {
            return;
        }

        var index = _arena.Journey.Nodes
            .Where(candidate => candidate.Depth == node.Depth)
            .Select((candidate, index) => (candidate.Id, Index: index))
            .Single(candidate => candidate.Id == _selected).Index;
        if (_arena.ChooseNextMap(index))
        {
            Close();
        }
    }
}
