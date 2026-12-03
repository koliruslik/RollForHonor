namespace RollForHonor.Godot.Diagnostics.Benchmark;

internal sealed class BenchmarkSafetyGuard
{
    private double _windowSeconds;
    private int _windowFrames;
    private double _slowSeconds;

    internal bool Observe(double frameSeconds)
    {
        if (frameSeconds >= 1)
        {
            return true;
        }

        _windowSeconds += frameSeconds;
        _windowFrames++;

        if (_windowSeconds < 1)
        {
            return false;
        }

        _slowSeconds = _windowFrames / _windowSeconds < 10 ? _slowSeconds + _windowSeconds : 0;
        _windowSeconds = 0;
        _windowFrames = 0;

        return _slowSeconds >= 3;
    }
}
