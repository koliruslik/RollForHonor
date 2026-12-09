# Godot runtime and test scenes

[Project overview](../README.md) · [Documentation index](README.md)

## Runtime composition

`GameBootstrap` creates one session in `_EnterTree`, before child nodes enter
the tree. It exposes `CombatState` for explicit participant/resource registration
and `Attacks` for launching an `AttackDefinition` with request/source identities.
An accepted launch returns an `AttackInstance`; call its `ResolveContact` for
each eligible physical contact and inspect the returned commit result. Resources
and cooldown are committed at launch, not charged again on each impact.

`InMemoryCombatState` implements the combat, initiation and equipment state ports. It stores immutable
combatant views, resources, cooldowns and deduplication receipts. Reads and writes
are synchronized; each successful transaction publishes one replacement state.
A conservative session-wide version rejects stale proposals without partial
changes or automatic retries. State belongs to one session; explicit
[save snapshots](saving.md) reconstruct it in a fresh bootstrap.

The baseline `BasicAttackPipelineFactory` composes attack rolls, hit quality,
typed damage, defense and new-status application. Runtime coefficients are
`0 / 0.5 / 1 / 2` for evaded/glancing/hit/critical. `NoResourceCostModifiers`
explicitly supplies no reductions. The factory also selects a single supported
`LifestealDefinition` from the payload's copied `Behaviors` collection, after
target damage/health effects. Behavior definitions are separate from `Effects`,
which still contains statuses to apply. Unknown behaviors and repeated lifesteal
definitions are rejected rather than silently stacked. Equipment inputs are recomposed
through the [equipment core](equipment.md); automatic active-status modifier collection
and selection of arbitrary existing-status behaviors remain separate work.
`RandomDiceRoller` uses `Random.Shared` with a fresh trace per impact or tick;
an explicit `Random` can be supplied for reproducible non-engine tests.

Cooldowns and attack lifetime share accumulated Godot game time. `_Process`
consumes the supplied delta once, already scaled by Godot; a paused tree does
not advance the clock. Configure the bootstrap's `CombatDiagnosticsEnabled`
and `DiagnosticView` before tree entry to send optional reports to Godot Output.
Diagnostics default to off and are separate from the scene's result-based journal.

Normal Play starts the runtime without automatically running tests or quitting.
`Bootstrap.tscn` hosts the [main menu](interface.md). Start Game loads
`ArenaBootstrap.tscn`, which hosts `Arena/RunArena.tscn` in a fresh session.
That inherited scene enables [five wave maps and a boss](runs.md) on the editable
`Arena.tscn`. `RoundArena.tscn` retains paired rounds and the base scene retains
its single-enemy fixture for isolated tests.
`WorkbenchBootstrap.tscn` hosts the separate `Game.tscn` combat laboratory.

## Actor foundation

Reusable actor behavior lives under `godot/Gameplay`, grouped by responsibility.
`DynamicEntity : CharacterBody3D` owns combat identity and its direct child
`EntityComponent` nodes. It assigns every component's host before calling any
`OnComponentsInitialized` hook. Required-component lookup rejects missing or
ambiguous matches. Scene hosts provide dependencies and enable the actor only
after configuration; components must not use their host in their own `_Ready`.

The player physics step runs these operations in order:

1. `ActorState` reads authoritative defeat state and updates a small FSM.
2. `PlayerInput` checks the actor's movement permission and converts held controls into horizontal world intent; a disallowed mode explicitly requests a horizontal stop.
3. `CommandProcessor` consumes queued commands once in FIFO order.
4. `MovementMotor` advances the native character body, including gravity.
5. After the shared sequence, `Player` asks `PlayerInput` to read the cursor and update facing.

Components do not independently run these steps in `_PhysicsProcess`.
`Player` handles unhandled left/right clicks through its controller; a different
controller can supply world intent and `AttackAt` commands to the same actor
capabilities. The arena scene host supplies attack content, services and the
projectile scene. `ProjectileAttack` depends on the launch service and combat
state port, rather than the bootstrap or laboratory actor class. `ICombatBody`
maps physical bodies to combat identities and aiming points.

