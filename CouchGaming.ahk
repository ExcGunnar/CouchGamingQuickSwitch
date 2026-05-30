#Requires AutoHotkey v2.0
#SingleInstance Force

; ============================================================
; CouchGaming Monitor Switcher (LoadConfig profile mode)
;
; SETUP:
;   1. Run save_profiles.ps1 to capture desk.cfg and couch.cfg
;   2. Double-click this script — green AHK icon appears in tray
;
; HOTKEYS:
;   Ctrl+Alt+G  →  Couch Gaming mode (loads couch.cfg)
;   Ctrl+Alt+D  →  Desk mode (loads desk.cfg)
; ============================================================

MMT       := A_ScriptDir . "\multimonitortool-x64\MultiMonitorTool.exe"
DESK_CFG  := A_ScriptDir . "\desk.cfg"
COUCH_CFG := A_ScriptDir . "\couch.cfg"

if !FileExist(MMT) {
    MsgBox("MultiMonitorTool.exe not found at:`n" . MMT, "CouchGaming", 16)
    ExitApp()
}
if !FileExist(DESK_CFG) || !FileExist(COUCH_CFG) {
    MsgBox("Profile files missing. Run save_profiles.ps1 first.", "CouchGaming", 16)
    ExitApp()
}

RunMMT(args) {
    global MMT
    cmd := '"' . MMT . '" ' . args
    try {
        exitCode := RunWait(cmd)
        FileAppend("CMD: " . cmd . " | Exit: " . exitCode . "`n", A_ScriptDir . "\hotkey_log.txt")
    } catch as e {
        FileAppend("ERROR: " . e.Message . " | CMD: " . cmd . "`n", A_ScriptDir . "\hotkey_log.txt")
    }
}

; Ctrl+Alt+G = Couch Gaming mode
^!g:: {
    global COUCH_CFG
    FileAppend("=== Ctrl+Alt+G fired at " . A_Now . " ===`n", A_ScriptDir . "\hotkey_log.txt")
    RunMMT('/LoadConfig "' . COUCH_CFG . '"')
    Sleep(2500)
    ; Pin TV as primary at the right refresh rate — .cfg has no Primary field
    ; so /LoadConfig alone often leaves Windows confused on multi-GPU.
    RunMMT('/SetMonitors "Name=\\.\DISPLAY2 Primary=1 BitsPerPixel=32 Width=3840 Height=2160 DisplayFlags=0 DisplayFrequency=120 DisplayOrientation=0 PositionX=0 PositionY=0"')
}

; Ctrl+Alt+D = Desk mode
; ORDER MATTERS. Coming from couch mode, the TV (DISPLAY2) is the PRIMARY
; display, and Windows refuses to disable the primary (MMT returns exit 0
; anyway, hiding the failure). The old LoadConfig-first approach also tried to
; drop the AW at x=0 while the TV was still active there, so Windows rejected
; the overlapping layout. Fix: re-enable the desk monitors, hand "primary" to
; the AW, THEN disable the (no-longer-primary) TV, THEN pin final geometry.
^!d:: {
    FileAppend("=== Ctrl+Alt+D fired at " . A_Now . " ===`n", A_ScriptDir . "\hotkey_log.txt")

    ; 1) Re-enable both desk monitors (couch mode left them disabled). Windows
    ;    parks them as extended displays — positions don't matter yet.
    RunMMT('/enable "\\.\DISPLAY1"')
    RunMMT('/enable "\\.\DISPLAY5"')
    Sleep(1500)

    ; 2) Make the AW primary BEFORE touching the TV. This is the key step the
    ;    old script never did reliably — the TV must stop being primary first.
    RunMMT('/SetPrimary "\\.\DISPLAY1"')
    Sleep(1000)

    ; 3) Now the TV is not primary, so it can actually be disabled. Retry loop
    ;    covers the Win11 24H2 multi-GPU race.
    Loop 5 {
        RunMMT('/disable "\\.\DISPLAY2"')
        Sleep(400)
    }

    ; 4) TV is gone — no more overlap at x=0 — so the layout now sticks:
    ;    AW primary @0,0 175Hz, U2414H to its left at -1920,0 60Hz.
    fixup := '/SetMonitors '
        . '"Name=\\.\DISPLAY1 Primary=1 BitsPerPixel=32 Width=3440 Height=1440 DisplayFlags=0 DisplayFrequency=175 DisplayOrientation=0 PositionX=0 PositionY=0" '
        . '"Name=\\.\DISPLAY5 BitsPerPixel=32 Width=1920 Height=1080 DisplayFlags=0 DisplayFrequency=60 DisplayOrientation=0 PositionX=-1920 PositionY=0"'
    RunMMT(fixup)
}
