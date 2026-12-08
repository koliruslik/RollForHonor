using System;
using System.Linq;
using Godot;

namespace RollForHonor.Godot.Gameplay.Combat;

internal static class AttackVisuals
{
    internal static StandardMaterial3D Material(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = color,
        EmissionEnabled = true,
        Emission = color,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = false
    };

    internal static void Ribbon(Node3D parent, Vector3[] points, Color color, float width, double lifetime, int priority = 0)
    {
        if (points.Length < 2)
        {
            return;
        }

        var mesh = new ImmediateMesh();
        var material = Material(color);
        material.RenderPriority = priority;
        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, material);
        for (var index = 1; index < points.Length; index++)
        {
            var tangent = (points[index] - points[index - 1]).Normalized();
            var side = tangent.Cross(Vector3.Up).Normalized();
            if (side.IsZeroApprox())
            {
                side = Vector3.Right;
            }

            side *= width / 2;
            var a = points[index - 1] - side;
            var b = points[index - 1] + side;
            var c = points[index] - side;
            var d = points[index] + side;
            foreach (var vertex in new[] { a, b, c, c, b, d })
            {
                mesh.SurfaceAddVertex(vertex);
            }
        }

        mesh.SurfaceEnd();
        var visual = TransientAttackMesh.Create(mesh, material);
        visual.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(visual);
        visual.Fade(lifetime);
    }

    internal static void Lightning(Node3D parent, Vector3 from, Vector3 to)
    {
        var direction = to - from;
        var side = direction.Normalized().Cross(Vector3.Up).Normalized();
        var points = Enumerable.Range(0, 13)
            .Select(index => from.Lerp(to, index / 12f) + (index is 0 or 12 ? Vector3.Zero
                : side * (index % 2 == 0 ? 0.22f : -0.22f) + Vector3.Up * Mathf.Sin(index * 2.3f) * 0.12f))
            .ToArray();
        Ribbon(parent, points, new("598dcc"), 0.24f, 0.32);
        Ribbon(parent, points, new("e6f8ff"), 0.055f, 0.22, 1);
        Impact(parent, to, new("a3dfff"));
        Flash(parent, to, new("8dcfff"), 6, 0.35);
    }

    internal static void Flash(Node3D parent, Vector3 point, Color color, float radius, double lifetime)
    {
        var light = new OmniLight3D { Position = point, LightColor = color, LightEnergy = 2.5f, OmniRange = radius };
        parent.AddChild(light);
        var tween = light.CreateTween();
        tween.TweenProperty(light, "light_energy", 0f, lifetime);
        tween.TweenCallback(Callable.From(light.QueueFree));
    }

    internal static Vector3[] SlashPoints(Vector3 origin, Vector3 forward, float radius, float sectorDot)
    {
        var right = forward.Cross(Vector3.Up);
        var halfAngle = Mathf.Acos(sectorDot);
        return Enumerable.Range(0, 19)
            .Select(index =>
            {
                var angle = Mathf.Lerp(-halfAngle, halfAngle, index / 18f);
                return origin + (forward * Mathf.Cos(angle) + right * Mathf.Sin(angle)) * radius;
            })
            .ToArray();
    }

    internal static void Slash(Node3D parent, Vector3 origin, Vector3 forward, bool heavy, float radius, float sectorDot)
    {
        var points = SlashPoints(origin, forward, radius, sectorDot);
        Ribbon(parent, points, new Color("d2af68"), heavy ? 0.42f : 0.26f, 0.22);
        Ribbon(parent, points, new Color("fff3d0"), 0.06f, 0.16, 1);
    }

    internal static void Ring(Node3D parent, Vector3 origin, Color color, float radius, double lifetime = 0.3)
    {
        Ribbon(parent, Enumerable.Range(0, 33)
            .Select(index => origin + new Vector3(Mathf.Cos(index * Mathf.Tau / 32), 0, Mathf.Sin(index * Mathf.Tau / 32)) * radius)
            .ToArray(), color, 0.06f, lifetime);
    }

    internal static void Impact(Node3D parent, Vector3 point, Color color)
    {
        for (var index = 0; index < 7; index++)
        {
            var angle = index * Mathf.Tau / 7;
            var offset = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle * 2) * 0.6f, Mathf.Sin(angle)) * 0.6f;
            Ribbon(parent, [point + offset * 0.15f, point + offset], color, 0.045f, 0.24);
        }
    }
}