`ProjectileAttack` owns shared launch admission and contact publication, with a
default straight projectile and an accepted-delivery callback. `WeaponSkills`
captures equipped weapon content and selects projectile, melee or lightning
delivery. `WeaponSkillDelivery` reports native overlaps and line-of-sight
contacts through the same Application instances; it never edits HP directly.

`PlayerInput` owns reading movement, clicks and the continuous cursor position.
`MouseFacing` performs the ray query, aim-point calculation, marker update and
visual yaw rotation; it does not move the character body. The host calls
`PlayerInput.UpdateCursorFacing` after movement so the ray uses the actor's
updated position. No separate cursor-input component is required.

`StateMachine` coordinates registered `IState` lifecycle callbacks. Changing to
the current state does nothing; missing states, duplicate registrations and
transitions requested recursively from lifecycle callbacks fail explicitly.
Callback exceptions propagate without rollback. `ActorState` uses Active and
Defeated modes to expose movement permission; it observes fresh combat state
and can return to Active after health is restored. The controller applies that
permission. `MovementMotor` does not read the FSM, combat state or a host movement
flag: it executes final world-space intent once, applies gravity and collision,
and exposes actual velocity, horizontal speed and floor contact. There is no
separate locomotion-state enum. Zero intent brakes; `StopHorizontalMotion`
immediately clears horizontal velocity and intent while preserving vertical
velocity. The controller uses that explicit stop when defeated, so gravity
continues and held movement cannot restart motion until recovery.
Walking uses 72 world units/s² acceleration, 120 when reversing and 96 for
braking. These internal constants keep the default speed of 6 responsive without
adding player settings. Application remains authoritative for launch refusal,
resources and cooldowns.

`CommandProcessor.CommandLifetime` is a read-only placeholder, currently null.
Age-based queue expiry is not implemented; its duration, clock and retry policy
must be defined before enabling retention. Commands have no automatic retry or
input buffer window. A refused shot is consumed once, so it cannot fire later
when a cooldown expires. Movement can continue during shooting. There is no layered state machine or global event
bus; launch/contact events feed the existing scene-owned journal directly.

## Greybox arena

Press **F5** from `godot/project.godot` to open the title through
`Bootstrap.tscn`, then choose Start Game. The editable `Arena.tscn` contains a 120×120 colored greybox
map, obstacles, passages, 0.4 m and 4 m terraces, ramps, five stationary targets,
an angled orthographic following camera and a directional arrow on the player.
Normal play replaces that fixture geometry with courtyard, barricade/crossing
maps and a final boss arena. Wave maps spawn five or ten mixed-role enemies
together; training targets are hidden and have no collision in runs. All layouts
use untextured greybox materials.

| Input | Action |
| --- | --- |
| W / A / S / D | Move relative to the camera, independently of facing |
| Mouse position | Face the observed surface point, rotating only visual yaw |
| Left click | Free primary weapon attack; movement can continue |
| Right click | Secondary weapon skill |
| Middle click | Select/clear a target |
| Mouse wheel | Zoom the camera |
| G | Pick up the nearest ground item within 2.5 world units |
| H / Reference | Open searchable rule and session explanations; gameplay pauses |
| R / Restart arena | Start a fresh arena session |
| Ctrl+Shift+F2 / Combat laboratory | Open the combat workbench in a fresh session |

The camera follows position independently of facing. Physical WASD bindings are
configured in Project Settings → Input Map (`arena_forward/back/left/right`).
The player reads held movement actions each physics step and queues discrete
shoot commands. `PlayerInput` converts camera-relative axes into world-space
intent; `MovementMotor` handles acceleration, braking, gravity, collisions and
physical observations without depending on a camera or actor mode.
`MouseFacing` handles the surface ray and horizontal arrow orientation.
`ProjectileAttack` calls the existing Application services. Release movement keys to brake.
Each left/right press requests one primary/secondary attack. Mouse clicks do not move the character except for an accepted retreat/lunge skill.

