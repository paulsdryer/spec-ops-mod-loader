SPEC OPS MOD LOADER
Spec Ops: The Line for Windows  |  Version 1.0.2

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

Select the entire set you want active. Click Install selected, review the
list and confirm. Wait for verification, then launch the game normally.
For model or weapon changes, load a fresh checkpoint.

To change one mod, keep the others checked. Unselect all clears pending
selections without changing installed files. Restore returns managed files
to their state before the first managed installation.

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
