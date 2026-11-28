using System;
using System.Collections.Generic;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Draws a translucent square cooldown mask removed clockwise from twelve o'clock, with time below its skill.</summary>
public partial class SkillCooldownOverlay : Control
{
    /// <summary>Gets the fraction of the square still covered by cooldown.</summary>
    public double RemainingFraction { get; private set; }

    private Label _time;

    /// <inheritdoc />
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _time = UiLayout.Place(this, UiLayout.Text("", 12, HonorTheme.Parchment), new Rect2(0, 66, 64, 20));
        _time.Name = "Time";
        _time.HorizontalAlignment = HorizontalAlignment.Center;
    }

    /// <inheritdoc />
    public override void _Draw()
    {
        if (RemainingFraction <= 0)
        {
            return;
        }

        var color = new Color(0, 0, 0, 0.68f);
        if (RemainingFraction >= 1)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), color);
            return;
        }

        var start = (float)((1 - RemainingFraction) * Mathf.Tau);
        var center = Size / 2;
        Vector2 Edge(float angle)
        {
            var direction = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            return center + direction / Math.Max(Mathf.Abs(direction.X), Mathf.Abs(direction.Y)) * center;
        }

        var points = new List<Vector2> { center, Edge(start) };
        for (var corner = 0; corner < 4; corner++)
        {
            var angle = Mathf.Pi / 4 + corner * Mathf.Pi / 2;
            if (angle > start)
            {
                points.Add(Edge(angle));
            }
        }

        points.Add(Edge(Mathf.Tau));
        DrawColoredPolygon(points.ToArray(), color);
    }

    /// <summary>Updates coverage from the actual remaining time and the accepted launch interval.</summary>
    /// <param name="remaining">Remaining cooldown in game seconds.</param>
    /// <param name="duration">The accepted cooldown duration; nonpositive values hide the mask.</param>
    public void Refresh(double remaining, double duration)
    {
        RemainingFraction = duration > 0 ? Math.Clamp(remaining / duration, 0, 1) : 0;
        L.SetText(_time, remaining > 0 ? L.Format($"{remaining:0.0} s") : "");
        QueueRedraw();
    }
}
