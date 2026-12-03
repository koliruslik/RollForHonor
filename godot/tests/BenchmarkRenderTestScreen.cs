using RollForHonor.Godot.Diagnostics.Benchmark;

namespace RollForHonor.Godot.Tests;

/// <summary>Runs unattended rendered checks without cancellation caused by the desktop changing focus; production focus handling is tested separately.</summary>
public partial class BenchmarkRenderTestScreen : BenchmarkScreen
{
    /// <inheritdoc />
    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusOut)
        {
            base._Notification(what);
        }
    }
}
