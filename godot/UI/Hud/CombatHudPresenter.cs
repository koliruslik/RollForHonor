using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Targeting;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Godot.Gameplay.Input;

namespace RollForHonor.Godot.UI.Hud;

internal sealed class CombatHudPresenter
{
    internal const float BossBarTop = 24;
    private readonly GameBootstrap _runtime;
    private readonly GreyboxArena _arena;
    private readonly Control _design;
    private readonly CharacterPanel _character;
    private readonly ActionJournalPanel _history;
    private readonly ActorBars _actorBars;
    private readonly FloatingCombatText _damageNumbers;
    private readonly ArenaMinimap _map;
    private readonly ResourceOrb _health;
    private readonly ResourceOrb _mana;
    private readonly DiceRollControl _roll;
    private readonly Label _objective;
    private readonly Label _attack;
    private readonly TextureRect _weaponIcon;
    private readonly Label _enemyName;
    private readonly Label _enemyAmount;
    private readonly Label _enemyState;
    private readonly ProgressBar _enemyHealth;
    private readonly TargetStatusIcons _enemyStatuses;
    private readonly Dictionary<CombatantId, Node3D> _bodies = new();
    private int _lastLevel;

    internal CombatHudPresenter(GameBootstrap runtime, GreyboxArena arena, Control design,
        CharacterPanel character, ActionJournalPanel history)
    {
        _runtime = runtime;
        _arena = arena;
        _design = design;
        _character = character;
        _history = history;
        _lastLevel = (int)runtime.CombatState.GetStats(arena.Player.CombatantId).Get(new(StatType.CharacterLevel));
        _actorBars = design.GetNode<ActorBars>("ActorBars");
        _damageNumbers = design.GetNode<FloatingCombatText>("DamageNumbers");
        _damageNumbers.Camera = arena.CameraRig.Camera;
        _map = design.GetNode<ArenaMinimap>("Minimap");
        _health = design.GetNode<ResourceOrb>("Health");
        _mana = design.GetNode<ResourceOrb>("Mana");
        _roll = design.GetNode<DiceRollControl>("ActionBar/RollValue");
        _objective = design.GetNode<Label>("Objective/ObjectiveText");
        _attack = design.GetNode<Label>("ActionBar/Recovery");
        _weaponIcon = design.GetNode<TextureRect>("ActionBar/PrimaryAttack/Icon");
        _enemyName = design.GetNode<Label>("Enemy/TargetName");
        _enemyAmount = design.GetNode<Label>("Enemy/TargetAmount");
        _enemyState = design.GetNode<Label>("Enemy/TargetState");
        _enemyHealth = design.GetNode<ProgressBar>("Enemy/TargetHealth");
        _enemyStatuses = design.GetNode<TargetStatusIcons>("Enemy/Statuses");
        _map.IsAlive = body => !runtime.CombatState.Read(arena.Player.CombatantId, ((ICombatBody)body).CombatantId).Target.IsDefeated;
        _map.IsSelected = body => arena.Player.GetRequiredComponent<CombatAwareness>().Selection.TargetId == ((ICombatBody)body).CombatantId;
        arena.ContactObserved += history.Record;
        arena.CombatResolved += ShowDamage;
        character.AttributeAllocationRequested += (attribute, version) =>
        {
            if (runtime.CombatState.TryAllocateAttribute(arena.Player.CombatantId, version, attribute))
            {
                history.RecordAction(L.Format($"Allocated 1 point to {attribute}."));
            }
        };
    }

    internal void RefreshParticipants()
    {
        _bodies.Clear();
        var bodies = new Node3D[] { _arena.Player }
            .Concat(_arena.Enemies)
            .Concat(_arena.AdminEnemies)
            .Concat(_arena.RunEnabled ? Enumerable.Empty<Node3D>() : _arena.GetNode<Node3D>("Targets").GetChildren()
                .OfType<Node3D>()
                .Where(body => body is ICombatBody));

        foreach (var body in bodies)
        {
            _bodies[((ICombatBody)body).CombatantId] = body;
        }

        _actorBars.Configure(_runtime, _arena, _bodies.Values);
        _map.Configure(_arena.GetNode<Node3D>("Map"), _arena.Player, _arena.Opponent);
        _map.Participants = _bodies.Values
            .Where(body => body != _arena.Player)
            .ToArray();
    }

