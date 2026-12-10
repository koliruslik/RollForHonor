using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using RollForHonor.Godot.Diagnostics.Benchmark;

namespace RollForHonor.Godot.Diagnostics;

internal static class ExportModelVerification
{
    internal const string SuccessMessage = "Export models verified: 6 animated actors and stone golem.";

    internal static async Task Run(GameBootstrap host)
    {
        BenchmarkWorld world = null;
        var exitCode = 1;
        try
        {
            world = new BenchmarkWorld();
            host.AddChild(world);
            world.SetLoad(6);
            world.SetPhysicsProcess(false);
            foreach (var actor in world.Actors)
            {
                actor.Controls.ThinkingEnabled = false;
            }

            for (var frame = 0; frame < 3; frame++)
            {
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            if (world.Summary.AnimatedActors != 6)
            {
                throw new InvalidOperationException($"Only {world.Summary.AnimatedActors}/6 exported actor models loaded.");
            }

            var scene = GD.Load<PackedScene>("res://ThirdParty/Stan/Stan.fbx");
            if (scene is null)
            {
                throw new InvalidOperationException("The exported stone-golem scene is unavailable.");
            }

            var golem = scene.Instantiate<Node3D>();
            try
            {
                if (!golem.FindChildren("*", "", true, false).OfType<MeshInstance3D>().Any(mesh => mesh.Mesh is not null)
                    || !golem.FindChildren("*", "", true, false).OfType<Skeleton3D>().Any(skeleton => skeleton.GetBoneCount() > 0)
                    || !golem.FindChildren("*", "", true, false).OfType<AnimationPlayer>().Any(player => player.GetAnimationList().Length > 0))
                {
                    throw new InvalidOperationException("The exported stone golem lacks mesh, skeleton or animations.");
                }
            }
            finally
            {
                golem.Free();
            }

            var capturePath = OS.GetEnvironment("RFH_EXPORT_MODEL_CAPTURE");
            if (DisplayServer.GetName() != "headless" && !string.IsNullOrWhiteSpace(capturePath))
            {
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = host.GetViewport().GetTexture().GetImage();
                if (image.SavePng(capturePath) != Error.Ok)
                {
                    throw new InvalidOperationException("The exported model verification image could not be saved.");
                }
            }

            GD.Print(SuccessMessage);
            exitCode = 0;
        }
        catch (Exception error)
        {
            GD.PushError("Export model verification failed: " + error.Message);
        }
        finally
        {
            world?.Free();
            host.GetTree().Quit(exitCode);
        }
    }
}
