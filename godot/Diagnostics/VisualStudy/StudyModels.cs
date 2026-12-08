using System;
using Godot;

namespace RollForHonor.Godot.Diagnostics.VisualStudy;

/// <summary>Builds original, untextured presentation studies without changing gameplay actors or equipment.</summary>
public static class StudyModels
{
    private static readonly Color Steel = new("879ca8");
    private static readonly Color Brass = new("b79858");
    private static readonly Color Leather = new("5e3827");

    /// <summary>Creates an equipment silhouette shared by inventory turntables and world displays.</summary>
    /// <param name="kind">Sword, bow, armor, wand, helmet, shield, boots or ring.</param>
    /// <param name="accent">Cloth, gem and engraved accent color.</param>
    /// <returns>An independent model centered near its origin, without collision or gameplay stats.</returns>
    public static Node3D Equipment(string kind, Color accent)
    {
        var root = new Node3D { Name = kind };
        switch (kind)
        {
            case "sword":
                Box(root, new(0.13f, 1.4f, 0.055f), new(0, 0.35f, 0), Steel);
                Part(root, new CylinderMesh { TopRadius = 0, BottomRadius = 0.09f, Height = 0.24f, RadialSegments = 4 }, new(0, 1.17f, 0), Steel);
                Box(root, new(0.64f, 0.09f, 0.12f), new(0, -0.39f, 0), Brass);
                Cylinder(root, 0.055f, 0.42f, new(0, -0.64f, 0), Leather);
                Gem(root, new(0, -0.9f, 0), accent, 0.1f);
                Box(root, new(0.025f, 1.12f, 0.065f), new(0, 0.35f, 0), Brass);
                break;
            case "bow":
                Vector3 previous = new(-0.05f, -0.95f, 0);
                for (var i = 1; i <= 16; i++)
                {
                    var t = i / 16f;
                    var next = new Vector3(0.52f * MathF.Sin(t * MathF.PI) - 0.05f, -0.95f + 1.9f * t, 0);
                    Rod(root, previous, next, 0.045f, Leather);
                    previous = next;
                }

                Rod(root, new(-0.05f, -0.95f, 0), new(-0.05f, 0.95f, 0), 0.008f, new("e3d5ac"));
                Cylinder(root, 0.07f, 0.32f, new(0.47f, 0, 0), accent);
                break;
            case "armor":
                var chest = Part(root, new CylinderMesh { TopRadius = 0.47f, BottomRadius = 0.36f, Height = 0.75f, RadialSegments = 6 }, new(0, 0, 0), Steel);
                chest.Scale = new(1, 1, 0.62f);
                Box(root, new(0.64f, 0.15f, 0.43f), new(0, -0.43f, 0), Leather);
                Box(root, new(0.12f, 0.16f, 0.06f), new(0, -0.42f, 0.24f), Brass);
                foreach (var side in new[] { -1, 1 })
                {
                    var shoulder = Part(root, new SphereMesh { Radius = 0.25f, Height = 0.38f, RadialSegments = 8, Rings = 4 }, new(side * 0.51f, 0.25f, 0), Steel);
                    shoulder.Scale = new(1, 0.6f, 1);
                    Box(root, new(0.1f, 0.68f, 0.045f), new(side * 0.19f, 0, 0.3f), accent);
                }

                Gem(root, new(0, 0.15f, 0.33f), accent, 0.09f);
                break;
            case "helmet":
                Part(root, new SphereMesh { Radius = 0.43f, Height = 0.72f, RadialSegments = 10, Rings = 5 }, Vector3.Zero, Steel);
                Box(root, new(0.65f, 0.1f, 0.08f), new(0, 0, 0.37f), new("131d26"));
                Box(root, new(0.07f, 0.48f, 0.1f), new(0, -0.1f, 0.41f), Brass);
                Box(root, new(0.09f, 0.25f, 0.5f), new(0, 0.42f, -0.08f), accent);
                break;
            case "wand":
                Cylinder(root, 0.045f, 1.42f, new(0, -0.14f, 0), Leather);
                Cylinder(root, 0.075f, 0.15f, new(0, 0.61f, 0), Brass);
                Gem(root, new(0, 0.93f, 0), accent, 0.25f);
                foreach (var side in new[] { -1, 1 })
                {
                    Rod(root, new(0, 0.57f, 0), new(side * 0.28f, 0.93f, 0), 0.035f, Brass);
                }

                break;
            case "shield":
                var shield = Cylinder(root, 0.62f, 0.12f, Vector3.Zero, Leather);
                shield.RotationDegrees = new(90, 0, 0);
                Box(root, new(1.02f, 0.1f, 0.08f), new(0, 0, 0.09f), Steel);
                Box(root, new(0.1f, 1.02f, 0.08f), new(0, 0, 0.09f), Steel);
                Gem(root, new(0, 0, 0.18f), accent, 0.16f);
                break;
            case "boots":
                foreach (var side in new[] { -1, 1 })
                {
                    Cylinder(root, 0.17f, 0.62f, new(side * 0.23f, 0.1f, 0), Leather);
                    Box(root, new(0.34f, 0.2f, 0.58f), new(side * 0.23f, -0.28f, 0.14f), Steel);
                    Box(root, new(0.36f, 0.09f, 0.3f), new(side * 0.23f, 0.18f, 0.04f), accent);
                }

                break;
            default:
                var ring = Part(root, new TorusMesh { InnerRadius = 0.29f, OuterRadius = 0.38f, Rings = 16, RingSegments = 8 }, Vector3.Zero, Brass);
                ring.RotationDegrees = new(90, 0, 0);
                Gem(root, new(0, 0.37f, 0), accent, 0.18f);
                break;
        }

        return root;
    }

