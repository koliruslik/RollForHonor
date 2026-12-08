using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Diagnostics.EffectsPreview;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks arena decoration preserves collision layout and renders all four standalone variants.</summary>
/// <param name="testScene">The native test host.</param>
public sealed class GodotArenaDressingTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Architecture adds no colliders and keeps authored obstacles while weather remains configurable.</summary>
    /// <returns>Completes after inspecting all themes and optionally capturing rendered frames.</returns>
    [Test]
    [Timeout(40_000)]
    public async Task DecorationPreservesGameplayAndSupportsWeather()
    {
        var previous = PresentationState.Current;
        PresentationState.Apply(previous with { Atmosphere = true, Fog = 0.3f, Weather = 1, Exposure = 1 });
        var preview = GD.Load<PackedScene>("res://Diagnostics/EffectsPreview/ArenaPreview.tscn").Instantiate<ArenaPreview>();
        TestScene.AddChild(preview);
        try
        {
            for (var index = 0; index < 4; index++)
            {
                preview.ShowMap(index);
                var map = preview.Map;
                var architecture = map.GetNode<Node3D>("Architecture");
                architecture.FindChildren("*", "CollisionObject3D", true, false).Count.ShouldBe(0);
                var bodies = map.GetChildren().OfType<StaticBody3D>().ToArray();
                bodies.Length.ShouldBe(index switch { 3 => 5, 0 => 7, _ => 8 });
                bodies[0].Name.ToString().ShouldBe("Base");
                bodies[0].Position.ShouldBe(new Vector3(-15, -0.5f, 24));
                bodies.All(body => body.CollisionLayer == 16).ShouldBeTrue();
                architecture.GetChildren().OfType<MeshInstance3D>().Count().ShouldBe(5);
                architecture.GetChildren().OfType<OmniLight3D>().Count().ShouldBe(index == 3 ? 12 : 8);
                if (index == 0)
                {
                    bodies.Skip(5).Select(body => body.Position).ShouldBe(new[] { new Vector3(-22, 1.2f, 18), new(-7, 1.2f, 32) });
                }

                var material = (ShaderMaterial)map.GetNode<MeshInstance3D>("Base/Mesh").MaterialOverride;
                material.GetShaderParameter("paved").AsBool().ShouldBeTrue();
                await Capture($"arena-{index}.png");
            }

            foreach (var weather in new[] { 2, 5, 1 })
            {
                PresentationState.Apply(previous with { Weather = weather, GroundWeather = true, Atmosphere = true });
                var material = (ShaderMaterial)preview.Map.GetNode<MeshInstance3D>("Base/Mesh").MaterialOverride;
                material.GetShaderParameter("weather").AsInt32().ShouldBe(weather);
                await Capture($"arena-weather-{weather}.png");
            }

            PresentationState.Apply(previous with { EffectsDistance = 25 });
            preview.Map.GetNode<Node3D>("Architecture").GetChildren().OfType<OmniLight3D>()
                .All(light => light.DistanceFadeEnabled && Mathf.IsEqualApprox(light.DistanceFadeBegin, 20)).ShouldBeTrue();
        }
        finally
        {
            preview.Free();
            PresentationState.Apply(previous);
        }
    }

    private async Task Capture(string filename)
    {
        for (var frame = 0; frame < 12; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        var folder = OS.GetEnvironment("RFH_ARENA_CAPTURES");
        if (folder.Length > 0 && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(folder.PathJoin(filename));
        }
    }
}
