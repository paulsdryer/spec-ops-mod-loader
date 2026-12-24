SPEC OPS MOD LOADER
Spec Ops: The Line for Windows  |  Version 1.1.1

KNOWN CONFLICT

The Vol. 5 Bootleg Spider-Man Walker replacement can fail during the
Atrium merge with Field Conditions. Choose another Walker look or
omit the campaign. Azov Squad worked with Delta Wear in testing.

INSTALL

1. Use the Windows PC version of the game. Start it once, then close it.
   A clean installation gives the loader a reliable starting point.
2. In Steam, right-click Spec Ops: The Line and choose Manage > Browse local files.
   Extract this ZIP into the folder that contains Binaries and SRGame.

   SpecOps_TheLine\
       Binaries\
       SRGame\
       SOTL Loader\
       Spec Ops Mod Loader.exe
       README - Spec Ops Mod Loader.txt

3. Open Spec Ops Mod Loader.exe from that folder. Keep the SOTL Loader
   folder beside it. No separate Python installation or online account is needed.

To update, close the game and loader. Move the old SOTL Loader folder
outside the game folder. Extract the entire new ZIP into the game folder.
Replace the loader EXE and guide when prompted. Keep your mod
archives and backups. Reopen the loader and check your full selection.

Keep mods in a separate Mods folder. At startup and before launching a
bundled tool, the loader checks all 579 files under SOTL Loader against
SHA-256 hashes inside its EXE. If a file is missing, changed or unexpected,
the loader stops. Move that folder aside and extract a fresh copy of the
entire ZIP from a trusted source. These checks cover the bundled files
only. Always verify the source of your loader download and separate mods.

USE

Drag a mod onto the window or use Add files or Add folder. You can also put
mod archives in a Mods folder beside the EXE and click Refresh. A new library
starts empty. Download your mods separately and keep their files available.

For a mod with variant folders, choose one option. For example, choosing
Black in a ZIP with Black, Tan and Shared installs Black and Shared.
Loose files beside the choices are included too. The selected option wins
when it replaces a shared file. Select another option to switch. Reinstall
the selection once to apply the change to a previously installed mod.

Pack authors can use Shared, Shared Files, Common, Common Files, Base Files
or Required Files alongside the choices. An outer folder is fine. Without
a shared folder, separate folders that target different files stay together.
Keep just one copy per destination within each option and the shared files.

A Game folder can wrap the whole archive. For example, a ZIP can contain
Game/Variants/Black, Game/Variants/Tan and Game/Shared. If you select Tan,
the loader includes Game/Shared and loose files directly in Game/Variants.
You do not need to select a separate entry for those files.

If an import is marked Unavailable, reconnect its drive or return the file
to its original location, then click Refresh. To remove an inactive entry,
right-click it and choose Forget imported file. This leaves the source intact.
Refresh remembers selected variants while a drive is disconnected.
If a selected pack goes offline, choosing a different weapon set or another
outfit for the same slot still clears the previous choice for recognized packs.
If a pack is offline when the loader opens, this requires a saved file hash
that identifies the installed pack in the catalog.
If you see a previous version, the source changed or the loader cannot
verify an older installation. Your installed files remain active. Check
your source, click Refresh and reselect the version you want to use.
If the library cannot be saved, close other programs using Library.txt
and retry. If Restore succeeds with a locked selection record, release
the lock on Installed.txt and click Refresh to clear the old selection. Check your choices after Refresh. Empty imports stay
unchecked. Review counts identical copies with the same variant and
destinations once. Files with different destinations are kept separately.

Finish editing mod files before selecting them. Click Refresh after edits. If a source changes or goes
offline during installation, skip that mod or cancel and click Refresh.
The free space estimate counts an included weapon preset only once.

Select the entire set you want active. Click Install selected, review the
list and confirm. Wait for verification, then launch the game normally.
For model or weapon changes, load a fresh checkpoint.

