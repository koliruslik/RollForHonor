# Roll For Honor

[![CI](https://github.com/koliruslik/RollForHonor/actions/workflows/ci.yaml/badge.svg)](https://github.com/koliruslik/RollForHonor/actions/workflows/ci.yaml)

Roll For Honor is a 3D action-game prototype built with Godot and C#.
It combines a playable greybox arena with a combat laboratory for inspecting
d20 attacks, typed damage, defenses and effects.

## Current state

- The bestiary covers all five enemy types with level, worn-rarity and map selectors for live loot probabilities; the Warden has 3000 HP and four independent equipment rolls.

- WASD movement, mouse-facing, a following top-down camera and two attacks per weapon.
- Weapon roles: fast bow (4/s), intermediate sword (3/s), slow charged wand (1/s before release grace); integer dice/flat formulas grow with progression.
- Free primary attacks: faster bow arrows, sword melee swings and charged wand bolts (×0.5 weapon-base damage on early release, ×2 after the attack-speed-scaled ready time). Secondary attacks: retreating shot, lunging strike and chain lightning, with mana costs and cooldowns. Visible weapons, swing arcs, trails and impact sparks distinguish each attack.
- A skill browser shows actual parameters and secondary upgrades up to rank five. Each upgrade costs one skill point. Retreating shot exposes its target to 20–40% more damage for five seconds; repeated applications refresh the duration.
- Cycles of five locations with ten waves each, followed by a separate boss arena; defeating the boss opens the next cycle with the same character and equipment. Maps configure five or ten simultaneous enemies per wave, enemy-level offsets, equipment rarity, combat effects and gold/XP/loot multipliers. After completion, Finish map opens a full-screen route graph with inspectable enemies, modifiers and loot probabilities; a separate action enters the selected next location.
- Eight-second inter-wave breaks have a top-center countdown. Death offers a focused Restart run button. F3 pauses the world and provides a reward-free Skip current map action; run-enemy damage has a shared ×0.5 multiplier.
- Melee Raiders, ranged Sentinels and Invokers use shared equipment and weapon skills. Enemies remember the last seen player position, route around obstacles and can spend movement skills during pursuit even without an attack hit.
- The unequipped Warden of the Gate uses telegraphed sword strikes, thrown bombs and collision-aware charges. Player state and uncollected loot carry through map transitions within the same session.
- Guaranteed world gold and optional equipment from accepted Sentinel tables; nearby gold is picked up automatically within 2.5 units (Ctrl+G toggles it). Items use manual pickup.
  G, mouse pickup and dragging into an open bag remain available. Drop bag items with the card button or by
  dragging them onto uncovered world space.
- Weapon affixes can poison, ignite or bleed. Chances normalize to actual attack speed; poison stacks independently, ignite/bleed refresh only their duration, and bleeding slows movement.
- Natural-one misses, rating-based glancing hits and armor, and a separate critical d20 (20+ succeeds, base ×2).
- Flat health/mana recovery stats: no base HP recovery, 200 base mana and 3 mana/s; item recovery bonuses remain active.
- An action journal for combat, defeats, automatic experience awards, pickups, equipment and sandbox changes.
- Immediate once-per-defeat XP, level progression through 10 and a live experience bar; Sentinel starts at 10 XP.
- Clockwise cooldown masks with remaining time below each skill, plus a wand charge gauge with a hidden 200 ms release grace window.
- Equipped weapon glow follows enhancement thresholds; visible item ilvl grows with base generation, rarity and enhancement and opens higher affix ranks.
- Session-local gold wallets, world pickup, and captured Luck for gold and generated affixes.
- F3 sandbox tools for monsters, actor stats, custom item/affix creation and drag-in editing of owned equipment.
- A separate editable laboratory with projectile/melee attacks, vampirism,
  Burning/Bleeding fixtures, manual/automatic ticks and a detailed combat journal.
- Shared character stats with editable player/enemy definitions and Flat/Increased/More modifiers.
- Four primary attributes in a 2×2 grid of clickable d20 tiles: Strength, Dexterity, Intelligence and Luck; level cap 10.
- Immutable item/affix models, configurable rarity capacity and procedural generation from a supplied pool.
- Paid item upgrades: guaranteed enhancement capped by rarity, evolution with excess-level transfer, locked full-affix rerolls and random affix addition. Open **Upgrade items** beside the inventory controls.
- Captured Luck bonuses for affix-tier d20 rolls and capped d100 quality/gold amounts; existing rolls remain immutable.
- Main-hand/offhand equipment with owned items, atomic stat updates and capacity-checked, version-checked equip/unequip operations. Ordinary enemies receive complete level-gated branch sets.
- Adaptive next-map choices use local combat health and clear-time statistics; unrevealed route nodes stay locked.
- Styled title/settings/pause screens, target selection, clickable status icons, resource bars, combat history and dice traces.
- Procedural arena architecture, directed lighting, weather and ground treatments, luminous attacks, status shaders and optional Quaternius character models with layered animation.
- A stone-golem boss with authored animations, telegraphed slams, falling rocks, charges and an independent health bar.
- Grouped graphics settings, control rebinding, UI palettes and cheat-gated admin tools with searchable item lists. Continue resumes the latest valid save and shows its location in the title footer.
- A separate Settings > Graphics > Display [combat benchmark](docs/benchmark.md) with real weapon skills, shadowed lighting, guarded standard/stress profiles and local per-processor telemetry.
- Floating damage shows separate numbers in distinct type colors, dim glancing hits, bold criticals and localized gray misses.
- Independent live inventory/character windows, muted damage colors, pinnable and draggable explanation cards, Alt inspection and right-click equipment.
- Optional inventory/character auto-pause in Game settings, with item sales and upgrades available while browsing. Credits lists model authors, license links and project contact.
- Character-sheet EHP averaged across six damage types, with click-only details for each type and all 15 mixed pairs.
- A searchable game reference with a bestiary, colored loot tables, 105 named bases across three branches and five generations (all 105 bases live), 54 visible affix families, each with T7–T1 tiers, and recent combat.
- Equipment Life Leech and Mana Leech restore resources from actual hit damage, with visible percentages and linked explanations.
- Sword Lunging Strike additionally restores 200% of each victim's actual HP loss, increasing by 20 percentage points per upgraded rank.
- Ukrainian/English interface with saved live language switching, localized item/affix names and searchable reference.
- Engine-independent combat rules and Application use cases, version-checked
  in-memory state, console scenarios and automated tests.

This is an early prototype with authored maps and static-obstacle pathfinding.
Each run starts with one chosen Common bow, sword or wand.
Runs autosave at each map entrance. Escape → **Save game** records the current
battle, and **F5** writes a separate quick save. **Load** in the title or pause
menu lists all slots with previews, save times, player levels and map information.
See [saving and loading](docs/saving.md). Procedural maps are not implemented.

Browse [live loot, per-monster rewards and all affix tiers](docs/loot-tables.md),
or open Reference in the game and choose Monsters, Items or Affixes.

## Run the prototype

Download a Windows package from [GitHub Releases](https://github.com/koliruslik/RollForHonor/releases), extract the complete archive and run `Roll For Honor.exe`.
See [Windows packaging](docs/windows-release.md) for build metadata and verification.

Install the **.NET 8 SDK** and **Godot 4.7.2 .NET** (the C# edition).
From the repository root:

```powershell
dotnet restore RollForHonor.sln
dotnet build RollForHonor.sln --no-restore
```

Open `godot/project.godot` in Godot .NET and press **F5** for the main menu, then choose **Почати гру** (Start Game).
The interface initially uses Ukrainian. Choose **Мова / Language** in Settings
and Apply to switch immediately between Ukrainian and English; the choice is saved.
Launch with `godot --path godot --language en` to override the saved startup language;
see [localization](docs/interface.md#localization) for scope and catalogs.
Press **Ctrl+Shift+F2** to switch between the arena and combat laboratory. Switching scenes
or restarting creates a fresh session and resets its state.

### Arena controls

| Input | Action |
| --- | --- |
| WASD | Move relative to the camera |
| Mouse | Face the cursor surface |
| Left click | Free primary attack in the world; inspect/pin items inside inventory |
| Right click | Secondary weapon skill in the world; equip/remove items inside inventory |
| Middle click | Select/clear a world target |
| K / Skills button | Browse weapon skills; gameplay pauses |
| U / upgrade icon | Open/close paid item upgrades |
| Alt | Show affix ranges, quality and current tier while inspecting items |
| Mouse wheel | Zoom |
| F3 | Toggle admin tools after enabling Settings → Sandbox → Cheat mode (or `-- --admin`) |
| Tap G | Pick up the selected nearby item within 2.5 world units |
| Hold G | Sell nearby ground items; gold drops remain pickups |
| Ctrl+G | Toggle automatic gold pickup |
| I / C | Toggle inventory / character stats independently; gameplay continues |
| H / Reference | Open the searchable game reference; gameplay pauses |
| Escape | Close an overlay or open pause/settings/navigation |
| F5 during play | Write a quick save |
| R | Restart the arena |
| Ctrl+Shift+F2 | Open the combat laboratory |

After ten waves, explore and collect loot for as long as you like, then choose
the next map. Every sixth map is a boss. Defeating it opens another five wave maps and a stronger boss, without resetting the character. Health, mana, equipment and
uncollected loot carry over; [run rules](docs/runs.md) describe initial tuning.
Primary attributes start at zero. Each level after
the first awards two attribute points and one separate skill point. Spend attribute
points with the + buttons in Character; the Skills window spends earned skill
points (nine by level 10). Monster XP advances levels automatically; thresholds
start at 100 XP and each next level requires 100 more. Secondary upgrades cost
one point per rank, up to rank five. Level increases show the reached level and
available points. F3 → Progression adds gold or XP independently, toggles infinite
gold or raises one level with normal awards. STR/DEX/INT are equipment
requirements, not direct combat bonuses.

The laboratory provides stat editors and attack/tick buttons. See the
[scene guide](docs/godot.md) for its controls and fixture limitations.

## Development

```powershell
dotnet test RollForHonor.sln --no-build --no-restore
dotnet run --project tools/RollForHonor.Console --no-build --no-restore -- smoke
```

[Verification instructions](docs/README.md#verification) also cover the actual
Godot test process. CI builds, tests and imports the engine project on pull
requests and pushes to `main`.

| Location | Contents |
| --- | --- |
| `src/` | Domain, Application and Infrastructure projects |
| `godot/` | Scenes, controls, physics and presentation |
| `tests/` | Domain and Application tests |
| `tools/RollForHonor.Console/` | Smoke scenarios, diagnostics, text duel and benchmarks |
| `docs/` | Technical guides and verification instructions |

## Documentation

- [Documentation index and verification](docs/README.md)
- [Combat architecture, rules and result contracts](docs/combat.md)
- [Godot runtime, arena and combat laboratory](docs/godot.md)
- [Game interface, equipment windows and settings](docs/interface.md)
- [Console scenarios, IDE profiles, diagnostics and benchmarks](docs/console.md)

## Copyright and Usage

Copyright © 2026 Ruslan. All rights reserved.

Original project code and assets are proprietary; this is not open-source
software. See [LICENSE](LICENSE) for the usage terms.

Third-party materials retain their own licenses. See
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), including the CC0 notice for
the Quaternius character models.
