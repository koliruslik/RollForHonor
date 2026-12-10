# Release verification

[Back to technical documentation](README.md)

Roll For Honor supports repeated cycles of five ten-wave maps and a boss.
Character progression, equipment and uncollected rewards continue between maps
and cycles within the same session. A fresh run starts with one Common weapon.

## Automated checks

- Build the solution and run the Domain and Application suites.
- Check the generated loot reference and import the Godot project.
- Run the native Godot suite, including snapshot compatibility, reward admission,
  wave transitions, combatant retirement and interface presentation.
- Export into a fresh Windows x64 directory and extract the resulting archive.
- Run the extracted executable with an isolated profile. Require the exported
  model check to load six animated actors and the stone golem's mesh, skeleton
  and animations. Record the package SHA-256 and source commit.

CI verifies pull requests and main. CD exports the verified main commit.
Version tags run the verification and packaging jobs before publishing a
GitHub Release with the Windows archive and checksum.
See [Windows packaging](windows-release.md) for the exact commands.

## Interactive checks

Inspect Ukrainian and English menus, save cards, the route graph, inventory,
character stats, skills and upgrade windows. Exercise long descriptions,
scrolling, comparison cards and pause settings.

Run the extracted game outside the editor: choose a weapon, fight, equip an
item, save, quit, restart, load, change maps and restart after defeat. Check
boss attacks and continuation into the next cycle. Fresh runs with all three
weapons provide balance and usability feedback beyond automated contracts.

Measure performance on the intended hardware in the agreed control encounter.
Record build, resolution, rendering method and settings alongside the report.
The built-in benchmark supplies a separate reproducible workload.

## Coursework materials

The technical specification, explanatory note, program listing and defense
presentation are separate coursework documents. Keep their version references
consistent with the published source and release. Record acceptance runs and
performance measurements as they are completed.
