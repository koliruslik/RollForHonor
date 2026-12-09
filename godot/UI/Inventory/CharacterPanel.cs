using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Inventory;

/// <summary>Displays current runtime resources and resolved combat stats in the wireframe's left-hand scrollable panel.</summary>
public partial class CharacterPanel : Control
{
    /// <summary>Raised when the player closes the character panel.</summary>
    public event Action Closed;

    /// <summary>Raised when an underlined combat stat opens its explanation.</summary>
    public event Action<InspectionTopic> InspectionRequested;

    /// <summary>Raised when one attribute point is requested against the displayed session version.</summary>
    public event Action<StatType, long> AttributeAllocationRequested;

    private readonly Dictionary<StatKey, Label> _values = new();
    private readonly Dictionary<StatType, Label> _primaryValues = new();
    private readonly Dictionary<StatType, Button> _allocationButtons = new();
    private Label _attributePoints;
    private long _advancementVersion;
    private Label _health;
    private Label _mana;
    private Label _hints;
    private Label _level;
    private Label _ehp;
    private CombatantSnapshot _ehpActor;
    private string _ehpLocale;
    private InspectionTopic _ehpTopic;

    /// <inheritdoc />
    public override void _Ready()
    {
        var panel = UiLayout.Panel(this, "Character", new Rect2(0, 0, 360, 1080));
        UiLayout.Place(panel, UiLayout.Text(L.Text("Character"), 24, heading: true), new Rect2(20, 16, 260, 48));
        UiLayout.Place(panel, UiLayout.CloseButton(() => Closed?.Invoke()), new Rect2(300, 20, 40, 40));
        UiLayout.Divider(panel, new Rect2(20, 80, 320, 2));
        _level = UiLayout.Place(panel, UiLayout.Text("", 16, HonorTheme.Brass), new Rect2(20, 62, 260, 24));
        BuildPrimaryAttributes(panel);
        UiLayout.Divider(panel, new Rect2(20, 292, 320, 1));
        _attributePoints = UiLayout.Place(panel, UiLayout.Text("", 16, HonorTheme.Brass), new Rect2(20, 298, 320, 28));
        _attributePoints.Name = "AttributePoints";
        var scroll = UiLayout.Place(panel, new ScrollContainer { Name = "StatsScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseForcePassScrollEvents = false }, new Rect2(20, 342, 320, 654));
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 6);
        var inset = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inset.AddThemeConstantOverride("margin_right", 16);
        scroll.AddChild(inset);
        inset.AddChild(rows);
        BuildResources(rows);
        BuildCombat(rows);
        BuildResistances(rows);
        _hints = UiLayout.Place(panel, UiLayout.Text("", 12, new Color(HonorTheme.Muted, 0.55f)), new Rect2(20, 1016, 320, 48));
        _hints.Name = "CharacterHints";
        Visible = false;
    }

    /// <summary>Updates displayed values from authoritative snapshots, without mutating gameplay state; EHP uses the shared deterministic reference calculator.</summary>
    /// <param name="stats">Resolved stats read from the current session.</param>
    /// <param name="baseStats">Unmodified starting values used as the movement-speed percentage baseline.</param>
    /// <param name="actor">The actor's current HP and combat view.</param>
    /// <param name="mana">The current mana resource balance.</param>
    public void Refresh(StatBlock stats, StatBlock baseStats, CombatantSnapshot actor, decimal mana)
    {
        L.SetText(_hints, L.Format($"Scroll  Browse stats\n{GameInputBindings.Name("rfh_character")}  Close character"));

        L.SetText(_level, L.Format($"Level {stats.Get(new(StatType.CharacterLevel)):0} / 10"));
        _health.Text = $"{actor.Health} / {actor.MaxHealth}";
        _mana.Text = $"{mana:0} / {stats.Get(new StatKey(StatType.MaxMana)):0}";
        RefreshEffectiveHealth(actor);

        foreach (var pair in _primaryValues)
        {
            pair.Value.Text = stats.Get(new StatKey(pair.Key)).ToString("0.##", CultureInfo.InvariantCulture);
        }

        foreach (var pair in _values)
        {
            var status = StatusEffectPresentation.ForStat(pair.Key.Type);
            var value = status?.Stats.Chance == pair.Key.Type && stats.Get(new(status.Stats.Guaranteed)) > 0 ? 1 : stats.Get(pair.Key);
            if (pair.Key.Type == StatType.AddedWeaponDice)
            {
                value = Math.Max(0, decimal.Floor(value)) + DamageDiceStats.Types
                    .SelectMany(type => DamageTypes.HitTypes.Select(kind => Math.Max(0, decimal.Floor(stats.Get(new(type, kind))))))
                    .Sum();
            }
            pair.Value.Text = Format(pair.Key, value, baseStats);
            pair.Value.GetParent<Control>().Visible = (pair.Key.Type != StatType.AddedDamage && DamageDiceStats.Sides(pair.Key.Type) == 0) || stats.Get(pair.Key) != 0;
        }
    }

    /// <summary>Refreshes the spendable budget and the version attached to subsequent allocation requests.</summary>
    /// <param name="version">The session version of this budget.</param>
    /// <param name="budget">Earned and spent attribute points, independent of skill points.</param>
    public void RefreshAdvancement(long version, AttributeAdvancement budget)
    {
        _advancementVersion = version;
        L.SetText(_attributePoints, L.Format($"Attribute points: {budget.AvailablePoints}"));

        foreach (var button in _allocationButtons.Values)
        {
            button.Disabled = budget.AvailablePoints == 0;
        }
    }

    private void RefreshEffectiveHealth(CombatantSnapshot actor)
    {
        var locale = TranslationServer.GetLocale();

        if (_ehpLocale == locale && _ehpActor is not null && _ehpActor.MaxHealth == actor.MaxHealth && _ehpActor.Armor == actor.Armor
            && _ehpActor.EvasionRating == actor.EvasionRating && _ehpActor.Resistances.SequenceEqual(actor.Resistances))
        {
            return;
        }

        _ehpActor = actor;
        _ehpLocale = locale;
        var presentation = EffectiveHealthPresentation.Build(actor);
        _ehp.Text = presentation.Average;
        _ehpTopic = presentation.Topic;
    }

    private void BuildPrimaryAttributes(Control panel)
    {
        var attributes = new[] { StatType.Strength, StatType.Dexterity, StatType.Intelligence, StatType.Luck };

        for (var index = 0; index < attributes.Length; index++)
        {
            var type = attributes[index];
            var position = new Vector2(48 + index % 2 * 132, 88 + index / 2 * 100);
            var tile = UiLayout.Place(panel, new PrimaryAttributeDie { Name = type.ToString(), IconKey = type.ToString().ToLowerInvariant() }, new Rect2(position, new Vector2(96, 96)));
            var value = tile.GetNode<Label>("Value");
            _primaryValues[type] = value;
            var allocate = UiLayout.Button("+", () => AttributeAllocationRequested?.Invoke(type, _advancementVersion));
            allocate.ThemeTypeVariation = "CloseButton";
            UiLayout.Place(panel, allocate, new Rect2(position + new Vector2(96, 34), new Vector2(32, 32)));
            allocate.Name = "Allocate" + type;
            allocate.Disabled = true;
            allocate.TooltipText = L.Format($"Increase {type} by 1");
            L.OnChanged(allocate, () => allocate.TooltipText = L.Format($"Increase {type} by 1"));
            _allocationButtons[type] = allocate;
            tile.Requested += () =>
            {
                var topic = CombatGlossary.Stat(new(type));
                InspectionRequested?.Invoke(new(topic.Title, topic.Description, topic.Accent, topic.Links, [new(value.Text, HonorTheme.Parchment)]));
            };
            tile.TooltipText = L.Text(type.ToString());
            L.OnChanged(tile, () => tile.TooltipText = L.Text(type.ToString()));
        }
    }

    private void BuildResources(VBoxContainer rows)
    {
        Section(rows, L.Text("VITALITY"));
        _health = Row(rows, L.Text("Health"));
        _mana = Row(rows, L.Text("Mana"));
        _ehp = Row(rows, L.Text("EHP"));
        _ehp.Name = "EffectiveHealthValue";
        var row = _ehp.GetParent();
        var heading = row.GetChild<Control>(0);
        row.RemoveChild(heading);
        heading.QueueFree();
        var link = new RichTextLabel
        {
            Name = "EffectiveHealthLink",
            FitContent = true,
            ScrollActive = false,
            MetaUnderlined = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop
        };
        link.AddThemeFontSizeOverride("normal_font_size", 18);
        row.AddChild(link);
        row.MoveChild(link, 0);
        void RefreshLink()
        {
            link.Clear();
            InspectionText.Link(link, L.Text("EHP"), "ehp", HonorTheme.Brass);
        }

        RefreshLink();
        L.OnChanged(link, RefreshLink);
        link.MetaClicked += _ =>
        {
            if (_ehpTopic is not null)
            {
                InspectionRequested?.Invoke(_ehpTopic);
            }
        };
        AddStat(rows, L.Text("Health recovery"), new(StatType.HealthRecovery));
        AddStat(rows, L.Text("Mana recovery"), new(StatType.ManaRecovery));
        AddStat(rows, L.Text("Life leech"), new(StatType.LifeLeech));
        AddStat(rows, L.Text("Mana leech"), new(StatType.ManaLeech));
        AddStat(rows, L.Text("Experience gain"), new(StatType.ExperienceGain));
        AddStat(rows, L.Text("Movement speed"), new StatKey(StatType.MovementSpeed));
    }

    private void BuildCombat(VBoxContainer rows)
    {
        Section(rows, L.Text("OFFENSE"));
        AddStat(rows, L.Text("Accuracy"), new StatKey(StatType.AttackModifier));
        AddStat(rows, L.Text("Weapon damage dice"), new(StatType.AddedWeaponDice));

        AddStat(rows, L.Text("Critical roll bonus"), new(StatType.CriticalRollBonus));
        AddStat(rows, L.Text("Critical damage bonus"), new(StatType.CriticalMultiplier));
        AddStat(rows, L.Text("Attack speed"), new(StatType.AttackSpeed));
        AddStat(rows, L.Text("Projectile speed"), new(StatType.ProjectileSpeed));
        AddStat(rows, L.Text("Chance to Poison on Hit"), new(StatType.PoisonChance));
        AddStat(rows, L.Text("Poison damage per tick"), new(StatType.PoisonDice));
        AddStat(rows, L.Text("Chance to Ignite on Hit"), new(StatType.IgniteChance));
        AddStat(rows, L.Text("Ignite damage per tick"), new(StatType.IgniteDice));
        AddStat(rows, L.Text("Chance to Bleed on Hit"), new(StatType.BleedChance));
        AddStat(rows, L.Text("Bleed damage per tick"), new(StatType.BleedDice));

        foreach (var type in DamageTypes.HitTypes)
        {
            AddStat(rows, L.Format($"{type} damage"), new StatKey(StatType.DamageMultiplier, type));
            AddStat(rows, L.Format($"{type} flat damage"), new StatKey(StatType.AddedDamage, type));
        }

        Section(rows, L.Text("DEFENSE"));
        AddStat(rows, L.Text("Armor"), new StatKey(StatType.Armor));
        AddStat(rows, L.Text("Evasion"), new StatKey(StatType.Evasion));
    }

    private void BuildResistances(VBoxContainer rows)
    {
        Section(rows, L.Text("RESISTANCES"));

        foreach (var type in DamageTypes.HitTypes)
        {
            AddStat(rows, L.Text(type.ToString()), new StatKey(StatType.Resistance, type));
        }
    }

    private static string Format(StatKey key, decimal value, StatBlock baseStats) => key.Type switch
    {
        StatType.HealthRecovery or StatType.ManaRecovery => value.ToString("0.##", CultureInfo.InvariantCulture) + L.Text(" /s"),
        StatType.PoisonDice or StatType.IgniteDice or StatType.BleedDice => StatusEffectPresentation.Damage(StatusEffectPresentation.ForStat(key.Type), value),
        StatType.PoisonChance or StatType.IgniteChance or StatType.BleedChance => (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%",
        StatType.LifeLeech or StatType.ManaLeech => (value * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%",
        StatType.Resistance => (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%",
        StatType.MovementSpeed => FormatMovementBonus(value, baseStats.Get(key)),
        StatType.AttackSpeed or StatType.ProjectileSpeed or StatType.ExperienceGain or StatType.DamageMultiplier or StatType.CriticalMultiplier => ((value - 1) * 100).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + "%",
        StatType.AddedDamage => value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture),
        StatType.AttackModifier => value.ToString("0.##", CultureInfo.InvariantCulture),
        _ => value.ToString("0.##", CultureInfo.InvariantCulture)
    };

    private static string FormatMovementBonus(decimal speed, decimal baseSpeed)
    {
        if (baseSpeed <= 0)
        {
            return "—";
        }

        var bonus = (speed / baseSpeed - 1) * 100;

        return bonus.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + "%";
    }

    private static void Section(VBoxContainer rows, string title)
    {
        var label = UiLayout.Text(title, 15, HonorTheme.Brass);
        label.CustomMinimumSize = new Vector2(0, 32);
        rows.AddChild(label);
    }

    private Label Row(VBoxContainer rows, string name, StatKey? key = null)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 28) };
        var linked = key is { } stat && (stat.DamageKind is not null || stat.Type is StatType.Armor or StatType.Evasion or StatType.AttackModifier or StatType.CriticalRollBonus or StatType.CriticalMultiplier or StatType.HealthRecovery or StatType.ManaRecovery or StatType.LifeLeech or StatType.ManaLeech or StatType.ProjectileSpeed or StatType.ExperienceGain or StatType.PoisonChance or StatType.PoisonDice or StatType.IgniteChance or StatType.IgniteDice or StatType.BleedChance or StatType.BleedDice);
        var heading = linked
            ? new RichTextLabel { FitContent = true, ScrollActive = false, MetaUnderlined = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop }
            : (Control)new Label { Text = name, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        row.AddChild(heading);
        if (heading is Label label)
        {
            L.SetText(label, name);
        }

        var value = UiLayout.Text("", 18, HonorTheme.Parchment);
        value.Name = key?.Type.ToString() + "Value";
        value.CustomMinimumSize = new Vector2(84, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(value);
        heading.AddThemeFontSizeOverride(linked ? "normal_font_size" : "font_size", 18);

        if (heading is RichTextLabel link)
        {
            ConfigureStatLink(link, value, name, key.Value);
        }

        rows.AddChild(row);

        return value;
    }

    private void ConfigureStatLink(RichTextLabel link, Label value, string name, StatKey key)
    {
        var color = CombatGlossary.StatColor(key);
        InspectionText.Link(link, name, "inspect", color);
        L.OnChanged(link, () =>
        {
            link.Clear();
            InspectionText.Link(link, name, "inspect", color);
        });
        value.AddThemeColorOverride("font_color", color);
        link.MetaClicked += _ =>
        {
            var topic = CombatGlossary.Stat(key);
            InspectionRequested?.Invoke(new InspectionTopic(topic.Title, topic.Description, topic.Accent, topic.Links,
                [new InspectionFact(value.Text, color)]));
        };
    }

    private void AddStat(VBoxContainer rows, string name, StatKey key) => _values.Add(key, Row(rows, name, key));
}
