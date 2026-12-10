# Map runs and enemy decisions

[Back to technical documentation](README.md)

Normal play enters `Arena/RunArena.tscn` under one `GameBootstrap`. Five wave
maps each contain ten waves, with all enemies of a wave admitted
together. Each map, including the boss location, starts with five game seconds
of preparation and a visible first-wave countdown. Eight game seconds separate waves; a large top-center countdown
shows the next wave number and remaining seconds, using the paused game clock.
Map completion leaves unlimited time for collection and crafting. **Finish map**
opens the full-screen route graph; nothing opens or travels automatically. After
every fifth ordinary map the next destination is a boss arena. Boss maps occur
at depths 6, 12, 18 and so on. Defeating one offers two destinations for the next
cycle without resetting the character, items, currency or progression. There are
no ordinary wave enemies on boss maps. Continue journey opens the route after
a boss; travel remains an explicit choice.

Death opens a centered defeat screen with a keyboard-focused **Restart run**
button. Restart uses the fresh `ArenaBootstrap.tscn` session, resetting the run
and returning to the starting-weapon choice. Defeat hides the wave countdown
and map choices. Existing menu navigation remains available.

Map transitions replace geometry under the same `Map` container and keep the
player, combat adapter, UI, inventory, equipment, XP, skill ranks, gold,
resource capacities, cooldowns and effects. Entering a new map restores current
HP and mana to their equipment-adjusted maxima before the entrance autosave.
Previewing choices and wave changes do not refill resources; loading a saved
battle retains its captured values. Uncollected ground items and gold move to a single entrance cache
on the next map, retaining exact instances and amounts. Approach the chest to
use the existing nearby-loot menu and gold collection. Captured placement
retries also remain in the session. Each map entrance writes an independent
autosave. The pause menu can also save the current battle; loading restores its
captured state. Starting or restarting a run creates a fresh session. See
[saving and loading](saving.md). Legacy paired rounds remain available in
`Arena/RoundArena.tscn` for existing sandbox tests.

`RunWaveDirector` owns wave counters, spawn deadlines, completion and the queued
map choice. `GreyboxArena` composes physical actors and maps, then applies travel
effects such as resource refill and autosave. Save/load reconstructs the director
from the existing version-one progress fields. Legacy paired-round progress is
kept separately from the playable run.

`MonsterRewardService` receives explicit session, dice and rule dependencies. It
awards experience and returns captured gold and equipment without accessing
scene nodes. The arena admits each defeat once, presents experience gains and
places or queues those exact rewards; gold still requires world pickup.

At spawn, travel and restoration boundaries the host retires combatants no
longer represented by session actors. Collected and uncollected reward receipts
survive this cleanup, without retaining each defeated monster's full equipment
and resource state. Mandatory effect scheduling and engagement updates finish
before combat presentation callbacks; callback failures are reported as warnings.

## Content and route

`Content/Runs/run-rules.json` contains **initial tuning**, not finalized balance:
wave sizes, delays, maps, level offsets, level scaling, map effects, enemy gear
rarity, reward factors and boss parameters. Layouts are compact authored
courtyard, barricade and crossing variants with a separate open boss layout.
The enclosed run area is 64×60 m, expanded from 44×40 m. Spawn candidates stay
20–40 m from the player’s current position, preserving clearance, spacing and
floor checks. The navigation grid and minimap cover the expanded area.
The seeded route is captured when the run starts: one starting node on the
left, two distinct destinations in each of stages two through five, and one
boss node on the right. Adjacent columns connect, allowing either destination
in the next column; profiles can recur on later stages. This is a compact
ten-node opening route, with authored terrain layouts. Each later cycle appends
eleven seeded nodes: five ordinary pairs and a boss. The canvas shows only six
columns around the current cycle; after a boss it shows that boss and the next
five ordinary pairs. Historical route nodes and choices remain in the save.

The graph pauses the world and highlights the current map, visited path,
available destinations and locked nodes. Only visited maps and the available
next pair can be inspected. Other nodes show no name, level or encounter data.
**Enter selected map** admits an available next destination; Escape or
**Return to battlefield** closes the graph without travel. After boss victory,
**Finish run** opens the same overview with a **New run** action.

The details panel shows enemy counts, primary and secondary attacks, equipment
rarity, health, outgoing damage, enemy levels and map effects. Enemy roster
details follow the reward preview. Gold, XP and
absolute equipment-rarity probabilities use the same encounter values and
modified loot table as live rewards, including current Luck and XP bonuses.
The preview shows the minimum dropped item ilvl from eligible bases and possible
rarities, without item-type percentages or adaptive performance statistics. Future maps remain
locked until the preceding map is completed; visited
nodes retain their actual enemy level. Previewing does not roll loot or change
combat state. The base pool includes every generation admitted by the defeated
enemy level.

