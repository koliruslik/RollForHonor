using System;
using System.Collections.Generic;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.UI.Saves;

namespace RollForHonor.Godot.UI.Hud;

public partial class ArenaHud
{
    private readonly List<(Button Button, Label Binding, string Action, string Title)> _navigationButtons = [];
    private Label _saveStatus;
    private LoadGameWindow _loadWindow;

    private void BuildHud()
    {
        _worldDropTarget = UiLayout.Place(_design, new WorldDropTarget
        {
            Name = "WorldDropTarget",
            Visible = false,
            CanRelease = id => _items.CanDiscardItem(id),
            Release = id => _items.DiscardOwnedItem(id)
        }, new Rect2(0, 0, 1920, 1080));
        UiLayout.Place(_design, UiLayout.Text("ROLL FOR HONOR", 20, HonorTheme.Brass, true), new Rect2(32, 24, 330, 40));

        BuildEnemyBar();
        var boss = UiLayout.Panel(_design, "Boss", new Rect2(510, 160, 900, 94));
        boss.Visible = false;
        boss.MouseFilter = Control.MouseFilterEnum.Ignore;
        var bossName = UiLayout.Place(boss, UiLayout.Text("", 26, HonorTheme.Brass, true), new Rect2(24, 4, 852, 38));
        bossName.Name = "Name";
        bossName.HorizontalAlignment = HorizontalAlignment.Center;
        var bossHp = UiLayout.Place(boss, new ProgressBar { Name = "Health", ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(24, 48, 852, 18));
        bossHp.AddThemeStyleboxOverride("fill", HonorTheme.Panel(new Color("a85e52"), HonorTheme.Brass, 0));
        var bossAmount = UiLayout.Place(boss, UiLayout.Text("", 14, HonorTheme.Muted), new Rect2(24, 68, 852, 22));
        bossAmount.Name = "Amount";
        bossAmount.HorizontalAlignment = HorizontalAlignment.Center;
        BuildMap();
        BuildActionBar();
        _design.AddChild(new FloatingCombatText { Name = "DamageNumbers" });
        _actorBars = UiLayout.Place(_design, new ActorBars { Name = "ActorBars" }, new Rect2(0, 0, 1920, 1080));
        UiLayout.Place(_design, new LevelUpNotice { Name = "LevelUpNotice" }, new Rect2(660, 150, 600, 136));
        _history = UiLayout.Place(_design, new ActionJournalPanel { Name = "History" }, new Rect2(24, 680, 400, 230));
        _history.InspectionRequested += OpenInspection;
        _rounds = new ArenaRoundPresenter(_design,
            () => _pause.Visible || _settings.Visible || _reference.Visible || _admin?.Visible == true || _skillsWindow?.Visible == true,
            () => (_inventory.Visible ? 560 : 0) - (_character.Visible ? 360 : 0), HoverItem,
            () => _navigation.Navigate("res://ArenaBootstrap.tscn"));
    }

    private void BuildWindows()
    {
        _inventoryGroup = UiLayout.Place(_design, new Control { Name = "InventoryOverlay", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
        _character = UiLayout.Place(_inventoryGroup, new CharacterPanel { Name = "Character" }, new Rect2(0, 0, 360, 1080));
        _inventory = UiLayout.Place(_inventoryGroup, new InventoryPanel { Name = "Inventory" }, new Rect2(1360, 0, 560, 1080));
        _comparison = UiLayout.Place(_inventoryGroup, new ItemDetailsPanel { Name = "Comparison" }, new Rect2(536, 16, ItemDetailsPanel.CardWidth, 620));
        _details = UiLayout.Place(_inventoryGroup, new ItemDetailsPanel { Name = "ItemDetails" }, new Rect2(948, 16, ItemDetailsPanel.CardWidth, 620));
        _items = new InventoryWindowController(_inventory, _character, _details, _comparison,
            UpdateOverlay, ClearItemInspection, ShowCapacityWarning, RefreshHud, _history.RecordAction);
        _inventory.ItemHovered += HoverItem;
        _character.Closed += CloseCharacter;
        _details.AffixHovered += ShowAffixTip;
        _comparison.AffixHovered += ShowAffixTip;
        _details.InspectionRequested += OpenInspection;
        _comparison.InspectionRequested += OpenInspection;
        _character.InspectionRequested += OpenInspection;
    }

    private void BuildPause()
    {
        _pauseShade = UiLayout.Place(_design, new ColorRect { Color = new Color(0.01f, 0.02f, 0.025f, 0.8f), Visible = false }, new Rect2(0, 0, 1920, 1080));
        _pause = UiLayout.Panel(_design, "Pause", new Rect2(650, 170, 620, 740));
        var title = UiLayout.Place(_pause, UiLayout.Text(L.Text("SESSION"), 22, HonorTheme.Brass, true), new Rect2(54, 32, 512, 48));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        UiLayout.Divider(_pause, new Rect2(54, 112, 512, 2));
        UiLayout.Place(_pause, UiLayout.Button(L.Text("Resume"), () => _navigation.Resume(), true), new Rect2(54, 138, 512, 54));
        _saveStatus = UiLayout.Place(_pause, UiLayout.Text("", 18, HonorTheme.Brass), new Rect2(54, 656, 512, 56));
        _saveStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var save = UiLayout.Place(_pause, UiLayout.Button(L.Text("Save game"), SaveCurrentRun), new Rect2(54, 208, 512, 54));
        save.Name = "SaveGame";
        var load = UiLayout.Place(_pause, UiLayout.Button(L.Text("Load"), () => _loadWindow.Open(_arena.SaveDirectory)), new Rect2(54, 278, 512, 54));
        load.Name = "Load";
        _loadWindow = new LoadGameWindow { Name = "LoadWindow" };
        _design.AddChild(_loadWindow);
        _loadWindow.LoadRequested += LoadSavedRun;
        _loadWindow.Closed += () => load.GrabFocus();
        UiLayout.Place(_pause, UiLayout.Button(L.Text("Restart"), () => _navigation.Navigate("res://ArenaBootstrap.tscn")), new Rect2(54, 348, 512, 54));
        UiLayout.Place(_pause, UiLayout.Button(L.Text("Reference"), ToggleReference), new Rect2(54, 418, 512, 54));
        UiLayout.Place(_pause, UiLayout.Button(L.Text("Settings"), () => _navigation.OpenSettings()), new Rect2(54, 488, 512, 54));
        UiLayout.Place(_pause, UiLayout.Button(L.Text("Main menu"), () => _navigation.Navigate("res://Bootstrap.tscn")), new Rect2(54, 558, 512, 54));
        _pause.VisibilityChanged += () =>
        {
            if (_pause.Visible)
            {
                save.Disabled = _arena is null || !_arena.RunEnabled || !_arena.SavingEnabled || _arena.NeedsStarterWeapon || !_arena.PlayerIsAliveForSave;
                L.SetText(_saveStatus, "");
            }
        };
        _pause.Hide();
    }

    private void LoadSavedRun(RunSaveSlot slot)
    {
        try
        {
            RunSaveFiles.Load(GetTree(), slot, _arena.SaveDirectory);
        }
        catch (Exception error) when (RunSaveFiles.IsSaveError(error))
        {
            GD.PushWarning("Game load failed: " + error.Message);
            _loadWindow.ShowLoadError();
        }
    }

    private void SaveCurrentRun()
    {
        var saved = _arena.SaveRun(false);
        L.SetText(_saveStatus, L.Text(saved ? "Game saved." : "Could not save the game."));
    }

    private void BuildSettings()
    {
        _settings = new SettingsPanel { Name = "Settings" };
        _design.AddChild(_settings);
    }

    private void BuildEnemyBar()
    {
        var panel = UiLayout.Panel(_design, "Enemy", new Rect2(670, 25, 580, 80));
        _enemyName = UiLayout.Place(panel, UiLayout.Text("", 24, heading: true), new Rect2(23, 10, 350, 38));
        _enemyName.Name = "TargetName";
        _enemyState = UiLayout.Place(panel, UiLayout.Text(L.Text("COURTYARD GUARD"), 13, HonorTheme.Muted), new Rect2(355, 12, 210, 34));
        _enemyState.Name = "TargetState";
        _enemyAmount = UiLayout.Place(panel, UiLayout.Text("", 16), new Rect2(23, 39, 300, 20));
        _enemyAmount.Name = "TargetAmount";
        _enemyHealth = UiLayout.Place(panel, new ProgressBar { ShowPercentage = false }, new Rect2(23, 60, 534, 8));
        _enemyHealth.Name = "TargetHealth";
        _enemyHealth.AddThemeStyleboxOverride("background", HonorTheme.Panel(new Color("29322e"), HonorTheme.Border, 0));
        _enemyHealth.AddThemeStyleboxOverride("fill", HonorTheme.Panel(new Color("a85e52"), new Color("a85e52"), 0));
        var statuses = UiLayout.Place(panel, new TargetStatusIcons { Name = "Statuses" }, new Rect2(23, 80, 534, 38));
        statuses.InspectionRequested += OpenInspection;
    }

    private void BuildMap()
    {
        _map = UiLayout.Place(_design, new ArenaMinimap { Name = "Minimap", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(1651, 28, 232, 200));
        var north = UiLayout.Place(_design, UiLayout.Text("N", 14, HonorTheme.Brass), new Rect2(1758, 8, 30, 20));
        north.Name = "North";
        var objective = UiLayout.Panel(_design, "Objective", new Rect2(1550, 248, 333, 110));
        objective.MouseFilter = Control.MouseFilterEnum.Ignore;
        objective.AddThemeStyleboxOverride("panel", HonorTheme.Panel(new Color(HonorTheme.Ink, 0.65f), new Color(HonorTheme.Border, 0.65f)));
        var objectiveTitle = UiLayout.Place(objective, UiLayout.Text(L.Text("THE PROVING GROUNDS"), 15, HonorTheme.Brass), new Rect2(18, 14, 300, 29));
        objectiveTitle.Name = "ObjectiveTitle";
        _objective = UiLayout.Place(objective, UiLayout.Text(L.Text("Defeat the Sentinel"), 18), new Rect2(18, 49, 296, 50));
        _objective.Name = "ObjectiveText";
        _objective.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    private void BuildActionBar()
    {
        var bar = UiLayout.Panel(_design, "ActionBar", new Rect2(560, 935, 800, 106));
        _health = UiLayout.Place(_design, new ResourceOrb { Name = "Health", Tint = new Color("c6655d") }, new Rect2(576, 918, 140, 140));
        _mana = UiLayout.Place(_design, new ResourceOrb { Name = "Mana", Tint = new Color("6c9db7") }, new Rect2(1204, 918, 140, 140));
        var experience = UiLayout.Place(_design, new ProgressBar
        {
            Name = "Experience",
            ShowPercentage = false,
            Value = 0,
            MouseFilter = Control.MouseFilterEnum.Pass,
            TooltipText = L.Text("Experience")
        }, new Rect2(560, 1064, 800, 8));
        var track = HonorTheme.Panel(new Color("121b1b"), HonorTheme.Brass.Darkened(0.35f), 0);
        track.SetBorderWidthAll(1);
        experience.AddThemeStyleboxOverride("background", track);
        var fill = HonorTheme.Panel(HonorTheme.Brass, HonorTheme.Brass, 0);
        fill.SetBorderWidthAll(0);
        experience.AddThemeStyleboxOverride("fill", fill);
        L.OnChanged(experience, () =>
        {
            if (_combat is not null)
            {
                RefreshHud();
            }
        });
        _roll = UiLayout.Place(bar, new DiceRollControl(), new Rect2(168, 4, 96, 102));
        _roll.Name = "RollValue";
        _roll.Requested += () => OpenInspection(_history.CreateDiceHistoryTopic());
        _attack = UiLayout.Place(bar, UiLayout.Text("", 12, HonorTheme.Muted), new Rect2(280, -36, 286, 18));
        _attack.Name = "Recovery";
        var charge = UiLayout.Place(bar, new ProgressBar
        {
            Name = "Charge",
            MaxValue = 1,
            ShowPercentage = false,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        }, new Rect2(280, -12, 280, 6));
        charge.AddThemeStyleboxOverride("background", HonorTheme.Panel(new("14202a"), HonorTheme.Border, 0));
        charge.AddThemeStyleboxOverride("fill", HonorTheme.Panel(new("7daac2"), new("7daac2"), 0));
        BuildNavigationButton("InventoryButton", "Inventory", "bag", "rfh_inventory", ToggleInventory, new(16, 967));
        BuildNavigationButton("CharacterButton", "Character", "character", "rfh_character", ToggleCharacter, new(86, 967));
        BuildNavigationButton("SkillsButton", "Skills", "nav-skills", "rfh_skills", ToggleSkills, new(156, 967));
        BuildNavigationButton("UpgradeItemsButton", "Upgrade items", "nav-upgrades", "rfh_upgrades", ToggleUpgrades, new(226, 967));
        BuildNavigationButton("ReferenceButton", "Reference", "skills", "rfh_reference", ToggleReference, new(296, 967));
        BuildAbilities(bar);
        BuildNavigationButton("MenuButton", "Menu", "nav-menu", "rfh_menu", Escape, new(1840, 967));
        RefreshNavigationButtons();
        var hints = UiLayout.Panel(_design, "Hints", new Rect2(1637, 822, 250, 128));
        hints.MouseFilter = Control.MouseFilterEnum.Ignore;
        hints.AddThemeStyleboxOverride("panel", HonorTheme.Panel(new Color(HonorTheme.Ink, 0.25f), new Color(HonorTheme.Border, 0.15f)));
        _hints = UiLayout.Place(hints, UiLayout.Text("", 12, new Color(HonorTheme.Secondary, 0.55f)), new Rect2(14, 10, 222, 108));
        _hints.VerticalAlignment = VerticalAlignment.Bottom;
    }

    private void BuildNavigationButton(string name, string title, string icon, string action, Action pressed, Vector2 position)
    {
        var button = UiLayout.Place(_design, UiLayout.Button("", pressed), new Rect2(position, new(64, 64)));
        button.Name = name;
        UiLayout.Place(button, UiLayout.Icon(icon), new Rect2(12, 8, 40, 40)).Name = "Icon";
        var binding = UiLayout.Place(button, UiLayout.Text("", 12, HonorTheme.Parchment), new Rect2(3, 45, 58, 16));
        binding.Name = "Binding";
        binding.HorizontalAlignment = HorizontalAlignment.Center;
        _navigationButtons.Add((button, binding, action, title));
    }

    private void RefreshNavigationButtons()
    {
        foreach (var item in _navigationButtons)
        {
            var binding = GameInputBindings.Name(item.Action);
            item.Binding.Text = binding;
            item.Button.TooltipText = L.Text(item.Title) + " — " + binding;
        }
    }

    private void BuildAbilities(Control bar)
    {
        for (var index = 0; index < 4; index++)
        {
            var slot = index;
            var button = UiLayout.Button("", () =>
            {
                if (slot == 0)
                {
                    LaunchPrimary();
                }
                else if (slot == 1)
                {
                    _combat.LaunchSecondary();
                }
            });
            button.Name = index == 0 ? "PrimaryAttack" : index == 1 ? "SecondaryAttack" : $"LockedSkill{index}";
            var tooltip = index == 0 ? "Basic attack" : "Locked skill slot";
            button.TooltipText = L.Text(tooltip);
            L.OnChanged(button, () => button.TooltipText = L.Text(tooltip));
            button.Disabled = index > 1;
            if (index == 0)
            {
                button.ActionMode = BaseButton.ActionModeEnum.Press;
            }
            UiLayout.Place(bar, button, new Rect2(280 + index * 72, 16, 64, 64));
            UiLayout.Place(button, UiLayout.Icon(index < 2 ? "weapon" : "lock"), new Rect2(12, 12, 40, 40)).Name = "Icon";
            if (index < 2)
            {
                UiLayout.Place(button, UiLayout.Text("", 10, HonorTheme.Parchment), new Rect2(3, 44, 58, 18)).Name = "Binding";
                UiLayout.Place(button, new SkillCooldownOverlay { Name = "Cooldown" }, new Rect2(Vector2.Zero, new Vector2(64, 64)));
            }

        }
    }

    private void BuildTooltips()
    {
        _textTip = new FloatingTip { Name = "TextTooltip" };
        _design.AddChild(_textTip);
        _itemTip = UiLayout.Place(_design, new ItemDetailsPanel { Name = "ItemTooltip" }, new Rect2(0, 0, ItemDetailsPanel.CardWidth, 620));
        _itemTip.UseAsHover();
        _itemTip.InspectionRequested += OpenInspection;
        _inspector = new InspectionStack { Name = "Inspections" };
        _design.AddChild(_inspector);
    }

    private void OpenInspection(InspectionTopic topic)
    {
        _textTip.Hide();
        _inspector.Open(topic, _design.GetLocalMousePosition() + new Vector2(18, 18));
    }

    private void ShowAffixTip(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _textTip.Hide();
        }
        else
        {
            _textTip.ShowText(text);
        }
    }

    private void UpdateDockLayout()
    {
        var width = _design.Size.X;
        _inventoryGroup.Size = _design.Size;
        _inventory.Position = new Vector2(width - 560, 0);
        if (_upgrades is not null)
        {
            _upgrades.Position = new Vector2(Math.Max(12, width - 1352), 120);
        }
        LayoutItemCards();
        _pause.Position = new Vector2((width - 620) / 2, 238);
        _reference.Position = new Vector2((width - 1000) / 2, 90);
        _pauseShade.Size = _design.Size;
        var center = width / 2;
        _design.GetNode<Panel>("Enemy").Position = new Vector2(center - 290, 25);
        _design.GetNode<Panel>("ActionBar").Position = new Vector2(center - 400, 935);
        _health.Position = new Vector2(center - 400 + 16, 918);
        _mana.Position = new Vector2(center + 400 - 156, 918);
        _design.GetNode<ProgressBar>("Experience").Position = new Vector2(center - 400, 1064);
        _actorBars.Size = _design.Size;
        var navigationY = width < 1552 ? 855 : 967;
        foreach (var entry in _navigationButtons)
        {
            entry.Button.Position = new Vector2(entry.Button.Position.X, navigationY);
        }

        _design.GetNode<Panel>("Hints").Position = new Vector2(width - 283, navigationY - 145);
        _map.Position = new Vector2(width - 269, 28);
        _design.GetNode<Label>("North").Position = new Vector2(width - 162, 8);
        _design.GetNode<Button>("MenuButton").Position = new Vector2(width - 80, navigationY);
        _design.GetNode<Panel>("Objective").Position = new Vector2(width - 370, 248);
    }

    private void LayoutItemCards()
    {
        var count = _comparison.Visible ? 2 : 1;
        var available = Math.Max(1, _design.Size.X - 560 - 12 * (count + 1));
        var scale = Math.Min(1, available / (ItemDetailsPanel.CardWidth * count));
        _details.Scale = _comparison.Scale = Vector2.One * scale;
        _details.Position = new Vector2(_design.Size.X - 572 - ItemDetailsPanel.CardWidth * scale, 16);
        _comparison.Position = new Vector2(_details.Position.X - 12 - ItemDetailsPanel.CardWidth * scale, 16);
    }

    private void CloseCharacter()
    {
        _inspector.Clear();
        _character.Hide();
        UpdateOverlay();
    }

    private void ReloadPreferences() => _actorBars.Preferences = new PreferencesStore().Load();
}
