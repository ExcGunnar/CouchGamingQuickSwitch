# CouchGaming Quick Switch

One-hotkey monitor switching between desk setup and couch/TV gaming on Windows 11.

- **Ctrl+Alt+G** — Couch mode: disables both desk monitors, enables the TV as the sole primary display
- **Ctrl+Alt+D** — Desk mode: disables the TV, re-enables both desk monitors, restores positions and refresh rates

No clicking through Display Settings. No layout drift. Runs silently in the system tray.

---

## Hardware this was built for

| Role | Display | Windows ID |
|------|---------|------------|
| Primary desk monitor | Dell AW3423DW (3440×1440 @ 175 Hz) | `\\.\DISPLAY1` |
| Secondary desk monitor | Dell U2414H (1920×1080 @ 60 Hz) | `\\.\DISPLAY5` (Intel iGPU port) |
| Couch / TV | Samsung Q90A (3840×2160 @ 120 Hz) | `\\.\DISPLAY2` |

The U2414H appears as DISPLAY5 because it is wired to the Intel integrated GPU rather than the RTX 4080 — this is normal.

The script is written for this specific setup but the approach adapts to any multi-monitor/multi-GPU configuration by changing the display names and geometry values (see [Adapting to Your Setup](#adapting-to-your-setup)).

---

## How it works

### Couch mode (Ctrl+Alt+G)

1. `/LoadConfig couch.cfg` — tells Windows to disable the two desk monitors and enable the TV.
2. `/SetMonitors` — pins the TV as primary at `0,0`, 3840×2160, 120 Hz.

The `/LoadConfig` step is needed because MMT's config format does not record the Primary flag, so Windows 11 on a multi-GPU system can restore the wrong primary after a config load. The follow-up `/SetMonitors` fixes that.

### Desk mode (Ctrl+Alt+D)

Coming from couch mode, the TV is the sole active display **and it is the primary**. Windows refuses to disable the primary display — and MultiMonitorTool returns exit code 0 regardless, hiding the failure silently. The sequence has to transfer primary status first:

1. `/enable DISPLAY1` and `/enable DISPLAY5` — bring the desk monitors back as extended displays.
2. `/SetPrimary DISPLAY1` — hand primary to the AW **before** touching the TV.
3. `/disable DISPLAY2` × 5 — now that the TV is no longer primary, Windows will actually honor the disable. The retry loop works around a Win11 24H2 multi-GPU timing race.
4. `/SetMonitors` — pin final geometry: AW primary at `0,0` 175 Hz, U2414H at `-1920,0` 60 Hz.

Skipping step 2 is the most common reason desk switching fails (all three monitors end up active).

---

## Requirements

- **Windows 10/11** (tested on Windows 11 24H2)
- [AutoHotkey v2](https://www.autohotkey.com/) — free, standard install
- [MultiMonitorTool x64](https://www.nirsoft.net/utils/multi_monitor_tool.html) — free, place in `multimonitortool-x64\` inside this folder

---

## Setup

### 1. Install AutoHotkey v2

Download and install from [autohotkey.com](https://www.autohotkey.com/). The v2 installer is straightforward — defaults are fine.

### 2. Place MultiMonitorTool

Download the **64-bit** zip from [nirsoft.net/utils/multi_monitor_tool.html](https://www.nirsoft.net/utils/multi_monitor_tool.html) and extract it so the folder looks like:

```
CouchGaming\
  multimonitortool-x64\
    MultiMonitorTool.exe
    ...
  CouchGaming.ahk
  save_profiles.ps1
  ...
```

### 3. Identify your display numbers

Before saving profiles, confirm which `\\.\DISPLAY#` maps to which physical monitor:

1. Right-click `identify_monitors.ps1` → **Run with PowerShell**
2. The output lists each active display with its name, resolution, and position
3. Cross-reference with your physical screens (you can also use Windows Settings → System → Display → "Identify")

Note the numbers for your primary monitor, secondary monitor, and TV. If they differ from the defaults in `CouchGaming.ahk`, update the three `/SetMonitors` and `/disable` calls accordingly.

### 4. Save your profiles

You need two saved states: one for desk layout, one for TV-only.

**4a. Get into your correct desk layout first:**
- All desk monitors on, positioned correctly, right refresh rates
- TV can be on or off — it doesn't matter for the desk profile, since `desk.cfg` only records the TV as disabled (BitsPerPixel=0)

**4b. Run the profile saver:**

```
Right-click save_profiles.ps1 → Run with PowerShell
```

Follow the two prompts:
- **Step 1** — confirm desk layout is ready, press Enter → saves `desk.cfg`
- **Step 2** — manually switch to TV-only (Win+P → "Second screen only"), press Enter → saves `couch.cfg`

After this step you will have `desk.cfg` and `couch.cfg` in the project folder. `restore_desk.ps1` is then available as a manual recovery tool if anything gets stuck.

### 5. Start the script

Double-click `CouchGaming.ahk`. A green **H** icon appears in the system tray. The hotkeys are now live.

**To start automatically on login:**

1. Press `Win+R`, type `shell:startup`, press Enter
2. Create a shortcut to `CouchGaming.ahk` in that folder

---

## Usage

| Hotkey | Action |
|--------|--------|
| `Ctrl+Alt+G` | Couch Gaming mode — desk monitors off, TV on as primary |
| `Ctrl+Alt+D` | Desk mode — TV off, desk monitors on, positions and refresh rates restored |

The switch takes 3–5 seconds while Windows commits the display topology changes.

---

## Troubleshooting

### After Ctrl+Alt+D, all three monitors are on / TV won't turn off

The most common cause is the script was still running an old version. The AHK process keeps the hotkey logic in memory — editing the `.ahk` file on disk has no effect until the script is reloaded.

**Fix:** right-click the green tray icon → **Reload Script**. Or kill the old process and double-click `CouchGaming.ahk` again (`#SingleInstance Force` handles the replacement automatically).

### Monitors come back in the wrong order / wrong positions

Check `hotkey_log.txt` in the project folder. Each hotkey press records every MMT command and its exit code. If you see `/SetPrimary` commands missing from a Ctrl+Alt+D run, the old version of the script ran.

If the log looks correct but layout is still wrong, run `identify_monitors.ps1` — on Win11 24H2 with multi-GPU, display numbers occasionally change after a reboot or driver update.

### Display numbers changed after reboot

Run `identify_monitors.ps1`, note the new numbers, and update the DISPLAY identifiers in `CouchGaming.ahk`. Then re-save profiles with `save_profiles.ps1`. Then reload the script.

### Script says "Profile files missing"

`desk.cfg` or `couch.cfg` doesn't exist yet. Run `save_profiles.ps1` (step 4 above).

### Script says "MultiMonitorTool.exe not found"

The `multimonitortool-x64\` folder is missing or the exe is in the wrong location. See step 2 above.

### Emergency recovery (stuck in TV-only with no keyboard access)

Run `restore_desk.ps1` (right-click → Run with PowerShell). It re-enables the desk monitors and sets the AW as primary without needing the hotkey script.

---

## Adapting to Your Setup

1. Run `identify_monitors.ps1` to get your display names.
2. In `CouchGaming.ahk`, find the three hardcoded display names (`DISPLAY1`, `DISPLAY2`, `DISPLAY5`) and replace them with yours.
3. Update the resolution, refresh rate, and position values in each `/SetMonitors` call to match your hardware.
4. Re-run `save_profiles.ps1` to capture your layout.
5. Reload the script.

The two-GPU case (one monitor on Intel iGPU, rest on discrete) is handled automatically — just make sure you use the correct `\\.\DISPLAY#` from `identify_monitors.ps1` for each physical screen.

---

## Files

| File | Purpose |
|------|---------|
| `CouchGaming.ahk` | Main script — defines the two hotkeys |
| `save_profiles.ps1` | Interactive wizard to capture `desk.cfg` and `couch.cfg` |
| `restore_desk.ps1` | Emergency recovery — re-enables desk monitors without AHK |
| `identify_monitors.ps1` | Lists all display names, resolutions, and positions |
| `desk.cfg` | MultiMonitorTool saved state for desk layout |
| `couch.cfg` | MultiMonitorTool saved state for TV-only layout |
| `hotkey_log.txt` | Appended log of every MMT command run by the hotkeys |
| `multimonitortool-x64/` | MultiMonitorTool binary (not included — download separately) |
