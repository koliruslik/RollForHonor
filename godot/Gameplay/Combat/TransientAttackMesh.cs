using Godot;

namespace RollForHonor.Godot.Gameplay.Combat;

internal partial class TransientAttackMesh : MeshInstance3D
{
    private Mesh _ownedMesh;
    private StandardMaterial3D _ownedMaterial;
    private Tween _fade;

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_fade))
        {
            _fade.Kill();
        }

        Mesh = null;
        MaterialOverride = null;

        if (_ownedMesh is ImmediateMesh immediate)
        {
            immediate.ClearSurfaces();
        }

        _ownedMesh?.Dispose();
        _ownedMaterial?.Dispose();
        _ownedMesh = null;
        _ownedMaterial = null;
    }

    internal static TransientAttackMesh Create(Mesh mesh, StandardMaterial3D material) => new()
    {
        Mesh = mesh,
        MaterialOverride = material,
        _ownedMesh = mesh,
        _ownedMaterial = material
    };

    internal void Fade(double lifetime)
    {
        Gameplay.Presentation.EffectDrawDistance.Register(this);
        _fade = CreateTween();
        _fade.TweenProperty(_ownedMaterial, "albedo_color:a", 0f, lifetime);
        _fade.TweenCallback(Callable.From(QueueFree));
    }
}
