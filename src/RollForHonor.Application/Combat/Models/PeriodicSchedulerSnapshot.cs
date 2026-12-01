using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Application.Combat.Models;

/// <summary>Captures the periodic clock, once-only observations and independent status deadlines.</summary>
/// <param name="Time">The last advanced game time.</param>
/// <param name="Observed">Already observed resolution identities.</param>
/// <param name="Effects">Each independently scheduled instance.</param>
public sealed record PeriodicSchedulerSnapshot(TimeSpan Time, Guid[] Observed, ScheduledEffectSnapshot[] Effects);

/// <summary>Retains one effect's next tick and expiry without restarting its duration.</summary>
/// <param name="Id">The applied effect identity.</param>
/// <param name="Target">The affected actor.</param>
/// <param name="Next">The next unconsumed tick time.</param>
/// <param name="Interval">Tick spacing; zero denotes an expiry-only debuff.</param>
/// <param name="Duration">Captured refresh duration.</param>
/// <param name="ExpiresAt">Current expiry deadline.</param>
/// <param name="Stopped">Whether defeat already stopped future ticks.</param>
public sealed record ScheduledEffectSnapshot(EffectInstanceId Id, CombatantId Target, TimeSpan Next,
    TimeSpan Interval, TimeSpan Duration, TimeSpan ExpiresAt, bool Stopped);