    internal bool Refresh()
    {
        var state = _runtime.CombatState;
        var id = _arena.Player.CombatantId;
        var read = state.Read(id, _arena.Opponent.CombatantId);
        var stats = state.GetStats(id);
        var launch = state.ReadForStart(id, "arena-shot", Guid.NewGuid());
        var mana = launch.Resources.Single().Amount;
        var weapon = state.ReadEquipment(id).Loadout.GetItem(EquipmentSlot.Weapon);
        var iconKey = weapon is null ? "weapon" : ItemPresentation.Icon(weapon, EquipmentSlot.Weapon);
        var iconPath = $"res://UI/Assets/{iconKey}.svg";

        if (_weaponIcon.Texture?.ResourcePath != iconPath)
        {
            _weaponIcon.Texture = GD.Load<Texture2D>(iconPath);
        }

        _weaponIcon.Modulate = weapon is null ? RollForHonor.Godot.UI.Common.HonorTheme.Parchment : ItemPresentation.RarityColor(weapon.Rarity);
        RefreshSkills(weapon is not null || !_arena.RoundsEnabled, read.Source.IsDefeated, mana);
        _health.UpdateValue(read.Source.Health, read.Source.MaxHealth, L.Text("HEALTH"));
        _mana.UpdateValue(mana, stats.Get(new StatKey(StatType.MaxMana)), L.Text("MANA"));
        RefreshTarget();
        var bossPanel = _design.GetNode<Panel>("Boss");
        var boss = _bodies.Values
            .OfType<RollForHonor.Godot.Gameplay.Actors.Enemy>()
            .FirstOrDefault(enemy => enemy.IsBoss && GodotObject.IsInstanceValid(enemy) && !enemy.IsQueuedForDeletion()
                && !_runtime.CombatState.Read(id, enemy.CombatantId).Target.IsDefeated);
        bossPanel.Visible = boss is not null;
        bossPanel.Position = new Vector2((_design.Size.X - bossPanel.Size.X) / 2, BossBarTop);
        var targetPanel = _design.GetNode<Panel>("Enemy");
        targetPanel.Position = new Vector2((_design.Size.X - targetPanel.Size.X) / 2,
            boss is null ? 25 : BossBarTop + bossPanel.Size.Y + 14);
        if (boss is not null)
        {
            var health = _runtime.CombatState.Read(id, boss.CombatantId).Target;
            L.SetText(bossPanel.GetNode<Label>("Name"), boss.MonsterName);
            var bar = bossPanel.GetNode<ProgressBar>("Health");
            bar.MaxValue = health.MaxHealth;
            bar.Value = health.Health;
            bossPanel.GetNode<Label>("Amount").Text = $"{health.Health} / {health.MaxHealth}";
        }
        L.SetText(_objective, read.Source.IsDefeated ? L.Text("You died") : read.Target.IsDefeated ? L.Text("The courtyard is yours.") : L.Text("Defeat the Sentinel"));
        _roll.UpdateValue(_history.LastRoll);
        var charging = _arena.Player.GetRequiredComponent<WeaponSkills>();
        L.SetText(_attack, charging.IsCharging ? L.Text("Charging") : "");
        var charge = _design.GetNode<ProgressBar>("ActionBar/Charge");
        charge.Visible = charging.IsCharging;
        charge.Value = charging.ChargeProgress;
        if (_character.IsVisibleInTree())
        {
            _character.Refresh(stats, state.GetStatProfile(id).BaseValues, read.Source, mana);
        }
        var advancement = state.ReadAttributeAdvancement(id);
        _character.RefreshAdvancement(advancement.Version, advancement.Budget);
        var experience = state.ReadExperience(id, RollForHonor.Godot.Content.Progression.ExperienceContent.Curve);
        var notice = _design.GetNode<LevelUpNotice>("LevelUpNotice");
        if (experience.Level > _lastLevel)
        {
            notice.Announce(experience.Level, advancement.Budget.AvailablePoints,
                state.ReadSkillAdvancement(id).Budget.AvailablePoints, _runtime.GameTime);
        }

        _lastLevel = experience.Level;
        notice.Refresh(_runtime.GameTime, _design.Size.X, _arena.RoundComplete, _design.GetTree().Paused,
            _arena.RunEnabled && _arena.WaveNumber > 0 && _arena.NextWaveDelay > TimeSpan.Zero);
        var experienceBar = _design.GetNode<ProgressBar>("Experience");
        experienceBar.MaxValue = Math.Max(1, experience.Required);
        experienceBar.Value = experience.Level == 10 ? experienceBar.MaxValue : experience.Current;
        experienceBar.TooltipText = experience.Level == 10 ? L.Text("Maximum level")
            : L.Format($"Experience: {experience.Current} / {experience.Required} · Level {experience.Level}");

        return !read.Source.IsDefeated;
    }

    internal void SelectTarget(InputEvent @event)
    {
        var point = @event is InputEventMouseButton mouse ? mouse.Position : _design.GetViewport().GetMousePosition();
        var camera = _arena.CameraRig.Camera;
        using var query = PhysicsRayQueryParameters3D.Create(camera.ProjectRayOrigin(point), camera.ProjectRayOrigin(point) + camera.ProjectRayNormal(point) * 200, 22);
        query.Exclude = [_arena.Player.GetRid()];
        var hit = _arena.GetWorld3D().DirectSpaceState.IntersectRay(query);
        var body = hit.Count > 0 ? hit["collider"].AsGodotObject() as ICombatBody : null;
        var selection = _arena.Player.GetRequiredComponent<CombatAwareness>().Selection;
        selection.Select(body?.CombatantId == selection.TargetId ? null : body?.CombatantId);
    }