    /// <summary>Creates an animated-character candidate with named pivots for a presentation-only motion study.</summary>
    /// <param name="kind">Zero for the existing capsule, one for a knight, two for d6, three for d20.</param>
    /// <returns>An independent actor visual without controls or combat behavior.</returns>
    public static Node3D Character(int kind)
    {
        var root = new Node3D { Name = "ActorStudy" };
        var teal = new Color("337b7c");
        if (kind == 0)
        {
            Part(root, new CapsuleMesh { Radius = 0.4f, Height = 1.8f }, new(0, 0.9f, 0), teal);
            Box(root, new(0.12f, 0.08f, 0.65f), new(0, 1, 0.65f), Brass);
        }
        else if (kind == 1)
        {
            var torso = Equipment("armor", teal);
            root.AddChild(torso);
            torso.Position = new(0, 1.12f, 0);
            var head = Equipment("helmet", teal);
            root.AddChild(head);
            head.Scale = Vector3.One * 0.65f;
            head.Position = new(0, 1.88f, 0);
            Box(root, new(0.7f, 1.1f, 0.07f), new(0, 0.92f, -0.29f), teal.Darkened(0.3f));
            foreach (var side in new[] { -1, 1 })
            {
                var arm = new Node3D { Name = side < 0 ? "LeftArm" : "RightArm", Position = new(side * 0.59f, 1.38f, 0) };
                root.AddChild(arm);
                Cylinder(arm, 0.13f, 0.6f, new(0, -0.28f, 0), Steel);
                var leg = new Node3D { Name = side < 0 ? "LeftLeg" : "RightLeg", Position = new(side * 0.22f, 0.72f, 0) };
                root.AddChild(leg);
                Cylinder(leg, 0.14f, 0.55f, new(0, -0.25f, 0), Leather);
                Box(leg, new(0.3f, 0.2f, 0.44f), new(0, -0.62f, 0.1f), Steel);
            }

            var sword = Equipment("sword", teal);
            root.GetNode<Node3D>("RightArm").AddChild(sword);
            sword.Position = new(0, -0.55f, 0.62f);
            sword.Scale = Vector3.One * 0.65f;
            sword.RotationDegrees = new(80, 0, 0);
        }
        else if (kind == 2)
        {
            var die = new Node3D { Name = "Die", Position = new(0, 1.1f, 0) };
            root.AddChild(die);
            Box(die, Vector3.One * 1.15f, Vector3.Zero, new("e2d4ae"));
            var normals = new[] { Vector3.Forward, Vector3.Back, Vector3.Left, Vector3.Right, Vector3.Up, Vector3.Down };
            int[] values = [1, 6, 2, 5, 3, 4];
            for (var face = 0; face < normals.Length; face++)
            {
                var normal = normals[face];
                var up = Math.Abs(normal.Y) > 0.5f ? Vector3.Forward : Vector3.Up;
                var right = up.Cross(normal).Normalized();
                var value = values[face];
                for (var dot = 0; dot < value; dot++)
                {
                    var center = value % 2 == 1 && dot == value - 1;
                    var x = center ? 0 : (dot % 2 == 0 ? -0.26f : 0.26f);
                    var y = center ? 0 : value == 6 ? (dot / 2 - 1) * 0.26f : dot < 2 ? -0.26f : 0.26f;
                    if (value is 2 or 3)
                    {
                        y = dot == 0 ? -0.26f : center ? 0 : 0.26f;
                    }

                    Part(die, new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 8, Rings = 4 }, normal * 0.58f + right * x + up * y, new("263c46"));
                }
            }
        }
        else
        {
            BuildD20(root);
        }