`Arena/Player.tscn` and `Arena/GreyboxMap.tscn` remain editable scene assets.
Movement uses native character collision against terrain, walls and targets.
There is no automatic obstacle routing.

Primary attacks cost no mana, including when current mana is zero. Their cooldown
comes from equipped weapon cadence and attack speed; the wand interval is at
least its scaled full-power time. Bow arrows travel at 32 units/second and wand
bolts at 16; both retain 4 game
seconds of flight. Resolved projectile speed multiplies these values.
It uses the current source/target state at contact and the same Application
commit and result-based journal path as the workbench. The separate d20 repeats
the natural roll of the latest newly committed impact.

### Weapon skills and effects

Each weapon has a primary and secondary attack. Sword primaries use a 2.4-unit,
roughly 139-degree front sector with a short active window, checking native
overlaps and visibility. The other primaries use swept straight projectiles.
The primary cooldown key is `arena-shot`; all secondary skills share
`weapon-secondary`, so changing weapons cannot bypass secondary recovery.

| Weapon | Primary | Secondary starter tuning |
| --- | --- | --- |
| Bow | Piercing arrow; no mana | Retreating shot: 40 mana, 4 s cooldown, 3.2-unit retreat over 0.28 s, base damage ×1.75; on hit, Exposed (+20% damage taken for 5 s) |
| Sword | Slashing melee swing; no mana | Lunging strike: 60 mana, 4 s cooldown, up to 4 units over 0.24 s, 2.8-unit front contact range, base damage ×2.5 |
| Wand | Charged lightning bolt; early ×0.5 or prepared ×2 weapon-base damage, no mana | Chain lightning: 100 mana, 5 s cooldown, base damage ×3.5 per recipient, initial range 14, jump range 5, up to 4 distinct recipients, 0.12 s between jumps |

Weapon timing and skill scaling come from `Content/Combat/weapon-skills.json`.
First-generation equipped base dice come from the item: bow 1d6 + 3, sword 1d8 + 3, wand
1d10 + 3 at Common +0. Rarity/enhancement grows actual integer dice and flat
bonuses. Primaries and secondaries share those equipped weapon components.
Base primary rates are bow 4/s, sword 3/s and wand 1/s (with its charge/grace).
Wand full power begins at `primaryCharge / attackSpeed` (base one second).
The visual gauge ends and automatically requests release after that time plus `chargeGrace`
(base 0.2 seconds), without a readiness indicator. Button release before full
power selects the captured ×0.5 payload; later release selects ×2. The gauge
and growing arcane charge visual use paused physics time.
The charge orb follows the weapon tip: the wizard uses a marker on the animated
staff, while primitive equipment uses its wand-tip position. The wizard starts
Spell1 on press and holds at its raised-staff frame (0.28 s in the source clip).
Release captures full/partial power and continues from the current pose to the
fire frame (0.48 s), over 0.2 seconds divided by the captured attack speed.
Actual admission and projectile lifetime begin at that fire frame; the animation
then continues into recovery without restarting. This release delay also applies
with primitive visuals, so graphics choices do not change attack timing. Saves
retain release progress and captured power; older charge snapshots remain readable.

`ChargedWeaponDelivery` is host-owned preparation, not an admitted attack.
`AttackStartStatus.Charging` carries no instance, costs or committed cooldown.
Actual admission occurs once at the fire marker after release, with the selected immutable payload;
only then does its four-second flight lifetime begin. Primary cooldown is at
least the scaled full-power time, preventing rapid weak-shot spam. Weapon,
attack-speed timing and projectile speed are captured at charge start. The
player refreshes pending world-space aim from the current cursor after movement
each physics frame. Early and automatic release use the latest valid aim at the fire marker; the
projectile captures its fixed flight direction only when spawned. Repeated
controller requests also refresh pending aim. Defeat or round cleanup cancels
preparation without launching.

