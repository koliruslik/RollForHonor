using System;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

internal sealed class ArenaDefeatPresenter
{
    private readonly Control _design;
    private readonly Func<bool> _isBlocked;
    private readonly ColorRect _overlay;
    private readonly Panel _panel;
    private readonly Button _restart;
    private bool _restartQueued;

    internal ArenaDefeatPresenter(Control design, Func<bool> isBlocked, Action restart)
    {
        _design = design;
        _isBlocked = isBlocked;
        _overlay = UiLayout.Place(design, new ColorRect
        {
            Name = "DefeatOverlay",
            Color = new Color(0.02f, 0.025f, 0.03f, 0.68f),
            MouseFilter = Control.MouseFilterEnum.Stop
        }, new Rect2(Vector2.Zero, design.Size));
        _panel = UiLayout.Panel(_overlay, "DefeatPanel", new Rect2(650, 390, 620, 280));
        var title = UiLayout.Place(_panel, UiLayout.Text(L.Text("You died"), 36, HonorTheme.Brass, true), new Rect2(32, 26, 556, 60));
        title.Name = "Title";
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var description = UiLayout.Place(_panel, UiLayout.Text(L.Text("Start a new run to try again."), 21), new Rect2(32, 98, 556, 60));
        description.HorizontalAlignment = HorizontalAlignment.Center;
        description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _restart = UiLayout.Place(_panel, UiLayout.Button(L.Text("Restart run"), () =>
        {
            if (_restartQueued)
            {
                return;
            }

            _restartQueued = true;
            _restart.Disabled = true;
            restart();
        }, true), new Rect2(100, 188, 420, 58));
        _restart.Name = "RestartRun";
        _overlay.Hide();
    }

    internal void Refresh(bool alive)
    {
        _overlay.Size = _design.Size;
        _panel.Position = (_design.Size - _panel.Size) / 2;
        var show = !alive && !_isBlocked();
        var entering = show && !_overlay.Visible;
        _overlay.Visible = show;
        if (alive)
        {
            _restartQueued = false;
            _restart.Disabled = false;
        }

        if (show)
        {
            _overlay.MoveToFront();
            if (entering && !_restartQueued)
            {
                _restart.GrabFocus();
            }
        }
    }
}
