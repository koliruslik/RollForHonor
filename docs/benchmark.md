# In-game combat benchmark

[Back to technical documentation](README.md)

Open **Settings > Graphics > Display > Benchmark** from the title screen,
choose a profile and select **Run benchmark**. Standard uses 6, 18 and 36 combatants; Stress uses 36, 72 and 108.
Each stage has five seconds of warm-up followed by approximately ten seconds
of measured wall-clock frame intervals, for about 45 seconds per complete run.

## Workload

The scene uses the actual `Enemy` actor, movement and AI components, weapon
visuals, charge handling, projectiles, melee/chain-lightning delivery and
Application/Domain combat services. Actors fight in pairs with swords, bows and
wands. The scenario schedules secondary commands through the normal command
processor to exercise lunging strikes, retreating shots and chain lightning;
AI chooses movement and primary attacks. Cooldowns, mana and hit admission remain
authoritative. Layout and secondary timing are repeatable; combat dice retain
the game's runtime randomness.

Three shadow-casting lights illuminate the floor, actors and six tall pillars.
Solid perimeter walls contain movement and retreating shots on the platform.
Lower ambient lighting makes the cast shadows visible. Actor health and mana
are deliberately large so the workload does not end with defeated participants.
Each stage creates a new, isolated combat session. No run journey, loot,
progression, game HUD or save-file writes are created. This is closer to combat
than version 1's synthetic colliding capsules, but it is not a full gameplay FPS
forecast or a stress test of every map, effect and interface window.

Temporary trails, impacts, projectile parts and charge orbs release their owned
mesh/material resources when removed, without waiting for managed garbage
collection. This avoids accumulating native graphics descriptors during dense
attack sequences. Paired lanes leave clear initial lines of fire even in the
108-actor profile, so crowding does not suppress entire weapon branches.

Reports retain accepted primary/secondary launch counts for all three weapon
branches, observed attack contacts and the configured shadowed-light count.
These counts cover warm-up and measurement; frame summaries exclude warm-up.

## Performance guard

The run requests disabled VSync and a 240 FPS engine limit to avoid rendering
hundreds of unnecessary extra frames. Physics catch-up is limited to at most
two steps per rendered frame during the test. Original VSync, FPS limit and
physics-step limit restore on completion, stop, return and scene disposal.

The test stops incomplete after three consecutive one-second measurement
windows below 10 FPS, or one frame interval of at least one second. This guard
also runs during warm-up and resets at every stage. It acts when the main thread
resumes; it is not an external watchdog and cannot prevent a driver hang or
interrupt a physics step already in progress. It does not monitor temperature.

Loss of application focus also stops the test incomplete. **Escape** stops a
running test; press again to return to the menu. The back button stops before
leaving. The profile cannot change while a run is active. Headless mode disables
the run button. Driver-level frame caps can still apply.

## Measurements

- **FPS / frame time:** live engine FPS and monotonic wall-clock interval between
  process callbacks. The graph retains 240 intervals, visually clips at 100 ms
  and marks 16.67 and 33.33 ms. Unclipped intervals feed statistics.
- **Average FPS:** measured frame count divided by summed frame intervals.
- **P95 / P99:** nearest-rank frame-time percentiles; lower is better.
- **CPU (game):** process CPU time divided by elapsed wall time and logical
  processor count. This measures the game's share of total CPU capacity.
  Peak process CPU is the largest observed quarter-second sample.
- **RAM:** resident process working set sampled about four times per second.
  Peak RAM is the largest observed sample, not all allocated or system RAM.
- **GPU render:** Godot's viewport GPU render time in milliseconds, not a GPU
  utilization percentage. Unsupported/zero readings appear unavailable.
- **Draw calls:** Godot's last-frame rendering monitor, including the interface.

## Logical processor telemetry

On Windows, native PDH `Processor Information` counters sample each logical
processor about once per second, without WMI queries, PowerShell subprocesses
or a new package. IDs use `processor-group,logical-processor`, such as `0,7`.
`PdhAddEnglishCounterW` keeps counter names independent of the Windows language.

These are **system-wide busy-time percentages**, including other programs,
interrupts and system work. They are not the game's CPU usage on each core and
need not match Task Manager's processor-utility metric. Reports contain:

- Timestamped per-processor samples, stage number and warm-up flag.
- Global peak per processor across the run, including warm-up.
- Per-stage peaks for samples observed during measurement.
- An explicit availability/partial-data status when counters cannot be read.

Unavailable readings are absent rather than reported as zero. One-second
samples cannot capture every short spike; cross-stage intervals can include
part of the previous stage. Other operating systems retain process telemetry
and report these Windows-specific counters unavailable.

## Reports and comparison

Each completed or explicitly interrupted run writes a unique JSON report to
`user://benchmarks`. **Open report folder** opens the directory for manual
sharing. Nothing is uploaded automatically. Reports include application/engine
versions, build type, profile, OS, CPU model/logical processors, physical RAM,
GPU model/API, renderer/driver, window/viewport dimensions, actual VSync/FPS and
physics settings during the test, completion reason, workload counters and
performance summaries. User names, machine names and serial numbers are not
requested.

The report schema remains **2**; the workload version is **3**. Versions 1 and 2
are not directly comparable: version 3 adds perimeter collision and uses shorter
measurement windows. Compare the same profile, build type, renderer, resolution and
settings; a reported 240 FPS can simply mean the safety cap was reached. A
physics catch-up limit can slow simulation below 30 FPS, so this regime should
be interpreted as a performance limit rather than equivalent real-time combat.

Set **Project Settings → Application → Config → Version** before distributing
an export. Reports use this value, or `unversioned` when it is empty. Windows
file/product version fields do not set the project version. Use a Release
export for comparing PCs; `DebugBuild` in the report identifies debug runs.

Report writes are separate from game saves and presentation preferences. A write
failure leaves results visible and displays an error.

API references: [Godot Performance](https://docs.godotengine.org/en/stable/classes/class_performance.html),
[Godot RenderingServer](https://docs.godotengine.org/en/stable/classes/class_renderingserver.html),
[Windows language-neutral counters](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw).
