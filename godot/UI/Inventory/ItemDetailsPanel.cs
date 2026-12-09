using System;
using System.Collections.Generic;
using Godot;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Inventory;

/// <summary>Fits intrinsic properties, affix contributions and optional range/quality details into a content-sized card.</summary>
public partial class ItemDetailsPanel : Control
{
    /// <summary>Shared card width used by pinned, comparison and hover layouts.</summary>
    public const float CardWidth = 400;

    /// <summary>Raised when this pinned card is dismissed.</summary>
    public event Action Closed;

    /// <summary>Raised when the selected owned item is discarded into the world.</summary>
    public event Action DropRequested;

    /// <summary>Raised when the owned-item sale action is selected.</summary>
    public event Action SellRequested;

    /// <summary>Raised when the pointer inspects affixes contributing to a highlighted property.</summary>
    public event Action<string> AffixHovered;

    /// <summary>Raised when underlined item text opens a stationary explanation.</summary>
    public event Action<InspectionTopic> InspectionRequested;

    /// <summary>Gets whether Alt is holding the cursor tooltip in place for interaction.</summary>
    public bool IsInspecting => _hover && _detailed;

    private Panel _panel;
    private Panel _header;
    private Label _caption;
    private Label _name;
    private Label _rarity;
    private Label _primaryCaption;
    private Label _primaryValue;
    private TextureRect _icon;
    private RichTextLabel _properties;
    private Button _action;
    private Button _close;
    private Button _discard;
    private Button _sell;
    private Label _status;
    private Label _price;
    private Action _activate;
    private ItemInstance _item;
    private decimal? _weaponAttacksPerSecond;
    private bool _detailed;
    private bool _hover;
    private Vector2? _pointer;
    private readonly Dictionary<string, string> _sources = new();
    private readonly Dictionary<string, InspectionTopic> _inspections = new();