Enemy count is a map parameter. Enemy level is another parameter, independent
of player level: **new enemy level = current enemy level + selected offset**,
with a minimum of one. New adaptive routes use a +1 offset; older saved routes
retain their captured offsets, including negative values. The initial
enemy level is one. Ordinary health and outgoing damage scale by configured
level factors; map-specific combat effects compose with that scaling. Player
character-level restrictions remain one through ten; displayed enemy level
does not silently release higher item generations.

## Adaptive map choices

New runs collect local per-map performance in the run save: time-weighted average
HP fraction during active waves, average wave duration and average time from an
enemy's first damaging player hit to its defeat. Misses do not start the kill
timer. Waiting between waves, map preparation, completed-map downtime and paused
game time are excluded. Mid-wave saves retain active timers and hit identities.
These values are not sent to an external service.

At map completion, the first next-map option receives a target budget increase
between 6% and 20%, based on health (50%), kill speed (25%) and wave speed (25%).
The second receives 1.5 times that increase: for example, +10% and +15%.
Lower health and slower clears produce a smaller increase. Healthier fast clears
raise it. The health/damage split also adapts: struggling health shifts more
pressure into enemy HP instead of incoming damage. The `adaptive` section in
`run-rules.json` owns these bounds and time targets. Missing usable combat data,
admin tools or an administrative skip use a default +10%/+15% step.

Both options preserve the current wave size and equipment rarity to avoid sudden
authored jumps in enemy counts or rarity. Enemy level advances by one, with base
HP/damage level growth compensated before applying the adaptive factors. Gold,
XP and loot grow with the square root of the target budget multiplier. Enemy
equipment generations still follow their level gates; their actual defence and
weapon changes, terrain and darkness affect practical difficulty beyond this
HP/damage budget. The calculated increase is a tuning target, not a measured
percentage of player deaths or clear time.

Route names and layouts remain seeded. Only the next pair is tuned, once; closing
the route screen, saving and loading do not reroll or compound its values.
Older saves retain their captured first-cycle rules and gain continuation after
a completed boss. Recurring bosses use the cumulative difficulty increase since
the previous boss: 60% of its logarithmic budget goes into HP, 40% into damage.
The first boss uses the authored profile. Ordinary progression after a boss
continues from the last ordinary map, rather than inheriting boss HP or its
one-enemy wave size. Reopening and loading do not create duplicate cycles.

Displayed enemy level continues increasing. The base exponential level curve
and linear reward baseline use an effective level capped at 50; adaptive factors
continue beyond it. Numeric safety bounds cap encounter HP at one billion and
source damage multiplier at one million, with bounded map/reward coefficients.
There is no configured final stage. Character level retains its existing cap.
The current new-run boss profile has 3000 HP, a 3.25 damage factor, +8 attack
modifier, 3d10+6 base bludgeoning damage, 0.95-second windup and 0.4-second recovery.
Previously captured save rules and already flying attacks retain their data.
The boss pursues the player through arena waypoints between attacks, stopping
within 3.5 units and during windup/recovery. Its controller owns locomotion;
the ordinary enemy controller does not cancel boss walking or charge bursts.

All run enemies, including the boss and F3-spawned sandbox enemies inside a run, have a shared outgoing damage multiplier
of **0.5**, configured as `enemyDamageMultiplier`. It composes with level and
map scaling through the existing source-damage stat and applies to both weapon
attacks and boss areas. It does not change the player's damage or d20 accuracy.

F3 admin tools pause game time, movement, cooldowns and wave waits while open;
closing restores the previous pause state shared with the other HUD overlays.
**World → Skip current map** queues a physics-safe administrative completion
and closes the tools. Remaining enemies are removed without their XP, gold or
equipment rewards; sandbox enemies and queued admin spawns are cleared too.
**Finish map** then becomes available. Skipping a boss map opens the next
cycle without boss rewards. Existing captured loot and player state
are retained.

## Equipment and rewards

Each ordinary enemy receives eight independently generated items at the map's
rarity: weapon, body armor, helmet, boots, amulet, two rings and a compatible
quiver/shield/focus. Every slot uses the highest released generation admitted by
its encounter level: generation 1 at levels 1–2, 2 at 3–4, 3 at 5–6, 4 at 7–8
and 5 from level 9. Branch attributes meet those requirements independently of
equipment bonuses; Domain character level remains capped at 10 while encounter
scaling can continue beyond it. Admin overrides preserve explicit compatible
weapon/helmet choices and reject unmet level/attribute requirements.

Items use the shared 55% affix occupancy rolls and current ilvl rank gates.
Common gear has no affixes; higher rarities can grant status chances and other
live bonuses. Shared ownership, equipment services and stat composition apply
all contributions. Enemies retain the 20% attack-speed baseline, which equipment
can modify. Enemy equipment consumes the same encounter random stream; exact
later wave/reward rolls for a seed change with these additional rolls. Melee, bow and wand actors have distinct colors and weapon
visuals. Each wave starts new enemies with full resources; base initial mana is 500. Initial HP and mana are filled after the complete
loadout is applied.

