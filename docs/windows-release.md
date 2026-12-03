# Windows release export

[Back to technical documentation](README.md)

The Windows preset is stored in `godot/export_presets.cfg`. Godot loads it when
the project opens. If the preset must be recreated, use **Project → Export →
Add → Windows Desktop** and enter the following values.

## First release settings

| Setting | Value |
| --- | --- |
| Export path | `../../Exports/v0.1/Roll For Honor.exe` |
| Custom template: Debug / Release | Both empty; use installed .NET export templates matching the editor |
| Export console wrapper | No |
| Embed PCK | On |
| Architecture | x86_64 |
| S3TC BPTC | On |
| ETC2 ASTC | Off |
| Shader baker | Off |
| Code signing | Off |
| Modify resources | On |
| Icon | `res://icon-release-v1.png` |
| Console wrapper icon | Empty |
| Icon interpolation | Lanczos |
| File version | `0.1.0.0` |
| Product version | `0.1.0.0` |
| Company name | `Ruslan Kolisnychenko` |
| Product name | `Roll For Honor` |
| File description | `Roll For Honor — fantasy action game prototype` |
| Copyright | `Copyright © 2026 Ruslan Kolisnychenko. All rights reserved.` |
| Trademarks | Empty |
| ANGLE / D3D12 export | Auto / Auto |
| D3D12 Agility SDK multiarch | On |
| Patches: enabled | Off |
| .NET Include Scripts Content | Off |
| .NET Include Debug Symbols | On |
| .NET Embed Build Outputs | On |
| Resource selection | Export all resources |
| Non-resource inclusion filter | `*.json` |

The copyright entry above preserves the full agreed notice. The screenshot's
copyright field is horizontally clipped. Debug symbols are retained from this
test-release configuration; they do not require enabling **Export With Debug**.

Choose **Export Project**, disable **Export With Debug**, and export into an
empty destination. Distribute the complete export folder as
`RollForHonor-v0.1.0-alpha-windows-x64.zip`. Test the extracted archive outside
the editor before attaching it to a GitHub pre-release with tag `v0.1.0-alpha`.
Embedding PCK alone does not establish that a C# export is a single-file build.

## Performance check before sharing

Release exports disable the F3 admin panel by default. To enable it explicitly
for a test session, launch from PowerShell with
`& '.\Roll For Honor.exe' -- --admin`. Debug builds retain normal F3 access.

Open **Benchmark** in the title menu. See [the in-game benchmark](benchmark.md)
for workload, measurements, local reports and interpretation limits.
