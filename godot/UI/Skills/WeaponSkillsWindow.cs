using System;
using System.Linq;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Skills;

/// <summary>Browses weapon skills and spends versioned character-owned skill points on secondary upgrades.</summary>
public partial class WeaponSkillsWindow : Panel
{
    /// <summary>Raised when the user closes the skill browser.</summary>
    public event Action Closed;

    /// <summary>Gets the branch currently inspected in the browser.</summary>
    public string SelectedBranch { get; private set; } = "bow";

    private HBoxContainer _cards;
    private Label _equipped;
    private Label _skillPoints;
    private Label _note;
    private Func<(long Version, SkillAdvancement Budget)> _advancement;
    private Func<long, string, bool> _upgrade;
    private Func<long, string, bool> _refund;
    private static readonly Color UpgradeColor = new("91cba5");
    private (long Version, SkillAdvancement Budget) _read;
    private Func<decimal> _attackSpeed = () => 1;
    private Func<decimal> _projectileSpeed = () => 1;
    private Func<WeaponSkillTemplate> _current;
    private Func<AttackDefinition> _primary;

    /// <inheritdoc />
    public override void _Ready()
    {
        Size = new(1100, 860);
        AddThemeStyleboxOverride("panel", HonorTheme.Panel(HonorTheme.Ink, HonorTheme.Brass));
        UiLayout.Place(this, UiLayout.Text(L.Text("SKILLS"), 28, HonorTheme.Brass, true), new Rect2(24, 18, 460, 44));
        _skillPoints = UiLayout.Place(this, UiLayout.Text("", 20, HonorTheme.Brass), new Rect2(590, 24, 420, 32));
        _skillPoints.Name = "SkillPoints";
        _skillPoints.HorizontalAlignment = HorizontalAlignment.Right;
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
        _note = UiLayout.Place(this, UiLayout.Text(L.Text("Green parameters improve with rank. Return one rank to recover one skill point."), 17, HonorTheme.Muted), new Rect2(24, 800, 1052, 36));
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        L.OnChanged(this, Refresh);
        Hide();
    }

    /// <summary>Connects actual equipped template and primary values without owning gameplay or progression state.</summary>
    /// <param name="current">Reads the actor's currently equipped template.</param>
    /// <param name="primary">Captures the actor's actual primary attack content.</param>
    /// <param name="advancement">Reads the actor's versioned unspent points and learned secondary ranks.</param>
    /// <param name="attackSpeed">Reads the current attack-speed coefficient for charge presentation.</param>
    /// <param name="projectileSpeed">Reads the current projectile-speed coefficient.</param>
    /// <param name="upgrade">Attempts one atomic point/rank change against the displayed version.</param>
    /// <param name="refund">Returns one paid rank and its point against the displayed version.</param>
    public void Configure(Func<WeaponSkillTemplate> current, Func<AttackDefinition> primary,
        Func<(long Version, SkillAdvancement Budget)> advancement,
        Func<decimal> attackSpeed, Func<decimal> projectileSpeed, Func<long, string, bool> upgrade, Func<long, string, bool> refund)
    {
        _current = current;
        _primary = primary;
        _advancement = advancement;
        _upgrade = upgrade;
        _refund = refund;
        _attackSpeed = attackSpeed;
        _projectileSpeed = projectileSpeed;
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
            _cards.RemoveChild(child);
            child.QueueFree();
        }

        _read = _advancement();
        var template = WeaponSkillCatalog.Get(SelectedBranch, _read.Budget.GetRank(SelectedBranch));
        L.SetText(_skillPoints, L.Format($"Skill points: {_read.Budget.AvailablePoints}"));
        L.SetText(_note, L.Text("Green parameters improve with rank. Return one rank to recover one skill point."));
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
        if (!secondary && template.Branch == "wand")
        {
            var charge = template.PrimaryReadyDuration(template.Branch == _current().Branch ? _attackSpeed() : 1);
            Text(rows, L.Format($"Charge time: {charge:0.##} s"), 18);
            Text(rows, L.Format($"Weapon base multiplier: ×{template.Parameters.GetProperty("primaryDamage").GetDecimal():0.##}"), 18);
        }

