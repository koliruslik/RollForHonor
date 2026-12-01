using Godot;

namespace RollForHonor.Godot.Gameplay.Persistence;

internal sealed record SavedVector(float X, float Y, float Z)
{
    internal Vector3 Value => new(X, Y, Z);
    internal static SavedVector From(Vector3 value) => new(value.X, value.Y, value.Z);
}
