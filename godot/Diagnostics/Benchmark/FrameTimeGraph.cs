using System;
using System.Collections.Generic;
using Godot;
using RollForHonor.Godot.UI.Common;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

/// <summary>Draws the recent wall-clock frame intervals against 60 and 30 FPS reference lines.</summary>
public partial class FrameTimeGraph : Control
{
    private readonly Queue<float> _samples = new();

    /// <inheritdoc />
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), HonorTheme.Ink);

        foreach (var milliseconds in new[] { 16.667f, 33.333f })
        {
            var y = Size.Y * (1 - milliseconds / 100);
            DrawLine(new Vector2(0, y), new Vector2(Size.X, y), HonorTheme.Border);
        }

        var points = _samples.ToArray();

        for (var index = 1; index < points.Length; index++)
        {
            DrawLine(new Vector2((index - 1) * Size.X / 239, Height(points[index - 1])),
                new Vector2(index * Size.X / 239, Height(points[index])), HonorTheme.Brass, 2);
        }
    }

    internal void Push(double milliseconds)
    {
        _samples.Enqueue((float)milliseconds);

        if (_samples.Count > 240)
        {
            _samples.Dequeue();
        }
    }

    internal void Clear() => _samples.Clear();

    private float Height(float milliseconds) => Size.Y * (1 - Math.Clamp(milliseconds / 100, 0, 1));
}
