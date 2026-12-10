using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Combat;

namespace RollForHonor.Godot.Arena;

public partial class GreyboxArena
{
    private void CompactRetiredCombatants()
    {
        var retained = _runtime.FindChildren("*", "", true, false)
            .Where(node => node is ICombatBody && RemainsInSession(node))
            .Cast<ICombatBody>()
            .Select(body => body.CombatantId)
            .ToHashSet();
        _runtime.PeriodicEffects.RetainTargets(retained);
        _runtime.CombatState.RetainCombatants(retained);
    }

    private static bool RemainsInSession(Node node)
    {
        for (var current = node; current is not null; current = current.GetParent())
        {
            if (current.IsQueuedForDeletion())
            {
                return false;
            }
        }

        return true;
    }
}
