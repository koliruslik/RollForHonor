using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Presentation;

namespace RollForHonor.Godot.Gameplay.Runs;

internal sealed class ArenaDressing
{
    private readonly Node3D _root = new() { Name = "Architecture" };
    private readonly Dictionary<string, SurfaceTool> _batches = new();
    private readonly Dictionary<string, StandardMaterial3D> _materials;
    private readonly string _theme;
    private readonly Vector3 _center = new(-15, 0, 24);

    private ArenaDressing(string theme)
    {
        _theme = theme;
        var stone = theme switch
        {
            "crossing" => new Color("51483e"),
            "barricades" => new Color("414d57"),
            "boss" => new Color("49414c"),
            _ => new Color("505455")
        };
        _materials = new()
        {
            ["Stone"] = new() { AlbedoColor = stone, Roughness = 0.92f },
            ["Trim"] = new() { AlbedoColor = stone.Lightened(0.2f), Roughness = 0.85f },
            ["Iron"] = new() { AlbedoColor = new("242c30"), Metallic = 0.6f, Roughness = 0.65f },
            ["Inlay"] = new() { AlbedoColor = new(theme == "boss" ? "ac8070" : "95907a"), Metallic = 0.3f, Roughness = 0.78f },
            ["Ember"] = new()
            {
                AlbedoColor = new(theme == "boss" ? "ff7849" : "ffd291"),
                EmissionEnabled = true,
                Emission = new(theme == "boss" ? "ff5229" : "ffb958"),
                EmissionEnergyMultiplier = 3,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
    }

    internal static void Attach(Node3D map, string theme)
    {
        var dressing = new ArenaDressing(theme);
        dressing.BuildPerimeter();
        dressing.BuildFloor();
        dressing.DressObstacles(map);
        dressing.Finish();
        map.AddChild(dressing._root);
    }

    private void Add(string material, Mesh mesh, Vector3 position, Vector3 rotation = default)
    {
        if (!_batches.TryGetValue(material, out var batch))
        {
            batch = new SurfaceTool();
            batch.Begin(Mesh.PrimitiveType.Triangles);
            _batches[material] = batch;
        }

        batch.AppendFrom(mesh, 0, new Transform3D(Basis.FromEuler(rotation), position));
        mesh.Dispose();
    }

    private void Box(string material, Vector3 position, Vector3 size, float yaw = 0) =>
        Add(material, new BoxMesh { Size = size }, position, new(0, yaw, 0));

    private void Pillar(Vector3 position, float height, bool broken = false)
    {
        Box("Stone", position + Vector3.Up * 0.22f, new(2.2f, 0.44f, 2.2f));
        Add("Stone", new CylinderMesh { TopRadius = 0.62f, BottomRadius = 0.78f, Height = height, RadialSegments = 8 },
            position + Vector3.Up * (height * 0.5f + 0.4f));
        Box("Trim", position + Vector3.Up * 0.52f, new(1.75f, 0.18f, 1.75f));
        if (!broken)
        {
            Box("Trim", position + Vector3.Up * (height + 0.45f), new(1.8f, 0.28f, 1.8f));
        }
    }

    private void Brazier(Vector3 position)
    {
        Box("Stone", position + Vector3.Up * 0.15f, new(1.5f, 0.3f, 1.5f));
        Add("Iron", new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.5f, Height = 1.25f, RadialSegments = 8 }, position + Vector3.Up * 0.9f);
        Add("Iron", new CylinderMesh { TopRadius = 0.75f, BottomRadius = 0.35f, Height = 0.5f, RadialSegments = 8 }, position + Vector3.Up * 1.7f);
        Add("Ember", new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.42f, Height = 0.85f, RadialSegments = 5 }, position + Vector3.Up * 2.15f);
        var light = new OmniLight3D
        {
            Name = "BrazierLight",
            Position = position + Vector3.Up * 2.6f,
            LightColor = new(_theme == "boss" ? "ed7556" : "ffc17c"),
            LightEnergy = 3.6f,
            OmniRange = 10,
            ShadowEnabled = false
        };
        EffectDrawDistance.Apply(light);
        _root.AddChild(light);
    }

