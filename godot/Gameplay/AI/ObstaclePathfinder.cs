using System;
using System.Linq;
using Godot;

namespace RollForHonor.Godot.Gameplay.AI;

internal sealed class ObstaclePathfinder : IDisposable
{
    private readonly AStarGrid2D _grid = new();
    private readonly World3D _world;
    private readonly Rect2I _region;
    private bool _built;

    internal ObstaclePathfinder(World3D world, Rect2I? region = null)
    {
        _world = world;
        _region = region ?? new Rect2I(-17, 3, 20, 19);
    }

    internal Vector3 NextPoint(Vector3 from, Vector3 destination)
    {
        if (!_built)
        {
            Build();
        }

        var start = ClosestOpen(from);
        var end = ClosestOpen(destination);
        var path = _grid.GetIdPath(start, end);
        return path.Count > 1 ? new Vector3(path[1].X * 2, from.Y, path[1].Y * 2) : from;
    }

    /// <inheritdoc />
    public void Dispose() => _grid.Dispose();

    private void Build()
    {
        _grid.Region = _region;
        _grid.CellSize = Vector2.One * 2;
        _grid.DiagonalMode = AStarGrid2D.DiagonalModeEnum.OnlyIfNoObstacles;
        _grid.Update();
        using var shape = new CapsuleShape3D { Radius = 0.65f, Height = 1.7f };
        using var query = new PhysicsShapeQueryParameters3D { Shape = shape, CollisionMask = 16 };
        for (var x = _region.Position.X; x < _region.End.X; x++)
        {
            for (var z = _region.Position.Y; z < _region.End.Y; z++)
            {
                query.Transform = new(Basis.Identity, new Vector3(x * 2, 0.95f, z * 2));
                _grid.SetPointSolid(new(x, z), _world.DirectSpaceState.IntersectShape(query, 1).Count > 0);
            }
        }

        _built = true;
    }

    private Vector2I ClosestOpen(Vector3 position) => Enumerable.Range(_region.Position.X, _region.Size.X)
        .SelectMany(x => Enumerable.Range(_region.Position.Y, _region.Size.Y).Select(z => new Vector2I(x, z)))
        .Where(point => !_grid.IsPointSolid(point))
        .OrderBy(point => new Vector2(point.X * 2 - position.X, point.Y * 2 - position.Z).LengthSquared())
        .First();
}
