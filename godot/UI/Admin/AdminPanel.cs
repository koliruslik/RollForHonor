using System.Linq;
using System;
using Godot;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Admin;

/// <summary>Compact live sandbox tools for current catalogs and canonical actor stat inputs.</summary>
public partial class AdminPanel : Control
{
    /// <summary>Shared width of the expanded item editor panel.</summary>
    public const int PanelWidth = 740;

    /// <summary>Raised when the panel is closed.</summary>
    public event Action Closed;

    private GameBootstrap _runtime;
    private GreyboxArena _arena;
    private Control _inventoryWindow;
    private OptionButton _actors;
    private OptionButton _stats;
    private AdminItemEditor _creator;
    private AdminItemEditor _editor;
    private SpinBox _value;
    private Label _resolved;
    private Label _status;
    private SpinBox _goldAmount;
    private SpinBox _experienceAmount;
    private CheckButton _infiniteGold;
    private Button _raiseLevel;
    private Button _skipMap;
    private OptionButton _monsters;
    private SpinBox _enemyLevel;
    private OptionButton _enemyRarity;
    private OptionButton _enemyWeapon;
    private OptionButton _enemyHelmet;
    private readonly string[] _enemyRoles = ["sword", "bow", "wand", "boss"];
    private Label _progression;
    private DynamicEntity[] _actorChoices = [];
    private StatKey[] _statChoices = [];

    /// <inheritdoc />
    public override void _Ready()
    {
        var panel = UiLayout.Panel(this, "Panel", new Rect2(0, 0, PanelWidth, 740));
        UiLayout.Place(panel, UiLayout.Text(L.Text("Admin tools"), 25, HonorTheme.Brass, true), new Rect2(20, 10, 470, 42));
        UiLayout.Place(panel, UiLayout.CloseButton(() => Closed?.Invoke()), new Rect2(680, 12, 40, 40));
        var tabs = UiLayout.Place(panel, new TabContainer { Name = "Tabs" }, new Rect2(18, 64, 704, 592));
        BuildWorld(Tab(tabs, "World"));
        BuildItems(Tab(tabs, "Items"));
        BuildEditor(Tab(tabs, "Edit item"));
        BuildStats(Tab(tabs, "Stats"));
        BuildProgression(Tab(tabs, "Progression"));
        _status = UiLayout.Place(panel, UiLayout.Text("", 15, HonorTheme.Brass), new Rect2(20, 668, 700, 56));
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Hide();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (Visible && _runtime is not null)
        {
            ArrangePanel();
            RefreshProgression();
        }
    }

    /// <summary>Connects the current sandbox session without introducing a second source of gameplay state.</summary>
    /// <param name="runtime">The live session.</param>
    /// <param name="arena">The active map and actors.</param>
    public void Configure(GameBootstrap runtime, GreyboxArena arena)
    {
        _runtime = runtime;
        _arena = arena;
        _inventoryWindow = arena.GetNode<ArenaHud>("Presentation").FindChild("Inventory", true, false) as Control;
        _creator.Configure(runtime, arena);
        _editor.Configure(runtime, arena);
    }

    /// <summary>Refreshes actor/catalog choices and opens tools only in debug builds or explicitly enabled release sessions.</summary>
    public void Open()
    {
        if (!AdminAccess.Allowed)
        {
            return;
        }

        _arena.Journey?.Performance.MarkAssisted();
        _actorChoices = new DynamicEntity[] { _arena.Player }
            .Concat(_arena.Enemies)
            .Concat(_arena.AdminEnemies)
            .ToArray();
        _actors.Clear();

        foreach (var actor in _actorChoices)
        {
            _actors.AddItem(_arena.ActorName(actor));
        }

        _creator.Open();
        _editor.Open();

        ArrangePanel();
        Show();
        ReadStat();
        RefreshProgression();
    }

