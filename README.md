# QuickView

**Edge-docked system monitor for the right edge of your Windows desktop.**

Live CPU and memory on the resting panel — GPU and disk behind metric chips — with brightness and volume on the main chrome, plus a quick settings drawer for everyday system actions. No installer required. No telemetry. Runs locally.

![Windows 10/11](https://img.shields.io/badge/Windows-10%2F11-0078D6?style=flat-square&logo=windows&logoColor=white)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.5%2B-512BD4?style=flat-square)
![License: MIT](https://img.shields.io/badge/License-MIT-yellow?style=flat-square)
![Size](https://img.shields.io/badge/Deps-None-success?style=flat-square)

---

## Screenshots

> Drop your images into [`assets/`](assets/) and they will show up here.

| Resting panel | Metric detail | Quick settings |
| :---: | :---: | :---: |
| ![Resting panel](assets/screenshot-panel.png) | ![CPU / Memory / GPU / Disk views](assets/screenshot-metrics.png) | ![Quick settings drawer](assets/screenshot-settings.png) |

<!-- Optional full-width shots:
![Header with Wi-Fi and battery](assets/screenshot-header.png)
![Panel parked / edge reveal](assets/screenshot-park.png)
-->

---

## Features

### Real-time monitoring

- **Resting overview** — compact CPU + Memory (no Disk/GPU blocks); graphs with title + current % (+ temp). CPU keeps name, cores/threads, rated/live clock, per-core grid; Memory keeps in-use / committed / cached + modules (pools on Memory chip)
- **CPU chip** — usage %, processor name, cores/threads, rated and live clock, per-core clocks, optional temperature, top processes
- **Memory chip** — in-use (Task Manager–aligned), committed, cached, paged/non-paged pools, module info, optional temperature, Trim, top processes
- **GPU chip** — 3D engine usage (capped at 100%), dedicated and shared adapter memory, optional temperature
- **Disk chip** — busy time, space in use, read/write rates, physical drive names/size/media type
- **60-second history graphs** on the resting page and in every metric view
- **Process lists** on CPU and Memory detail views, color-coded (system / Windows apps / installed apps)
- **Memory Trim** — shrinks background working sets without closing apps (Memory detail)

### Status header / chrome

- Wide **drawer** hit zone (control fills the hover rect → Quick settings); **network** (stable-width Wi-Fi + rates) sits next to **battery**
- Compact **battery** percent in a fixed slot (semibold metric face) with charging indicator
- Click network → Windows network settings · Click battery → power options
- **Brightness** fill block with sun icon + level — drag or scroll ±1%; panel soft-dims while scrolling. Up to **two identified** displays get thinner named strips in the same chrome height; one controllable keeps the single unnamed strip. Displays without software brightness stay visible (frosted) with brand + resolution, but are not adjustable
- **Volume** column — speaker above a shortened fill, level digits inside; drag or scroll ±1% (no dim)

### Quick settings drawer

Open from the left-edge drawer control (hover or click):

| Section | What you get |
| --- | --- |
| **Actions** | Grid: Explorer, Lock, Sleep, Restart, Shut down, Display, Sound, Mute, Relaunch (restarts QuickView), Text (opens **Accessibility → Text size**), Keyboard (persistent on-screen keyboard) |

Restart and Shut down require a second confirm within two seconds.

**Keyboard** stays on screen until you close it. It does not take focus, so mouse use and physical typing leave it up (unlike the Windows OSK). Keys go to the app you were using, including fullscreen players such as PotPlayer (`A` / `S` for audio and subtitles). **Keys** follows the Windows taskbar touch keyboard: large mouse targets, US QWERTY with a number row, Caps, sticky Ctrl / Shift / Alt / Win, and an inverted-T arrow cluster. Escape and the function row are omitted from the grid. **Combos** sends one-click chords: Shift+S, Ctrl+Delete, Win+Shift+S, Ctrl+C/V/X/Z/A, Alt+Tab, Alt+F4, Win+D, Ctrl+Shift+Esc, PrtSc, F11. Leaving the Actions drawer hides the drawer only; the keyboard remains.

### Smart shell behavior

- **Hover-only park** while a real app window is open; **Rest** (visible, not topmost) on an empty desktop
- **Reveal on right-edge hover** after a short dwell; parks again when you leave
- **Pinned to all virtual desktops**; hidden from Task View clutter
- Recovers after **Win+D / Show Desktop** (iconic or cloaked panel is restored)
- **Per-monitor DPI aware** — sharp text on high-DPI and mixed-DPI setups
- Start with Windows is **off** until `%LOCALAPPDATA%\QuickView\startup.txt` is `on`. EDR notes: [docs/CROWDSTRIKE.md](docs/CROWDSTRIKE.md)

---

## Quick start

### Standalone (no install)

```bat
scripts\setup-standalone.bat
```

Compiles to `bin\QuickView.exe`, creates `run.bat`, and launches the panel.

### System install

Right-click `scripts\setup.bat` → **Run as administrator**.

Installs to `C:\Program Files\QuickView`, adds Desktop and Start Menu shortcuts, and starts the app.

### Build only

```powershell
.\scripts\build.ps1
```

Output: `bin\QuickView.exe`

### Tests

```powershell
.\scripts\test.ps1
```

Runs unit tests (SliderWheel, OpacityFade, DisplayScale, ChromeLayout, BrightnessChrome, KeyInjector, ComboCatalog). Manual matrices: [docs/TEST-SliderWheel.md](docs/TEST-SliderWheel.md), [docs/TEST-PanelBrightness.md](docs/TEST-PanelBrightness.md), [docs/TEST-DisplayScale.md](docs/TEST-DisplayScale.md), [docs/TEST-OnScreenKeyboard.md](docs/TEST-OnScreenKeyboard.md).

---

## Usage

| Situation | Behavior |
| --- | --- |
| Empty desktop | Panel Rests on the right edge |
| Any real app window | Parks off-screen; dwell on the right edge to reveal |
| Virtual desktops | Same panel on every desktop |
| Win+D / Show Desktop | Panel Rests on the empty desktop |

**Metric chips** — resting shows CPU + Memory only; click CPU, Memory, GPU, or Disk for a detailed view; click again to return to the resting page.

**Quick settings** — drawer control on the left edge of the panel (tile grid; hover opens instantly at full opacity). Esc or leave the drawer to close (brief leave grace). Keyboard stays up after the drawer closes; dismiss it with the keyboard Close button.

---

## Requirements

- Windows 10 or Windows 11
- .NET Framework 4.5+ (already on modern Windows)
- No extra runtimes or packages

---

## Disabling auto-start

On first run QuickView adds a Startup shortcut. To turn that off, delete:

```text
%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\QuickView.lnk
```

The app will not recreate it unless you clear the preference under `%LOCALAPPDATA%\QuickView`.

---

## Uninstalling

**Installed with `setup.bat`**

```bat
C:\Program Files\QuickView\uninstall.bat
```

**Standalone**

1. Close QuickView  
2. Delete the repo folder  
3. Remove the Startup shortcut (path above)  
4. Optionally delete `%LOCALAPPDATA%\QuickView`

---

## Project structure

```text
QuickView/
├── src/              # C# sources (WinForms)
├── tests/            # Unit tests (SliderWheel, DisplayScale, etc.)
├── scripts/          # build.ps1, test.ps1, setup*.bat
├── docs/             # Manual test matrices
├── assets/           # Screenshots for this README
├── bin/              # Build output (generated)
├── LICENSE           # MIT
├── CONTRIBUTING.md
└── README.md
```

---

## Contributing

Bugs, fixes, and ideas welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for build steps and guidelines.

Work on a **feature branch** and open a pull request against `master` — direct pushes to `master` are blocked.

---

## Troubleshooting

| Issue | What to try |
| --- | --- |
| Won't start | Confirm .NET Framework 4.5+; check `quickview.log` next to the exe |
| Brightness row frosted / no drag | That display has no DDC/CI or WMI path; brand + resolution still show. Use the monitor’s own OSD buttons |
| No temperature | Only shown when Windows publishes a real WMI reading — often blank on laptops |

---

## Privacy

Everything stays on your PC. QuickView does not collect, upload, or phone home with system data.

---

## License

[MIT](LICENSE) © 2026 Bhaskar Singh
