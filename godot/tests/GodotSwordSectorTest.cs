using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.CombatDemo;
using RollForHonor.Godot.Gameplay.Combat;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks mirrored sword visuals and actual sector contacts using the native arena camera and physics.</summary>
/// <param name="testScene">Running engine test host.</param>
public sealed class GodotSwordSectorTest(Node testScene) : TestClass(testScene)
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>Screen-left and screen-right arcs have identical projected extents under the actual angled camera.</summary>
    [Test]
    public void MirroredArcsHaveEqualProjectedSize()
    {
        var arena = Create();
        try
        {
            var camera = arena.CameraRig.Camera;
            var origin = arena.Player.AimPoint;
            var right = camera.GlobalBasis.X;
            right.Y = 0;
            right = right.Normalized();
            var data = arena.Player.GetRequiredComponent<WeaponSkills>().Template.Parameters;
            foreach (var secondary in new[] { false, true })
            {
                var radius = data.GetProperty(secondary ? "strikeRange" : "primaryRange").GetSingle();
                var dot = data.GetProperty("sectorDot").GetSingle();
                var left = ProjectedSize(camera, AttackVisuals.SlashPoints(origin, -right, radius, dot));
                var mirrored = ProjectedSize(camera, AttackVisuals.SlashPoints(origin, right, radius, dot));
                GD.Print($"Sword projected extents: left={left}; right={mirrored}");
                Math.Abs(left.X - mirrored.X).ShouldBeLessThan(0.02f);
                Math.Abs(left.Y - mirrored.Y).ShouldBeLessThan(0.02f);
            }
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Boundary targets inside the configured sector are contacted identically in all four horizontal directions.</summary>
    /// <returns>Completes after native melee windows and optional left/right screenshots.</returns>
    [Test]
    public async Task ContactsAreSymmetricAndMatchTheConfiguredArc()
    {
        foreach (var side in new[] { "left", "right", "forward", "back" })
        {
            var arena = Create();
            try
            {
                var right = arena.CameraRig.Camera.GlobalBasis.X;
                right.Y = 0;
                right = right.Normalized();
                var direction = side switch { "left" => -right, "right" => right, "forward" => right.Cross(Vector3.Up), _ => -right.Cross(Vector3.Up) };
                var data = arena.Player.GetRequiredComponent<WeaponSkills>().Template.Parameters;
                var radius = data.GetProperty("primaryRange").GetSingle();
                var halfAngle = Mathf.Acos(data.GetProperty("sectorDot").GetSingle());
                var center = arena.Player.GlobalPosition;
                var inside = new[] { -1, 1 }
                    .Select(sign => Target(arena, center + direction.Rotated(Vector3.Up, sign * (halfAngle - 0.06f)) * (radius - 0.15f)))
                    .ToArray();
                var outsideAngle = Target(arena, center + direction.Rotated(Vector3.Up, halfAngle + 0.08f) * (radius - 0.15f));
                var outsideRange = Target(arena, center + direction * (radius + 0.15f));
                var hits = new System.Collections.Generic.List<RollForHonor.Domain.Combat.State.Models.CombatantId>();
                arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, read, _) =>
                {
                    contact.Impact.IsCommitted.ShouldBeTrue();
                    hits.Add(read.Target.Id);
                };
                await Frames(3);
                arena.Player.GetNode<Node3D>("Visual").Rotation = new(0, Mathf.Atan2(-direction.X, -direction.Z), 0);
                arena.Player.GetRequiredComponent<ProjectileAttack>().RequestAttack(arena.Player.AimPoint + direction * 5);
                var paused = TestScene.GetTree().Paused;
                TestScene.GetTree().Paused = true;
                try
                {
                    await Capture($"sword-{side}.png");
                }
                finally
                {
                    TestScene.GetTree().Paused = paused;
                }

                await Frames(18);
                hits.Count.ShouldBe(2);
                inside.All(target => hits.Contains(target.CombatantId)).ShouldBeTrue();
                hits.ShouldNotContain(outsideAngle.CombatantId);
                hits.ShouldNotContain(outsideRange.CombatantId);
            }
            finally
            {
                arena.Free();
            }
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RoundArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("strength-weapon-travel").ShouldBeTrue();
        arena.RoundsEnabled = false;
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;
        arena.Opponent.Position += Vector3.Right * 100;
        foreach (var body in arena.GetNode<Node3D>("Targets").GetChildren().OfType<Node3D>())
        {
            body.Position += Vector3.Right * 100;
        }

        return arena;
    }

    private DemoCombatant Target(GreyboxArena arena, Vector3 point)
    {
        var target = GD.Load<PackedScene>("res://Arena/TrainingTarget.tscn").Instantiate<DemoCombatant>();
        target.Position = point;
        target.GetNode<CollisionShape3D>("Shape").Shape = new SphereShape3D { Radius = 0.06f };
        target.GetNode<MeshInstance3D>("Mesh").Scale = Vector3.One * 0.16f;
        target.GetNode<Label3D>("Name").Hide();
        arena.AddChild(target);
        Runtime.CombatState.AddCombatant(new(target.CombatantId, 1000, 1000, 0, 0, [], []));
        return target;
    }

    private static Vector2 ProjectedSize(Camera3D camera, Vector3[] points)
    {
        var projected = points.Select(camera.UnprojectPosition).ToArray();
        return new(projected.Max(point => point.X) - projected.Min(point => point.X), projected.Max(point => point.Y) - projected.Min(point => point.Y));
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_SWORD_CAPTURE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name)).ShouldBe(Error.Ok);
        }
    }
}
