# Optional Quaternius character models

These character models integrate with the game's existing actors and can be
enabled or disabled in Settings. Their source links, hashes and supplied license
are retained alongside the adapter code.

The user supplied [this Drive folder](https://drive.google.com/drive/folders/1MIRQXLfTd21HMI5rwOb6Xy0rv0xv1m8b).
Its `License.txt` identifies Quaternius and declares CC0 1.0 Universal. The supplied
license text is retained here; [source-manifest.json](source-manifest.json) records
the exact model source links and SHA-256 digests. Unmodified downloaded originals
are also retained in the project's external LocalDevelopment area.

The selected Ranger, Warrior and Wizard glTF files embed their own buffers and
material images. No other asset pack, retargeted animation library or external
texture dependency was downloaded.

Open `ModelGallery.tscn` and run the current scene to compare models and play
Idle, Run, Attack and Death clips. In the experimental game, the equipped bow,
sword or wand selects Ranger, Warrior or Wizard. Existing actors retain their
combat identity, capsule collision, targeting, physics and attack timing.
Model animations observe movement, admitted launches and defeat; they do not
resolve damage. The model's bundled costume and weapon are cosmetic stand-ins,
not a representation of each equipped item's exact appearance. Boss-specific
weapon/telegraph visuals remain separate.

Settings → Game → Experimental character models toggles the replacement.
Disabling it restores the original primitive body and equipment visuals. Missing
model files leave those originals available. The imported model height is scaled
to the existing actor envelope. Status and exposed-target effects remain attached
to the existing actor.

## Layered actor animation

Gameplay uses independent native animation players with disjoint bone tracks.
The lower layer owns Root/Body, leg and foot tracks; the upper layer owns Hips and
its torso/arm descendants. Run and Idle blend independently from weapon attacks.
An upper skeleton modifier preserves the authored clip's body orientation and
shares aim yaw across abdomen/torso after both layers evaluate.

The model pivot follows actual horizontal velocity while the controller's aim
pivot remains unchanged. Retreating uses reversed Run playback with the hips
facing forward. Step tempo follows world speed divided by the clip's measured
stance-foot speed and model scale. Stopping selects Idle; defeat disables both
layers and plays the original whole-body Death clip once. Model or weapon changes
create fresh layer players while filtered clip resources are shared by model type.

These are adaptations of the supplied forward-run clips. The source pack does
not provide dedicated strafe/backpedal cycles or foot-placement IK.

The staff primary starts Spell1 when charging begins, holds its raised pose and
resumes toward the fire frame on release. A physics-owned release timeline drives
the pose and actual projectile admission, independently of model visibility.
Full/partial power is captured at release; the remaining windup survives saves.
The wizard's upper body additionally aligns its visible forward direction with
the actor's aim after applying the authored pose and movement compensation.