        return root;
    }

    /// <summary>Advances the selected idle, walking or attack motion without affecting gameplay.</summary>
    /// <param name="model">A model returned by <see cref="Character"/>.</param>
    /// <param name="kind">The corresponding character kind.</param>
    /// <param name="time">Elapsed presentation time in seconds.</param>
    /// <param name="motion">Zero for idle, one for walking, two for attack.</param>
    public static void Animate(Node3D model, int kind, float time, int motion)
    {
        if (kind == 1)
        {
            var swing = motion == 1 ? MathF.Sin(time * 7) * 0.6f : MathF.Sin(time * 2) * 0.035f;
            model.GetNode<Node3D>("LeftLeg").Rotation = new(swing, 0, 0);
            model.GetNode<Node3D>("RightLeg").Rotation = new(-swing, 0, 0);
            model.GetNode<Node3D>("LeftArm").Rotation = new(-swing, 0, 0);
            model.GetNode<Node3D>("RightArm").Rotation = motion == 2
                ? new(-0.4f + MathF.Sin(time * 5), 0, -0.4f) : new(swing, 0, 0);
        }
        else if (kind >= 2)
        {
            var die = model.GetNode<Node3D>("Die");
            die.Position = new(0, 1.1f + MathF.Sin(time * 2) * 0.08f, 0);
            die.Rotation = motion == 1 ? new(time * 1.6f, time * 0.4f, 0.15f)
                : new(0.15f, time * 0.35f, motion == 2 ? MathF.Sin(time * 5) * 0.5f : 0.15f);
        }
    }

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 position, Color color) =>
        Part(parent, new BoxMesh { Size = size }, position, color);

    private static MeshInstance3D Cylinder(Node3D parent, float radius, float height, Vector3 position, Color color) =>
        Part(parent, new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 10 }, position, color);

    private static MeshInstance3D Part(Node3D parent, Mesh mesh, Vector3 position, Color color)
    {
        var part = new MeshInstance3D
        {
            Mesh = mesh,
            Position = position,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.65f, Metallic = color == Steel || color == Brass ? 0.65f : 0.1f }
        };
        parent.AddChild(part);

        return part;
    }

    private static void Gem(Node3D root, Vector3 position, Color color, float radius) =>
        Part(root, new PrismMesh { Size = Vector3.One * radius * 2 }, position, color);

    private static void Rod(Node3D root, Vector3 from, Vector3 to, float radius, Color color)
    {
        var direction = to - from;
        var rod = Cylinder(root, radius, direction.Length(), (from + to) / 2, color);
        rod.Quaternion = new Quaternion(Vector3.Up, direction.Normalized());
    }

    private static void BuildD20(Node3D root)
    {
        var die = new Node3D { Name = "Die", Position = new(0, 1.1f, 0) };
        root.AddChild(die);
        var phi = (1 + MathF.Sqrt(5)) / 2;
        Vector3[] vertices = [new(-1, phi, 0), new(1, phi, 0), new(-1, -phi, 0), new(1, -phi, 0),
            new(0, -1, phi), new(0, 1, phi), new(0, -1, -phi), new(0, 1, -phi),
            new(phi, 0, -1), new(phi, 0, 1), new(-phi, 0, -1), new(-phi, 0, 1)];
        int[] faces = [0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1];
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var index = 0; index < faces.Length; index += 3)
        {
            var a = vertices[faces[index]].Normalized() * 0.85f;
            var b = vertices[faces[index + 1]].Normalized() * 0.85f;
            var c = vertices[faces[index + 2]].Normalized() * 0.85f;
            var center = (a + b + c) / 3;
            var normal = center.Normalized();
            surface.SetNormal(normal);
            surface.SetColor(index % 2 == 0 ? new("28646c") : new("347a83"));
            surface.AddVertex(a);
            surface.AddVertex(c);
            surface.AddVertex(b);
            var number = new Label3D
            {
                Text = (index / 3 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Position = center + normal * 0.008f,
                FontSize = 64,
                PixelSize = 0.004f,
                Modulate = new("f2db9f"),
                OutlineSize = 0,
                NoDepthTest = false,
                Shaded = true
            };
            die.AddChild(number);
            number.Basis = Basis.LookingAt(normal, Math.Abs(normal.Y) > 0.95f ? Vector3.Forward : Vector3.Up, true);
        }

        var mesh = new MeshInstance3D
        {
            Mesh = surface.Commit(),
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.42f, Metallic = 0.3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled }
        };
        die.AddChild(mesh);
    }
}