        if (template.Branch == "bow" || template.Branch == "wand" && !secondary)
        {
            var speed = template.Parameters.GetProperty("projectileSpeed").GetDecimal()
                * (template.Branch == _current().Branch ? Math.Max(0.01m, _projectileSpeed()) : 1);
            Text(rows, L.Format($"Projectile speed: {speed:0.##} m/s"), 18);
        }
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
                Text(rows, L.Format($"Initial range: {data.GetProperty("range").GetSingle():0.##} m"), 18, UpgradeColor).Name = "InitialRange";
                Text(rows, L.Format($"Jump range: {data.GetProperty("jumpRange").GetSingle():0.##} m"), 18, UpgradeColor).Name = "JumpRange";
                Text(rows, L.Format($"Jumps: {data.GetProperty("targets").GetInt32() - 1} · Targets: {data.GetProperty("targets").GetInt32()}"), 18, UpgradeColor).Name = "Jumps";
            }
            else
            {
                Text(rows, L.Format($"Travel distance: {data.GetProperty("distance").GetSingle():0.##} m"), 18, UpgradeColor);
                if (template.Branch == "sword")
                {
                    Text(rows, L.Format($"Life steal: {data.GetProperty("lifesteal").GetDecimal() * 100:0.##}% of actual HP lost per enemy"), 18, UpgradeColor);
                }
                if (template.Branch == "bow")
                {
                    Text(rows, L.Format($"Exposed: +{data.GetProperty("damageTakenIncrease").GetDecimal() * 100:0.##}% damage taken for {data.GetProperty("debuffDuration").GetDouble():0.##} s"), 18, UpgradeColor);
                }
            }
        }

        Text(rows, L.Text(secondary ? "UPGRADES" : "FUTURE UPGRADES"), 14, HonorTheme.Muted);
        Text(rows, secondary ? L.Text(data.GetProperty("upgrade").GetString()) : L.Text("Primary attack upgrades will be defined later."), 17);
        if (secondary)
        {
            var rank = Text(rows, L.Format($"Rank {template.Rank} / {SkillAdvancement.MaximumRank}"), 18, HonorTheme.Brass);
            rows.MoveChild(rank, 3);
            if (template.Rank < SkillAdvancement.MaximumRank)
            {
                Text(rows, L.Format($"Next rank: {RankEffect(WeaponSkillCatalog.Get(template.Branch, template.Rank + 1))}"), 16, UpgradeColor);
            }
        }

        rows.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var maximum = template.Rank >= SkillAdvancement.MaximumRank;
        var upgrade = UiLayout.Button(L.Text(!secondary ? "Upgrade — coming later" : maximum ? "Maximum rank" : "Upgrade · 1 skill point"), () =>
        {
            if (!secondary || maximum || _read.Budget.AvailablePoints == 0)
            {
                return;
            }

            var applied = _upgrade(_read.Version, template.Branch);
            Refresh();
            if (!applied)
            {
                L.SetText(_note, L.Text("Character state changed. Try the upgrade again."));
            }
        });
        upgrade.Name = "Upgrade";
        upgrade.Disabled = !secondary || maximum || _read.Budget.AvailablePoints == 0;
        upgrade.TooltipText = !secondary ? L.Text("Primary attack upgrades will be defined later.")
            : maximum ? L.Text("Maximum rank") : _read.Budget.AvailablePoints == 0 ? L.Text("Not enough skill points.") : L.Text("Upgrade · 1 skill point");
        rows.AddChild(upgrade);
        if (secondary)
        {
            rows.MoveChild(upgrade, 4);
            var refund = UiLayout.Button(L.Text("Return 1 rank · +1 skill point"), () =>
            {
                if (template.Rank <= 1)
                {
                    return;
                }

                var applied = _refund(_read.Version, template.Branch);
                Refresh();
                if (!applied)
                {
                    L.SetText(_note, L.Text("Character state changed. Try the upgrade again."));
                }
            });
            refund.Name = "Refund";
            refund.Disabled = template.Rank <= 1;
            rows.AddChild(refund);
            rows.MoveChild(refund, 5);
        }
    }

    private static string RankEffect(WeaponSkillTemplate template) => template.Branch switch
    {
        "bow" => L.Format($"Exposed: +{template.Parameters.GetProperty("damageTakenIncrease").GetDecimal() * 100:0.##}% damage taken · Retreat distance: {template.Parameters.GetProperty("distance").GetDouble():0.##} m"),
        "sword" => L.Format($"Lunge distance: {template.Parameters.GetProperty("distance").GetDouble():0.##} m · Life steal: {template.Parameters.GetProperty("lifesteal").GetDecimal() * 100:0.##}%"),
        _ => L.Format($"Lightning jumps: {template.Parameters.GetProperty("targets").GetInt32() - 1} · Initial range: {template.Parameters.GetProperty("range").GetDouble():0.##} m · Jump range: {template.Parameters.GetProperty("jumpRange").GetDouble():0.##} m")
    };

    private static Label Text(VBoxContainer rows, string text, int size, Color? color = null)
    {
        var label = UiLayout.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rows.AddChild(label);
        return label;
    }
}
