using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Draws the captured left-to-right route and exposes inspection clicks without admitting travel.</summary>
public partial class RunRouteCanvas : Control
{
    internal Action<int> Selected { get; set; }
    private RunJourney _journey;
    private readonly Dictionary<int, Button> _buttons = new();
    private readonly Dictionary<int, Vector2> _centers = new();
    private bool _complete;
    private int _windowStart;
    private int[] _pageNodes = [];
    private readonly Label[] _stages = new Label[6];

    /// <inheritdoc />
    public override void _Draw()
    {
        if (_journey is null || _centers.Count == 0)
        {
            return;
        }

        for (var x = 0; x < Size.X; x += 48)
        {
            DrawLine(new(x, 0), new(x, Size.Y), new Color(0.35f, 0.42f, 0.43f, 0.045f));
        }

        for (var y = 0; y < Size.Y; y += 48)
        {
            DrawLine(new(0, y), new(Size.X, y), new Color(0.35f, 0.42f, 0.43f, 0.045f));
        }

        foreach (var node in _pageNodes.Select(id => _journey.Nodes[id]))
        {
            foreach (var next in _pageNodes
                .Select(id => _journey.Nodes[id])
                .Where(next => next.Depth == node.Depth + 1))
            {
                var visited = _journey.Visited.Contains(node.Id) && _journey.Visited.Contains(next.Id);
                var available = node.Id == _journey.CurrentNodeId && _complete;
                var color = visited ? new Color("91ad90") : available ? HonorTheme.Brass : new Color("344147");
                var from = _centers[node.Id] + new Vector2(84, 0);
                var to = _centers[next.Id] - new Vector2(84, 0);
                DrawLine(from, to, color, visited || available ? 2.5f : 1.2f, true);
                var midpoint = from.Lerp(to, 0.55f);
                var direction = (to - from).Normalized();
                DrawLine(midpoint - direction.Rotated(0.55f) * 9, midpoint, color, 1.5f, true);
                DrawLine(midpoint - direction.Rotated(-0.55f) * 9, midpoint, color, 1.5f, true);
            }
        }

        DrawCircle(_centers[_journey.CurrentNodeId] + new Vector2(0, -82), 5, new Color("79a4ad"));
    }

    internal void Configure(RunJourney journey, bool complete = false)
    {
        var start = journey.IsBoss && complete ? journey.Depth : (journey.Depth - 1) / 6 * 6 + 1;
        var page = journey.Nodes
            .Where(node => node.Depth >= start && node.Depth < start + 6)
            .Select(node => node.Id)
            .ToArray();
        if (ReferenceEquals(_journey, journey) && _windowStart == start && _pageNodes.SequenceEqual(page))
        {
            return;
        }

        foreach (var button in _buttons.Values)
        {
            RemoveChild(button);
            button.QueueFree();
        }

        _buttons.Clear();
        _centers.Clear();
        _journey = journey;
        _windowStart = start;
        _pageNodes = page;
        for (var index = 0; index < _stages.Length; index++)
        {
            if (_stages[index] is null)
            {
                _stages[index] = UiLayout.Place(this, UiLayout.Text("", 17, HonorTheme.Muted), new Rect2(0, 20, 160, 30));
                _stages[index].HorizontalAlignment = HorizontalAlignment.Center;
            }
        }

        foreach (var node in _pageNodes.Select(id => journey.Nodes[id]))
        {
            var button = UiLayout.Button("", () => Selected?.Invoke(node.Id));
            button.Name = $"Node{node.Id}";
            button.Size = new(160, 132);
            AddChild(button);
            var icon = UiLayout.Place(button, UiLayout.Text(node.Map.Theme == "boss" ? "◆" : "◇", 28, HonorTheme.Brass), new Rect2(10, 6, 140, 34));
            icon.Name = "Icon";
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var name = UiLayout.Place(button, UiLayout.Text("", 18, HonorTheme.Parchment, true), new Rect2(10, 43, 140, 54));
            name.Name = "MapName";
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var level = UiLayout.Place(button, UiLayout.Text("", 15, HonorTheme.Muted), new Rect2(10, 103, 140, 22));
            level.Name = "Level";
            level.HorizontalAlignment = HorizontalAlignment.Center;
            _buttons[node.Id] = button;
        }
    }

    internal void Refresh(int selected, bool complete)
    {
        _complete = complete;
        for (var index = 0; index < _stages.Length; index++)
        {
            _stages[index].Position = new Vector2(12 + (Size.X - 184) * index / 5, 20);
            L.SetText(_stages[index], L.Format($"Stage {_windowStart + index}"));
        }

        foreach (var node in _pageNodes.Select(id => _journey.Nodes[id]))
        {
            var button = _buttons[node.Id];
            var revealed = _journey.IsMapRevealed(node.Id);
            button.Disabled = !revealed;
            var x = 92 + (Size.X - 184) * (node.Depth - _windowStart) / 5;
            var y = node.Depth == 1 || node.Map.Theme == "boss" ? Size.Y * 0.5f : node.Lane == 0 ? Size.Y * 0.29f : Size.Y * 0.71f;
            _centers[node.Id] = new(x, y);
            button.Position = _centers[node.Id] - button.Size / 2;
            var color = StateColor(node);
            var style = HonorTheme.Panel(new Color("152025"), selected == node.Id ? HonorTheme.Brass : color, 8);
            style.SetBorderWidthAll(selected == node.Id ? 3 : 1);
            style.SetCornerRadiusAll(8);
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("disabled", style);
            var hover = (StyleBoxFlat)style.Duplicate();
            hover.BgColor = new Color("263135");
            hover.BorderColor = HonorTheme.Brass;
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", hover);
            L.SetText(button.GetNode<Label>("MapName"), L.Text(revealed ? node.Map.Name : "Locked"));
            button.GetNode<Label>("Icon").Text = !revealed ? "×" : node.Map.Theme == "boss" ? "◆" : "◇";
            var levels = _journey.PreviewLevels(node.Id);
            L.SetText(button.GetNode<Label>("Level"), !revealed ? "" : levels.Minimum == levels.Maximum
                ? L.Format($"Level {levels.Minimum}") : L.Format($"Level {levels.Minimum}–{levels.Maximum}"));
            button.Modulate = node.Depth < _journey.Depth && !_journey.Visited.Contains(node.Id) ? new Color(1, 1, 1, 0.4f) : Colors.White;
        }

        QueueRedraw();
    }

    private Color StateColor(RunGraphNode node) => node.Id == _journey.CurrentNodeId ? new("79a4ad")
        : _journey.Visited.Contains(node.Id) ? new("91ad90") : node.Depth == _journey.Depth + 1 && _complete ? HonorTheme.Brass
        : new("435058");
}
