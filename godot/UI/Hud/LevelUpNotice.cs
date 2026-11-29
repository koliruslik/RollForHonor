using System;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Shows a nonblocking localized level-up banner with the actual available advancement budgets.</summary>
public partial class LevelUpNotice : Panel
{
    private Label _level;
    private Label _points;
    private TimeSpan _until;

    /// <inheritdoc />
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 20;
        AddThemeStyleboxOverride("panel", HonorTheme.Panel(new Color("15211f", 0.95f), HonorTheme.Brass, 0));
        var title = UiLayout.Place(this, UiLayout.Text(L.Text("LEVEL UP!"), 24, HonorTheme.Brass, true), new Rect2(20, 8, 560, 34));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _level = UiLayout.Place(this, UiLayout.Text("", 28, HonorTheme.Parchment, true), new Rect2(20, 44, 560, 36));
        _level.Name = "Level";
        _level.HorizontalAlignment = HorizontalAlignment.Center;
        _points = UiLayout.Place(this, UiLayout.Text("", 16, HonorTheme.Parchment), new Rect2(20, 86, 560, 40));
        _points.Name = "Points";
        _points.HorizontalAlignment = HorizontalAlignment.Center;
        _points.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Hide();
    }

    /// <summary>Shows the latest reached level and current unspent points for four game seconds.</summary>
    /// <param name="level">The newly reached character level.</param>
    /// <param name="attributePoints">Actual currently available attribute points.</param>
    /// <param name="skillPoints">Actual currently available skill points.</param>
    /// <param name="now">The current paused-game clock value.</param>
    public void Announce(int level, int attributePoints, int skillPoints, TimeSpan now)
    {
        L.SetText(_level, L.Format($"Level {level}"));
        L.SetText(_points, L.Format($"Available points: {attributePoints} attribute · {skillPoints} skill"));
        _until = now + TimeSpan.FromSeconds(4);
        Modulate = Colors.White;
        Show();
    }

    /// <summary>Centers the banner, preserves its lifetime during pause and fades its final half-second.</summary>
    /// <param name="now">The current paused-game clock value.</param>
    /// <param name="width">Available HUD design width.</param>
    /// <param name="roundComplete">Whether the round-completion banner occupies the upper center.</param>
    /// <param name="blocked">Whether a pause/reference/skill overlay should temporarily cover this announcement.</param>
    /// <param name="waveCountdown">Whether an inter-wave countdown occupies the top center.</param>
    public void Refresh(TimeSpan now, float width, bool roundComplete, bool blocked, bool waveCountdown = false)
    {
        Position = new((width - Size.X) / 2, roundComplete ? 330 : waveCountdown ? 156 : 20);
        Visible = now < _until && !blocked;
        Modulate = new Color(1, 1, 1, (float)Math.Clamp((_until - now).TotalSeconds / 0.5, 0, 1));
    }
}