    private void BuildPerimeter()
    {
        for (var index = 0; index < 9; index++)
        {
            var x = -47 + index * 8;
            Pillar(new(x, 0, -6.8f), 4.6f + index % 3 * 0.6f, index % 4 == 1);
            if (index is 1 or 3 or 5 or 7)
            {
                Brazier(new(x, 3.1f, -6));
            }

            Box("Trim", new(x + 3.5f, 3.04f, -6), new(6.3f, 0.16f, 1.2f));
        }

        for (var index = 0; index < 7; index++)
        {
            var z = 2 + index * 8;
            foreach (var x in new[] { -47.8f, 17.8f })
            {
                Pillar(new(x, 0, z), 3.6f, index % 3 == 0);
                Box("Trim", new(x < 0 ? -47 : 17, 3.04f, z + 3.5f), new(1.2f, 0.16f, 6.2f));
            }
        }

        foreach (var x in new[] { -47f, 17f })
        {
            Brazier(new(x, 3.1f, 28));
            Brazier(new(x, 3.1f, 46));
        }

        Box("Trim", new(-15, 3.04f, 54), new(64, 0.16f, 1.2f));
        foreach (var height in new[] { 0.95f, 1.95f })
        {
            Box("Iron", new(-46.48f, height, 24), new(0.025f, 0.035f, 60));
            Box("Iron", new(16.48f, height, 24), new(0.025f, 0.035f, 60));
            Box("Iron", new(-15, height, -5.48f), new(64, 0.035f, 0.025f));
            Box("Iron", new(-15, height, 53.48f), new(64, 0.035f, 0.025f));
        }

        var gate = new Vector3(-15, 0, -9);
        foreach (var side in new[] { -1, 1 })
        {
            Pillar(gate + new Vector3(side * 5.5f, 0, 0), 7);
            Box("Stone", gate + new Vector3(side * 6.2f, 2.8f, -1.2f), new(3, 5.6f, 3));
            Box("Iron", gate + new Vector3(side * 3.8f, 3.8f, 0), new(0.16f, 6, 0.2f));
            Box("Stone", gate + new Vector3(side * 2.6f, 6.7f, 0), new(5.6f, 1, 1.6f), side * -0.25f);
        }

        Box("Inlay", gate + new Vector3(0, 7.8f, 0), new(1.3f, 1.5f, 1.9f));
        for (var index = 0; index < 15; index++)
        {
            Box("Stone", new(-45 + index * 4.2f, 3.4f, -6), new(1.3f, 0.75f, 1.1f));
        }

        for (var index = 0; index < 4; index++)
        {
            var x = -42 + index * 18;
            var z = -16 - index % 2 * 2;
            var height = 8 + index % 3 * 1.5f;
            Add("Stone", new CylinderMesh { TopRadius = 2.1f, BottomRadius = 2.7f, Height = height, RadialSegments = 8 }, new(x, height * 0.5f, z));
            Add("Trim", new CylinderMesh { TopRadius = 2.7f, BottomRadius = 2.1f, Height = 0.6f, RadialSegments = 8 }, new(x, height, z));
            for (var tooth = 0; tooth < 8; tooth++)
            {
                var angle = tooth * Mathf.Tau / 8;
                Box("Stone", new(x + Mathf.Sin(angle) * 2.25f, height + 0.8f, z + Mathf.Cos(angle) * 2.25f), new(0.7f, 1.1f, 0.8f), angle);
            }
        }

        for (var index = 0; index < 20; index++)
        {
            var side = index % 2 == 0 ? -1 : 1;
            var x = side < 0 ? -50.5f : 20.5f;
            Box("Stone", new(x + Mathf.Sin(index * 2.7f) * 0.8f, 0.2f, index * 2.8f - 3), new(0.6f + index % 3 * 0.2f, 0.4f, 0.7f), index * 0.73f);
        }
    }

