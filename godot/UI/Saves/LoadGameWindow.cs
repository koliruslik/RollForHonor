using System;
using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Saves;

/// <summary>Lists all local save types with their captured scene, time, character level and map information.</summary>
public partial class LoadGameWindow : Control
{
    /// <summary>Raised when the browser is dismissed without loading a session.</summary>
    public event Action Closed;

    internal event Action<RunSaveSlot> LoadRequested;

    private Panel _panel;
    private Control _rows;
    private Label _status;
    private Button _close;

    /// <inheritdoc />
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Stop;
        var shade = new ColorRect { Color = new Color(0.01f, 0.02f, 0.025f, 0.9f), MouseFilter = MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _panel = UiLayout.Panel(this, "SaveList", new Rect2(0, 0, 1120, 770));
        UiLayout.Place(_panel, UiLayout.Text(L.Text("Load"), 30, HonorTheme.Brass, true), new Rect2(32, 24, 950, 48));
        _close = UiLayout.Place(_panel, UiLayout.CloseButton(Close), new Rect2(1048, 28, 40, 40));
        _close.Name = "Close";
        UiLayout.Divider(_panel, new Rect2(32, 88, 1056, 1));
        _rows = UiLayout.Place(_panel, new Control { Name = "Slots", MouseFilter = MouseFilterEnum.Ignore }, new Rect2(32, 108, 1056, 546));
        _status = UiLayout.Place(_panel, UiLayout.Text("", 18, HonorTheme.Brass), new Rect2(32, 674, 1056, 66));
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Resized += CenterPanel;
        CenterPanel();
        Hide();
    }

    /// <summary>Dismisses the browser while leaving the underlying title screen or paused session in place.</summary>
    public void Close()
    {
        Hide();
        Closed?.Invoke();
    }

    internal void Open(string directory = "")
    {
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        var slots = Enum.GetValues<RunSaveSlot>()
            .Where(slot => RunSaveFiles.Exists(slot, directory))
            .ToArray();
        L.SetText(_status, slots.Length == 0 ? L.Text("No saves yet.") : "");
        for (var index = 0; index < slots.Length; index++)
        {
            AddSlot(slots[index], index, directory);
        }

        Show();
        MoveToFront();
        var focusable = _rows.GetChildren()
            .OfType<Button>()
            .Where(button => !button.Disabled)
            .Append(_close)
            .ToArray();
        for (var index = 0; index < focusable.Length; index++)
        {
            var button = focusable[index];
            button.FocusNext = button.GetPathTo(focusable[(index + 1) % focusable.Length]);
            button.FocusPrevious = button.GetPathTo(focusable[(index + focusable.Length - 1) % focusable.Length]);
            button.FocusNeighborBottom = button.FocusNext;
            button.FocusNeighborTop = button.FocusPrevious;
            button.FocusNeighborLeft = button.GetPathTo(button);
            button.FocusNeighborRight = button.GetPathTo(button);
        }

        focusable[0].GrabFocus();
    }

    internal void ShowLoadError() => L.SetText(_status,
        L.Text("Could not load this save. The file is missing, damaged or incompatible."));

    private void CenterPanel() => _panel.Position = (Size - _panel.Size) / 2;

    private void AddSlot(RunSaveSlot slot, int index, string directory)
    {
        var row = UiLayout.Place(_rows, UiLayout.Button("", () => LoadRequested?.Invoke(slot)), new Rect2(0, index * 182, 1056, 172));
        row.Name = slot.ToString();
        var title = slot switch
        {
            RunSaveSlot.Auto => "Autosave",
            RunSaveSlot.Quick => "Quick save",
            _ => "Manual save"
        };
        UiLayout.Place(row, UiLayout.Text(L.Text(title), 26, HonorTheme.Brass, true), new Rect2(320, 12, 710, 38));
        var preview = UiLayout.Place(row, new TextureRect
        {
            Name = "Preview",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore
        }, new Rect2(8, 5, 288, 162));
        try
        {
            var saved = RunSaveFiles.ReadSummary(slot, directory);
            var when = UiLayout.Text(L.Format($"Saved {saved.SavedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss} · Player level {saved.PlayerLevel}"), 19);
            when.Name = "SavedAt";
            UiLayout.Place(row, when, new Rect2(320, 56, 710, 34));
            var map = UiLayout.Text(L.Format($"{L.Text(saved.MapName)} · Map {saved.MapDepth}/6 · Enemy level {saved.EnemyLevel}"), 20);
            map.Name = "Map";
            map.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            UiLayout.Place(row, map, new Rect2(320, 94, 710, 64));
            if (saved.PreviewPng is { Length: > 0 } png)
            {
                using var image = new Image();
                if (image.LoadPngFromBuffer(png) == Error.Ok)
                {
                    preview.Texture = ImageTexture.CreateFromImage(image);
                }
            }
        }
        catch (Exception error) when (RunSaveFiles.IsSaveError(error))
        {
            row.Disabled = true;
            UiLayout.Place(row, UiLayout.Text(L.Text("Save is damaged or incompatible."), 19, HonorTheme.Muted), new Rect2(320, 64, 710, 70));
        }

        if (preview.Texture is null)
        {
            var empty = UiLayout.Text(L.Text("Preview unavailable"), 18, HonorTheme.Muted);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            UiLayout.Place(preview, empty, new Rect2(0, 0, 288, 162));
        }
    }
}
