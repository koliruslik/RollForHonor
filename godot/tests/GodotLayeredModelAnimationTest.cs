using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Experimental.DriveModels;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks split skeleton tracks, movement-relative facing, stride rate and attacks during locomotion.</summary>
public sealed class GodotLayeredModelAnimationTest : TestClass
{
    /// <summary>Connects the native test host.</summary>
    /// <param name="testScene">The active native test scene.</param>
    public GodotLayeredModelAnimationTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>All three models keep leg motion during upper-body attacks and use backward playback for retreating.</summary>
    /// <returns>Completes after native skeleton checks and optional rendered frames.</returns>
    [Test]
    [Timeout(40_000)]
    public async Task MovementAndAttackUseIndependentSkeletonTracks()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var previous = PresentationState.Current;
        PresentationState.Apply(previous with { ExperimentalModels = true });
        try
        {
            foreach (var branch in new[] { "bow", "sword", "wand" })
            {
                var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
                runtime.AddChild(arena);
                var starter = branch switch { "sword" => "strength-weapon-travel", "wand" => "intelligence-weapon-travel", _ => "dexterity-weapon-travel" };
                arena.SelectStarterWeapon(starter).ShouldBeTrue();
                var actor = arena.Player;
                actor.Controls.HardwareInput = false;
                actor.SetPhysicsProcess(false);
                arena.CameraRig.Camera.Size = 8;
                arena.CameraRig.GlobalPosition = actor.GlobalPosition;
                try
                {
                    arena.GetNode<WorldPresentation>("WorldPresentation")._Process(0.2);
                    var presenter = actor.GetNode<ExperimentalActorModel>("Visual/ExperimentalModel");
                    var visual = actor.GetNode<Node3D>("Visual");
                    visual.Rotation = Vector3.Zero;
                    actor.Velocity = Vector3.Zero;
                    presenter._Process(0.1);
                    var layers = presenter.AnimationLayers;
                    var torso = layers.Skeleton.FindBone("Torso");
                    var restForward = layers.Skeleton.GetBoneGlobalRest(torso).Basis.Inverse() * Vector3.Back;
                    var torsoForward = Vector3.Zero;
                    layers.Skeleton.GetNode<UpperBodyAim>("UpperBodyAim").ModificationProcessed += () =>
                    {
                        var forward = layers.Skeleton.GlobalBasis * layers.Skeleton.GetBoneGlobalPose(torso).Basis * restForward;
                        forward.Y = 0;
                        torsoForward = forward.Normalized();
                    };
                    for (var frame = 0; frame < 3; frame++)
                    {
                        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                    }

                    var standingAim = torsoForward;
                    actor.Velocity = Vector3.Right * 4;
                    for (var frame = 0; frame < 30; frame++)
                    {
                        presenter._Process(1.0 / 60);
                    }

                    for (var frame = 0; frame < 3; frame++)
                    {
                        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                    }

                    standingAim.Dot(torsoForward).ShouldBeGreaterThan(0.9f);
                    layers.Lower.CurrentAnimation.ToString().ShouldBe("Run");
                    layers.ReferenceRunSpeed.ShouldBeGreaterThan(0);
                    var model = presenter.GetChild<Node3D>(0);
                    model.GlobalBasis.Z.Normalized().Dot(Vector3.Right).ShouldBeGreaterThan(0.99f);
                    visual.GlobalBasis.Z.Normalized().Dot(Vector3.Back).ShouldBeGreaterThan(0.999f);
                    layers.Lower.SpeedScale.ShouldBe(4 / layers.ReferenceRunSpeed, 0.001f);
                    var leg = layers.Skeleton.FindBone("UpperLeg.L");
                    var before = layers.Skeleton.GetBonePoseRotation(leg);
                    layers.Attack();
                    for (var frame = 0; frame < 4; frame++)
                    {
                        presenter._Process(1.0 / 60);
                    }

                    layers.Lower.CurrentAnimation.ToString().ShouldBe("Run");
                    layers.Upper.CurrentAnimation.ToString().ShouldBe(branch switch { "sword" => "Sword_Attack", "wand" => "Spell1", _ => "Bow_Shoot" });
                    Mathf.Abs(before.Dot(layers.Skeleton.GetBonePoseRotation(leg))).ShouldBeLessThan(0.99999f);
                    var upper = layers.Upper.GetAnimation(layers.Upper.CurrentAnimation);
                    Enumerable.Range(0, upper.GetTrackCount()).All(track => !upper.TrackGetPath(track).ToString().Contains("UpperLeg")).ShouldBeTrue();
                    await Capture($"moving-attack-{branch}.png");
                    actor.Velocity = Vector3.Back * 4;
                    for (var frame = 0; frame < 30; frame++)
                    {
                        presenter._Process(1.0 / 60);
                    }

                    model.GlobalBasis.Z.Normalized().Dot(Vector3.Forward).ShouldBeGreaterThan(0.99f);
                    layers.Lower.SpeedScale.ShouldBeLessThan(0);
                    for (var frame = 0; frame < 90; frame++)
                    {
                        presenter._Process(1.0 / 60);
                    }

                    layers.Upper.CurrentAnimation.ToString().ShouldBe("Idle_Weapon");
                    actor.Velocity = Vector3.Zero;
                    presenter._Process(1.0 / 60);
                    layers.Lower.CurrentAnimation.ToString().ShouldBe("Idle");
                    if (branch == "wand")
                    {
                        actor.GetRequiredComponent<ProjectileAttack>().RequestAttack(actor.AimPoint + Vector3.Forward * 20);
                        presenter._Process(1.0 / 60);
                        var charge = arena.GetChildren().OfType<ChargedWeaponDelivery>().Single();
                        for (var frame = 0; frame < 6; frame++)
                        {
                            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                        }

                        charge._Process(0);
                        presenter.TryGetChargeOrigin(out var tip).ShouldBeTrue();
                        charge.GlobalPosition.DistanceTo(tip).ShouldBeLessThan(0.001f);
                        var staff = model.FindChild("Wizard_Staff", true, false) as MeshInstance3D;
                        staff.ShouldNotBeNull();
                        var localCharge = staff.ToLocal(charge.GlobalPosition);
                        localCharge.Z.ShouldBeGreaterThan(0.5f);
                        visual.RotateY(0.8f);
                        charge._Process(0);
                        presenter.TryGetChargeOrigin(out tip).ShouldBeTrue();
                        charge.GlobalPosition.DistanceTo(tip).ShouldBeLessThan(0.001f);
                        await Capture("wand-charge-tip.png");
                        charge.Cancel();
                    }

                    var mode = actor.GetRequiredComponent<ActorState>();
                    mode.Configure(() => true);
                    mode.PhysicsStep(0);
                    presenter._Process(1.0 / 60);
                    layers.Lower.Active.ShouldBeFalse();
                    layers.Upper.Active.ShouldBeFalse();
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

    private async Task Capture(string name)
    {
        await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        var path = OS.GetEnvironment("RFH_ANIMATION_CAPTURES");
        if (!string.IsNullOrEmpty(path) && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(path.PathJoin(name));
        }
    }
}