    private void BuildProgression(Control page)
    {
        UiLayout.Place(page, UiLayout.Text(L.Text("Gold amount"), 18), new Rect2(12, 28, 190, 40));
        _goldAmount = UiLayout.Place(page, new SpinBox { Name = "GoldAmount", MinValue = 1, MaxValue = 1_000_000_000, Step = 1, Value = 1000 }, new Rect2(210, 28, 210, 42));
        UiLayout.Place(page, UiLayout.Button(L.Text("Add gold"), () => ApplyProgression(() =>
        {
            var amount = (long)_goldAmount.Value;
            _runtime.CombatState.AddAdminGold(_arena.Player.CombatantId, amount);
            RecordProgression(L.Format($"Admin: added {amount} gold."));
        })), new Rect2(440, 28, 220, 42)).Name = "AddGold";
        UiLayout.Place(page, UiLayout.Text(L.Text("Experience amount"), 18), new Rect2(12, 92, 190, 40));
        _experienceAmount = UiLayout.Place(page, new SpinBox { Name = "ExperienceAmount", MinValue = 1, MaxValue = 1_000_000_000, Step = 1, Value = 100 }, new Rect2(210, 92, 210, 42));
        UiLayout.Place(page, UiLayout.Button(L.Text("Add experience"), () => ApplyProgression(() =>
        {
            var amount = (long)_experienceAmount.Value;
            _runtime.CombatState.AddAdminExperience(_arena.Player.CombatantId, amount, Content.Progression.ExperienceContent.Curve);
            RecordProgression(L.Format($"Admin: added {amount} experience."));
        })), new Rect2(440, 92, 220, 42)).Name = "AddExperience";
        _infiniteGold = UiLayout.Place(page, new CheckButton { Name = "InfiniteGold" }, new Rect2(210, 166, 450, 48));
        L.SetText(_infiniteGold, L.Text("Infinite gold"));
        _infiniteGold.Toggled += enabled => ApplyProgression(() =>
        {
            _runtime.CombatState.SetInfiniteGold(_arena.Player.CombatantId, enabled);
            RecordProgression(enabled ? L.Text("Admin: infinite gold enabled.") : L.Text("Admin: infinite gold disabled."));
        });
        _raiseLevel = UiLayout.Place(page, UiLayout.Button(L.Text("Raise level by 1"), () => ApplyProgression(() =>
        {
            var award = _runtime.CombatState.RaiseAdminLevel(_arena.Player.CombatantId, Content.Progression.ExperienceContent.Curve);
            if (award is not null)
            {
                RecordProgression(L.Format($"Admin: reached level {award.Level}."));
            }
        })), new Rect2(210, 236, 450, 44));
        _raiseLevel.Name = "RaiseLevel";
        _progression = UiLayout.Place(page, UiLayout.Text("", 18, HonorTheme.Brass), new Rect2(12, 320, 648, 120));
        _progression.Name = "ProgressionSummary";
        _progression.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    private void ApplyProgression(Action action)
    {
        try
        {
            action();
            RefreshProgression();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            SetStatus(L.Text("Invalid progression value. No change was published."));
        }
    }

    private void RecordProgression(string message)
    {
        _arena.GetNode<ArenaHud>("Presentation").RecordAction(message);
        SetStatus(message);
    }

    private void RefreshProgression()
    {
        var owner = _arena.Player.CombatantId;
        var wallet = _runtime.CombatState.ReadGoldWallet(owner);
        var experience = _runtime.CombatState.ReadExperience(owner, Content.Progression.ExperienceContent.Curve);
        _infiniteGold.SetPressedNoSignal(wallet.Infinite);
        _raiseLevel.Disabled = experience.Level >= 10;
        _skipMap.Disabled = !_arena.RunEnabled || _arena.RoundComplete || _arena.RunComplete
            || _runtime.CombatState.Read(owner, owner).Source.IsDefeated;
        L.SetText(_progression, L.Format($"Gold: {wallet.Balance}\nTotal experience: {experience.Total}\nLevel {experience.Level} / 10"));
    }

    private void ArrangePanel()
    {
        var parent = GetParent<Control>();
        var bagWidth = _inventoryWindow?.IsVisibleInTree() == true ? 560f : 0;
        var available = Mathf.Max(320, parent.Size.X - bagWidth - 36);
        var scale = Mathf.Min(1, Mathf.Min(available / PanelWidth, Mathf.Max(320, parent.Size.Y - 48) / 740));
        Scale = Vector2.One * scale;
        Position = new Vector2(bagWidth > 0 ? Mathf.Max(12, parent.Size.X - bagWidth - PanelWidth * scale - 24)
            : Mathf.Max(12, (parent.Size.X - PanelWidth * scale) / 2),
            Mathf.Min(160, Mathf.Max(12, parent.Size.Y - 740 * scale - 24)));
    }

    private static Control Tab(TabContainer tabs, string title)
    {
        var page = new Control { Name = title };
        tabs.AddChild(page);
        L.OnChanged(page, () => tabs.SetTabTitle(page.GetIndex(), L.Text(title)));

        return page;
    }

    private void BuildWorld(Control page)
    {
        UiLayout.Place(page, UiLayout.Text(L.Text("Monster"), 17), new Rect2(12, 14, 160, 32));
        _monsters = UiLayout.Place(page, new OptionButton { Name = "Monster" }, new Rect2(180, 14, 440, 36));
        foreach (var name in new[] { "Raider", "Sentinel", "Invoker", "Warden of the Gate" })
        {
            _monsters.AddItem(L.Text(name));
        }

        _monsters.Selected = 1;
        UiLayout.Place(page, UiLayout.Text(L.Text("Enemy level"), 17), new Rect2(12, 66, 160, 36));
        _enemyLevel = UiLayout.Place(page, new SpinBox { Name = "EnemyLevel", MinValue = 1, MaxValue = 50, Step = 1, Value = 1 }, new Rect2(180, 66, 160, 36));
        UiLayout.Place(page, UiLayout.Text(L.Text("Equipment rarity"), 17), new Rect2(12, 118, 160, 36));
        _enemyRarity = UiLayout.Place(page, new OptionButton { Name = "EnemyRarity" }, new Rect2(180, 118, 440, 36));
        foreach (var rarity in Enum.GetValues<ItemRarity>())
        {
            _enemyRarity.AddItem(L.Text(rarity.ToString()), (int)rarity);
        }

        UiLayout.Place(page, UiLayout.Text(L.Text("Weapon"), 17), new Rect2(12, 170, 160, 36));
        _enemyWeapon = UiLayout.Place(page, new OptionButton { Name = "EnemyWeapon" }, new Rect2(180, 170, 440, 36));
        UiLayout.Place(page, UiLayout.Text(L.Text("Helmet"), 17), new Rect2(12, 222, 160, 36));
        _enemyHelmet = UiLayout.Place(page, new OptionButton { Name = "EnemyHelmet" }, new Rect2(180, 222, 440, 36));
        _monsters.ItemSelected += _ => RefreshEnemyGear();
        _enemyLevel.ValueChanged += _ => RefreshEnemyGear();
        RefreshEnemyGear();
        UiLayout.Place(page, UiLayout.Button(L.Text("Spawn monster"), () =>
        {
            var queued = _arena.QueueAdminEnemy(_enemyRoles[_monsters.Selected], (int)_enemyLevel.Value,
                (ItemRarity)_enemyRarity.GetSelectedId(),
                _enemyWeapon.Selected <= 0 ? null : _enemyWeapon.GetItemMetadata(_enemyWeapon.Selected).AsString(),
                _enemyHelmet.Selected <= 0 ? null : _enemyHelmet.GetItemMetadata(_enemyHelmet.Selected).AsString());
            SetStatus(queued ? L.Text("Spawn queued. Close admin tools to release the enemy.") : L.Text("Invalid enemy settings or player defeated."));
        }), new Rect2(180, 284, 440, 42)).Name = "Spawn";
        _skipMap = UiLayout.Place(page, UiLayout.Button(L.Text("Skip current map"), () =>
        {
            if (_arena.QueueAdminMapSkip())
            {
                Closed?.Invoke();
            }
        }), new Rect2(180, 346, 440, 42));
        _skipMap.Name = "SkipMap";
        var note = UiLayout.Place(page, UiLayout.Text(L.Text("The world is paused while admin tools are open. Skipping a map grants no rewards."), 15, HonorTheme.Muted), new Rect2(12, 412, 650, 104));
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    private void RefreshEnemyGear()
    {
        var role = _enemyRoles[_monsters.Selected];
        var boss = role == "boss";
        _enemyWeapon.Clear();
        _enemyHelmet.Clear();
        _enemyWeapon.AddItem(L.Text(boss ? "Unique boss weapon" : "Role default"));
        _enemyHelmet.AddItem(L.Text(boss ? "No equipment" : "Role default"));
        _enemyHelmet.AddItem(L.Text("No helmet"));
        _enemyHelmet.SetItemMetadata(1, "none");
        foreach (var entry in GameLootCatalog.Bases.Where(entry => entry.GetProperty("item_level").GetInt32() <= (int)_enemyLevel.Value
            && entry.GetProperty("loot_enabled").GetBoolean()
            && (entry.GetProperty("required_attribute_value").GetInt32() == 0
                || entry.GetProperty("branch").GetString() == (role == "sword" ? "Strength" : role == "wand" ? "Intelligence" : "Dexterity"))))
        {
            var slot = entry.GetProperty("slot").GetString();
            var picker = slot == "helmet" ? _enemyHelmet : slot == "weapon"
                && entry.GetProperty("tags").EnumerateArray().Any(tag => tag.GetString() == role) ? _enemyWeapon : null;
            if (picker is not null)
            {
                picker.AddItem(L.Text(entry.GetProperty("name").GetString()));
                picker.SetItemMetadata(picker.ItemCount - 1, entry.GetProperty("id").GetString());
            }
        }

        _enemyRarity.Disabled = boss;
        _enemyWeapon.Disabled = boss;
        _enemyHelmet.Disabled = boss;
    }

    private void BuildItems(Control page)
    {
        _creator = UiLayout.Place(page, new AdminItemEditor { Name = "ItemBuilder" }, new Rect2(12, 10, 680, 560));
        _creator.StatusChanged += SetStatus;
    }

    private void BuildEditor(Control page)
    {
        _editor = UiLayout.Place(page, new AdminItemEditor { Name = "ItemEditor", EditExisting = true }, new Rect2(12, 10, 680, 560));
        _editor.StatusChanged += SetStatus;
    }

    private void BuildStats(Control page)
    {
        _actors = UiLayout.Place(page, new OptionButton { Name = "Actor" }, new Rect2(12, 10, 500, 36));
        _actors.ItemSelected += _ => ReadStat();
        _stats = UiLayout.Place(page, new OptionButton { Name = "Stat" }, new Rect2(12, 54, 500, 36));
        _statChoices = Enum.GetValues<StatType>()
            .Where(type => type is not (StatType.Resistance or StatType.AddedDamage or StatType.Constitution) && DamageDiceStats.Sides(type) == 0)
            .Select(type => new StatKey(type))
            .Concat(DamageTypes.HitTypes
                .SelectMany(type => new[] { new StatKey(StatType.Resistance, type), new StatKey(StatType.AddedDamage, type), new StatKey(StatType.DamageMultiplier, type) }))
            .ToArray();

        foreach (var key in _statChoices)
        {
            _stats.AddItem(CombatGlossary.Stat(key).Title);
        }

        _stats.ItemSelected += _ => ReadStat();
        UiLayout.Place(page, UiLayout.Text(L.Text("Base value"), 17), new Rect2(12, 104, 160, 36));
        _value = UiLayout.Place(page, new SpinBox { Name = "Value", MinValue = -1000000, MaxValue = 1000000, Step = 0.01, AllowGreater = false }, new Rect2(180, 104, 332, 36));
        _resolved = UiLayout.Place(page, UiLayout.Text("", 15, HonorTheme.Muted), new Rect2(12, 148, 500, 28));
        UiLayout.Place(page, UiLayout.Button(L.Text("Apply stat"), ApplyStat), new Rect2(12, 186, 500, 40)).Name = "Apply";
    }

    private void ReadStat()
    {
        if (_runtime is null || _actorChoices.Length == 0 || _stats.Selected < 0)
        {
            return;
        }

        var actor = _actorChoices[Math.Max(0, _actors.Selected)];
        var key = _statChoices[_stats.Selected];
        _value.Value = (double)_runtime.CombatState.ReadEquipment(actor.CombatantId).NonEquipmentProfile.BaseValues.Get(key);
        L.SetText(_resolved, L.Format($"Resolved value: {_runtime.CombatState.GetStats(actor.CombatantId).Get(key):0.##}"));
    }

    private void ApplyStat()
    {
        try
        {
            var actor = _actorChoices[Math.Max(0, _actors.Selected)];
            var key = _statChoices[_stats.Selected];
            var profile = _runtime.CombatState.ReadEquipment(actor.CombatantId).NonEquipmentProfile;
            _runtime.CombatState.UpdateNonEquipmentStats(actor.CombatantId, new(profile.BaseValues.With(key, (decimal)_value.Value), profile.Modifiers));
            _arena.GetNode<ArenaHud>("Presentation").RecordAction(L.Format($"Admin: changed {CombatGlossary.Stat(key).Title} to {_value.Value:0.##}."));
            ReadStat();
            SetStatus(L.Text("Stat updated. Equipped bonuses are preserved."));
        }
        catch (Exception error) when (error is ArgumentException or OverflowException)
        {
            SetStatus(L.Text("Invalid stat value. No change was published."));
        }
    }

    private void SetStatus(string message) => L.SetText(_status, message);
}
