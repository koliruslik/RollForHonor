using System.Collections.Generic;
using System.Linq;
using Godot;

namespace RollForHonor.Godot.UI.Admin;

internal static class AdminAccess
{
    internal static bool Allowed => IsAllowed(UI.Settings.PresentationState.Current.CheatMode, OS.GetCmdlineUserArgs());

    internal static bool IsAllowed(bool cheatMode, IEnumerable<string> userArguments) =>
        cheatMode || userArguments.Contains("--admin", System.StringComparer.Ordinal);
}
