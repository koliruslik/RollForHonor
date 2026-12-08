# Visual studies

[Back to technical documentation](README.md)

The three card directions are also available on real game items under
**Settings → Item card style**. Armory is the selected default; Apply saves the
choice and updates existing cards. The gallery below still uses illustrative
values and models. The current capsule character is the selected gameplay direction.

Open one of these scenes in Godot .NET and press **F6**:

| Scene | Comparison |
| --- | --- |
| `godot/Diagnostics/VisualStudy/ItemCards.tscn` | Fifteen sample cards: five rarities in parchment field notes, a restrained armory and an ornamental reliquary |
| `godot/Diagnostics/VisualStudy/Equipment.tscn` | Eight original equipment models in inventory turntables and a shared world display |
| `godot/Diagnostics/VisualStudy/Characters.tscn` | Current capsule, jointed armored wanderer, numbered d6 and twenty-faced d20 |

The navigation buttons switch galleries. English/Ukrainian switching applies
only to this study and does not write game preferences. Character buttons
select idle, walking/rolling or attack motion; another button stops the overview
rotation. These are presentation experiments: the warrior uses procedural joint
motion, without a skeletal rig or imported animation clips. The dice roll in
place and do not simulate physical contact with terrain.

All models are original procedural geometry with flat material colors. Inventory
and world examples reuse the same model builder. Card values, requirements and
names are illustrative; they are not generated loot or proposed balance.
The rarities in this sheet identify the card treatment, independently of the
sample item's grammatical gender.

The gameplay character, collisions, attack timings, item definitions and existing
inventory presentation remain independent of these studies. Integrating a chosen
direction requires mapping real base IDs to visuals, replacing sample values
with the existing item presentation, supporting affix ranges and scrolling,
and testing animation independently of authoritative combat delivery.

The Windows export preset excludes `Diagnostics/VisualStudy/*`. The galleries
are development scenes and do not appear in the game menu. Avoid running one
SubViewport per bag item in a production inventory: bake static previews from
the shared model, reserving a live viewport for the selected item.
