using System;
using System.Linq;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Application.Combat.Models;
using Godot;

namespace RollForHonor.Godot.Gameplay.Projectiles;

public partial class AirborneProjectile
{
    internal SavedDelivery CaptureDelivery() => new("projectile", _attack.SourceId, null, _attack.CaptureSnapshot(),
        System.Text.Json.JsonSerializer.SerializeToElement(0), SavedVector.From(GlobalPosition), SceneFilePath, SavedVector.From(Direction), Speed,
        GetChildren().OfType<WeaponProjectileVisual>().Any(visual => visual.IsMagic), []);

    internal static AirborneProjectile RestoreDelivery(SavedDelivery saved, DynamicEntity source, AttackInstance attack)
    {
        var projectile = GD.Load<PackedScene>(saved.Scene).Instantiate<AirborneProjectile>();
        projectile.Speed = saved.Speed;
        var launcher = source.GetRequiredComponent<ProjectileAttack>();
        projectile.Initialize(attack, source, saved.Direction!.Value, body => launcher.ResolveBody(attack, body));
        projectile.Position = saved.Position.Value;
        projectile.AddChild(new WeaponProjectileVisual { IsMagic = saved.Magic });
        return projectile;
    }
}