    private void BuildFloor()
    {
        foreach (var x in new[] { -43f, 13f })
        {
            Box("Inlay", new(x, 0.018f, 24), new(0.18f, 0.025f, 52));
            Box("Trim", new(x + (x < -15 ? -0.6f : 0.6f), 0.025f, 24), new(0.45f, 0.04f, 52));
        }

        foreach (var z in new[] { -2f, 50f })
        {
            Box("Inlay", new(-15, 0.018f, z), new(56, 0.025f, 0.18f));
        }

        if (_theme == "crossing")
        {
            for (var index = 0; index < 15; index++)
            {
                Box("Trim", new(-15, 0.026f, -3 + index * 3.8f), new(5.6f, 0.045f, 3.55f));
            }

            Box("Inlay", new(-18.2f, 0.032f, 24), new(0.12f, 0.03f, 54));
            Box("Inlay", new(-11.8f, 0.032f, 24), new(0.12f, 0.03f, 54));
        }
        else
        {
            var radius = _theme == "boss" ? 12f : 9;
            foreach (var ring in new[] { radius, radius - 0.6f })
            {
                Add("Inlay", new TorusMesh { InnerRadius = ring, OuterRadius = ring + 0.18f, Rings = 64, RingSegments = 4 }, _center + Vector3.Up * 0.1f);
            }

            for (var index = 0; index < 16; index++)
            {
                var angle = index * Mathf.Tau / 16;
                Box("Inlay", _center + new Vector3(Mathf.Sin(angle) * (radius - 1.1f), 0.035f, Mathf.Cos(angle) * (radius - 1.1f)), new(0.14f, 0.03f, 0.7f), angle);
            }

            if (_theme == "boss")
            {
                foreach (var x in new[] { -35f, -25f, -5f, 5f })
                {
                    Brazier(new(x, 3.1f, -6));
                }

                Box("Inlay", _center + Vector3.Up * 0.025f, new(0.18f, 0.035f, 9));
                Box("Inlay", _center + Vector3.Up * 0.025f, new(9, 0.035f, 0.18f));
            }
        }
    }

    private void DressObstacles(Node3D map)
    {
        foreach (var body in map.GetChildren().OfType<StaticBody3D>().Skip(5))
        {
            var size = ((BoxShape3D)body.GetChildren().OfType<CollisionShape3D>().Single().Shape).Size;
            var p = body.Position;
            body.GetNode<MeshInstance3D>("Mesh").MaterialOverride = _materials["Stone"];
            Box("Trim", p + Vector3.Up * (size.Y * 0.5f), new(size.X + 0.2f, 0.18f, size.Z + 0.2f));
            for (var course = 0; course < 3; course++)
            {
                foreach (var side in new[] { -1, 1 })
                {
                    var y = -0.85f + course * 0.78f;
                    Box("Iron", p + new Vector3(0, y, side * (size.Z * 0.5f + 0.012f)), new(size.X, 0.035f, 0.025f));
                    Box("Iron", p + new Vector3(side * (size.X * 0.5f + 0.012f), y, 0), new(0.025f, 0.035f, size.Z));
                    Box("Iron", p + new Vector3(course % 2 == 0 ? -0.5f : 0.5f, y + 0.37f, side * (size.Z * 0.5f + 0.012f)), new(0.035f, 0.7f, 0.025f));
                }
            }

            if (_theme == "barricades")
            {
                for (var index = 0; index < 5; index++)
                {
                    var point = p + new Vector3(-size.X * 0.4f + index * size.X * 0.2f, size.Y * 0.5f + 0.6f, 0);
                    Add("Iron", new CylinderMesh { TopRadius = 0, BottomRadius = 0.16f, Height = 1, RadialSegments = 4 }, point);
                }
            }
            else
            {
                foreach (var side in new[] { -1, 1 })
                {
                    Box("Trim", p + new Vector3(side * (size.X * 0.5f - 0.18f), 0, 0), new(0.26f, size.Y + 0.14f, size.Z + 0.06f));
                }
            }
        }
    }

    private void Finish()
    {
        foreach (var (name, surface) in _batches)
        {
            _root.AddChild(new MeshInstance3D { Name = name, Mesh = surface.Commit(), MaterialOverride = _materials[name] });
            surface.Dispose();
        }
    }
}
