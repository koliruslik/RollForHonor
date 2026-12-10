# Saving and loading

[Back to technical documentation](README.md)

Playable map runs have three independent local slots:

- **Autosave** records the entrance to each map, before the preparation countdown
  advances. On the first map it is written after choosing a starting weapon.
- **Save game** in the Escape pause menu replaces the manual slot at the current
  moment. Saving is available to a living player after the starting choice.
- **F5** replaces the quick-save slot without opening pause. Key-repeat events
  do not create additional saves. Text editing, item dragging and the open load
  browser suppress this shortcut.

One **Load** button in both the title screen and pause menu opens the same save
browser. Cards identify **Manual save**, **Autosave** and **Quick save**, with a
small world preview, local date/time, character level, map name/depth and enemy
level. Missing slots are omitted; an empty browser reports that no saves exist.
Damaged or incompatible entries are shown disabled when their listing metadata
cannot be read. Selecting a card reconstructs a fresh session
and continues from the captured moment, including an unfinished wave or boss
attack. Starting or restarting a run still creates a new character; it does not
load a slot. The three slots never overwrite each other.

The preview is a 384×216 PNG rendered through a separate camera into the same
3D world. Pause menus and HUD overlays do not cover it. Preview capture follows
the durable state write, then updates only the matching save revision. A newer
save cannot receive an older capture. Preview failure leaves the saved game
usable. Existing version-one saves without presentation metadata remain
loadable and display a placeholder instead of an image.

## Continue and title background

The title's Continue button selects the newest valid slot by the snapshot's
SavedAt timestamp across manual, automatic and quick saves. Missing, damaged or
incompatible slots are skipped. With no valid save the button is disabled.
The title shows the saved map and wave; its procedural background selects the
courtyard, ashen crossing, rainy barricade or boss palette and silhouette from
that same saved map, including the darkness modifier. No run is created to render
this background. Continue rechecks available slots before loading through the
normal validated scene-replacement path.

## Captured state

The version-one snapshot retains:

- The captured route graph, visited nodes and levels, current map and wave,
  completion state, pending choices, preparation and wave deadlines.
- Actor identities, health, resources, non-equipment stat inputs, exact owned
  items and equipped slots, XP, attribute budgets, skill ranks and gold.
- Actual item bases, affix values, captured ranges and rolls, enhancement and
  rarity scaling. Loading does not generate items again or read their values
  from a changed catalog.
- Player-arranged bag positions, ground items and gold, the entrance cache,
  pending placement retries, and reward/sale/upgrade consumption receipts.
- Actor positions, velocity, movement bursts, targeting, enemy decision timers,
  pending commands, accepted attack identities and already consumed contacts.
- Projectiles in flight, melee windows, lightning jumps, pending wand charges,
  boss telegraphs and charge attacks, including their captured payloads.
- The game clock, cooldown deadlines, independent periodic tick/expiry schedules
  and fractional health-recovery remainder. Time spent outside the game does
  not advance these clocks.

Presentation settings remain in their existing settings files. Transient HUD
history, hover cards and open overlays are not restored. Future random outcomes
are newly sampled; this is a state snapshot rather than a deterministic replay.
Authored scene assets and supported weapon/effect kinds must still be available.
Legacy round and laboratory fixtures do not offer game saves.

Applied effects retain source identity, health, defenses and resolved offensive
inputs without retaining the source's active-effect history. This bounds nested
snapshots while preserving the values needed for later periodic calculations.
Existing readable version-one source snapshots are normalized when loaded.

Wave and map cleanup removes actor resources, equipment and launch state after
physical deliveries have ended. Timers targeting removed actors are discarded;
effects still active on retained actors keep their original source inputs and
deadlines. Compact reward and replay receipts remain available. The optional
version-one `RetiredGoldSources` field records captured reward sources whose
live actors have been removed; older saves without this field remain readable.

Component state contracts live in `godot/Gameplay/Persistence/Snapshots`.
Movement, enemy decisions and attack deliveries capture and restore their own
private state through these named records. Explicit JSON property aliases retain
the version-one `Value0`–`ValueN` keys and existing optional-field defaults;
the clearer C# names do not change the on-disk format.

## Storage and failure behavior

Godot resolves the slots to `user://saves/autosave.json`,
`user://saves/manual.json` and `user://saves/quick.json`. Preview PNG data is
embedded in its owning JSON file. On Windows, the default location is
`%APPDATA%/Godot/app_userdata/Roll For Honor/saves`; the project settings and
Godot's user-data configuration determine the actual directory.

`JsonSaveStore` serializes a complete versioned envelope, flushes a temporary
file in the destination directory, and replaces the selected slot. Serialization
or write failure leaves the prior complete slot in place. A failed save is
reported in the pause menu/action journal.

Loading checks schema/version, domain values, ownership, route references,
timing and bag placement before replacing the current scene. Missing, damaged
and unsupported saves produce a localized message. Scene construction must
finish before the previous session is discarded. Saving again replaces only
the selected slot; there is one retained entry per save type and no schema
migration yet.

## Verification

`JsonSaveStoreTests` checks independent slots, exact numeric values and failed
serialization. `SessionSnapshotTests` checks restored equipment and atomic
rejection. Attack-contact tests verify that restoration neither charges launch
costs again nor repeats consumed target admissions. `GodotSaveTest` exercises
fresh native sessions, in-flight projectiles, map-entry autosaves, paused manual
save controls, loot/bag restoration, charge/lightning/boss delivery and retained
periodic deadlines. It also checks F5 slot isolation, all three browser cards,
preview images in rendered mode, old saves without images, damaged entries,
empty lists and Escape returning to pause. Engine tests use isolated temporary
save directories.

`GodotSnapshotCompatibilityTest` round-trips fixed legacy component payloads and
checks the optional boss-lock and charge-release defaults. `GodotRunWaveDirectorTest`
checks restored spawn retries and queued map travel independently of scene geometry.
`CombatLifetimeTests` covers reciprocal status capture, retired-source ticks and
reward receipts. `GodotCombatLifetimeTest` verifies bounded actor counts over
five waves, old ground gold after disk loading and failed presentation observers.
