using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Application.Combat.Models;

/// <summary>Captures one accepted launch, including consumed contacts, without its service dependencies.</summary>
/// <param name="Id">The original accepted attack identity.</param>
/// <param name="SourceId">The original source identity.</param>
/// <param name="Attack">Captured immutable damage and effect rules.</param>
/// <param name="ExecutionRules">Captured lifetime and contact policies.</param>
/// <param name="StartedAt">Launch time on the saved game timeline.</param>
/// <param name="AttacksPerSecond">Accepted launch cadence, or null for cadence-free attacks.</param>
/// <param name="Contacted">Targets whose contact admission has already been consumed.</param>
/// <param name="EndReason">The observed ending condition, or null for an active attack.</param>
public sealed record AttackInstanceSnapshot(Guid Id, CombatantId SourceId, AttackPayload Attack,
    AttackExecutionRules ExecutionRules, TimeSpan StartedAt, decimal? AttacksPerSecond,
    CombatantId[] Contacted, AttackEndReason? EndReason);
