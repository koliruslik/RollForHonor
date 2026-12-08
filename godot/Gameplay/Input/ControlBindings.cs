using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace RollForHonor.Godot.Gameplay.Input;

internal static class ControlBindings
{
    internal static readonly (string Action, string Label)[] Actions =
    [
        ("arena_forward", "Move forward"), ("arena_back", "Move backward"),
        ("arena_left", "Move left"), ("arena_right", "Move right"),
        ("rfh_primary", "Primary attack"), ("rfh_skill2", "Secondary attack"),
        ("rfh_skill3", "Skill 3"), ("rfh_skill4", "Skill 4"),
        ("rfh_inventory", "Inventory"), ("rfh_character", "Character"),
        ("rfh_skills", "Skills"), ("rfh_upgrades", "Upgrades"), ("rfh_reference", "Reference"),
        ("rfh_pickup", "Pick up items"), ("rfh_auto_gold", "Automatic gold pickup"),
        ("rfh_target", "Select target"), ("rfh_sell", "Sell item"), ("rfh_details", "Item details"),
        ("rfh_zoom_in", "Zoom in"), ("rfh_zoom_out", "Zoom out")
    ];
    private static readonly Dictionary<string, InputEvent[]> Defaults = new();

    internal static void CaptureDefaults()
    {
        GameInputBindings.EnsureDefaults();
        foreach (var entry in Actions)
        {
            if (!Defaults.ContainsKey(entry.Action))
            {
                Defaults[entry.Action] = InputMap.ActionGetEvents(entry.Action).ToArray();
            }
        }
    }

    internal static Dictionary<string, string> Decode(string json)
    {
        try
        {
            return string.IsNullOrEmpty(json) ? new() : (JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new())
                .Where(pair => Actions.Any(entry => entry.Action == pair.Key) && Event(pair.Value) is not null)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        }
        catch (JsonException)
        {
            return new();
        }
    }

    internal static string Encode(InputEvent input)
    {
        if (input is InputEventKey key)
        {
            return $"K:{(long)(key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode)}:{(key.CtrlPressed ? 1 : 0)}:{(key.AltPressed ? 1 : 0)}:{(key.ShiftPressed ? 1 : 0)}:{(key.MetaPressed ? 1 : 0)}";
        }

        return input is InputEventMouseButton mouse
            ? $"M:{(long)mouse.ButtonIndex}:{(mouse.CtrlPressed ? 1 : 0)}:{(mouse.AltPressed ? 1 : 0)}:{(mouse.ShiftPressed ? 1 : 0)}:{(mouse.MetaPressed ? 1 : 0)}" : "";
    }

    internal static InputEvent Event(string text)
    {
        if (text is null)
        {
            return null;
        }

        var parts = text.Split(':');
        if (parts.Length != 6 || !long.TryParse(parts[1], out var code) || code <= 0
            || parts.Skip(2).Any(value => value is not ("0" or "1")))
        {
            return null;
        }

        InputEventWithModifiers input = parts[0] switch
        {
            "K" when code <= (long)Key.Special + 0xFFFFFF => new InputEventKey { PhysicalKeycode = (Key)code },
            "M" when code <= 9 => new InputEventMouseButton { ButtonIndex = (MouseButton)code },
            _ => null
        };
        if (input is not null)
        {
            input.CtrlPressed = parts[2] == "1";
            input.AltPressed = parts[3] == "1";
            input.ShiftPressed = parts[4] == "1";
            input.MetaPressed = parts[5] == "1";
        }

        return input;
    }

    internal static void Apply(string json)
    {
        CaptureDefaults();
        var overrides = Decode(json);
        foreach (var entry in Actions)
        {
            InputMap.ActionEraseEvents(entry.Action);
            var events = overrides.TryGetValue(entry.Action, out var value) ? new[] { Event(value) } : Defaults[entry.Action];
            foreach (var input in events)
            {
                InputMap.ActionAddEvent(entry.Action, input);
            }
        }
    }

    internal static string DefaultBinding(string action)
    {
        CaptureDefaults();
        return Defaults[action].Length > 0 ? Encode(Defaults[action][0]) : "";
    }
}