These secondary values are playtest tuning in `Content/Combat/weapon-skills.json`.
Exposed increases damage taken by 20% for five seconds at rank one, rising
by five percentage points per paid rank to 40% at rank five. Secondary upgrades
cost one skill point; bow also gains 0.25 m retreat, sword gains 0.5 m lunge and 20 percentage points of life steal, and
wand gains one jump, 0.5 m initial range and 0.25 m jump range per rank. The
skill browser highlights these parameters and can return one paid rank at a time.
Melee and lightning reuse one accepted attack with once-per-target admission;
each target still gets an independent ordinary combat resolution, including a
possible natural-one miss. The chain starts near the captured aim point, then
chooses the nearest visible living unvisited recipient; walls block each link.
An empty cast spends its launch cost. There is no periodic chain damage or
automatic refund. Base multipliers preserve separate affix-added contributions.
The captured secondary coefficient is applied by Domain `SkillBaseDamageStep`
immediately after raw rolls; it is no longer folded into item component scaling.
The damage explanation shows its captured coefficient and effective typed
damage changes inline with the other stages.

`MovementMotor` performs retreat/lunge displacement with swept character collision
and stops at obstacles. Bursts grant no invulnerability. Defeat stops movement
and ongoing melee/lightning delivery. Switching weapons preserves accepted
delivery, payload and cooldown; ordinary impacts retain fresh source-state reads.

Held weapon geometry, animated sword swings, fading slash arcs, oriented arrows
with fletching, elongated wand bolts, trails, sparks and jagged lightning links
are generated in Godot. Their tweens follow paused game time and free themselves.
Sword arcs lie in the horizontal hit plane and use the same configured radius
and angle as contact selection, so mirrored attacks have matching projected size.

`WeaponSkillCatalog` loads immutable `WeaponSkillTemplate` objects from that JSON.
Descriptions, rank previews, execution and delivery share these objects.
`WeaponSkills` is also present on `Arena/Enemy.tscn` and has no player-input dependency.
Enemy composition selects `EnemyController.WeaponBranch` (bow/sword/wand), optional
authored primary content, and a target-eligibility predicate shared by projectiles,
melee and lightning. Enemy chains therefore exclude allies. The current Sentinel
retains its authored bow damage, accuracy, cooldown and 12-unit projectile speed.
`UseSecondarySkills` is an AI opt-in that checks recovery and mana before queuing
`SecondaryAttackAt`. Current Sentinels have zero mana and keep it off; tests use
all three templates on enemy actors and exercise an opted-in enemy chain cast.
New enemy variants need content/controller choices rather than copied execution.

K/the separate Skills button opens the skill browser, freezing game-time effect expiry.

`AirborneProjectile` fixes its three-dimensional direction at launch and flies
straight without gravity, homing or per-frame ground-height correction. The
launch point is 1 m above the actor's feet, without a forward spawn offset that
could skip a nearby wall. Attack aiming first searches layers 2–3 for combat bodies, excluding the source
and skipping non-combat scenery on the shared enemy/obstacle layer, so scenery
between the camera and an enemy cannot replace its aim height. With no actor
under the cursor, it raycasts actors, terrain and obstacles together. A target uses its fixture body center (0.9 m above its
feet); empty terrain uses the observed surface plus 1 m; an obstacle uses its
actual surface point. The actor's visual still rotates only in yaw.
The visible cursor marker uses the same actor-priority query (excluding the
player), sits slightly outside the surface and aligns its disc to the hit normal.
It therefore appears on target bodies and vertical walls as well as the ground.

Swept body collision stops the projectile at an actor, wall or the ground and
reports that contact through the existing Application/journal path. A shot can
pass above descending terrain, hit a higher/lower target when the line is clear,
or strike a slope/cliff that obstructs it. Expiry still ends an unobstructed
shot after its lifetime. Terrain uses physics layer 5 (mask 16), obstacles layer
3 (mask 4), player/training targets layer 2 (mask 2), enemies layer 3 (mask 4); the projectile collision mask is 22.

## Ranged enemy

`Arena/Enemy.tscn` hosts an `Enemy : DynamicEntity` with the same actor-mode FSM,
command processor, movement motor and temporary `ProjectileAttack` component
as the player. `EnemyController` runs in the Input stage, supplies world-space
intent and queues `AttackAt` commands. It owns no HP mutation, attack arithmetic
or collision integration. Player and enemy use independent combat identities
in the existing session; changing scenes resets both.

