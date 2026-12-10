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

## Automated builds and releases

The workflows use .NET 8 and Godot 4.7.2 with matching .NET export templates.
They export the existing **Windows Desktop** preset on a Windows runner. The
whole export folder is packaged, including any companion runtime files.

| Trigger | Workflow | Result |
| --- | --- | --- |
| Successful `CI` after a push to `main` | `cd.yml` | Windows x64 Release ZIP and SHA-256 checksum in Actions artifacts, retained for 14 days |
| **Actions → CD → Run workflow** | `cd.yml` | The same package for the selected branch or tag |
| Push a version tag such as `v0.1.1-alpha` | `release.yml` | Full CI for the tagged source, Windows package, then a GitHub Release with ZIP and checksum |

Automatic CD checks out the exact commit that passed CI, even if `main` has
advanced meanwhile. Manual CD runs Release .NET tests and the export/startup
check; it does not independently run the full native test suite. Release calls
the existing CI workflow before invoking the same CD build job. Failed checks
prevent subsequent publication. CI runs from pull requests do not trigger CD.

`tools/export_windows.ps1` imports and exports the game, adds `LICENSE.txt` and
`build-info.json`, creates the ZIP, extracts it into a separate directory and
starts that extracted executable headlessly for ten frames. A second launch with
`-- --verify-export-models` creates six animated benchmark actors and checks the
stone golem mesh, skeleton and animations. Its explicit success marker is required;
a title-screen launch alone cannot pass model verification. Both launches use an
isolated roaming/cache profile, so existing settings and .NET cache cannot mask
missing dependencies. A nonzero exit or timeout fails any stage; engine errors
also fail export, startup and model verification. Import
uses Godot's exit status because a clean model import can report empty mesh
surfaces while successfully producing resources; those diagnostics remain in
the logs and produce a script warning. This is a startup check;
playtesting the rendered game is still required. Export/startup logs are uploaded
as a separate Actions artifact, including when packaging fails.

Build artifacts use `RollForHonor-build-<commit>-windows-x64.zip`; tagged builds
use `RollForHonor-<tag>-windows-x64.zip`. The `.zip.sha256` file verifies the
archive. Tags containing a prerelease suffix create a GitHub **pre-release**;
plain tags such as `v0.1.1` create a regular release. Release notes are generated
by GitHub. The source preset continues to own executable version metadata;
the tag names the package and does not rewrite `export_presets.cfg`.

After merging these workflows and the intended game changes into `main`, tag
the commit to publish:

```powershell
git switch main
git pull --ff-only
git tag v0.1.1-alpha
git push origin v0.1.1-alpha
```

Choose a new version that does not already exist. Only push the tag when the
release is intended: this starts publication automatically. An existing release
is not overwritten by rerunning the workflow. Ordinary CD runs only upload
Actions artifacts. No personal token is required; the publish job alone receives
`contents: write` through the built-in `GITHUB_TOKEN`. Repository or organization
policies must allow Actions and that permission.

For local packaging, first build the solution in Release and install matching
.NET export templates, then run PowerShell 7 from the repository root:

```powershell
dotnet build RollForHonor.sln --configuration Release
./tools/export_windows.ps1 -BuildLabel local -Commit (git rev-parse HEAD)
```

The default output is `artifacts/package/`. Supply `-GodotExecutable` when
`godot` is not on `PATH`, and `-OutputDirectory` to select a fresh destination.
Local packaging uses the current files; its commit field identifies the base
commit and does not certify a clean worktree.

## Performance check before sharing

Release exports disable the F3 admin panel by default. To enable it explicitly
for a test session, launch from PowerShell with
`& '.\Roll For Honor.exe' -- --admin`. Debug builds retain normal F3 access.

Open **Benchmark** in the title menu. See [the in-game benchmark](benchmark.md)
for workload, measurements, local reports and interpretation limits.
