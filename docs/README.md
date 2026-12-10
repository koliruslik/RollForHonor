# Technical documentation

[Back to project overview](../README.md)

| Guide | Read it for |
| --- | --- |
| [Map runs and enemies](runs.md) | Five wave maps, route choices, enemy equipment, relative loot bonuses and the boss |
| [Saving and loading](saving.md) | Independent map-entry autosaves and exact-moment manual saves |
| [Performance benchmark](benchmark.md) | Combat profiles, performance guards and local logical-processor telemetry |
| [Windows release](windows-release.md) | Saved first-release export settings and packaging |
| [First alpha acceptance](release-readiness.md) | Release checks and the boundary between a playable alpha and coursework acceptance |
| [Visual studies](visual-studies.md) | Isolated item-card, equipment-model and animated-character comparisons |
| [Character stats](stats.md) | Base definitions, modifier stacking, runtime ownership and combat projection |
| [Items and affixes](items.md) | Rarity rules, immutable items, weighted procedural generation and stat inputs |
| [Equipment](equipment.md) | Slot rules, ownership, atomic equip/unequip and non-equipment stat inputs |
| [Rewards and gold](rewards.md) | Independent loot-group rolls, captured amounts, wallet ownership and world collection |
| [Live loot tables](loot-tables.md) | Per-monster probabilities, base stats and every affix tier, generated from runtime JSON |
| [Game interface](interface.md) | Screens, HUD, inventory, searchable reference, shared explanations and Ukrainian localization |
| [Combat](combat.md) | Layer responsibilities, calculation order, damage/defense rules, launch/contact contracts and returned facts |
| [Godot](godot.md) | Runtime composition, arena controls, physical delivery, editable laboratory, vampirism and periodic rounds |
| [Console](console.md) | Smoke scenarios, diagnostic views/JSONL, IDE launch profiles, text duel and benchmark interpretation |

These guides describe current behavior and fixture limitations. Planned features
are identified explicitly; project history is not used as setup instructions.

## Verification

Run commands from the repository root. Install .NET 8 SDK; engine checks also
require Godot 4.7.2 .NET. In the commands below, `godot` means that executable
on PATH; substitute its actual path/name if needed.

```powershell
dotnet restore RollForHonor.sln
dotnet build RollForHonor.sln --configuration Debug --no-restore
dotnet test RollForHonor.sln --configuration Debug --no-build --no-restore
dotnet run --project tools/RollForHonor.Console --configuration Debug --no-build --no-restore -- smoke
godot --headless --editor --path godot --quit
godot --headless --path godot --language en --run-tests --quit-on-finish
```

The .NET test command runs the Domain and Application suites. It does not start
Godot: engine tests require the final command above. Build Debug before using
the runtime test flags. Normal game startup does not run tests automatically.
Native test runs redirect the default presentation-preference store to a fresh
process-local temporary file. Player settings cannot change test defaults, and
test settings do not overwrite the player's presentation configuration.
An explicitly supplied preference path is still honored for persistence tests.
Existing text assertions run in English; localization tests temporarily select
Ukrainian to verify native labels, reference search, authored coverage and numeric facts.
The [CI workflow](../.github/workflows/ci.yaml) performs these same stages.

`dotnet build RollForHonor.sln --configuration Release --no-restore` builds every
project, including the Godot assembly, in Release. Native test discovery uses
the Debug assembly and is excluded from Release by its existing compile guard.

| Coverage | Sources |
| --- | --- |
| Calculation rules and immutable contracts | [Domain tests](../tests/RollForHonor.Domain.Tests) |
| Initiation, contacts, adapter commits and ticks | [Application tests](../tests/RollForHonor.Application.Tests) |
| Engine composition, workbench, melee and arena physics | [Godot tests](../godot/tests) |

For focused .NET cases, use `--filter FullyQualifiedName~AttackContactTests` or
the relevant test-class name. Console scenarios supplement automated tests.

## Diagnostic test output

Detailed xUnit combat output is opt-in through `RFH_COMBAT_DIAGNOSTICS=1` or
`true`; it is off by default in CI. This switch does not enable runtime Godot
logging or configure console demo providers. See [diagnostics](console.md#detailed-combat-diagnostics)
for runtime views, filters and JSONL.