The controller detects the configured living player within 18 world units using
a three-dimensional distance and an unobstructed ray between body aiming points.
It pursues directly at 3 units/second while beyond 7 units, turns its visual yaw
toward the player, then stops horizontal motion and fires at the current body
position when the Application cooldown is ready. Losing visibility, leaving
detection range, losing the target or observing either actor's defeat stops
movement and new attacks. Gravity continues. There is no navigation, last-known
position memory, prediction, strafing or retreat behavior; walls can prevent
engagement and the controller does not route around them. Obstacle routing
and extended aggro/threat behavior are deferred.

The fixture has 40 HP, armor 2 and evasion 10. Its free basic shot has attack
modifier +5, `1d6 + 2` piercing damage, a 1.5-second source-local cooldown and a
4-second lifetime. Red projectiles travel at 12 units/second along a fixed 3D
launch direction and use the same swept collision and impact pipeline as player
shots. The configured cooldown reader uses the shared session clock rather
than an AI timer. `ThinkingEnabled` can disable decisions for isolated scene
tests; it is enabled for ordinary play.

The enemy label shows current HP and Idle/Engaged/Defeated observations. These
labels describe controller activity and authoritative defeat, not another
locomotion FSM. The shared journal identifies the actual attack source and
recipient; its separate d20 shows the most recent committed impact from either
side. In round play, defeated enemies stop physics, lose collision and hide after
creating one captured drop. The base single-enemy fixture retains its defeated body.

## Rounds and loot

The legacy `RoundArena.tscn` fixture uses `GreyboxArena.Rounds` to admit ten
enemies per round in five successive pairs. Normal play uses the [run flow](runs.md).
The first pair appears at round start; the next waits for both living enemies
to be defeated. At most two enemies are active together. Each pair is placed
in the authored courtyard. Placement
uses bounded random candidates followed by a bounded grid fallback, validates
flat floor contact and capsule clearance, keeps enemies separated and away
from the player. Spawning does not require sight of the player, who can freely
explore before starting another round.
`SpawnSeed` permits reproducible engine checks; zero chooses a fresh scene seed.
This is spawn selection on the existing map, not procedural map generation.

Ten distinct authoritative defeats complete a round. Outstanding projectiles
are cancelled, a nonmodal banner announces free time, and the next round waits
for an explicit button press. Health, mana, equipment and uncollected drops
carry over. Player defeat prevents advancing; R creates a fresh session.

Every enemy rolls one item from the authored starter pool, with fresh captured
d100 affix qualities. A nearby-loot menu lists items within 2.5 units; G takes
the selected row (nearest initially), clicking takes a specific item, and native
dragging into an open bag validates the chosen rectangle. A full or fragmented bag
leaves the exact item on the ground for a later attempt. See [items](items.md)
for acquisition ownership and capacity checks. Selected bag items can be dropped
on free nearby ground, including directly from equipped slots. The same captured
instance survives release and reacquisition.

The round host reads HealthRecovery and ManaRecovery from resolved stats and
restores resources in one-second batches, including free time. Player content
starts at 0 HP/s and 3 mana/s, with a 200-point mana pool.
Equipment recovery bonuses remain effective. Fractional HP carries while hurt; full or defeated
actors do not bank healing. Application converts elapsed game time to a mana request;
the adapter restores at most the live maximum under the same lock as spending.
Full or defeated actors cause no publication. Pausing stops elapsed game time.

Ground loot uses a bounded search around its origin, validating floor contact,
terrain/obstacle clearance and separation from existing uncollected drops.
Existing drops stay in place; collected space can be reused. A player release
checks for a valid position before removing ownership, so blocked ground keeps
the item equipped or in the bag. Already-generated enemy/admin loot waits in a
captured pending queue when placement is blocked and retries without rerolling.

## Sandbox tools