    internal void LaunchPrimary()
    {
        if (_arena.NeedsStarterWeapon || _design.GetTree().Paused || _arena.Player.Controls.CanShoot?.Invoke() == false)
        {
            return;
        }

        _arena.Player.GetRequiredComponent<ProjectileAttack>().RequestAttack(AimPoint());
    }

    internal void LaunchSecondary()
    {
        if (_arena.NeedsStarterWeapon || _design.GetTree().Paused || _arena.Player.Controls.CanShoot?.Invoke() == false)
        {
            return;
        }

        _arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(AimPoint());
    }

    private Vector3 AimPoint()
    {
        var id = _arena.Player.GetRequiredComponent<CombatAwareness>().Selection.TargetId;
        return id is not null && _bodies.TryGetValue(id, out var body) ? ((ICombatBody)body).AimPoint
            : _arena.Player.GlobalPosition - _arena.Player.GetNode<Node3D>("Visual").GlobalBasis.Z * 10 + Vector3.Up;
    }

    internal void Dispose()
    {
        _arena.ContactObserved -= _history.Record;
        _arena.CombatResolved -= ShowDamage;
    }

    private void RefreshSkills(bool equipped, bool defeated, decimal mana)
    {
        var skills = _arena.Player.GetRequiredComponent<WeaponSkills>();
        foreach (var secondary in new[] { false, true })
        {
            var button = _design.GetNode<Button>(secondary ? "ActionBar/SecondaryAttack" : "ActionBar/PrimaryAttack");
            var key = secondary ? WeaponSkills.SecondaryKey : "arena-shot";
            var read = _runtime.CombatState.ReadForStart(_arena.Player.CombatantId, key, Guid.NewGuid());
            var remaining = Math.Max(0, (read.ReadyAt - _runtime.GameTime).TotalSeconds);
            button.Disabled = !equipped || defeated || remaining > 0 || secondary && mana < skills.SecondaryMana;
            button.GetNode<Label>("Binding").Text = GameInputBindings.Name(secondary ? "rfh_skill2" : "rfh_primary");
            var accepted = _arena.Player.GetRequiredComponent<ProjectileAttack>().LatestAttack(key);
            var duration = accepted?.AttacksPerSecond is > 0 ? (double)(1 / accepted.AttacksPerSecond.Value) : remaining;
            button.GetNode<SkillCooldownOverlay>("Cooldown").Refresh(remaining, duration);
            button.GetNode<TextureRect>("Icon").Modulate = Colors.White;
            button.TooltipText = secondary
                ? L.Format($"{L.Text(skills.SecondaryName)}\nMana cost  {skills.SecondaryMana:0.##}\nCooldown  {skills.SecondaryCooldown:0.#} s")
                : L.Text("Basic attack — no mana cost");
            if (secondary)
            {
                button.GetNode<TextureRect>("Icon").Texture = GD.Load<Texture2D>($"res://UI/Assets/skill-{skills.Branch}.svg");
            }
        }
    }

    private void ShowDamage(CombatResolution resolution)
    {
        var target = resolution.Result.Target.TargetId;

        if (target != _arena.Player.CombatantId && _bodies.TryGetValue(target, out var body)
            && GodotObject.IsInstanceValid(body))
        {
            _damageNumbers.ShowResult(body.GlobalPosition + Vector3.Up * 1.8f, resolution.Result.Target);
        }
    }

    private void RefreshTarget()
    {
        var selection = _arena.Player.GetRequiredComponent<CombatAwareness>();
        var id = selection.Selection.TargetId;
        var panel = _design.GetNode<Panel>("Enemy");
        panel.Visible = id is not null && _bodies.TryGetValue(id, out var body)
            && body is not RollForHonor.Godot.Gameplay.Actors.Enemy { IsBoss: true }
            && !_runtime.CombatState.Read(_arena.Player.CombatantId, id).Target.IsDefeated;

        if (!panel.Visible)
        {
            _enemyStatuses.Refresh([]);
            return;
        }

        var target = _runtime.CombatState.Read(_arena.Player.CombatantId, id).Target;
        L.SetText(_enemyName, _arena.ActorName(_bodies[id]));
        _enemyHealth.MaxValue = target.MaxHealth;
        _enemyHealth.Value = target.Health;
        _enemyAmount.Text = $"{target.Health} / {target.MaxHealth}";
        _enemyStatuses.Refresh(target.Effects);
        panel.Size = new Vector2(panel.Size.X, _enemyStatuses.HasActiveStatuses ? 122 : 80);
        L.SetText(_enemyState, selection.IsInCombat ? L.Text("IN COMBAT") : L.Text("SELECTED"));
    }
}
