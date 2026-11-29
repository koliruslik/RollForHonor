using System.Linq;
using Godot;

namespace RollForHonor.Godot.UI.Hud;

public partial class ArenaHud
{
    private bool _lootHeld;
    private bool _lootSelling;
    private double _lootHoldSeconds;
    private string _lootTapId;

    private bool LootInputBlocked() => GetTree().Paused || _arena.NeedsStarterWeapon || _rounds.IsRouteOpen
        || _admin.Visible || GetViewport().GuiIsDragging() || GetViewport().GuiGetFocusOwner() is LineEdit;

    private bool HandleLootKey(InputEvent @event)
    {
        if (@event is not InputEventKey key)
        {
            return false;
        }

        if (key.CtrlPressed || key.ShiftPressed || key.AltPressed || key.MetaPressed)
        {
            ResetLootInput();
        }

        if (!key.IsAction("rfh_pickup", true))
        {
            return false;
        }

        if (LootInputBlocked())
        {
            ResetLootInput();
            return false;
        }

        if (key.Pressed && !key.Echo)
        {
            _lootHeld = true;
            _lootSelling = false;
            _lootHoldSeconds = 0;
            _lootTapId = _rounds.SelectedLootId ?? _arena.NearestDrop()?.Item.Id ?? _arena.NearbyGoldDrops().FirstOrDefault()?.LootId;
        }
        else if (!key.Pressed && _lootHeld)
        {
            if (!_lootSelling)
            {
                _arena.PickUpLoot(_lootTapId);
            }

            ResetLootInput();
        }

        GetViewport().SetInputAsHandled();
        return true;
    }

    private void AdvanceLootInput(double delta)
    {
        if (!_lootHeld)
        {
            return;
        }

        if (LootInputBlocked())
        {
            ResetLootInput();
            return;
        }

        _lootHoldSeconds += delta;
        if (_lootHoldSeconds >= (_lootSelling ? 0.2 : 0.65))
        {
            _lootSelling = true;
            _lootHoldSeconds = 0;
            _arena.SellNearbyItems();
        }
    }

    private void ResetLootInput()
    {
        _lootHeld = false;
        _lootSelling = false;
        _lootHoldSeconds = 0;
        _lootTapId = null;
    }
}
