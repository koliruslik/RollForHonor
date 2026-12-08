using System.Linq;
using Godot;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Gameplay.Input;

/// <summary>Shares action-map defaults and readable current binding names between controls and hints.</summary>
public static class GameInputBindings
{
    /// <summary>Registers missing interface actions while preserving existing user bindings.</summary>
    public static void EnsureDefaults()
    {
        Add("rfh_inventory", Key.I);
        Add("rfh_character", Key.C);
        Add("rfh_skills", Key.K);
        Add("rfh_upgrades", Key.U);
        Add("rfh_reference", Key.H);
        Add("rfh_menu", Key.Escape);
        Add("rfh_details", Key.Alt);
        Add("rfh_pickup", Key.G);
        Add("rfh_auto_gold", Key.G, ctrl: true);
        AddMouse("rfh_skill2", MouseButton.Right);
        AddMouse("rfh_sell", MouseButton.Right, shift: true);
        Add("rfh_skill3", Key.E);
        Add("rfh_skill4", Key.F);
        AddMouse("rfh_primary", MouseButton.Left);
        AddMouse("rfh_target", MouseButton.Middle);
        AddMouse("rfh_zoom_in", MouseButton.WheelUp);
        AddMouse("rfh_zoom_out", MouseButton.WheelDown);
    }

    /// <summary>Reads the current key and modifiers for an action.</summary>
    /// <param name="action">A registered action identifier.</param>
    /// <returns>The key combination, or a dash if no key is bound.</returns>
    public static string Name(string action)
    {
        var events = InputMap.ActionGetEvents(action);
        var key = events
            .OfType<InputEventKey>()
            .FirstOrDefault();

        if (key is not null)
        {
            var code = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;

            var modifiers = (key.CtrlPressed ? "Ctrl+" : "") + (key.AltPressed ? "Alt+" : "")
                + (key.ShiftPressed ? "Shift+" : "") + (key.MetaPressed ? "Meta+" : "");
            return modifiers + (code == Key.Escape ? "Esc" : OS.GetKeycodeString(code));
        }

        var mouse = events
            .OfType<InputEventMouseButton>()
            .FirstOrDefault();
        var prefix = mouse is null ? "" : (mouse.CtrlPressed ? "Ctrl+" : "") + (mouse.AltPressed ? "Alt+" : "")
            + (mouse.ShiftPressed ? "Shift+" : "") + (mouse.MetaPressed ? "Meta+" : "");
        return prefix + (mouse?.ButtonIndex switch
        {
            MouseButton.Right => L.Text("RMB"),
            MouseButton.Left => L.Text("LMB"),
            MouseButton.Middle => L.Text("MMB"),
            MouseButton.WheelUp => L.Text("Wheel up"),
            MouseButton.WheelDown => L.Text("Wheel down"),
            _ => "—"
        });
    }

    private static void AddMouse(string action, MouseButton button, bool shift = false)
    {
        if (!InputMap.HasAction(action))
        {
            InputMap.AddAction(action);
            InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button, ShiftPressed = shift });
        }
    }

    private static void Add(string action, Key key, bool ctrl = false)
    {
        if (!InputMap.HasAction(action))
        {
            InputMap.AddAction(action);
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, CtrlPressed = ctrl });
        }
    }
}