To change one mod, keep the others checked. Unselect all clears pending
selections without changing installed files. Restore returns managed files
to their backed-up state. Once a mod releases a settings file, later
edits to it are preserved through other switches and Restore.

Fast Launch accepts the verified original splash and can replace a
loader-managed splash when its original backup is available. The loader
checks the original backups again before removing returned movies or
the splash. If it reports missing or damaged backup records,
keep the entire backup folder and locate any moved files before retrying.

SHARED PACKAGES

Two checked mods can still conflict. Review shows which choices overlap
and lets you choose a mod to skip before the game files change.

Select one overhaul, one primary weapon pack and your squad looks in
any order. MP Guns In All Modes is a separate option. The loader stages
the overhaul first, applies compatible models, weapon art, sounds and
labels, then combines the campaign loadouts and controller icons.
The overhaul keeps unrelated missions, difficulty and co-op settings.

Imported squads can carry separate storm gear for Walker, Adams and
Lugo in Chapters 1 and 9. The loader checks the attachments against
the original characters before combining them with an overhaul.

MP Guns uses the regular third-person campaign option. AO2 already
contains these weapon classes. Compatible selections reuse them.
Start from a fresh checkpoint to check pickups and enemy loadouts.
If two scripts or object tables cannot be combined, review the conflict
and skip one of the listed mods or cancel the installation.

AO2 Filters, My mix and No Hat for Lugo can share SRGame.upk. Add the
original mod archives and select them together. The loader merges the
compatible changes into a single core and keeps separate music maps in DLC1.

Beta Reclamation 6 and High Resolution Textures 0.8.9 can each use FPS
V10 FOV90 and No Hat for Lugo (SRGame), separately or together. Choose
the No Hat variant from Squad Replacements Vol 5. Use the original archives.

Standalone Field Conditions also supports separate squad looks.
In Squad Replacements Vol. 5 you can check No Hat for Lugo (SRGame)
and one outfit option in either order.

Field Conditions campaign packs with High Resolution Textures 0.8.9
keep their gameplay and mission events. Selected squad models take
priority over the campaign's outfits. Other compatible textures stay
in place. Use one campaign build at a time. These packs include weapons.

When combining Field Conditions (with or without the texture pack)
with MP Guns In All Modes, the loader recognizes the Field Conditions
mesh materials and reuses the 11 campaign weapons. It checks the
weapon references before installing. Choose one campaign build.
For compatible campaigns with Ready or Not weapons, it also maps
retail multiplayer mesh slots to the correct campaign materials.

High Resolution Textures 0.8.9 also supports My mix and FPS V10 FOV90
together. Use the original archives. Shared missions keep their music
events and high-resolution textures. The FPS camera can reset on Roofs.
If it does, restart Chapter 5 from the first checkpoint.
One compatible weapon pack can also add its HUD icons to the shared core.

When the loader identifies the source of a conflict, the Skip list shows
the affected mods. Cancel leaves the current installation in place.
Unsupported additions and incompatible edits to the same object can
still require a choice. Keep the originals for reinstallation.

COMPATIBILITY

Use 64-bit Windows 10 or 11 with .NET Framework 4.8 and write access to the
game folder. ZIP files work directly. RAR and 7Z archives need 7-Zip in its
usual Program Files location. An extracted folder is another option.

Choose one full overhaul and one look per squad member. A whole-squad look
already occupies all three slots. Use one primary weapon set. The loader
checks compatible edits inside shared packages. If two mods need different
versions of the same object, choose one to skip or cancel and review.
Keep extra free space for staging and backups, especially with large packs.

With the separate RON outfit downloads, select RON Officers - Squad or
mix Judge (Walker), King (Adams) and Gurney (Lugo) with other looks.
Selecting a matching catalog outfit clears any outfit using the same
slot. A squad ZIP counts as one choice for all three slots. The outfits
work with the original weapons or a separate weapon set. Leave the old
Officers v1.2 bundle unchecked when using the new outfits. The Ranger
helmet set gives Judge and King black helmets and Gurney an olive one.
Use the loader for helmeted Gurney so the original cap stays hidden.

