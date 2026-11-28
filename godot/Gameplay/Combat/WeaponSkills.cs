#nullable enable
using System;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Movement;

namespace RollForHonor.Godot.Gameplay.Combat;

/// <summary>Executes shared weapon templates for any configured actor, independently of player input or enemy decisions.</summary>
public partial class WeaponSkills : EntityComponent
{
    /// <summary>Gets the source-local secondary cooldown key shared across weapon changes.</summary>
    public const string SecondaryKey = "weapon-secondary";

    /// <summary>Gets the current immutable weapon template.</summary>
    public WeaponSkillTemplate Template => WeaponSkillCatalog.ForWeapon(_weapon?.Invoke(), _fallbackBranch);

    /// <summary>Gets the equipped or explicitly configured weapon branch.</summary>
    public string Branch => Template.Branch;

    /// <summary>Gets the English secondary skill name.</summary>
    public string SecondaryName => Template.SecondaryName;

    /// <summary>Gets the secondary base mana cost.</summary>
    public decimal SecondaryMana => Template.Mana;

    /// <summary>Gets secondary recovery in unpaused game seconds.</summary>
    public double SecondaryCooldown => Template.Cooldown;

    private Func<ItemInstance?>? _weapon;
    private Func<decimal> _speed = () => 1;
    private ICombatStateAdapter _state = null!;
    private ProjectileAttack _launcher = null!;
    private WeaponEquipmentVisual? _visual;
    private string _fallbackBranch = "bow";
    private AttackDefinition? _primary;

    /// <inheritdoc />
    public override void OnComponentsInitialized() => _launcher = Host.GetRequiredComponent<ProjectileAttack>();

    /// <inheritdoc />
    public override void _Process(double delta) => _visual?.SetBranch(Branch);

    /// <summary>Connects shared execution to equipment or an authored actor template and optional target eligibility.</summary>
    /// <param name="weapon">Reads equipped weapons at command execution; may return null for enemies without inventory equipment.</param>
    /// <param name="speed">Reads the resolved attack-speed coefficient.</param>
    /// <param name="state">The session's authoritative combat reader.</param>
    /// <param name="fallbackBranch">Registered actor weapon branch when equipment is absent.</param>
    /// <param name="primary">Optional authored primary damage, accuracy and cadence for an unequipped actor.</param>
    /// <param name="canHit">Optional faction/target filter shared by projectiles, melee and lightning.</param>
    public void Configure(Func<ItemInstance?> weapon, Func<decimal> speed, ICombatStateAdapter state,
        string fallbackBranch = "bow", AttackDefinition? primary = null, Func<Node3D, bool>? canHit = null)
    {
        _ = WeaponSkillCatalog.Get(fallbackBranch);
        _weapon = weapon;
        _speed = speed;
        _state = state;
        _fallbackBranch = fallbackBranch;
        _primary = primary;
        _launcher.CanHit = canHit;
        var actorVisual = Host.GetNodeOrNull<Node3D>("Visual");
        if (actorVisual is not null && _visual is null)
        {
            actorVisual.GetNodeOrNull<Node3D>("ArrowShaft")?.Hide();
            actorVisual.GetNodeOrNull<Node3D>("ArrowTip")?.Hide();
            _visual = new WeaponEquipmentVisual { Name = "EquippedWeapon" };
            actorVisual.AddChild(_visual);
            _visual.SetBranch(Branch);
        }

        _launcher.AttackProvider = () => CreateDefinition(false);
        _launcher.PrimaryDelivery = (attack, point) => Deliver(attack, point,
            WeaponSkillCatalog.Get(attack.Attack.Tags.HasFlag(AttackTags.Melee) ? "sword"
                : attack.Attack.Tags.HasFlag(AttackTags.Spell) ? "wand" : "bow"), false);
    }

    /// <summary>Requests the current secondary through shared Application admission.</summary>
    /// <param name="point">World-space aim supplied by any controller.</param>
    /// <returns>The actual launch response, including resource/cooldown refusal.</returns>
    public AttackStartResult RequestSecondary(Vector3 point)
    {
        var template = Template;
        var attack = template.CreateAttack(_weapon?.Invoke(), _speed(), true, _primary);
        return _launcher.RequestAttack(point, attack, (instance, aim) => Deliver(instance, aim, template, true));
    }

    /// <summary>Captures the current template and actor weapon content without launching.</summary>
    /// <param name="secondary">True for secondary; false for the primary attack.</param>
    /// <returns>An immutable definition independent of controller type.</returns>
    public AttackDefinition CreateDefinition(bool secondary) => Template.CreateAttack(_weapon?.Invoke(), _speed(), secondary, _primary);

    private void Deliver(AttackInstance attack, Vector3 point, WeaponSkillTemplate template, bool secondary)
    {
        var branch = template.Branch;
        var tuning = template.Parameters;
        _visual?.SetBranch(branch);
        _visual?.Play(secondary && branch == "bow");
        if (branch == "sword" || secondary && branch == "wand")
        {
            var delivery = new WeaponSkillDelivery();
            delivery.Configure(Host, _launcher, _state, attack, point, branch, secondary, tuning);
            Host.GetParent().AddChild(delivery);
        }
        else
        {
            var projectile = _launcher.SpawnProjectile(attack, point);
            if (secondary || _primary is null)
            {
                projectile.Speed = tuning.GetProperty("projectileSpeed").GetSingle();
            }
            projectile.AddChild(new WeaponProjectileVisual { IsMagic = branch == "wand" });
            if (secondary)
            {
                var direction = point - Host.AimPoint;
                direction.Y = 0;
                if (direction.IsZeroApprox())
                {
                    direction = Vector3.Forward;
                }

                Host.GetRequiredComponent<MovementMotor>().BeginBurst(-direction, tuning.GetProperty("distance").GetSingle(), tuning.GetProperty("duration").GetSingle());
                AttackVisuals.Ring(Host.GetParent<Node3D>(), Host.GlobalPosition + Vector3.Up * 0.08f, new("b7dcc7"), 1.2f);
            }
        }
    }
}