F3 opens the live admin panel after enabling Settings → Sandbox → Cheat mode,
or when launched with `-- --admin`, and pauses the shared game clock until the panel closes. In run mode,
World → Skip current map completes the map without skipped-enemy rewards and
enables Finish map to open the route graph. The enemy spawner offers Raider, Sentinel, Invoker and Warden roles, levels
1–50, released role weapons/helmets filtered by level and attribute requirements,
and worn-item rarity. Ordinary enemies receive a complete eight-slot branch set
with the best admitted generation and independently rolled affixes.
The boss retains its own equipment-free profile. Requests capture their
settings while the tools are paused and spawn after closing the panel.
The item catalog offers 105 released bases across five generations. Generated
admin items receive unique identities;
full bags leave them on the ground. Stat edits replace non-equipment base inputs
through the canonical adapter and preserve equipped contributions. Sandbox
enemy spawning is queued for the next physics step, uses validated placement
and does not change the ten-enemy round counter. Their defeat can still produce
a drop and an action-journal entry. Gold grants wait for an implemented wallet.

## Combat laboratory

Build the solution, open `godot/project.godot` in Godot .NET and press **F5**
to run the arena through `Bootstrap.tscn`, then press **Ctrl+Shift+F2** for the laboratory.
Alternatively, open `WorkbenchBootstrap.tscn` and press **F6** to run it directly.
Open `Game.tscn` to edit its
objects visually; it depends on its parent bootstrap and cannot run standalone
with F6.

The scene includes a player, enemy, floor, camera, lighting and an editable
combat workbench. Press **Space** or **Player attacks** to launch a projectile;
press **E** or **Enemy attacks** to attack the player. Each side owns its mana
and cooldown. A successful
launch costs 10 of the initial 100 mana and starts a 0.8-second cooldown. Failed
launches create no projectile. Each arrow travels at 6 units per game second,
ends at its first target/obstacle contact, or expires after 3 game seconds.
**Restart session** reloads the bootstrap and resets both state and visuals.

Select **Melee** in the delivery dropdown and enable **Bring enemy into melee
range** to test a close-range strike with the same Space/E controls. Projectile
and melee delivery implement the Godot-side Strategy contract `IAttackDelivery`;
both request an ordinary Application launch and share its snapshot/calculation/
commit path. Each mode has its own source-local cooldown key, while resource
balances are shared. Changing selection affects future launches only.

`DemoHurtbox` is a separate actor-owned contact area on collision layer 4.
`DemoMeleeHitbox` monitors that layer during a 0.45-game-second demo swing;
it follows its parent actor and reports `AnimationFinished` when that timed
window ends. The blade/range visuals are greybox indicators, not a final rig or
animation graph. A fresh hitbox is spawned per accepted strike, so targets
already in range are detected by real physics entry events. The source is
ignored. Application owns once-per-target admission: several targets may be
processed within one window, including reentry rejection for a previously
contacted target. No second health store or damage formula lives in a delivery
strategy. Melee does not stop on the first target, and a missed strike is not
refunded. Current melee contact geometry is a forward-offset sphere, not a
weapon-accurate sweep, obstruction/line-of-sight solver or terrain-following
delivery. Those behaviors are outside this bounded slice.

`DemoCombatant` maps scene bodies to session identities. `DemoProjectile`
forwards real `Area3D.BodyEntered` callbacks to the accepted attack; moving the
visual alone does not calculate damage. Actors use collision layer 2 and
environment bodies layer 3; the projectile monitors both and ignores its source.
The sample speed/shape relies on discrete overlap detection; this is not a
high-speed projectile or swept-collision implementation.

The scene uses a 1920×1080 design viewport, opening in a 1280×720 window with
canvas scaling. Both stat panels expose current/maximum HP, armor, evasion,
attack modifier, damage dice/count/flat bonus/type and every supported typed
resistance. Resistance inputs are percentages; negative values are weaknesses.
**Apply draft stats** explicitly applies HP/defense edits, including any draft
current HP, while preserving live statuses, mana, cooldowns and receipts. Invalid
HP bounds leave state unchanged and produce a journal entry. Weapon/effect
selections affect the next launch; defense edits affect subsequent contacts,
including projectiles already in flight. Laboratory edits remain explicit combat-view edits; arena actors use the [shared character stat model](stats.md).

