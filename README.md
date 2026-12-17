# Tzar: The Burden of the Crown – HD Patch & Launcher

An unofficial HD patch and launcher for **Tzar: The Burden of the Crown** (GOG / Steam, v1.10) on Windows 10 and 11. It fixes the startup configuration error, restores widescreen gameplay (16:9 and 16:10) with an automatically widened HUD frame, brings back MIDI music on Windows 11 and official EAX 3D audio, and uninstalls cleanly byte for byte.

*Inoffizieller HD-Patch mit eigenem Launcher für Tzar: The Burden of the Crown unter Windows 10/11 – deutsche Kurzfassung unten.*

![Tzar HD Launcher – Start page](docs/screens/launcher_start_en.png)

![Tzar HD Launcher – Graphics page](docs/screens/launcher_graphics_en.png)

## What it does

| Area | Solution |
|---|---|
| **"Invalid TZAR configuration" error** | In-memory byte-pattern patch via a 8 KB zero-CRT `wsock32.dll` proxy (bypasses the strict audio/DirectDraw device-count check without modifying `Tzar.exe` on disk) |
| **Display, Fullscreen & Alt+Tab** | Bundled `cnc-ddraw` (`OpenGL` / `Direct3D 9` / `GDI`), borderless fullscreen, VSync, FPS cap, aspect-ratio scaling and `adjmouse=true` |
| **Widescreen (16:9 & 16:10)** | In-memory width + 8 dirty-rect patches (16 px → 32 px per bit, eliminating right-edge cursor trails) for `1368 × 768` (16:9) and `1232 × 768` (16:10), plus runtime widening of the player's own 16-bit HUD frame (`SCREEN 1024 LEFT.BMP`) and `DATA\LAYOUT.INI` |
| **MIDI music on Windows 11 (GOG)** | Bypasses GOG's `EmulateHeap` compatibility shim (`goggame.sdb`) via `Tzar_.exe` without admin rights, restoring `midiOutGetNumDevs()` and full 10-track rotation (`CDAUDIO=0`, `STARTSONG=1`, `ENDSONG=10`) |
| **Official EAX 3D audio** | Bundled `DSOAL` + `OpenAL Soft` restoring the game's built-in DirectSound3D / EAX support |
| **Logo videos** | Optional skip of publisher/developer logo videos (`SkipLogos=1`), keeping the game intro intact (optional `SkipIntro=1`) |
| **Launcher & Setup** | Parchment-coloured "blades" launcher (sliding pages, faint backdrop from your own game, keyboard / mouse / controller, DE/EN, sharp at any DPI, update check at start with SHA-256-verified updates) and a single-file setup in the same look with byte-exact uninstall |

## Installation

