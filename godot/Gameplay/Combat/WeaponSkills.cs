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
    public WeaponSkillTemplate Template => RankedTemplate(_weapon?.Invoke());

    /// <summary>Gets the equipped or explicitly configured weapon branch.</summary>
    public string Branch => Template.Branch;

    /// <summary>Gets the English secondary skill name.</summary>
    public string SecondaryName => Template.SecondaryName;

    /// <summary>Gets the secondary base mana cost.</summary>
    public decimal SecondaryMana => Template.Mana;

    /// <summary>Gets secondary recovery in unpaused game seconds.</summary>
    public double SecondaryCooldown => Template.Cooldown;

    /// <summary>Gets whether a primary is charging or completing its release animation before admission.</summary>
    public bool IsCharging => _charge is not null && GodotObject.IsInstanceValid(_charge) && !_charge.IsQueuedForDeletion();

    /// <summary>Gets normalized visual charge progress, or zero when idle.</summary>
    public double ChargeProgress => IsCharging ? _charge!.Progress : 0;

    internal double? PrimaryCastTime => IsCharging ? _charge!.CastTime : null;
    internal double PrimaryCastSpeed => IsCharging ? _charge!.CastSpeed : 1;

    internal decimal SecondaryDamageMultiplier { get; set; } = 1;

    private ChargedWeaponDelivery? _charge;
    private Vector3 _chargeAim;

    private Func<ItemInstance?>? _weapon;
    private Func<decimal> _speed = () => 1;
    private Func<decimal> _projectileSpeed = () => 1;
    private Func<string, int> _rank = _ => 1;
    private ICombatStateAdapter _state = null!;
    private ProjectileAttack _launcher = null!;
    private WeaponEquipmentVisual? _visual;
    private string _fallbackBranch = "bow";
    private AttackDefinition? _primary;

    /// <inheritdoc />
    public override void OnComponentsInitialized() => _launcher = Host.GetRequiredComponent<ProjectileAttack>();

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        var weapon = _weapon?.Invoke();
        _visual?.SetBranch(RankedTemplate(weapon).Branch, weapon?.Progression.Enhancement ?? 0);
    }

    /// <summary>Connects shared execution to equipment or an authored actor template and optional target eligibility.</summary>
    /// <param name="weapon">Reads equipped weapons at command execution; may return null for enemies without inventory equipment.</param>
    /// <param name="speed">Reads the resolved attack-speed coefficient.</param>
    /// <param name="state">The session's authoritative combat reader.</param>
    /// <param name="fallbackBranch">Registered actor weapon branch when equipment is absent.</param>
    /// <param name="primary">Optional authored primary damage, accuracy and cadence for an unequipped actor.</param>
    /// <param name="canHit">Optional faction/target filter shared by projectiles, melee and lightning.</param>
    /// <param name="projectileSpeed">Optional resolved projectile-speed coefficient captured at launch.</param>
    /// <param name="rank">Optional character-owned secondary rank by branch.</param>
    public void Configure(Func<ItemInstance?> weapon, Func<decimal> speed, ICombatStateAdapter state,
        string fallbackBranch = "bow", AttackDefinition? primary = null, Func<Node3D, bool>? canHit = null, Func<decimal>? projectileSpeed = null,
        Func<string, int>? rank = null)
    {
        _ = WeaponSkillCatalog.Get(fallbackBranch);
        _weapon = weapon;
        _speed = speed;
        _projectileSpeed = projectileSpeed ?? (() => 1);
        _rank = rank ?? (_ => 1);
        _state = state;
        _fallbackBranch = fallbackBranch;
        _primary = primary;
        _launcher.CanHit = body => body.IsInsideTree() && !body.IsQueuedForDeletion()
            && Host.GetParent().IsAncestorOf(body) && canHit?.Invoke(body) != false;
        var actorVisual = Host.GetNodeOrNull<Node3D>("Visual");
        if (actorVisual is not null && _visual is null)
        {
            actorVisual.GetNodeOrNull<Node3D>("ArrowShaft")?.Hide();
            actorVisual.GetNodeOrNull<Node3D>("ArrowTip")?.Hide();
            _visual = new WeaponEquipmentVisual { Name = "EquippedWeapon" };
            actorVisual.AddChild(_visual);
            _visual.SetBranch(Branch, _weapon?.Invoke()?.Progression.Enhancement ?? 0);
        }

        _launcher.AttackProvider = () => CreateDefinition(false);
        _launcher.PrimaryRequestProvider = RequestPrimary;
    }

    /// <summary>Begins a wand charge or immediately admits another weapon's primary, capturing weapon settings while charge aim remains live.</summary>
    /// <param name="point">Finite world-space aim distinct from the actor's launch origin.</param>
    /// <returns>Charging before wand admission, or the actual launch response for immediate primaries.</returns>
    /// <exception cref="ArgumentException">The aim direction is zero or nonfinite.</exception>
    public AttackStartResult RequestPrimary(Vector3 point)
    {
        if (IsCharging)
        {
            UpdatePrimaryAim(point);
            return AttackStartResult.PendingCharge();
        }

        var direction = point - (Host.GlobalPosition + Vector3.Up * ProjectileAttack.ShotHeight);
        if (!direction.IsFinite() || direction.IsZeroApprox())
        {
            throw new ArgumentException("Aim must define a finite nonzero flight direction.", nameof(point));
        }

        var weapon = _weapon?.Invoke();
        var template = RankedTemplate(weapon);
        var speed = _speed();
        var definition = template.CreateAttack(weapon, speed, false, _primary);
        var projectileSpeed = _projectileSpeed();
        var useTemplateSpeed = _primary is null || template.Branch == "wand";
        void Delivery(AttackInstance attack, Vector3 aim) => Deliver(attack, aim, template, false, projectileSpeed, useTemplateSpeed);

        if (template.Branch != "wand" || _state.Read(Host.CombatantId, Host.CombatantId).Source.IsDefeated)
        {
            return _launcher.RequestAttack(point, definition, Delivery);
        }

        var payload = definition.Attack;
        var partial = new AttackDefinition(definition.Key,
            new(payload.AttackRoll, payload.AttackModifier, payload.OutcomeShiftRules, payload.Damage, payload.Effects, payload.Tags,
                payload.Behaviors, template.Parameters.GetProperty("partialDamage").GetDecimal(), payload.WeaponAttacksPerSecond),
            definition.Cooldown, definition.BaseCosts, definition.ExecutionRules);
        BeginCapturedCharge(new ChargeSave(definition, partial, template.Branch, template.Parameters, template.Rank,
            projectileSpeed, useTemplateSpeed, Gameplay.Persistence.SavedVector.From(point),
            Gameplay.Persistence.SavedVector.From(direction), template.PrimaryChargeDuration(speed),
            template.PrimaryReadyDuration(speed) / template.PrimaryChargeDuration(speed), null));

        return AttackStartResult.PendingCharge();
    }

    /// <summary>Updates the world-space destination of a pending charge without changing its damage, timing or travel speed.</summary>
    /// <param name="point">The latest observed aim point, distinct from the current projectile origin.</param>
    /// <returns>True when a valid pending-charge aim was updated; false when idle or the aim is zero/nonfinite.</returns>
    public bool UpdatePrimaryAim(Vector3 point)
    {
        var direction = point - (Host.GlobalPosition + Vector3.Up * ProjectileAttack.ShotHeight);
        if (!IsCharging || !direction.IsFinite() || direction.IsZeroApprox())
        {
            return false;
        }

        _chargeAim = point;
        return true;
    }

    /// <summary>Requests the release animation at the next physics step; power is captured then and admission waits for its fire marker.</summary>
    public void ReleasePrimary()
    {
        if (IsCharging)
        {
            _charge!.ReleaseEarly();
        }
    }

    /// <summary>Requests the current secondary through shared Application admission.</summary>
    /// <param name="point">World-space aim supplied by any controller.</param>
    /// <returns>The actual launch response, including resource/cooldown refusal.</returns>
    public AttackStartResult RequestSecondary(Vector3 point)
    {
        var weapon = _weapon?.Invoke();
        var template = RankedTemplate(weapon);
        var attack = ScaleSecondary(template.CreateAttack(weapon, _speed(), true, _primary));
        var projectileSpeed = _projectileSpeed();
        return _launcher.RequestAttack(point, attack, (instance, aim) => Deliver(instance, aim, template, true, projectileSpeed, true));
    }

    /// <summary>Captures the current template and actor weapon content without launching.</summary>
    /// <param name="secondary">True for secondary; false for the primary attack.</param>
    /// <returns>An immutable definition independent of controller type.</returns>
    public AttackDefinition CreateDefinition(bool secondary)
    {
        var weapon = _weapon?.Invoke();

        var definition = RankedTemplate(weapon).CreateAttack(weapon, _speed(), secondary, _primary);
        return secondary ? ScaleSecondary(definition) : definition;
    }

    private AttackDefinition ScaleSecondary(AttackDefinition definition)
    {
        if (SecondaryDamageMultiplier == 1)
        {
            return definition;
        }

        var payload = definition.Attack;
        return new(definition.Key,
            new(payload.AttackRoll, payload.AttackModifier, payload.OutcomeShiftRules, payload.Damage, payload.Effects, payload.Tags,
                payload.Behaviors, payload.SkillBaseDamageMultiplier * SecondaryDamageMultiplier, payload.WeaponAttacksPerSecond),
            definition.Cooldown, definition.BaseCosts, definition.ExecutionRules);
    }

    private WeaponSkillTemplate RankedTemplate(ItemInstance? weapon)
    {
        var basis = WeaponSkillCatalog.ForWeapon(weapon, _fallbackBranch);
        return WeaponSkillCatalog.Get(basis.Branch, _rank(basis.Branch));
    }

    private void Deliver(AttackInstance attack, Vector3 point, WeaponSkillTemplate template, bool secondary, decimal projectileSpeed, bool useTemplateSpeed)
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
            if (useTemplateSpeed)
            {
                projectile.Speed = tuning.GetProperty("projectileSpeed").GetSingle();
            }
            projectile.Speed *= (float)Math.Max(0.01m, projectileSpeed);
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