The journal uses returned calculation data, independently of optional diagnostic
output. It shows source/target names, admission and commit status, attack roll
and modifier, input defenses, ordered typed damage stages and coefficients,
component dice/flat bonuses, complete dice trace, effect changes and actual
clamped HP changes. Damage types have distinct colors; proposed changes are
marked separately from applied changes. The separate d20 repeats only the
natural die value. Text can be selected and copied; Clear removes the journal
and the view retains at most 100 entries. Modifier tooltips are not implemented.

`DemoEffectCatalog` is a small fixture catalog outside Domain. Burning and
Bleeding selections attach existing `PeriodicDamageEffectDefinition` values to
the next attack payload (test formulas: 1d4 Fire and 1d4 Slashing). Active statuses
and their application/replacement appear in the live panel and journal, with a
captured source. The existing baseline applies selected statuses on processed
contact, including evaded contacts; this work does not introduce a new successful-
hit condition. Production bleeding-specific defense rules and status durations
remain unspecified; the fixture tick pipeline uses current armor/resistance rules.

Enable **Vampirism on attack** and set its percentage (0–100) on either side.
`LifestealEffect` heals from actual opponent HP lost after defenses and any prior
target health adjustments, excluding overkill. Healing rounds upward to whole
HP and finalization clamps the source to maximum HP. Target damage and source
healing publish atomically in the same resolution. Self-damage, ticks and zero
actual HP loss do not trigger vampirism. The behavior must be scheduled last
among damage/target-health effects; subsequent steps must not alter that basis.

**Next tick** advances one global workbench round: each periodic instance on
living participants is attempted once, as a separate transaction with fresh
recipient state, dice and resolution identity. Source state remains captured
at application, even after source death. Removed/replaced/uncaptured instances
and defeated recipients are rejected before dice. Ticks do not reroll d20,
charge mana, restart cooldowns or trigger vampirism. Conflicts return without
hidden retries; a later round is a new attempt, not a replay of the failed one.

Enable **Automatic ticks** to run those same rounds at the selected interval
(default 1 game second). Manual ticking is disabled while automatic mode is on.
Mode/interval changes restart the deadline; game-time pause holds it, and elapsed
intervals are processed in order. This is a scene-wide test clock, not individual
effect application-time scheduling. Statuses have no automatic expiry in this
slice and remain until replacement/reset; defeated recipients stop ticking and
can resume if explicitly restored through the editor. The journal identifies
each tick and its captured inputs while keeping the last attack's d20 display.
`PeriodicTickResult` returns these facts directly; it does not masquerade as an
attack diagnostic report. No weapon-property pipeline stage is introduced.

