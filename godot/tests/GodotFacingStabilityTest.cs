using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Experimental.DriveModels;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks visible facing through repeated direction changes, attacks and locomotion transitions.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotFacingStabilityTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Every weapon model keeps its head facing aim after repeated strafing and animation changes.</summary>
    /// <returns>Completes after evaluating the native skeleton modifiers across all three branches.</returns>
    [Test]
    public async Task FacingSurvivesRepeatedMovementAndAttacks()
    {
        var previous = PresentationState.Current;
        PresentationState.Apply(previous with { ExperimentalModels = true });
        var runtime = TestScene.GetTree().Root.GetChildren()
            .OfType<GameBootstrap>()
            .Single();
        try
        {
            foreach (var branch in new[] { "strength", "dexterity", "intelligence" })
            {
                var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
                runtime.AddChild(arena);
                arena.SetPhysicsProcess(false);
                try
                {
                    arena.SelectStarterWeapon($"{branch}-weapon-travel");
                    var actor = arena.Player;
                    actor.Controls.HardwareInput = false;
                    actor.SetPhysicsProcess(false);
                    arena.GetNode<RollForHonor.Godot.Gameplay.Presentation.WorldPresentation>("WorldPresentation")._Process(0.2);
                    var visual = actor.GetNode<Node3D>("Visual");
                    var model = visual.GetNode<ExperimentalActorModel>("ExperimentalModel");
                    model.SetProcess(false);
                    model._Process(0);
                    var head = new BoneAttachment3D { BoneName = "Head" };
                    model.AnimationLayers.Skeleton.AddChild(head);
                    for (var frame = 0; frame < 120; frame++)
                    {
                        visual.Rotation = new(0, frame * 0.37f, 0);
                        actor.Velocity = frame % 30 < 5 ? Vector3.Zero
                            : new Vector3(Mathf.Sin(frame * 0.21f), 0, Mathf.Cos(frame * 0.21f)) * 4;
                        model._Process(1.0 / 30);
                        if (frame % 17 == 0)
                        {
                            model.AnimationLayers.Attack();
                        }

                        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                        var facing = head.GlobalBasis.Z;
                        facing.Y = 0;
                        facing.Normalized().Dot(-visual.GlobalBasis.Z.Normalized()).ShouldBeGreaterThan(0.95f,
                            $"{branch}, frame {frame}");
                    }
                }
                finally
                {
                    arena.Free();
                }
            }
        }
        finally
        {
            PresentationState.Apply(previous);
        }
    }
}
