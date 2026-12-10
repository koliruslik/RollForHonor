using RollForHonor.Godot.UI.Admin;
using System.Linq;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Settings;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Skills;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

/// <summary>Coordinates styled HUD, live character/equipment windows and owned pause/settings navigation.</summary>
public partial class ArenaHud : CanvasLayer
{
    internal bool AllowsPausedInventory => _navigation?.AllowsPausedInventory == true;

    private ArenaRoundPresenter _rounds;
    private ArenaDefeatPresenter _defeat;
    private CombatHudPresenter _combat;
    private HudNavigationController _navigation;
    private InventoryWindowController _items;
    private WorldDropTarget _worldDropTarget;
    private AdminPanel _admin;
    private ItemUpgradeWindow _upgrades;
    private WeaponSkillsWindow _skillsWindow;
    private GameBootstrap _runtime;
    private GreyboxArena _arena;
    private Control _design;
    private Control _inventoryGroup;
    private InventoryPanel _inventory;
    private CharacterPanel _character;
    private ItemDetailsPanel _details;
    private ItemDetailsPanel _comparison;
    private Panel _pause;
    private ColorRect _pauseShade;
    private SettingsPanel _settings;
    private ActorBars _actorBars;
    private ActionJournalPanel _history;
    private FloatingTip _textTip;
    private InspectionStack _inspector;
    private ItemDetailsPanel _itemTip;
    private ItemInstance _hoveredItem;
    private Label _hints;
    private Label _enemyName;
    private Label _enemyAmount;
    private ResourceOrb _health;
    private ResourceOrb _mana;
    private ArenaMinimap _map;
    private ProgressBar _enemyHealth;
    private Label _enemyState;
    private DiceRollControl _roll;
    private Label _objective;
    private Label _attack;

    /// <inheritdoc />
    public override void _Ready()
    {
        GameInputBindings.EnsureDefaults();
        ProcessMode = ProcessModeEnum.Always;
        var root = new Control { Name = "Root", Theme = HonorTheme.Create(), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        _design = UiLayout.Design(root, true);
        BuildHud();
        BuildWindows();
        BuildPause();
        BuildSettings();
        BuildReference();
        BuildTooltips();
        _skillsWindow = UiLayout.Place(_design, new WeaponSkillsWindow { Name = "Skills" }, new Rect2(410, 110, 1100, 860));
        _navigation = new HudNavigationController(GetTree(), _pause, _pauseShade, _settings,
            _reference, _inspector, ClearItemInspection, CaptureReference, RefreshHints, ReloadPreferences, _skillsWindow,
            () => _admin?.Visible == true || _rounds.IsRouteOpen,
            () => _inventory.Visible || _character.Visible || _upgrades?.Visible == true);
        _items.AllowPausedInteraction = () => _navigation.AllowsPausedInventory;
        _rounds.RouteVisibilityChanged += RefreshAdminPause;
        _admin = UiLayout.Place(_design, new AdminPanel { Name = "Admin" }, new Rect2(590, 160, AdminPanel.PanelWidth, 740));
        _admin.Closed += () => _admin.Hide();
        _admin.VisibilityChanged += RefreshAdminPause;
        PresentationState.Changed += OnPresentationChanged;
        _upgrades = UiLayout.Place(_design, new ItemUpgradeWindow { Name = "ItemUpgrades" }, new Rect2(560, 120, 780, 820));
        _upgrades.AllowPausedInteraction = () => _navigation.AllowsPausedInventory;
        _upgrades.VisibilityChanged += RefreshAdminPause;
        _upgrades.Applied += message =>
        {
            _items.Invalidate();
            _items.Refresh();
            _history.RecordAction(message);
            RefreshHud();
        };
        _defeat = new ArenaDefeatPresenter(_design,
            () => _pause.Visible || _settings.Visible || _reference.Visible || _admin.Visible || _skillsWindow.Visible,
            () => _navigation.Navigate("res://ArenaBootstrap.tscn"));
        _design.Resized += UpdateDockLayout;
        UpdateDockLayout();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_runtime is null)
        {
            return;
        }

        AdvanceLootInput(delta);
        var data = GetViewport().GuiGetDragData();
        _worldDropTarget.Size = _design.Size;
        _worldDropTarget.Visible = GetViewport().GuiIsDragging() && ItemCell.TryReadItem(data, out var dragged) && _items.CanDiscardItem(dragged);
        RefreshHud();
        _items.Refresh();
        if (_upgrades.Visible)
        {
            _details.Hide();
            _comparison.Hide();
            _itemTip.Hide();
        }
        LayoutItemCards();
        RefreshHover();
        RefreshHints();
        RefreshNavigationButtons();
    }

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        if (_settings?.IsCapturingBinding == true)
        {
            return;
        }

        if (_runtime is null || _arena.NeedsStarterWeapon)
        {
            return;
        }

