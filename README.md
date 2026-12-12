# CouchGaming Quick Switch

One-hotkey monitor switching between desk setup and couch/TV gaming on Windows 11.

- **Ctrl+Alt+G**: Couch mode. The TV becomes the only display and the primary.
- **Ctrl+Alt+D**: Desk mode. The TV turns off, both desk monitors come back, and positions and refresh rates are restored.

There's no clicking through Display Settings. It runs silently in the system tray, and switches take about 4 seconds.

## Status

**Stable on the author's machine; not yet packaged for other people.**

- **What it's for:** play on the TV from the couch with one keypress (only the TV on, set as the main screen), then get the full desk setup back with another keypress.
- **Tested and passing:**
  - Switching both ways, after reboots in either mode
  - TV turned off with the remote, and HDMI unplugged
  - Turning the TV off while in couch mode
  - Sleep and wake
  - Pressing the hotkeys rapidly
  - A refresh rate the monitor can't do (falls back with a warning)
  - Recovering from all monitors being on at once
- **Current form:** an AutoHotkey v2 script plus a small C# helper that it compiles itself. To use it with your own monitors, you edit two layout lines at the top of `CouchGaming.ahk`.
- **Next:** packaging for other people. That means a setup flow that captures your layouts without editing code, a single download, and signed releases.

---

## Hardware this was built for

| Role | Display | Short ID |
|------|---------|----------|
| Primary desk monitor | Dell AW3423DW (3440×1440 @ 175 Hz) | `DELA1E4` |
| Secondary desk monitor | Dell U2414H (1920×1080 @ 60 Hz, Intel iGPU port) | `DELA0B2` |
| Couch / TV | Samsung Q90A (3840×2160 @ 120 Hz) | `SAM713F` |

---

## How it works

Switching is done by `displayswitch\DisplaySwitch.exe`, a small helper that calls the Windows display-configuration API (`QueryDisplayConfig` / `SetDisplayConfig`). It's the same API that Settings → Display uses. Each switch runs in two steps:

1. **Topology:** turn on exactly the monitors in the layout and turn every other monitor off, in a single `SetDisplayConfig(SDC_TOPOLOGY_SUPPLIED)` call.
2. **Geometry:** set resolution, position and refresh rate for each monitor that's on. The monitor at `0,0` becomes the primary.

The helper then reads the result back from Windows. It exits 0 only if the result matches the layout. The AHK script retries up to 3 times and shows a tray notification if the switch still fails.

### Why it doesn't break after reboots

Earlier versions of this tool broke three times, each for a different reason:

| What broke | Why | What the script does now |
|---|---|---|
| Hotkeys targeted the wrong screens | Windows renumbers `\\.\DISPLAY#` on reboot, on driver events (for example the Meta Quest virtual monitor) and even between modes | Matches monitors by **EDID short ID** (e.g. `DELA1E4`), which comes from the monitor itself and never changes |
| `couch.cfg` turned the wrong monitor on | MultiMonitorTool's saved configs store `DISPLAY#` names and an index-suffixed Monitor ID, and both drift | No saved snapshots. The configuration is rebuilt from the live system on every switch |
| After a reboot nothing switched, and all monitors stayed on | The legacy `ChangeDisplaySettingsEx` API that MultiMonitorTool uses started returning `DISP_CHANGE_FAILED`, while MMT still reported success. A step-by-step sequence (enable → set primary → disable → set modes) also has many fragile intermediate states | Uses the modern API, sets the whole layout at once, and checks the real return codes |

Adapter IDs (LUIDs) also change on every boot. The helper never stores them; it looks them up again on every call.

---

## Requirements

- **Windows 10/11** (tested on Windows 11 24H2, multi-GPU: RTX 4080 + Intel iGPU)
- [AutoHotkey v2](https://www.autohotkey.com/)
- Nothing else. `DisplaySwitch.exe` is compiled automatically on first run from `displayswitch\DisplaySwitch.cs`, using the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).

---

## Setup

1. Install AutoHotkey v2.
2. Double-click `CouchGaming.ahk`. On first run it builds `DisplaySwitch.exe`, then a green **H** icon appears in the tray.
3. Right-click the tray icon → **List monitors** to see each connected monitor's short ID.
4. Edit `DESK_LAYOUT` / `COUCH_LAYOUT` at the top of `CouchGaming.ahk`:
   ```
   DESK_LAYOUT  := ["DELA1E4:3440x1440@175,0,0", "DELA0B2:1920x1080@60,-1920,0"]
   COUCH_LAYOUT := ["SAM713F:3840x2160@120,0,0"]
   ```
   Each entry is `SHORTID:WIDTHxHEIGHT@HZ,X,Y`. The **first entry is the primary** and must be at `0,0`. Any connected monitor that isn't listed is turned off.
5. Reload the script (tray icon → **Reload Script**).

**To start automatically on login:** press `Win+R`, type `shell:startup`, and put a shortcut to `CouchGaming.ahk` in that folder.

---

## Troubleshooting

**A switch failed.** Right-click the tray icon → **Open log**. Each switch logs the display state before and after, the Windows return code for each step, and `OK` or `MISMATCH: <reason>`.

**"A monitor in this layout isn't connected."** The monitor (usually the TV) is powered off, or its input isn't detected. Turn it on and press the hotkey again.

**Run the helper by hand:**
```
displayswitch\DisplaySwitch.exe list
displayswitch\DisplaySwitch.exe apply "DELA1E4:3440x1440@175,0,0" "DELA0B2:1920x1080@60,-1920,0"
```

**Tray warning "isn't running at the requested refresh rate".** The layout was applied, but a monitor couldn't run at the refresh rate in the layout. Common causes are a TV input not set to PC/Game mode, or an HDMI cable or port that only supports a lower rate. The screen works at the closest rate it supports.

**Emergency recovery** (for example, stuck on the TV): run `restore_desk.ps1` (right-click → Run with PowerShell), or press `Win+P`.

---

## Files

| File | Purpose |
|------|---------|
| `CouchGaming.ahk` | Main script: layouts, hotkeys, tray menu, retries |
| `displayswitch/DisplaySwitch.cs` | Source for the helper that applies a layout through `SetDisplayConfig`; built automatically |
| `restore_desk.ps1` | Emergency recovery: applies the desk layout without AHK |
| `hotkey_log.txt` | Log of every switch |
| `identify_monitors.ps1`, `save_profiles.ps1`, `*.cfg` | Legacy MultiMonitorTool tooling, no longer used by the hotkeys |
