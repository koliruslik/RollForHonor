using System;
using System.Linq;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Skills;

/// <summary>Browses shared weapon skills, their actual parameters and future upgrade directions without spending progression resources.</summary>
public partial class WeaponSkillsWindow : Panel
{
    /// <summary>Raised when the user closes the skill browser.</summary>
    public event Action Closed;

    /// <summary>Gets the branch currently inspected in the browser.</summary>
    public string SelectedBranch { get; private set; } = "bow";

    private HBoxContainer _cards;
    private Label _equipped;
    private Func<WeaponSkillTemplate> _current;
    private Func<AttackDefinition> _primary;

    /// <inheritdoc />
    public override void _Ready()
    {
        Size = new(1100, 860);
        AddThemeStyleboxOverride("panel", HonorTheme.Panel(HonorTheme.Ink, HonorTheme.Brass));
        UiLayout.Place(this, UiLayout.Text(L.Text("SKILLS"), 28, HonorTheme.Brass, true), new Rect2(24, 18, 880, 44));
        UiLayout.Place(this, UiLayout.CloseButton(Close), new Rect2(1036, 14, 40, 40));
        _equipped = UiLayout.Place(this, UiLayout.Text("", 17, HonorTheme.Muted), new Rect2(24, 66, 1052, 28));
        for (var index = 0; index < WeaponSkillCatalog.All.Count; index++)
        {
            var template = WeaponSkillCatalog.All[index];
            var button = UiLayout.Button(L.Text(BranchName(template.Branch)), () => SelectBranch(template.Branch));
            button.Name = template.Branch;
            UiLayout.Place(this, button, new Rect2(24 + index * 354, 106, 340, 44));
        }

        var scroll = UiLayout.Place(this, new ScrollContainer
        {
            Name = "SkillScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        }, new Rect2(24, 172, 1052, 608));
        _cards = new HBoxContainer { Name = "Cards", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cards.AddThemeConstantOverride("separation", 20);
        scroll.AddChild(_cards);
        var note = UiLayout.Place(this, UiLayout.Text(L.Text("Skill upgrades are not available yet."), 17, HonorTheme.Muted), new Rect2(24, 800, 1052, 36));
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        L.OnChanged(this, Refresh);
        Hide();
    }

    /// <summary>Connects actual equipped template and primary values without owning gameplay or progression state.</summary>
    /// <param name="current">Reads the actor's currently equipped template.</param>
    /// <param name="primary">Captures the actor's actual primary attack content.</param>
    public void Configure(Func<WeaponSkillTemplate> current, Func<AttackDefinition> primary)
    {
        _current = current;
        _primary = primary;
    }

    /// <summary>Opens on the equipped weapon; all registered weapon templates remain inspectable.</summary>
    public void Open()
    {
        SelectedBranch = _current().Branch;
        Refresh();
        Show();
        MoveToFront();
    }

    /// <summary>Closes the browser and releases its owner's pause through the close event.</summary>
    public void Close()
    {
        Hide();
        Closed?.Invoke();
    }

    /// <summary>Displays the named registered weapon's two attacks.</summary>
    /// <param name="branch">The bow, sword or wand identity.</param>
    public void SelectBranch(string branch)
    {
        _ = WeaponSkillCatalog.Get(branch);
        SelectedBranch = branch;
        Refresh();
    }

    private static string BranchName(string branch) => branch switch { "sword" => "Sword", "wand" => "Wand", _ => "Bow" };

    private void Refresh()
    {
        if (_cards is null || _current is null)
        {
            return;
        }

        foreach (var child in _cards.GetChildren())
        {
            child.Free();
        }

        var template = WeaponSkillCatalog.Get(SelectedBranch);
        _equipped.Text = L.Format($"Equipped weapon: {L.Text(BranchName(_current().Branch))}");
        BuildCard(template, false);
        BuildCard(template, true);
    }

    private void BuildCard(WeaponSkillTemplate template, bool secondary)
    {
        var card = new PanelContainer
        {
            Name = secondary ? "Secondary" : "Primary",
            CustomMinimumSize = new(500, 570),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        card.AddThemeStyleboxOverride("panel", HonorTheme.Panel(new Color("182321"), HonorTheme.Border));
        _cards.AddChild(card);
        var rows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 10);
        card.AddChild(rows);
        var heading = new HBoxContainer();
        rows.AddChild(heading);
        var iconName = secondary ? $"skill-{template.Branch}" : template.Branch == "bow" ? "weapon" : template.Branch;
        heading.AddChild(new TextureRect
        {
            Texture = GD.Load<Texture2D>($"res://UI/Assets/{iconName}.svg"),
            CustomMinimumSize = new(48, 48),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        });
        var title = UiLayout.Text(L.Text(secondary ? template.SecondaryName : template.PrimaryName), 24, HonorTheme.Brass);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        heading.AddChild(title);
        title.Name = "SkillName";
        Text(rows, secondary ? L.Text("Secondary attack") : L.Text("Primary attack"), 15, HonorTheme.Muted);
        Text(rows, GameInputBindings.Name(secondary ? "rfh_skill2" : "rfh_primary"), 15, HonorTheme.Muted);
        var data = template.Parameters;
        Text(rows, L.Text(data.GetProperty(secondary ? "description" : "primaryDescription").GetString()), 18);
        var primary = template.Branch == _current().Branch ? _primary() : template.CreateAttack(null, 1, false);
        Text(rows, L.Format($"Mana cost: {(secondary ? template.Mana : 0):0.##}"), 18);
        Text(rows, L.Format($"Cooldown: {(secondary ? template.Cooldown : primary.Cooldown.TotalSeconds):0.##} s"), 18);
        if (!secondary)
        {
            Text(rows, L.Format($"Maximum range: {data.GetProperty("primaryRange").GetSingle():0.##} m"), 18);
            Text(rows, L.Format($"Weapon base damage: {string.Join(", ", primary.Attack.Damage.Select(part => ItemPresentation.WeaponDamageRange(part)))}"), 17);
        }
        else
        {
            Text(rows, L.Format($"Weapon base multiplier: ×{data.GetProperty("damage").GetDecimal():0.##}"), 18);
            if (template.Branch == "wand")
            {
                Text(rows, L.Format($"Initial range: {data.GetProperty("range").GetSingle():0.##} m"), 18);
                Text(rows, L.Format($"Jump range: {data.GetProperty("jumpRange").GetSingle():0.##} m"), 18);
                Text(rows, L.Format($"Jumps: {data.GetProperty("targets").GetInt32() - 1} · Targets: {data.GetProperty("targets").GetInt32()}"), 18);
            }
            else
            {
                Text(rows, L.Format($"Travel distance: {data.GetProperty("distance").GetSingle():0.##} m"), 18);
                if (template.Branch == "bow")
                {
                    Text(rows, L.Format($"Exposed: +{data.GetProperty("damageTakenIncrease").GetDecimal() * 100:0.##}% damage taken for {data.GetProperty("debuffDuration").GetDouble():0.##} s"), 18, HonorTheme.Brass);
                }
            }
        }

        Text(rows, L.Text("FUTURE UPGRADES"), 14, HonorTheme.Muted);
        Text(rows, secondary ? L.Text(data.GetProperty("upgrade").GetString()) : L.Text("Primary attack upgrades will be defined later."), 17);
        rows.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var upgrade = UiLayout.Button(L.Text("Upgrade — coming later"), () => { });
        upgrade.Name = "Upgrade";
        upgrade.Disabled = true;
        rows.AddChild(upgrade);
    }

    private static Label Text(VBoxContainer rows, string text, int size, Color? color = null)
    {
        var label = UiLayout.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rows.AddChild(label);
        return label;
    }
}