1. Download the latest `TzarHD_Patch_<version>.zip` from [Releases](https://github.com/BockwurstWilly/Tzar-HD-Patch/releases).
2. Extract the archive and run `TzarHD_Setup.exe` (no admin rights required).
3. Launch the game via the **Tzar - HD Launcher** shortcut (Desktop, Start Menu, or game folder).
4. To remove the patch completely and restore the original game folder byte for byte, open **Info → Uninstall HD Patch …** in the launcher or use Windows **Apps & Features**.

## Building

Requirements on Windows:
- Visual Studio 2022 Build Tools (x86 `cl.exe` via `vcvars32.bat`)
- .NET Framework 4 (`C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe`)
- Third-party payloads in `payload/` (verified by SHA-256 during build): `cnc-ddraw` and `DSOAL` + `OpenAL Soft`

```powershell
.\build.ps1
```

Outputs:
- `out\wsock32.dll` – 32-bit zero-CRT in-memory patch proxy
- `out\TzarHD_Launcher.exe` – C# WinForms HD launcher (`/play`, `/apply`, `/update`, `/lang=de|en`, test switches `/snapshot=<dir> [/scale=2]`, `/bench=<file> [/scale=2]`, `/sounds=<dir>`)
- `out\TzarHD_Setup.exe` – single-file installer with embedded `payload.zip` (`/install`, `/uninstall`, `/dir="<path>"`, `/silent`, `/nodesktop`, `/nostartmenu`, `/lang=de|en`, `/snapshot=<dir> [/scale=2]`)
- `out\release\TzarHD_Patch_<version>.zip` and `TzarHD_Setup.exe.sha256`

Version is defined in `src/common/Text.cs` (`AppInfo.Version`) and `build.ps1`. Run `.\tests\e2e.ps1` against a local `testgame\` copy to verify fresh install, settings preservation on update, and byte-exact uninstall (0 MD5 differences).

## Layout

```text
src/
  proxy/      wsock32.c (32-bit zero-CRT in-memory patcher + native ws2_32 forwarders)
  common/     Text.cs, Files.cs (INI, Game detection, 16-bit HUD widener), Theme.cs (fonts), IconArt.cs (HD icon)
  ui/         BladeUi.cs (blade drawing + DPI), GlyphIcon.cs (keys / pad buttons), MenuSounds.cs, Pad.cs, CrownArt.cs (drawn crown)
  launcher/   Updater.cs, LauncherForm.cs, LauncherProgram.cs, res/labs.png
  setup/      Installer.cs, SetupForm.cs, SetupProgram.cs
tools/        IconTool.cs (fallback icon for the EXEs; icon previews)
payload/
  licenses/   Third-party license texts (cnc-ddraw, DSOAL, OpenAL Soft)
tests/        e2e.ps1 (install -> update -> byte-exact MD5 uninstall check)
build.ps1     End-to-end build and release packager
```

Game files are not part of the repository. The launcher's faint backdrop, the HD icon (built at install time from the game's title picture, with drawn lettering) and the widened HUD frames come from the player's own installation; the EXEs only carry a drawn fallback icon.

## Technical notes

- **Proxy choice (`wsock32.dll`):** On modern Windows, `version.dll` is often preloaded from `System32` before `Tzar.exe`'s imports resolve. `Tzar.exe` statically imports 18 Winsock 1 functions from `WSOCK32.dll` (not a KnownDLL), which our proxy forwards natively to `ws2_32.dll` via linker pragma forwarders with zero CRT overhead.
- **Dirty-rect expansion:** Tzar tracks screen redraws in a 64-bit bitmask per 16 px row (`64 × 16 = 1024 px`). Widening past 1024 px leaves stale cursor trails unless the 8 horizontal shift/step instructions in `0x4F99B0` and `0x4F3760` are patched to 32 px per bit (reaching 2048 px).
- **Windows 11 MIDI fix:** GOG's installer registers an AppCompat SDB (`GOG.com Tzar`) applying `EmulateHeap` to `Tzar.exe`. On Windows 11 this breaks `winmmbase.dll` MIDI enumeration (`midiOutGetNumDevs()` returns `0`). Launching an unmodified copy named `Tzar_.exe` bypasses the SDB cleanly without admin rights and restores all 10 MIDI tracks.

## Credits

- **cnc-ddraw** by FunkyFr3sh – MIT
- **DSOAL** (LGPL-2.1) & **OpenAL Soft** (LGPL-2.0)
- Widescreen dirty-rect analysis informed by [ttbotc_resolution_mod](https://github.com/bruno-gelb/ttbotc_resolution_mod)
- *Tzar: The Burden of the Crown* © Haemimont Games / Infinite Loop
- Made by BockwurstWilly using generative AI · Licence: PolyForm Noncommercial 1.0.0

## Deutsch (Kurzfassung)

Inoffizieller HD-Patch mit eigenem Launcher für **Tzar: The Burden of the Crown** (GOG / Steam) unter Windows 10 und 11: behebt die Startmeldung *„Ungültige Konfiguration von TZAR wurde erkannt“*, ergänzt echtes 16:9- (`1368 × 768`) und 16:10-Breitbild (`1232 × 768`) mit sauber verbreitertem HUD, bringt die MIDI-Musik unter Windows 11 sowie offizielles EAX-3D-Audio zurück und entfernt sich bei der Deinstallation byte-genau ohne Rückstände.

**Installation:** Release-ZIP entpacken, `TzarHD_Setup.exe` ausführen (keine Adminrechte nötig) und über die Verknüpfung **Tzar - HD Launcher** spielen. Ausführliche Hinweise für Spieler liegen als `Liesmich - Readme.txt` im Release-ZIP.
