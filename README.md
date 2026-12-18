# Spec Ops Mod Loader 1.0.2

Source for moderator review of [Nexus Mods entry 72](https://www.nexusmods.com/specopstheline/mods/72?tab=files). See [BUILD.md](BUILD.md) to compile and compare against the release. The game is unnecessary for those checks.

## Contents

- `loader/nexus/` contains the Windows Forms application, catalog, player guide and release build script. The generated assembly version is 1.0.2.0.
- `loader/nexus/runtime/` contains the 29 Python modules and the retail package list. The distribution ships these modules as plain source.
- `loader/extensions/Supported.tsv`, `loader/Known.txt`, `labels/current/Changes.tsv` and `selector/Squad.ico` supply the other compiler resources.
- `build.py` and `verify.py` are review utilities added for this source package. `SHA256SUMS.txt` lists the SHA-256 of every file inside the original local release ZIP.

## Behavior relevant to review

The launcher verifies the contents of the private SOTL Loader folder at startup and before each bundled Python process. RuntimeIntegrity.cs checks 579 SHA-256 digests from an embedded build resource and rejects unexpected files, additional folders and linked paths. Python runs with bytecode cache writes disabled. This check cannot authenticate the launcher itself or verify third-party mods. The distributed ZIP digest is in RELEASE.sha256.

The loader reads user-selected mod archives and folders. It stages compatible changes, checks for conflicts and backs up managed files for restoration. Applying mods can change files in the game directory and the game profile under Documents.

The launcher starts the bundled Python interpreter in isolated mode for package processing. RAR and 7z support uses a local installation of 7-Zip. The Inno reader handles supported installer data without running the setup program. ReShade support can place a user-supplied DLL in the game directory after a warning. The game can then load that code. A user must separately obtain and trust any such mod.

The Python runtime and standard library come from the official Windows embeddable distribution identified in BUILD.md. The release includes its LICENSE.txt. The source package contains no game installation, third-party mod downloads or compiled runtime.

