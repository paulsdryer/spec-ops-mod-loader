# Spec Ops Mod Loader 1.1.1

Source for moderator review of [Nexus Mods entry 72](https://www.nexusmods.com/specopstheline/mods/72?tab=files). See [BUILD.md](BUILD.md) to compile and compare against the release. The game is unnecessary for those checks.

## Changes in 1.1.1

- Combine Field Conditions 1.0.0 with a Squad Flags outfit, My mix, or both. This also covers the External Weapons edition.
- Preserve campaign animations and Konrad textures when applying fitted squad outfits.
- Keep flag textures connected to the correct uniforms in missions with added music events.

## Changes in 1.1.0

Version 1.1.0 includes the squad and headgear fixes from 1.0.23 and 1.0.24. It uses the same mod handling as the tested 1.0.24 build.

- Apply compatible squad outfits over standalone Field Conditions campaigns.
- Keep No Hat for Lugo selected when switching outfits in Squad Replacements Vol. 5.
- Use No Hat with Delta Sewn, Delta Insignia XL, Delta Wear and Delta Insignia.

**Known conflict.** The Vol. 5 Bootleg Spider-Man Walker replacement can pass review but fail during the Atrium merge with Field Conditions. Choose a different Walker look or omit the campaign. Delta Wear passed installation and restore with Azov Squad, No Hat and PlayStation Buttons.

## Changes in 1.0.24

- No Hat for Lugo from Squad Replacements Vol. 5 now works with Field Conditions Delta Sewn, Delta Insignia XL, Delta Wear and Delta Insignia. The loader replaces only the recognized cap mesh. Other campaign edits and fitted squad headgear keep their existing priority.
- Unknown cap edits still trigger the conflict prompt.

## Changes in 1.0.23

- Standalone Field Conditions applies selected squad outfits after the campaign. Only the chosen character assets replace campaign models. Mission scripts and unrelated edits stay in place.
- Squad Replacements Vol. 5 lets you select No Hat for Lugo alongside one squad look, in either order. Changing outfits keeps the separate No Hat choice.

## Changes in 1.0.22

- Fixed the late MP Guns conflict when combining Field Conditions and MP Guns In All Modes (Regular), with or without High Resolution Textures 0.8.9.
- Reuse the 11 existing campaign weapons and keep their Field Conditions mesh materials. Validate the complete 359-object layout and all 136 campaign properties before applying the selected HUD.
- Fixed a second conflict on the Mossberg and other multiplayer meshes when a compatible campaign includes Field Conditions materials and you select Ready or Not weapons. The loader checks the replacement slots against the retail mesh and keeps the campaign socket and material references.

## Changes in 1.0.21

- Recognize Field Conditions campaign packages by their contents, including renamed archives.
- Keep the campaign's object tables and scripts when combining shared missions and SRGame.upk with High Resolution Textures 0.8.9. Apply verified compatible textures before the FPS or No Hat add-on.
- Give selected squad models and their matching textures priority over bundled squad appearances. Keep existing checks for incompatible edits.
- Merge My Mix pause audio when the shared cooked property matches exactly. Verify remapped names and audio objects before installation.
- Keep Field Conditions weapon classes intact when no separate multiplayer or weapon overlay is selected.

## Changes in 1.0.20

- Beta Reclamation 6 now accepts FPS V10 FOV90, No Hat for Lugo (SRGame), or both.
- High Resolution Textures 0.8.9 now accepts the same No Hat variant alongside FPS and My mix.
- Squads with fitted helmets now keep the verified No Hat mesh while the loader clears the original cap attachments.
- Select the original archives in any order. The loader checks the add-on files and the overhaul's object tables, then merges compatible changes into one backed-up SRGame.upk. If another mod changes the same object differently, the conflict prompt remains available.

## Previous texture pack changes

- High Resolution Textures 0.8.9 can now be selected with the original FPS V10 FOV90 archive, My mix, or both.
- Shared missions keep the music sequence objects and apply the texture pack's changes. The loader checks the camera defaults and writes a single startup core.
- Keep using the original archives. Modified copies and conflicting changes may still require review. The texture author's warning about memory use on Roofs still applies.

## Previous variant fixes

- Loose files beside the choices inside Variants now install with the selected option, even when Shared is outside Variants.
- A Game folder around the entire archive no longer makes the loader reject valid variants as duplicate files.
- When Game is beside the choices, it still supplies common files. The selected option takes priority over shared copies. Conflicting copies within one option still require review.

## Existing package support

An overhaul is the base of the staged installation, regardless of selection order. The loader keeps the selected weapon set and MP Guns checked when an overhaul is added. It checks shared exports against retail before applying weapon models, audio, icon pages and compatible script changes. Matching weapon art takes priority. Conflicting changes to the same script or unsupported object tables still stop for review.

MP Guns uses the regular campaign variant. The loader verifies an existing AO2 campaign weapon block before reusing it. Otherwise it imports the verified block, then applies selected multiplayer weapon art where available. It merges campaign loadouts and weapon settings into the staged game and profile files. Unrelated overhaul settings survive the merge.

The loader recognizes additional whole-squad Rangers and Ready or Not archives. Beta Reclamation support includes merging the two Lobby packages and correcting the known stale inline audio and texture offsets when rebuilding its core. A failed stage can be skipped or cancelled before the installation transaction begins.

## Contents

- `loader/nexus/` contains the Windows Forms application, catalog, player guide and release build script. The generated assembly version is 1.0.21.0.
- `loader/nexus/runtime/` contains the 29 Python modules and the retail package list. The distribution ships these modules as plain source.
- `loader/extensions/Supported.tsv`, `loader/Known.txt`, `labels/current/Changes.tsv` and `selector/Squad.ico` supply the other compiler resources.
- `build.py` and `verify.py` are review utilities added for this source package. `SHA256SUMS.txt` lists the SHA-256 of every file inside the original local release ZIP.

## Behavior relevant to review

The launcher verifies the contents of the private SOTL Loader folder at startup and before each bundled Python process. RuntimeIntegrity.cs checks 579 SHA-256 digests from an embedded build resource and rejects unexpected files, additional folders and linked paths. Python runs with bytecode cache writes disabled. This check cannot authenticate the launcher itself or verify third-party mods. The distributed ZIP digest is in RELEASE.sha256.

The loader reads user-selected mod archives and folders. It stages compatible changes, checks for conflicts and backs up managed files for restoration. Applying mods can change files in the game directory and the game profile under Documents.

The launcher starts the bundled Python interpreter in isolated mode for package processing. RAR and 7z support uses a local installation of 7-Zip. The Inno reader handles supported installer data without running the setup program. ReShade support can place a user-supplied DLL in the game directory after a warning. The game can then load that code. A user must separately obtain and trust any such mod.

The Python runtime and standard library come from the official Windows embeddable distribution identified in BUILD.md. The release includes its LICENSE.txt. The source package contains no game installation, third-party mod downloads or compiled runtime.