    /// <inheritdoc />
    public override void _Ready()
    {
        L.OnChanged(this, () =>
        {
            if (_item is not null)
            {
                BuildProperties();
                RefreshLayout();
            }
        });

        MouseFilter = MouseFilterEnum.Stop;
        _panel = UiLayout.Panel(this, "Card", new Rect2(0, 0, 400, 680));
        Size = _panel.Size;
        _header = UiLayout.Panel(_panel, "Header", new Rect2(2, 2, 396, 216));
        _caption = UiLayout.Place(_header, UiLayout.Text(L.Text("SELECTED ITEM"), 12, HonorTheme.Muted), new Rect2(16, 8, 320, 28));
        _close = UiLayout.Place(_header, UiLayout.CloseButton(() => Closed?.Invoke()), new Rect2(342, 8, 40, 40));
        _icon = UiLayout.Place(_header, UiLayout.Icon("bag"), new Rect2(16, 106, 84, 88));
        _rarity = UiLayout.Place(_header, UiLayout.Text("", 14), new Rect2(116, 98, 264, 42));
        _rarity.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _name = UiLayout.Place(_header, UiLayout.Text("", 21, heading: true), new Rect2(16, 36, 364, 56));
        _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _primaryCaption = UiLayout.Place(_header, UiLayout.Text("", 12), new Rect2(116, 143, 264, 20));
        _primaryValue = UiLayout.Place(_header, UiLayout.Text("", 30), new Rect2(116, 165, 264, 44));
        _primaryValue.Name = "PrimaryValue";
        _properties = UiLayout.Place(_panel, new RichTextLabel { Name = "Properties", MouseFilter = MouseFilterEnum.Stop, BbcodeEnabled = true, MetaUnderlined = true }, new Rect2(20, 180, 360, 344));
        _properties.AddThemeFontSizeOverride("normal_font_size", 15);
        _properties.AddThemeConstantOverride("line_separation", 1);
        _properties.MetaHoverStarted += key => AffixHovered?.Invoke(_sources.GetValueOrDefault(key.AsString(), ""));
        _properties.MetaHoverEnded += _ => AffixHovered?.Invoke("");
        _properties.MetaClicked += key =>
        {
            if (_inspections.TryGetValue(key.AsString(), out var topic))
            {
                InspectionRequested?.Invoke(topic);
            }
        };
        _action = UiLayout.Place(_panel, UiLayout.Button(L.Text("Equip"), () => _activate?.Invoke(), true), new Rect2(20, 536, 360, 48));
        _action.Name = "Action";
        _discard = UiLayout.Place(_panel, UiLayout.Button(L.Text("Drop item"), () => DropRequested?.Invoke()), new Rect2(20, 590, 360, 44));
        _discard.Name = "Discard";
        _discard.Hide();
        _sell = UiLayout.Place(_panel, UiLayout.Button(L.Text("Sell"), () => SellRequested?.Invoke()), new Rect2(20, 642, 360, 44));
        _sell.Name = "Sell";
        _sell.AddThemeColorOverride("font_color", HonorTheme.Brass);
        _sell.Hide();
        _status = UiLayout.Place(_panel, UiLayout.Text(L.Text("Hold Alt for ranges and current tier"), 12, new Color(HonorTheme.Muted, 0.55f)), new Rect2(20, 604, 360, 52));
        _status.Name = "Status";
        _price = UiLayout.Place(_panel, UiLayout.Text("", 13, HonorTheme.Brass), new Rect2(260, 604, 120, 24));
        _price.Name = "Price";
        _price.HorizontalAlignment = HorizontalAlignment.Right;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.VerticalAlignment = VerticalAlignment.Top;
        ItemCardAppearance.Changed += RefreshAppearance;
        Hide();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        ItemCardAppearance.Changed -= RefreshAppearance;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        RefreshLayout();

        if (_hover)
        {
            var parent = GetParent<Control>();
            var cursor = CursorPosition(parent);
            Position = _detailed ? Position.Clamp(Vector2.Zero, (parent.Size - Size).Max(Vector2.Zero))
                : TooltipPlacement.Place(parent.Size, Size, cursor, TooltipPlacement.SourceBounds(parent, cursor));
        }
    }

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            _pointer = motion.Position;
        }
        else if (@event is InputEventMouseButton button)
        {
            _pointer = button.Position;
        }
    }

    private Vector2 CursorPosition(Control parent) => _pointer is { } position
        ? parent.GetGlobalTransformWithCanvas().AffineInverse() * position : parent.GetLocalMousePosition();

    /// <summary>Displays real properties of a captured owned item.</summary>
    /// <param name="item">The captured item.</param>
    /// <param name="slot">Its compatible or occupied slot, or null for non-equipment.</param>
    /// <param name="equipped">Whether the item is equipped.</param>
    /// <param name="activate">The operation invoked by the action button.</param>
    /// <param name="weaponAttacksPerSecond">The equipped weapon's base speed for nonweapon items.</param>
    public void ShowItem(ItemInstance item, EquipmentSlot? slot, bool equipped, Action activate, decimal? weaponAttacksPerSecond = null)
    {
        if (!ReferenceEquals(_item, item))
        {
            ResetStatus();
        }

        _item = item;
        _weaponAttacksPerSecond = item.Base.Weapon?.AttacksPerSecond ?? weaponAttacksPerSecond;
        L.SetText(_caption, _hover ? L.Text("ITEM") : L.Text("SELECTED ITEM"));
        L.SetText(_name, ItemPresentation.Name(item));
        var slotName = slot is { } target ? ItemPresentation.SlotName(target) : L.Text("Item");
        L.SetText(_rarity, L.Format($"{item.Rarity}\n{slotName}"));
        _icon.Texture = ItemPresentation.LoadIcon(ItemPresentation.Icon(item, slot));
        _action.Hide();
        _discard.Hide();
        _sell.Hide();
        L.SetText(_price, L.Format($"{ItemSalePrice.Calculate(item)} gold"));
        L.SetText(_sell, L.Format($"Sell · {ItemSalePrice.Calculate(item)} gold"));
        _action.Disabled = slot is null;
        L.SetText(_action, slot is null ? L.Text("Cannot equip") : equipped ? L.Format($"Unequip · {slotName}") : L.Format($"Equip · {slotName}"));
        _activate = activate;
        RefreshAppearance();
        Show();
        RefreshLayout();
        if (_hover)
        {
            var parent = GetParent<Control>();
            var cursor = CursorPosition(parent);
            Position = TooltipPlacement.Place(parent.Size, Size, cursor, TooltipPlacement.SourceBounds(parent, cursor));
        }
    }

    /// <summary>Shows the actual item being replaced without offering an action on the comparison card.</summary>
    /// <param name="item">The currently equipped item.</param>
    /// <param name="slot">Its occupied slot.</param>
    /// <param name="weaponAttacksPerSecond">The equipped weapon's base speed for nonweapon items.</param>
    public void ShowComparison(ItemInstance item, EquipmentSlot slot, decimal? weaponAttacksPerSecond = null)
    {
        ShowItem(item, slot, true, null, weaponAttacksPerSecond);
        L.SetText(_caption, L.Text("CURRENTLY EQUIPPED"));
        _action.Hide();
        _discard.Hide();
        _sell.Hide();
        RefreshLayout();
    }

    /// <summary>Shows a crafting item without equipment actions or a redundant close control.</summary>
    /// <param name="item">The exact owned snapshot.</param>
    /// <param name="slot">Its compatible equipment category.</param>
    /// <param name="equipped">Whether canonical equipment currently contains the item.</param>
    /// <param name="weaponAttacksPerSecond">The equipped weapon's base speed for nonweapon items.</param>
    public void ShowUpgradeItem(ItemInstance item, EquipmentSlot? slot, bool equipped, decimal? weaponAttacksPerSecond = null)
    {
        ShowItem(item, slot, equipped, null, weaponAttacksPerSecond);
        L.SetText(_caption, equipped ? L.Text("CURRENTLY EQUIPPED") : L.Text("SELECTED ITEM"));
        _action.Hide();
        _discard.Hide();
        _sell.Hide();
        _close.Hide();
        RefreshLayout();
    }

    /// <summary>Controls whether affixes show captured quality, ranges and their current tier.</summary>
    /// <param name="detailed">True while the details modifier is held.</param>
    public void SetDetailed(bool detailed)
    {
        if (_detailed != detailed)
        {
            _detailed = detailed;

            if (_hover)
            {
                SetHoverInteractivity();
            }

            if (_item is not null)
            {
                BuildProperties();
                RefreshLayout();
            }
        }
    }

    /// <summary>Configures this instance as a noninteractive cursor-following tooltip.</summary>
    public void UseAsHover()
    {
        _hover = true;
        SetHoverInteractivity();
        _close.Hide();
        _action.Hide();
    }

    /// <summary>Shows an equipment-operation result.</summary>
    /// <param name="message">The short result text.</param>
    public void SetStatus(string message)
    {
        L.SetText(_status, message);
        _status.AddThemeFontSizeOverride("font_size", 14);
        _status.AddThemeColorOverride("font_color", CardMuted());
        RefreshLayout();
    }

    private void RefreshLayout()
    {
        _name.Size = new Vector2(364, Mathf.Max(56, _name.GetCombinedMinimumSize().Y));
        var statsTop = Mathf.Max(98, _name.GetRect().End.Y + 6);
        _icon.Position = new Vector2(16, statsTop + 8);
        _rarity.Position = new Vector2(116, statsTop);
        _rarity.Size = new Vector2(264, Mathf.Max(42, _rarity.GetCombinedMinimumSize().Y));
        _primaryCaption.Position = new Vector2(116, _rarity.GetRect().End.Y + 3);
        _primaryValue.Position = _primaryCaption.Position + new Vector2(0, 22);
        _header.Size = new Vector2(396, Mathf.Max(216, _primaryValue.GetRect().End.Y + 8));
        var actionHeight = _action.Visible ? Mathf.Max(48, _action.GetCombinedMinimumSize().Y) : 0;
        var priceWidth = Mathf.Clamp(_price.GetCombinedMinimumSize().X, 64, 180);
        _status.Size = new Vector2(348 - priceWidth, _status.Size.Y);
        var statusHeight = Mathf.Max(24, _status.GetCombinedMinimumSize().Y);
        var footerHeight = 16 + actionHeight + (_action.Visible ? 20 : 0) + (_discard.Visible ? 52 : 0) + (_sell.Visible ? 52 : 0) + statusHeight + 24;
        var contentTop = _header.GetRect().End.Y + 20;
        var contentLimit = Mathf.Max(24, AvailableHeight() - contentTop - footerHeight);
        var contentHeight = Mathf.Clamp(_properties.GetContentHeight() + 4, 24, contentLimit);
        _properties.Position = new Vector2(20, contentTop);
        _properties.Size = new Vector2(360, contentHeight);
        LayoutFooter(contentTop + contentHeight + 16, actionHeight, statusHeight);
    }

    private void RefreshAppearance()
    {
        if (_item is null)
        {
            return;
        }

        var style = ItemCardAppearance.Current;
        var paper = style == ItemCardStyle.FieldNotes;
        var color = ItemPresentation.RarityColor(_item.Rarity);
        var background = style switch
        {
            ItemCardStyle.FieldNotes => new Color("d7ccac"),
            ItemCardStyle.Reliquary => new Color("211d2a"),
            _ => new Color("18232c")
        };
        var headerColor = style switch
        {
            ItemCardStyle.FieldNotes => new Color("c8b78e"),
            ItemCardStyle.Reliquary => new Color("30263c"),
            _ => new Color("20313d")
        };
        var foreground = paper ? new Color("273136") : HonorTheme.Parchment;
        var frame = HonorTheme.Panel(new Color(background, _hover ? 0.95f : 1), color, 0);
        frame.SetBorderWidthAll(style == ItemCardStyle.Reliquary ? 3 : 1);
        frame.BorderWidthTop = style == ItemCardStyle.Reliquary ? 6 : 2;
        frame.ShadowColor = ItemPresentation.EnhancementGlow(_item.Progression.Enhancement);
        frame.ShadowSize = _item.Progression.Enhancement >= 3 ? 8 : 0;
        _panel.AddThemeStyleboxOverride("panel", frame);
        _header.AddThemeStyleboxOverride("panel", HonorTheme.Panel(new Color(headerColor, _hover ? 0.95f : 1), color, 0));
        _caption.AddThemeColorOverride("font_color", CardMuted());
        _name.AddThemeColorOverride("font_color", paper ? color.Darkened(0.55f) : color.Lightened(0.15f));
        _rarity.AddThemeColorOverride("font_color", paper ? color.Darkened(0.55f) : color);
        _icon.Modulate = Colors.White;
        _price.AddThemeColorOverride("font_color", paper ? new Color("805615") : new Color("dfb76b"));
        _properties.AddThemeColorOverride("default_color", foreground);
        _primaryCaption.AddThemeColorOverride("font_color", CardMuted());
        _primaryValue.AddThemeColorOverride("font_color", foreground);
        _status.AddThemeColorOverride("font_color", CardMuted());
        BuildProperties();
        RefreshLayout();
    }

    private static Color CardMuted() => ItemCardAppearance.Current == ItemCardStyle.FieldNotes
        ? new Color("55594d") : HonorTheme.Muted;

    private static Color CardStatColor(Color color) => ItemCardAppearance.Current == ItemCardStyle.FieldNotes
        ? color.Darkened(0.5f) : color;

    private float AvailableHeight()
    {
        var parent = GetParent() as Control;
        var height = parent?.Size.Y ?? GetViewportRect().Size.Y / GetGlobalTransformWithCanvas().Scale.Y;

        return height - (_hover ? 0 : Position.Y) - 16;
    }

    private void LayoutFooter(float top, float actionHeight, float statusHeight)
    {
        if (_action.Visible)
        {
            _action.Position = new Vector2(20, top);
            _action.Size = new Vector2(360, actionHeight);
            top += actionHeight + 20;
        }

        if (_discard.Visible)
        {
            _discard.Position = new Vector2(20, top);
            _discard.Size = new Vector2(360, 44);
            top += 52;
        }

        if (_sell.Visible)
        {
            _sell.Position = new Vector2(20, top);
            _sell.Size = new Vector2(360, 44);
            top += 52;
        }

        _status.Position = new Vector2(20, top);
        _status.Size = new Vector2(_status.Size.X, statusHeight);
        _price.Position = new Vector2(32 + _status.Size.X, top);
        _price.Size = new Vector2(348 - _status.Size.X, statusHeight);
        Size = _panel.Size = new Vector2(400, top + statusHeight + 24);
    }

    private void ResetStatus()
    {
        L.SetText(_status, L.Format($"{GameInputBindings.Name("rfh_details")}  Ranges / current tier"));
        _status.AddThemeFontSizeOverride("font_size", 12);
        _status.AddThemeColorOverride("font_color", CardMuted());
    }

    private void SetHoverInteractivity()
    {
        MouseFilter = _panel.MouseFilter = _header.MouseFilter = _properties.MouseFilter =
            _detailed ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
    }

}
