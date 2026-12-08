using Godot;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Gameplay.Runs;

internal static class RunMapBuilder
{
    internal static readonly Rect2 Bounds = new(-47, -6, 64, 60);
    internal static readonly Rect2 SpawnBounds = new(-43, -2, 56, 52);
    internal static readonly Rect2I NavigationRegion = new(-23, -2, 31, 29);
    internal static readonly Vector3 LootCachePosition = new(-12, 0.05f, 39);

    internal static Node3D BuildLootCache()
    {
        var cache = new Node3D { Name = "TravelLoot", Position = LootCachePosition };
        cache.AddChild(new MeshInstance3D
        {
            Position = Vector3.Up * 0.45f,
            Mesh = new BoxMesh { Size = new Vector3(1.1f, 0.8f, 0.8f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("9b7945") }
        });
        var label = new Label3D
        {
            Position = Vector3.Up * 1.3f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 32,
            PixelSize = 0.006f
        };
        cache.AddChild(label);
        L.OnChanged(label, () => label.Text = L.Text("Uncollected loot"));
        cache.Hide();
        return cache;
    }

    internal static Node3D Build(string theme)
    {
        var root = new Node3D { Name = "RunMap" };
        var floor = theme switch
        {
            "crossing" => new Color("484039"),
            "barricades" => new Color("3a444e"),
            "boss" => new Color("433b46"),
            _ => new Color("454c49")
        };
        Box(root, new(-15, -0.5f, 24), new(80, 1, 80), floor);
        root.GetChild<StaticBody3D>(0).Name = "Base";
        Box(root, new(-47, 1.5f, 24), new(1, 3, 60), floor.Lightened(0.15f));
        Box(root, new(17, 1.5f, 24), new(1, 3, 60), floor.Lightened(0.15f));
        Box(root, new(-15, 1.5f, -6), new(64, 3, 1), floor.Lightened(0.15f));
        Box(root, new(-15, 1.5f, 54), new(64, 3, 1), floor.Lightened(0.15f));

        if (theme == "boss")
        {
            ArenaDressing.Attach(root, theme);
            return root;
        }

        var positions = theme switch
        {
            "barricades" => new[] { new Vector3(-24, 1.2f, 19), new(-7, 1.2f, 29), new(-20, 1.2f, 35) },
            "crossing" => new[] { new Vector3(-23, 1.2f, 27), new(-8, 1.2f, 18), new(-9, 1.2f, 36) },
            _ => new[] { new Vector3(-22, 1.2f, 18), new(-7, 1.2f, 32) }
        };
        foreach (var position in positions)
        {
            Box(root, position, new(theme == "barricades" ? 6 : 3, 2.4f, 2), floor.Lightened(0.22f));
        }

        ArenaDressing.Attach(root, theme);
        return root;
    }

    private static void Box(Node3D root, Vector3 position, Vector3 size, Color color)
    {
        var body = new StaticBody3D { Position = position, CollisionLayer = 16, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 1 }
        });
        root.AddChild(body);
    }
}