RON Officers v1.2 already includes the RON weapons. You can leave both
checked. Shared data installs once. If a separate weapon pack changes the
same supported weapon mesh, texture or sound bank as a squad bundle, that
weapon pack takes priority. Other compatible edits stay in place. For
example, Ten Hammers leaves the RON pistols, SMGs and shotguns in place
when paired with Officers.

Salem Rios Lugo - DLC1 fills the three squad slots. It can share mission
packages with My mix and use a separate weapon pack. The original Squad 4K
and Weapons 4K packs fill in textures that replacements leave unchanged.
An install that skips a mod leaves that mod out of the active set.

Supported layouts include game packages, specific game and profile settings,
localization, movies, controller prompts and compatible ReShade presets.
Only install trusted mods. The game loads ReShade DLLs at startup. Custom
installer scripts, split archives and arbitrary package edits are unsupported.
Some conversions require an exact mod version and verified game originals.
The loader cannot remove the game's 32-bit memory limit. The author of
High Resolution Textures 0.8.9 reports crashes near the end of Roofs.

LIBRARY AND SELECTION WARNINGS

If the loader cannot read Installed.txt or InstalledTargets.tsv, it pauses
installation. Close the program holding the file, click Refresh and review
your selections. If you opened the loader during the lock, Refresh restores
your installed selections and keeps the changes you made while waiting.
A newly selected outfit or weapon pack replaces the old one. Unselect all
clears the pending selection and prevents automatic reselection.

If another loader window changes the installed setup during Review or staging,
click Refresh and check the current choices before you try again. The same
check protects Restore. When an import is forgotten in one window, Refresh
updates the others. Forget leaves the original mod files on your computer.

If Library.txt is locked, the loader can show imports from the last successful
scan stored in Library.lastgood.txt. Close the program holding the file and
click Refresh to save new imports. Repair any invalid lines shown in the
status message. While a line is invalid, the recovery copy keeps earlier
valid imports alongside new ones. Use Forget to remove an import from
both lists. A valid empty list clears inactive imports from recovery.

Keep this window open until Refresh saves any new imports. Reconnect offline
sources and refresh again. If the backup is busy, the latest list is kept in
Library.lastgood.txt.pending until a refresh can update the regular backup.

If Library.txt is missing, the loader tries to restore the last saved list.
It can also reconnect verified installed imports after a library lock.
Keep the original mod files where you imported them. If Forget reports a
locked library or fallback, close the program using that file and retry.

If you skip an installed mod after Review, confirm its deactivation or cancel
to keep the current setup. If Installed.txt or InstalledTargets.tsv is locked,
release it and click Refresh before installing.
If the full selection cannot be verified, check every mod you want to keep.
Installing a new selection removes any active mods you leave out.

RECOVERY AND REMOVAL

Keep the game closed during installation and restore. After an interrupted
install, reopen the loader and use Restore before applying a new selection.
Keep your original files and backups until restoration succeeds.

The loader stores its library and staging data in %LOCALAPPDATA%\SpecOps Loader.
Backups normally live in %LOCALAPPDATA%\SpecOps Squad Backups. On another
drive, look for .SpecOps Loader Backups in the game folder. Keep the game
at the same path until you restore.

To remove the loader, click Restore first. After verification, close the
loader and remove its EXE, the SOTL Loader folder and this guide.

RUNTIME

Includes a private Windows x64 runtime based on the Python Software Foundation's
CPython 3.13.13 embeddable distribution. The standard library was unpacked,
the module search path was restricted to bundled folders and unused native
components were omitted. See SOTL Loader\Python\LICENSE.txt for license terms.
OpenSSL 3.0.19, copyright 1998-2026 The OpenSSL Authors, is included for hashing.
This is an unofficial community utility. Game and mod assets are supplied
by the player.
