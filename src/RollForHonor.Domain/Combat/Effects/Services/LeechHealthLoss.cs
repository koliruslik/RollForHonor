using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.State.Services;

namespace RollForHonor.Domain.Combat.Effects.Services;

internal static class LeechHealthLoss
{
    internal static int Calculate(CombatContext context, IHealthStateProjector projector)
    {
        var damage = context.AfterDefenses ?? throw new InvalidOperationException("Leech requires completed defenses.");
        var target = context.Request.StateSnapshot.Target;
        var adjustments = context.HealthAdjustments.Where(value => value.CombatantId == target.Id);
        var amount = damage.Sum();
        if (amount > 0)
        {
            adjustments = adjustments.Append(new HealthAdjustment(target.Id, -amount));
        }

        var projected = projector.Project(target, adjustments.ToArray());
        return Math.Max(0, target.Health - projected.CurrentHealth);
    }
}
