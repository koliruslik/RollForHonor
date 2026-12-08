using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Experimental.DriveModels;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks the wizard's visible facing and the charged staff animation in the native skeleton.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotStaffAnimationTest(Node testScene) : TestClass(testScene)
{
    /// <summary>The staff rises during preparation, holds, then resumes without a pose restart and fires once toward aim.</summary>
    /// <returns>Completes after native poses, a moving charge and optional rendered captures.</returns>
    [Test]
    public async Task WizardFacesTheAimDirection()
    {
        var previous = PresentationState.Current;
        PresentationState.Apply(previous with { ExperimentalModels = true });
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        try
        {
            arena.SelectStarterWeapon("intelligence-weapon-travel").ShouldBeTrue();
            var actor = arena.Player;
            actor.Controls.HardwareInput = false;
            actor.SetPhysicsProcess(false);
            actor.GetNode<Node3D>("Visual").Rotation = Vector3.Zero;
            arena.GetNode<WorldPresentation>("WorldPresentation")._Process(0.2);
            var model = actor.GetNode<ExperimentalActorModel>("Visual/ExperimentalModel");
            model._Process(0.1);
            model.SetProcess(false);
            arena.CameraRig.GlobalPosition = actor.GlobalPosition;
            var camera = arena.CameraRig.Camera;
            camera.Position = new(5, 5, -8);
            camera.LookAt(actor.GlobalPosition + Vector3.Up);
            camera.Size = 7;
            arena.GetNode<CanvasLayer>("Presentation").Hide();
            await Pose();
            AssertFacing(model, Vector3.Forward);
            var visual = actor.GetNode<Node3D>("Visual");
            foreach (var angle in new[] { Mathf.Pi / 2, Mathf.Pi, -Mathf.Pi / 2, 0 })
            {
                visual.Rotation = new(0, angle, 0);
                model._Process(0.1);
                await Pose();
                AssertFacing(model, -visual.GlobalBasis.Z.Normalized());
            }

            model.TryGetChargeOrigin(out var restingTip).ShouldBeTrue();
            await Capture("staff-idle.png");

            var launcher = actor.GetRequiredComponent<ProjectileAttack>();
            launcher.RequestAttack(actor.AimPoint + Vector3.Forward * 20);
            var charge = arena.GetChildren().OfType<ChargedWeaponDelivery>().Single();
            charge.SetPhysicsProcess(false);
            charge._PhysicsProcess(0.15);
            model._Process(0.15);
            await Pose();
            model.TryGetChargeOrigin(out var raisingTip).ShouldBeTrue();
            raisingTip.Y.ShouldBeGreaterThan(restingTip.Y + 0.3f);
            await Capture("staff-raising.png");

            charge._PhysicsProcess(0.3);
            model._Process(0.3);
            await Pose();
            model.TryGetChargeOrigin(out var heldTip).ShouldBeTrue();
            heldTip.Y.ShouldBeGreaterThan(restingTip.Y + 0.5f);
            model.AnimationLayers.Upper.CurrentAnimationPosition.ShouldBe(StaffCastTiming.HoldFrame, 0.001);
            charge._PhysicsProcess(0.3);
            model._Process(0.3);
            await Pose();
            model.TryGetChargeOrigin(out var stillHeldTip).ShouldBeTrue();
            heldTip.DistanceTo(stillHeldTip).ShouldBeLessThan(0.01f);
            AssertFacing(model, Vector3.Forward);
            await Capture("staff-held.png");

            actor.Velocity = Vector3.Right * 4;
            for (var frame = 0; frame < 30; frame++)
            {
                model._Process(1.0 / 60);
            }

            await Pose();
            AssertFacing(model, Vector3.Forward);
            model.AnimationLayers.Lower.CurrentAnimation.ToString().ShouldBe("Run");
            model.AnimationLayers.Upper.CurrentAnimationPosition.ShouldBe(StaffCastTiming.HoldFrame, 0.001);
            actor.Velocity = Vector3.Zero;
            model._Process(0.3);

            charge._PhysicsProcess(0.2);
            charge.ReleaseEarly();
            charge._PhysicsProcess(0);
            charge.FullPower.ShouldBeFalse();
            charge._PhysicsProcess(0.1);
            model._Process(0.1);
            await Pose();
            charge.IsReleasing.ShouldBeTrue();
            launcher.LastAttack.ShouldBeNull();
            model.AnimationLayers.Upper.CurrentAnimationPosition.ShouldBeGreaterThan(StaffCastTiming.HoldFrame);
            await Capture("staff-releasing.png");

            charge._PhysicsProcess(0.11);
            launcher.LastAttack.ShouldNotBeNull();
            launcher.LastAttack.Attack.SkillBaseDamageMultiplier.ShouldBe(0.5m);
            arena.GetChildren().OfType<RollForHonor.Godot.Gameplay.Projectiles.AirborneProjectile>().Single().Direction.Dot(Vector3.Forward).ShouldBeGreaterThan(0.99f);
            model.AnimationLayers.Upper.CurrentAnimationPosition.ShouldBe(StaffCastTiming.FireFrame, 0.001);
            actor.GetRequiredComponent<WeaponSkills>().IsCharging.ShouldBeFalse();
            model._Process(0);
            await Pose();
            await Capture("staff-fired.png");
            model._Process(0.2);
            model.AnimationLayers.Upper.CurrentAnimationPosition.ShouldBeGreaterThan(StaffCastTiming.FireFrame);
            model._Process(1);
            model._Process(0.02);
            model.AnimationLayers.Upper.CurrentAnimation.ToString().ShouldBe("Idle_Weapon");
        }
        finally
        {
            arena.Free();
            PresentationState.Apply(previous);
        }
    }

    /// <summary>A saved release resumes its remaining windup and retains power captured before crossing the full-power threshold.</summary>
    [Test]
    public void ReleaseStatePreservesItsFramePowerAndSingleShot()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        try
        {
            arena.SelectStarterWeapon("intelligence-weapon-travel");
            arena.Player.Controls.HardwareInput = false;
            var shots = new List<bool>();
            var original = new ChargedWeaponDelivery();
            original.Configure(arena.Player, runtime.CombatState, 1.2, 1 / 1.2, shots.Add, () => { });
            arena.AddChild(original);
            original.SetPhysicsProcess(false);
            original._PhysicsProcess(0.95);
            original.ReleaseEarly();
            original._PhysicsProcess(0);
            original._PhysicsProcess(0.1);
            var saved = original.CaptureState();
            var time = original.CastTime;
            original.Cancel();
            var restored = new ChargedWeaponDelivery();
            restored.Configure(arena.Player, runtime.CombatState, 1.2, 1 / 1.2, shots.Add, () => { });
            restored.RestoreState(saved);
            arena.AddChild(restored);
            restored.SetPhysicsProcess(false);
            restored.CastTime.ShouldBe(time);
            restored._PhysicsProcess(0.09);
            shots.ShouldBeEmpty();
            restored._PhysicsProcess(0.02);
            restored._PhysicsProcess(1);
            shots.ShouldBe(new[] { false });
            var legacy = new ChargedWeaponDelivery();
            legacy.Configure(arena.Player, runtime.CombatState, 1.2, 1 / 1.2, shots.Add, () => { });
            legacy.RestoreState(System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                Value0 = 1.2,
                Value1 = 1 / 1.2,
                Value2 = 0.4,
                Value3 = false,
                Value4 = false
            }));
            arena.AddChild(legacy);
            legacy.SetPhysicsProcess(false);
            legacy.Progress.ShouldBe(0.4 / 1.2, 0.000001);
            legacy.IsReleasing.ShouldBeFalse();
            legacy.Cancel();
        }
        finally
        {
            arena.Free();
        }
    }

    private void AssertFacing(ExperimentalActorModel model, Vector3 aim)
    {
        var face = model.FindChildren("Face", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Single();
        var direction = face.GlobalBasis.Z;
        direction.Y = 0;
        direction.Normalized().Dot(aim).ShouldBeGreaterThan(0.95f);
    }

    private async Task Pose()
    {
        for (var frame = 0; frame < 4; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Capture(string name)
    {
        var folder = OS.GetEnvironment("RFH_STAFF_CAPTURES");
        if (folder.Length > 0 && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(folder.PathJoin(name));
        }
    }
}