Defeat loot is generated independently from worn equipment. Existing Sentinel
reward content remains the baseline profile for these three roles. The defeated
enemy's level admits base generations at the same 1/3/5/7/9 gates; drops can
select any admitted base, while worn gear always chooses the highest generation. Map and
enemy-level factors multiply XP and gold; player Experience Gain and Luck keep
their existing roles. Luck adjusts the base equipment table first, then map/
level equipment occurrence multiplies every nonempty outcome. Epic/Legendary
enemy gear also multiplies its matching rarity probability by an initial factor
of two. The eight worn slots do not multiply this bonus repeatedly. Other outcome gains are
taken from the empty result; if equipment probabilities exceed 100%, they are
proportionally capped and rounded to a million-face table. A relative +100%
bonus doubles 0.1% to 0.2% when there is sufficient empty probability.

Gold bounds are scaled before rolling, preserving matching generation context
for placement retries. Boss gold/XP and its equipment occurrence factor come
from its own profile. The boss has no worn-item rarity bonus and no equipment.
The current boss tuning is 3000 HP, ×1.75 profile damage, 1.0 s windup and
0.7 s recovery (plus the shared 0.5 s attack-cycle interval). Base rewards are
750 XP and 500 gold before level factors. It makes four independent equipment
rolls, each using the same released-base pool and its ×3 occurrence factor.
At the current baseline this guarantees four items, with independent rarities,
slots and bases. Each captured item has a distinct identity; gold and XP are
awarded once. A Legendary item is not guaranteed.

The Reference bestiary includes Sentinel, Raider, Invoker, Warden and the
reward-free training target. Its preview controls select enemy level (1–30),
worn-equipment rarity and map profile. Selecting a map also selects its default
gear rarity; that rarity can then be overridden. Boss previews disable gear
and map selection because the boss wears no gear and uses its own arena.
Current player Luck is retained, or zero from the title screen. Tables refresh
without creating actors, items or random rolls. Each item row reports the
chance of at least one copy per defeat, combining the boss's independent rolls;
these boss row probabilities overlap and do not sum to 100%. Amount is the
possible quantity when that row drops. Ordinary gear bonuses remain random;
the preview displays base health and the encounter damage factor.

## Decisions and boss attacks

The tactical controller uses visible targets and up to four seconds of last
seen position memory. It does not update the remembered position from a hidden
player. A shared terrain-clearance grid supplies waypoints around static
obstacles; dynamic actors still collide through the native movement motor.
The grid is rebuilt for each location. It does not handle arbitrary changing
terrain, multi-floor navigation or jumps through walls.

Bow users can shoot any visible living target without an AI attack/detection
distance cutoff. Physical projectile travel, collision and lifetime still apply.
Cover blocks sight and triggers remembered-position pursuit.

Melee actors can lunge to close distance outside primary range. Archers can
use the retreating secondary with opposite aim to move along a pursuit route,
or leap away from a nearby visible player. The associated arrow need not hit.
Casters use ready, affordable secondary attacks and charge their primary.
Run enemies wait three seconds after spawning before using secondary skills.
Enemy chain lightning has an additional ×0.5 base-damage factor, composed with
the shared enemy/map/level damage scaling. Player skill values are unchanged.
The caster warns for 0.8 game seconds with a blue ring at the captured target
position before admitting lightning. Moving outside its initial selection area
can avoid that cast; losing visibility cancels preparation.
Resources and cooldowns are always enforced by Application admission.

The Warden uses its own profile and shared combat pipeline without ordinary
weapon equipment. Shyr's CC0 Stan model presents a close rectangular ground slam,
a falling rock over a captured circle, and a charging attack. Stone materials
and an amber core adapt the model to the arena palette. The model does not grant
equipment stats. The close rectangle and charge corridor fill from the boss
outward, while the circle fills from its center. The dim full boundary stays
visible throughout the windup; filling finishes at the actual impact time.
All three attacks deal Bludgeoning damage. An independent boss health bar shows
its name and actual HP while alive, including without target selection. There
are no HP phases.
Rectangular and circular telegraphs capture their area at launch;
moving out before impact avoids contact. The linear charge telegraphs its
corridor, then moves through native swept collision and contacts the player
along the actual movement. Each accepted attack can hit the player once.
Boss defeat cancels its pending attack areas. Map travel immediately ends
accepted melee, lightning and boss deliveries before deferred removal, clears
sandbox enemies/queued spawns, and hides the retired opponent. Player HP and
mana refill on entry; status effects retain their existing cross-map semantics. Damage, timings and visuals are
prototype content and need playtesting alongside the larger wave counts.