For automated checks, see [Verification](README.md#verification).

## Procedural combat lighting

`WorldPresentation` adds a warm player lantern, HDR glow and texture-free animated
status shells. Poison uses green motes, ignite uses rising orange streaks with a
local fire light, and bleed uses red trails. Combined statuses remain visible;
auras follow authoritative state and disappear on removal or defeat. These are
presentation effects and do not change status balance.

Arcane bolts carry blue local lights; lightning contacts briefly illuminate the
impact area. Ordinary arrows and sword swings retain their existing presentation.

Run maps accept `darkness: true` in `Content/Runs/run-rules.json` (Royal ruins uses
it). The modifier travels with the map in route saves and appears in destination
previews. Darkness reduces ambient/sun light and uses a soft screen mask below
the HUD, revealing areas around the player and active lights. Overhead bars are
hidden outside light range. This is radius-based visibility, without wall-aware
fog of war. Up to 32 local light sources contribute to the mask; the player lantern avoids self-shadowing, while directed scene lights cast shadows. Bloom requires a renderer supporting
environment glow; local lighting and the mask work independently of bloom.

## Standalone effect previews

Open any scene below in Godot and press **F6** (Run Current Scene):

- `res://Diagnostics/EffectsPreview/StatusEffectsPreview.tscn`: clean, poison,
  ignite, bleed, combined and exposed-target samples side by side.
- `res://Diagnostics/EffectsPreview/AttackLightingPreview.tscn`: repeating
  lightning impacts and a moving arcane bolt with a fading trail.
- `res://Diagnostics/EffectsPreview/AtmospherePreview.tscn`: directed lighting,
  weather and mist with access to the same atmosphere/interface settings.
- `res://Diagnostics/EffectsPreview/ArenaPreview.tscn`: the four production
  arena environments, with theme buttons, WASD panning, wheel zoom, R to reset
  the view and access to graphics/weather settings.
- `res://Diagnostics/EffectsPreview/DarknessPreview.tscn`: move the lantern
  to inspect visibility around stationary fire and moving attack lights.

These scenes run independently of the main menu, combat session and run saves.
They reuse the production status/darkness shaders, lightning presentation and
arcane bolt geometry/light factory. The bolt follows a preview path rather than
performing combat collision or damage. Status samples are fixed visual inputs.

Use **1/2/3/4** or the buttons to switch previews, **WASD/arrows** to move the
lantern, **mouse wheel** to zoom, and **Space** to replay lightning. Controls
also toggle darkness, bloom and repeating attacks. Bloom needs Forward+ or
another renderer with environment glow support.

Direct launch example:

```powershell
godot --path godot res://Diagnostics/EffectsPreview/DarknessPreview.tscn
```

`AtmosphereRig` owns map lighting and cosmetic weather without changing AI,
combat or spawn rules. Courtyard/boss maps use mist, crossings ash, barricades
rain unless overridden. Forward+ adds a procedural FogVolume with drifting
height-decaying density. Other renderers keep ordinary fog; rain/ash use untextured
primitive particles around the player. Weather has no gameplay damage or slowing.
The exposed-target shader follows the bow secondary's DamageTaken effect identity
and disappears on effect removal or defeat. Player lantern shadows are disabled
to prevent the actor from casting a black circular shadow into its own light.

## Experimental models, effect range and weather surfaces

The [branch-local Drive model experiment](../godot/Experimental/DriveModels/README.md)
uses three supplied Quaternius glTF characters. `ModelGallery.tscn` previews their
clips independently; gameplay selects their appearance through the existing weapon
branch without changing physics or combat calculations.

`EffectsDistance` (20–150 world units) controls visual-effect geometry visibility,
local-light fading, fog volume extent and volumetric fog length. `WeatherDistance`
(10–75) separately sets weather emission coverage and its matching visibility AABB;
particle counts scale with coverage up to a fixed budget of 4000. This avoids a
fixed emission box or stale culling bounds when extending the weather range.
These are presentation limits; gameplay targeting and attack reach are unchanged.

The run floor and standalone weather preview share a procedural ground material:
rain adds wet patches with ripple normals and low roughness; snow changes coverage
and albedo; ash adds a dull deposit. Clear weather removes those treatments. The
Ground weather toggle disables them independently. These are cosmetic current-
weather treatments, without persistent accumulation, collision changes or SSR.

## Arena environment geometry

`RunMapBuilder` composes the run's existing floor, boundary walls and cover with
`ArenaDressing`. The decoration uses original procedural geometry and flat
materials: capped stone walls, broken columns, a gate and distant towers, masonry
seams, iron details, rubble beyond the boundary and wall-mounted braziers. Repeated
pieces are combined into five material batches per map. No texture files or new
third-party assets are required.

Courtyard floors have restrained circular inlays, crossings a broad segmented
causeway, barricades iron spikes over their existing cover, and the boss arena a
larger ritual circle. The floor shader adds staggered paving joints and subtle
per-stone color variation before applying the existing weather treatment. The
standalone atmosphere sample retains its plain floor.

The decoration adds no collision bodies. The original map dimensions, cover
positions, navigation, spawns and combat telegraphs remain authoritative. Solid
props sit beyond the boundary, above wall height or against existing cover;
floor inlays are cosmetic. Brazier lights use the existing effect-distance fade
and participate in darkness visibility alongside the player and luminous attacks.