        if (_loadWindow.Visible)
        {
            if (@event.IsActionPressed("rfh_menu"))
            {
                _loadWindow.Close();
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F5 } quickKey
            && !quickKey.CtrlPressed && !quickKey.AltPressed && !quickKey.MetaPressed && !quickKey.ShiftPressed
            && GetViewport().GuiGetFocusOwner() is not LineEdit && !GetViewport().GuiIsDragging())
        {
            _arena.SaveRun(Gameplay.Persistence.RunSaveSlot.Quick);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("rfh_sell", false, true) && _inventory.Visible
            && (!GetTree().Paused || AllowsPausedInventory) && !_settings.Visible && !_reference.Visible && !_admin.Visible
            && !_upgrades.Visible && !_skillsWindow.Visible && !GetViewport().GuiIsDragging())
        {
            var hovered = GetViewport().GuiGetHoveredControl();
            while (hovered is not null && hovered is not ItemCell)
            {
                hovered = hovered.GetParent() as Control;
            }

            if (hovered is ItemCell cell && _inventory.IsAncestorOf(cell))
            {
                _items.SellOwnedItem(cell.ItemId);
                _hoveredItem = null;
                _itemTip.Hide();
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (HandleLootKey(@event))
        {
            return;
        }

        if (_rounds.IsRouteOpen)
        {
            if (@event.IsActionPressed("rfh_menu"))
            {
                _rounds.CloseRoute();
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        if (@event.IsAction("rfh_details"))
        {
            RefreshHover();
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (GetViewport().GuiGetFocusOwner() is LineEdit && !key.IsActionPressed("rfh_menu") && key.PhysicalKeycode != Key.F3)
        {
            return;
        }

        if (key.IsActionPressed("rfh_auto_gold", false, true))
        {
            if (GetTree().Paused || GetViewport().GuiIsDragging())
            {
                return;
            }

            _arena.ToggleAutoGoldPickup();
        }
        else if (key.PhysicalKeycode == Key.F3 && AdminAccess.Allowed)
        {
            if (_admin.Visible)
            {
                _admin.Hide();
            }
            else
            {
                _admin.Position = new Vector2((_design.Size.X - AdminPanel.PanelWidth) / 2, 160);
                _admin.Open();
                _admin.MoveToFront();
            }
        }
        else if (key.IsActionPressed("rfh_reference") && !_settings.Visible)
        {
            ToggleReference();
        }
        else if (key.IsActionPressed("rfh_inventory") && !_pause.Visible && !_settings.Visible)
        {
            ToggleInventory();
        }
        else if (key.IsActionPressed("rfh_character") && !_pause.Visible && !_settings.Visible)
        {
            ToggleCharacter();
        }
        else if (key.IsActionPressed("rfh_upgrades") && !_pause.Visible && !_settings.Visible)
        {
            ToggleUpgrades();
        }
        else if (key.IsActionPressed("rfh_skills") && !_settings.Visible)
        {
            ToggleSkills();
        }
        else if (key.IsActionPressed("rfh_menu"))
        {
            Escape();
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (_runtime is null || GetTree().Paused || !@event.IsActionPressed("rfh_target"))
        {
            return;
        }

        _combat.SelectTarget(@event);
        GetViewport().SetInputAsHandled();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        PresentationState.Changed -= OnPresentationChanged;
        if (_rounds is not null)
        {
            _rounds.RouteVisibilityChanged -= RefreshAdminPause;
        }

        if (_admin is not null)
        {
            _admin.VisibilityChanged -= RefreshAdminPause;
        }

        if (_upgrades is not null)
        {
            _upgrades.VisibilityChanged -= RefreshAdminPause;
        }

        _combat?.Dispose();
        _navigation?.Dispose();
    }

    /// <summary>Connects presentation to the already configured scene-local combat and equipment runtime.</summary>
    /// <param name="runtime">The owning session bootstrap.</param>
    /// <param name="arena">The configured world and actors.</param>
    public void Configure(GameBootstrap runtime, GreyboxArena arena)
    {
        _runtime = runtime;
        _arena = arena;
        arena.CameraRig.IsZoomBlocked = IsPointerOverInterface;
        _rounds.Configure(runtime, arena);
        _items.Configure(runtime, arena);
        _admin.Configure(runtime, arena);
        _upgrades.Configure(runtime.CombatState, arena.Player.CombatantId);
        var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
        _skillsWindow.Configure(() => skills.Template, () => skills.CreateDefinition(false),
            () => runtime.CombatState.ReadSkillAdvancement(arena.Player.CombatantId),
            () => runtime.CombatState.GetStats(arena.Player.CombatantId).Get(new(RollForHonor.Domain.Stats.StatType.AttackSpeed)),
            () => runtime.CombatState.GetStats(arena.Player.CombatantId).Get(new(RollForHonor.Domain.Stats.StatType.ProjectileSpeed)),
            (version, branch) =>
            {
                var applied = runtime.CombatState.TryUpgradeSkill(arena.Player.CombatantId, version, branch);
                if (applied)
                {
                    var rank = runtime.CombatState.ReadSkillAdvancement(arena.Player.CombatantId).Budget.GetRank(branch);
                    RecordAction(L.Format($"Upgraded {WeaponSkillCatalog.Get(branch).SecondaryName} to rank {rank}."));
                }

                return applied;
            }, (version, branch) =>
            {
                var applied = runtime.CombatState.TryRefundSkill(arena.Player.CombatantId, version, branch);
                if (applied)
                {
                    RecordAction(L.Format($"Returned 1 rank of {WeaponSkillCatalog.Get(branch).SecondaryName}. Refunded 1 skill point."));
                }

                return applied;
            });
        _combat?.Dispose();
        _combat = new CombatHudPresenter(runtime, arena, _design, _character, _history);
        RefreshParticipants();
        ReloadPreferences();
        RefreshHud();
        RefreshHints();
    }

    /// <summary>Refreshes round actors in target selection, overhead bars and the minimap without recreating the HUD.</summary>
    public void RefreshParticipants() => _combat.RefreshParticipants();

    /// <summary>Opens or closes the inventory independently, respecting the auto-pause preference.</summary>
    public void ToggleInventory()
    {
        if (_pause.Visible || _settings.Visible || _reference.Visible || _skillsWindow.Visible)
        {
            return;
        }

        _items.ToggleInventory();
        if (!_inventory.Visible)
        {
            _upgrades.Hide();
        }
    }

    /// <summary>Opens the paid-upgrade window beside the inventory, respecting the auto-pause preference.</summary>
    public void ToggleUpgrades()
    {
        if (_runtime is null || _arena.NeedsStarterWeapon || _pause.Visible || _settings.Visible || _reference.Visible || _skillsWindow.Visible)
        {
            return;
        }

        if (_upgrades.Visible)
        {
            _upgrades.Hide();
            return;
        }

        if (!_inventory.Visible)
        {
            _items.ToggleInventory();
        }

        _character.Hide();
        _admin.Hide();
        _details.Hide();
        _comparison.Hide();
        _upgrades.Open();
        UpdateOverlay();
    }

    /// <summary>Toggles the live character panel independently of the equipment window.</summary>
    public void ToggleCharacter()
    {
        if (_pause.Visible || _settings.Visible || _reference.Visible || _skillsWindow.Visible)
        {
            return;
        }

        _character.Visible = !_character.Visible;
        UpdateOverlay();
        if (_character.Visible)
        {
            RefreshHud();
        }
    }

    /// <summary>Opens or closes the shared skill browser while preserving the world's previous pause state.</summary>
    public void ToggleSkills()
    {
        if (_runtime is null || _arena.NeedsStarterWeapon)
        {
            return;
        }

        _itemTip.Hide();
        _textTip.Hide();
        _navigation.ToggleSkills();
    }

    private void RefreshHud()
    {
        var alive = _combat.Refresh();
        _rounds.Refresh(alive);
        _defeat.Refresh(alive);
    }

    private void OnPresentationChanged()
    {
        _navigation.Refresh();
        if (!AdminAccess.Allowed)
        {
            _admin.Hide();
        }
    }

    private void RefreshAdminPause() => _navigation.Refresh();

    private bool IsPointerOverInterface(Vector2 point) => _design.GetChildren()
        .OfType<Control>()
        .Any(control => IsInteractiveAt(control, point));

    private static bool IsInteractiveAt(Control control, Vector2 point)
    {
        if (!control.IsVisibleInTree())
        {
            return false;
        }

        var local = control.GetGlobalTransformWithCanvas().AffineInverse() * point;

        return control.MouseFilter != Control.MouseFilterEnum.Ignore && new Rect2(Vector2.Zero, control.Size).HasPoint(local)
            || control.GetChildren()
                .OfType<Control>()
                .Any(child => IsInteractiveAt(child, point));
    }

    private void Escape()
    {
        if (_skillsWindow.Visible)
        {
            _skillsWindow.Close();
            return;
        }

        if (_upgrades.Visible)
        {
            _upgrades.Hide();
            return;
        }

        if (_admin.Visible)
        {
            _admin.Hide();
            return;
        }

        if (!_settings.Visible && !_pause.Visible && _inspector.CloseLast())
        {
            return;
        }

        if (_settings.Visible)
        {
            _settings.Close();
        }
        else if (_reference.Visible)
        {
            _reference.Close();
        }
        else if (_inventoryGroup.Visible)
        {
            _items.CloseWindows();
        }
        else
        {
            _navigation.TogglePause();
        }
    }

    private void UpdateOverlay()
    {
        _inventoryGroup.Visible = _inventory.Visible || _character.Visible;
        _items.Invalidate();
        UpdateDockLayout();
        _navigation.Refresh();
        _items.Refresh();
    }

    private void ClearItemInspection()
    {
        _inspector.Clear();
        _hoveredItem = null;
        _itemTip.Hide();
        _textTip.Hide();
    }
}
