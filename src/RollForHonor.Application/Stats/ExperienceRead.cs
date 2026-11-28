namespace RollForHonor.Application.Stats;

/// <summary>Captures cumulative and within-level experience at one session version.</summary>
/// <param name="Version">The observed session version.</param>
/// <param name="Total">Cumulative earned experience.</param>
/// <param name="Level">Current character level, within one through ten.</param>
/// <param name="Current">Earned experience within the current level; zero at the cap.</param>
/// <param name="Required">Experience needed to advance from the current level; zero at the cap.</param>
public sealed record ExperienceRead(long Version, long Total, int Level, long Current, long Required);

/// <summary>Describes one newly credited defeat reward for journal presentation.</summary>
/// <param name="Amount">Experience credited after the captured reward coefficient and upward rounding.</param>
/// <param name="PreviousLevel">The level before this reward.</param>
/// <param name="Level">The resulting level after all crossed thresholds.</param>
public sealed record ExperienceAward(long Amount, int PreviousLevel, int Level);
