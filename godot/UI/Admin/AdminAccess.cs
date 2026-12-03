using System.Collections.Generic;
using System.Linq;
using Godot;

namespace RollForHonor.Godot.UI.Admin;

internal static class AdminAccess
{
    internal static bool Allowed => IsAllowed(OS.IsDebugBuild(), OS.GetCmdlineUserArgs());

    internal static bool IsAllowed(bool debugBuild, IEnumerable<string> userArguments) =>
        debugBuild || userArguments.Contains("--admin", System.StringComparer.Ordinal);
}
