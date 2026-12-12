#Requires AutoHotkey v2.0
#SingleInstance Force

; ============================================================
; CouchGaming Monitor Switcher
;
; HOTKEYS:
;   Ctrl+Alt+G  →  Couch Gaming mode (TV only)
;   Ctrl+Alt+D  →  Desk mode (ultrawide primary + side monitor)
;   (also available from the tray icon menu)
;
; HOW IT STAYS ROBUST (across reboots, driver updates, renumbering)
;   * Switching is done by displayswitch\DisplaySwitch.exe, a tiny helper on
;     the Windows CCD API (SetDisplayConfig) — the same API Settings → Display
;     uses. It sets the whole layout (which monitors are on, primary,
;     positions, refresh rates) at once instead of a fragile step-by-step
;     sequence, and it returns real error codes.
;   * Monitors are matched by EDID short ID (e.g. DELA1E4), read fresh on
;     every switch. Nothing depends on \\.\DISPLAYn numbers or adapter IDs,
;     which Windows reshuffles on reboot and when drivers (e.g. Meta Quest's
;     virtual monitor) add/remove displays.
;   * The helper verifies the final state against the layout and the switch
;     is retried if it doesn't match. A failure shows a tray notification.
;   * The helper kills itself after 45s, so the hotkeys can never freeze.
;   * Hotkey presses while a switch is in progress are ignored.
;
; (Why not MultiMonitorTool any more: after a reboot on this machine the old
;  ChangeDisplaySettingsEx API it relies on started failing — Windows returned
;  DISP_CHANGE_FAILED for every change while MMT still reported success.)
; ============================================================

; ---------------- Layouts (edit these) ----------------
; Each entry: "SHORTID:WIDTHxHEIGHT@HZ,X,Y". The FIRST entry is the primary
; and must be at 0,0. Every connected monitor not listed is turned off.
; List connected monitors' short IDs:  tray icon → "List monitors".
;   DELA1E4 = Dell AW3423DW   DELA0B2 = Dell U2414H   SAM713F = Samsung Q90A TV
DESK_LAYOUT  := ["DELA1E4:3440x1440@175,0,0", "DELA0B2:1920x1080@60,-1920,0"]
COUCH_LAYOUT := ["SAM713F:3840x2160@120,0,0"]

MAX_ATTEMPTS := 3
; ------------------------------------------------------

DS_DIR   := A_ScriptDir . "\displayswitch"
DS_EXE   := DS_DIR . "\DisplaySwitch.exe"
DS_SRC   := DS_DIR . "\DisplaySwitch.cs"
LOG_FILE := A_ScriptDir . "\hotkey_log.txt"
Busy := false

EnsureHelper()

; Keep the log from growing forever.
try {
    if FileExist(LOG_FILE) && FileGetSize(LOG_FILE) > 512 * 1024
        FileMove(LOG_FILE, LOG_FILE . ".old", true)
}

A_IconTip := "CouchGaming (Ctrl+Alt+G couch / Ctrl+Alt+D desk)"
A_TrayMenu.Insert("1&", "Couch mode`tCtrl+Alt+G", (*) => SwitchTo("COUCH"))
A_TrayMenu.Insert("2&", "Desk mode`tCtrl+Alt+D", (*) => SwitchTo("DESK"))
A_TrayMenu.Insert("3&", "List monitors", (*) => ListMonitors())
A_TrayMenu.Insert("4&", "Open log", (*) => Run('notepad.exe "' . LOG_FILE . '"'))
A_TrayMenu.Insert("5&")

^!g:: SwitchTo("COUCH")
^!d:: SwitchTo("DESK")

; ==================================================================

SwitchTo(modeName) {
    global Busy, DESK_LAYOUT, COUCH_LAYOUT, MAX_ATTEMPTS
    if Busy {
        WriteLog("Ignored " . modeName . " request: switch already in progress")
        return
    }
    Busy := true
    try {
        layout := (modeName = "DESK") ? DESK_LAYOUT : COUCH_LAYOUT
        args := "apply"
        for spec in layout
            args .= ' "' . spec . '"'

        WriteLog("=== " . modeName . " requested " . FormatTime(, "yyyy-MM-dd HH:mm:ss") . " ===")
        code := -1
        Loop MAX_ATTEMPTS {
            WriteLog("-- attempt " . A_Index)
            code := RunHelper(args)
            if code = 0 || code = 12 ; 12 = applied, but a refresh rate wasn't available
                break
            if code = 2              ; bad layout spec — retrying won't help
                break
            Sleep(1500)
        }

        if code = 0 {
            WriteLog("OK " . modeName)
        } else if code = 12 {
            WriteLog("OK " . modeName . " (refresh rate fallback)")
            TrayTip("Switched, but a monitor isn't running at the requested refresh rate (cable/input mode?). Tray icon → Open log for details.", "CouchGaming: " . modeName, 2)
        } else {
            msg := (code = 3) ? "A monitor in this layout isn't connected (is it powered on?)."
                 : (code = 2) ? "The layout in CouchGaming.ahk is invalid."
                 : "Windows didn't apply the layout (code " . code . ")."
            WriteLog("FAILED " . modeName . " (exit " . code . ")")
            TrayTip(msg . "`nTray icon → Open log for details.", "CouchGaming: " . modeName . " failed", 3)
        }
    } catch as e {
        WriteLog("EXCEPTION: " . e.Message)
        TrayTip("Error switching to " . modeName . ": " . e.Message, "CouchGaming", 3)
    } finally {
        Busy := false
    }
}

; Runs the helper hidden, appending its output to the log; returns exit code.
RunHelper(args) {
    global DS_EXE, LOG_FILE
    return RunWait(A_ComSpec . ' /c ""' . DS_EXE . '" ' . args . ' >> "' . LOG_FILE . '" 2>&1"', , "Hide")
}

ListMonitors() {
    global DS_EXE
    tmp := A_Temp . "\couchgaming_list.txt"
    RunWait(A_ComSpec . ' /c ""' . DS_EXE . '" list > "' . tmp . '" 2>&1"', , "Hide")
    txt := FileExist(tmp) ? FileRead(tmp) : "(no output)"
    MsgBox(txt, "CouchGaming — monitors")
}

; Build DisplaySwitch.exe from source if it's missing or older than the
; source. csc.exe ships with every Windows 10/11 install (.NET Framework 4).
EnsureHelper() {
    global DS_EXE, DS_SRC
    if FileExist(DS_EXE) && (!FileExist(DS_SRC) || FileGetTime(DS_EXE) >= FileGetTime(DS_SRC))
        return
    csc := A_WinDir . "\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if !FileExist(csc)
        csc := A_WinDir . "\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    if !FileExist(DS_SRC) || !FileExist(csc) {
        MsgBox("DisplaySwitch.exe is missing and can't be built.`n" . DS_EXE, "CouchGaming", 16)
        ExitApp()
    }
    code := RunWait('"' . csc . '" /nologo /optimize /out:"' . DS_EXE . '" "' . DS_SRC . '"', , "Hide")
    if code != 0 || !FileExist(DS_EXE) {
        MsgBox("Failed to build DisplaySwitch.exe (csc exit " . code . ").", "CouchGaming", 16)
        ExitApp()
    }
}

WriteLog(msg) {
    global LOG_FILE
    try FileAppend(FormatTime(, "HH:mm:ss") . " " . msg . "`n", LOG_FILE)
}
