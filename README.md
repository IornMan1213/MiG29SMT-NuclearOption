# MiG-29SMT for Nuclear Option

[![Latest release](https://img.shields.io/github/v/release/IornMan1213/MiG29SMT-NuclearOption?include_prereleases&label=release)](https://github.com/IornMan1213/MiG29SMT-NuclearOption/releases)
[![Downloads](https://img.shields.io/github/downloads/IornMan1213/MiG29SMT-NuclearOption/total?label=downloads)](https://github.com/IornMan1213/MiG29SMT-NuclearOption/releases)
[![Nuclear Option 0.35](https://img.shields.io/badge/Nuclear%20Option-0.35%20Cold%20Front-red)](https://store.steampowered.com/app/2168680/Nuclear_Option/)
[![Blueprinter 2.2.0+](https://img.shields.io/badge/Blueprinter-2.2.0%2B-orange)](https://github.com/nikkorap/NOBlueprinter-Releases)
[![Licence: code MIT, model CC BY-NC-SA 4.0](https://img.shields.io/badge/licence-MIT%20%2B%20CC%20BY--NC--SA%204.0-blue)](#licence)

A flyable **MiG-29SMT (9.19)**, the modernised Fulcrum, for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/):
an all-glass cockpit, the R-77, laser-guided and anti-radiation strike weapons, more fuel in the dorsal spine, and everything the
[MiG-29 Fulcrum mod](https://github.com/IornMan1213/MiG29-NuclearOption) has. It is a separate jet and installs beside the Fulcrum.

**[Download](https://github.com/IornMan1213/MiG29SMT-NuclearOption/releases/latest) · [Changelog](CHANGELOG.md) · [Report an issue](https://github.com/IornMan1213/MiG29SMT-NuclearOption/issues/new/choose) · [MiG-29 Fulcrum mod](https://github.com/IornMan1213/MiG29-NuclearOption)**

![The MiG-29SMT in BDF Steel 41](docs/img/smt_preview.jpg)

**0.3.1**: the start-up runs on all three screens with the SMT's own wireframe, plus fixes to the nose-gear bay and doors, the
boarding ladder, the louvres, the flight display, the HUD engine readouts and the night panel light. See the [changelog](CHANGELOG.md).

## New in 0.3.0

Ready for Nuclear Option 0.35 (Cold Front), plus:

- **The MiG-29 damage model**: it breaks apart as a MiG-29, with its own parts, fitted hitboxes and structure at the breaks
- **MFD pages**: Ctrl+[ steps the left screen through flight, RADAR and MAP; Ctrl+] steps the right through engines, ENG FUEL and DAMAGE
- **TV seeker** picture for [Taiga Arsenal](https://github.com/IornMan1213/TaigaArsenal-NuclearOption)'s Kh-29T and KAB-500Kr, and an **R-77 cue** for how long to keep the radar on
- Everything new on the Fulcrum: **IRST and helmet sight** (Ctrl+H), HUD readouts, gunsight, bombing cue, BEAM cue, radar warning
  tones, shock diamonds, overwing louvres, a ladder and covers when parked, **worn liveries**, Taiga presets, Russian text
- The SMT's own cold start and loading screens; the spine tank holds its 4,460 kg

The full list is in the [changelog](CHANGELOG.md).

## Install

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx) into the Nuclear Option folder.
2. Install [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) 2.2.0 or newer into `BepInEx/plugins`.
3. Install the SMT with a mod manager that uses [NOMNOM](https://github.com/KopterBuzz/NOMNOM) (NOMM, for example; it is listed as
   **MiG-29SMT**), or by hand: download `MiG-29SMT-Mod_x.y.z.zip` from the
   [latest release](https://github.com/IornMan1213/MiG29SMT-NuclearOption/releases/latest) and put everything in it in
   `BepInEx/plugins/MiG-29SMT/`. Delete any older `MiG-29SMT_*.nobp` first.

`MiG29SMTInstruments.dll` draws the cockpit screens, feeds the drop tanks and drives the brake chute, intake doors, nozzles and the
features above. The SMT and the Fulcrum can be installed together: each has its own aircraft, weapons, plugin and folder. Every
player in a multiplayer server needs the same version.

Optional: [NO Mirrors](https://github.com/IornMan1213/NuclearOption-Mirrors) makes the three rear-view mirrors reflect, and
[Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager) (F1 in game) changes the mod's settings and keys.

**On Linux**, the game runs natively since 0.35: set its Steam launch options to `./run_bepinex.sh %command%`.

[mod/README.md](mod/README.md) has the full feature list, the cockpit screens and troubleshooting.
**Weapon modders:** [WEAPON_MODS.md](WEAPON_MODS.md) has the SMT's aircraft key, hardpoint sets and pylon clearances.

## What makes it an SMT

| | |
|---|---|
| **Glass cockpit** | Three large colour displays (flight display; tactical display with stores; radar warning, signature, engines and systems) with extra pages, an up-front control panel whose keys light up with flight events, and standby instruments. |
| **Strike** | Kh-29L and KAB-500L home on the laser spot of a target the SMT (or a friendly designator) lases; the Kh-31P homes on radars at over Mach 3. Presets for precision strike and SEAD. |
| **R-77 (RVV-AE)** | Active radar missile on AKU-170 launchers; the default loadout is four R-77 and two R-73. |
| **Dorsal spine** | The raised spine behind the canopy holds the extra tank: 4,460 kg of internal fuel against the 9.12's 3,690 kg. |
| **Signature** | Radar size 0.15 clean (the 9.12's 0.2, less for the SMT's radar-absorbent treatment), rank 3, $90 M. |
| **Liveries** | BDF Steel 41 and BDF Digital 68, PALA Digital Sand 402 and PALA Ash 427, each with a weathered version and offered only at its side's airbases. |

![The MiG-29SMT banking](assets/loading/loading_mig29_bank.png)

## Liveries on the Steam Workshop

The SMT's own VKS Grey 26 and Dark Grey 52, for either side, made with Shockfront's official livery kit. Subscribe to the ones you
want and they appear in the MiG-29SMT's livery list:

- [SMT VKS Grey 26](https://steamcommunity.com/sharedfiles/filedetails/?id=3836426901)
- [SMT Dark Grey 52](https://steamcommunity.com/sharedfiles/filedetails/?id=3836427583)

[liveries/README.md](liveries/README.md) shows how to make your own with the official kit.

## Building from source

The Sketchfab model and the game's assemblies are **not** in this repository. You need Nuclear Option, the
[Blueprinter Editor](https://github.com/nikkorap) project, Blender 4.2 or newer, Python 3 with `numpy` and `Pillow`, the .NET SDK,
and the [MiG-29 model by bohmerang](https://sketchfab.com/3d-models/mig-29-fighter-jet-free-0a21787096244220b246ec8747e7b09c)
(free download).

- **Unity:** game 0.35 runs on Unity 6000.3.28f1; [tools/unity6/README.md](tools/unity6/README.md) sets up a Unity 6 Blueprinter
  project. The older Unity 2022.3.62f2 project still builds: the plugin fills in what 0.35 changed when the jet loads.
- **Steps:**
  1. Export the model: `blender -b MiG-29.blend --python blender/export_mig29.py -- <project>/MiG29SMTSource`
  2. Prepare the textures: `python tools/prepare_textures.py <sketchfab>/textures <project>/MiG29SMTSource`
  3. Build: `./tools/build_mig29.ps1 -Project <project>` (PowerShell). It copies `unity/MiG29Tools` into the project, generates the
     missiles, flight model, liveries and cockpit, and writes the `.nobp` and `MiG29SMTInstruments.dll` to `<project>/MiG29SMTBuild/`.
  4. `-Release -Note "..."` also backs the build up to a `builds` branch; `python tools/gh_release.py <version>` publishes it.
- **On Linux:** run `tools/setup_linux.sh [<project>]` once (apt, dnf or pacman), then build with
  `pwsh tools/build_mig29.ps1 -Project <project>`.

<details>
<summary>More build notes</summary>

- Without the Windows fonts the texture scripts fall back to Liberation Sans and DejaVu Sans Condensed. For byte-identical textures,
  copy `arial.ttf`, `arialbd.ttf` and `bahnschrift.ttf` into `~/.local/share/fonts`.
- `python tools/cockpit_atlas.py <project>/MiG29SMTSource` and
  `blender -b --python blender/cockpit_build.py -- <project>/MiG29SMTSource <preview dir>` rebuild just the cockpit and render previews.
- `python tools/fm_sim.py` checks flight-model changes offline from `tools/fm_config.json` and the part data in
  `tools/aero_reference.json`.

</details>

### Repository layout
| Path | What it is |
|---|---|
| `unity/MiG29Tools/` | Unity editor scripts that build the mod inside the [Blueprinter Editor](https://github.com/nikkorap) project: they clone the KR-67 Ifrit, swap in the MiG model (with the SMT's dorsal spine, `tools/smt_hump.py`), split it into the game's damage parts, and set up the flight model, weapons, canopy, gear doors, displays, liveries and loading screens |
| `unity/MiG29Instruments/` | The BepInEx plugin that drives the cockpit instruments from the live aircraft (`dotnet build`, against the installed game; `MiG29Tools/MiG29InstrumentMath.cs` is shared with the editor preview); it also draws the glass-cockpit screens (`Pfd.cs`, `Widgets.cs`) |
| `liveries/` | Making liveries with Shockfront's official kit: the guide, the MiG builder for the kit (`MiG29LiveryBuilder.cs`) and the texture templates (`tools/livery_template.py`) |
| `tools/` | The headless build (`build_mig29.ps1`), the offline flight-model simulator (`fm_sim.py` + `fm_config.json`), the procedural missile, launcher and drop-tank generator (`missile_gen.py`), and the cockpit texture generator (`cockpit_atlas.py`: gauge faces, switch panels, caution lights) |
| `blender/` | The model export (`export_mig29.py`), the procedural cockpit (`cockpit_build.py`, fitted to the airframe), the loading-screen and showcase renders, and the measurement scripts used while fitting parts |
| `assets/loading/` | Loading screens (model renders over game terrain) |
| `cockpit/` | Optional, not in the repository: your own Cockpit Editor layout, decals, screens and MFD pages. The build applies them when the folder is there |
| `docs/` | The GitHub Pages project site |
| `CHANGELOG.md` | What changed in each version |
| `DEVLOG.md` | The development journal, including the game internals the build relies on |


## Licence
- **Source code** in this repository: [MIT](LICENSE).
- **The released `.nobp`** contains a converted and modified version of
  ["MiG-29 - Fighter Jet - Free"](https://sketchfab.com/3d-models/mig-29-fighter-jet-free-0a21787096244220b246ec8747e7b09c) by
  **bohmerang**, licensed [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/). The release file is distributed under
  the same licence: it is free, non-commercial, and requires credit. Renders of the model in `docs/img/` and `assets/` are also covered by CC BY-NC-SA 4.0. See [LICENSE-MODEL.md](LICENSE-MODEL.md).
- Nuclear Option is by Shockfront. This is an unofficial fan mod with no affiliation to Shockfront. It uses the game's own
  KR-67 systems at runtime through Blueprinter and redistributes no game files.
- This mod was made with the assistance of AI (Anthropic's Claude), which helped write the code, tools and documentation.
