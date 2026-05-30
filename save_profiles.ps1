$mmt = "C:\Users\gunna\VsCodeRepos\CouchGaming\multimonitortool-x64\MultiMonitorTool.exe"
$deskCfg  = "C:\Users\gunna\VsCodeRepos\CouchGaming\desk.cfg"
$couchCfg = "C:\Users\gunna\VsCodeRepos\CouchGaming\couch.cfg"

# Wait for a single, deliberate Enter press. Flushes any buffered/spammed
# keystrokes first so leftover input from a previous step can't auto-skip
# this prompt (which would capture a profile before the layout is ready).
function Wait-ForEnter {
    param([string]$Message)

    # Drain anything already sitting in the keyboard buffer.
    while ($Host.UI.RawUI.KeyAvailable) {
        $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    }

    Write-Host $Message -ForegroundColor Yellow -NoNewline
    do {
        $key = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    } while ($key.VirtualKeyCode -ne 13)  # 13 = Enter
    Write-Host ""
}

Write-Host ""
Write-Host "STEP 1 of 2: Save DESK profile" -ForegroundColor Cyan
Write-Host "Make sure your monitors are arranged exactly how you want them for desk use:"
Write-Host "  - AW3423DW primary at 0,0"
Write-Host "  - U2414H to the left at -1920,0"
Write-Host "  - Q90A TV to the right at 3440,0"
Write-Host "  - All orientations / resolutions / refresh rates correct"
Write-Host ""
Wait-ForEnter "Press Enter when desk layout is ready..."

& $mmt /SaveConfig $deskCfg
Start-Sleep -Seconds 1
if (Test-Path $deskCfg) {
    Write-Host "Saved desk.cfg" -ForegroundColor Green
} else {
    Write-Host "FAILED to save desk.cfg" -ForegroundColor Red
    exit
}

Write-Host ""
Write-Host "STEP 2 of 2: Save COUCH profile" -ForegroundColor Cyan
Write-Host "Now switch manually to TV-only mode using Windows Display Settings:"
Write-Host "  1. Press Win+P, choose 'Second screen only'  (OR)"
Write-Host "  2. Open Settings > System > Display, click each desk monitor and choose 'Disconnect'"
Write-Host "  3. Make sure ONLY the Q90A TV is active, positioned at 0,0, set as primary"
Write-Host ""
Wait-ForEnter "Press Enter when TV-only layout is ready..."

& $mmt /SaveConfig $couchCfg
Start-Sleep -Seconds 1
if (Test-Path $couchCfg) {
    Write-Host "Saved couch.cfg" -ForegroundColor Green
} else {
    Write-Host "FAILED to save couch.cfg" -ForegroundColor Red
    exit
}

Write-Host ""
Write-Host "Both profiles saved. Restore desk by pressing Ctrl+Alt+D (or run restore_desk.ps1)." -ForegroundColor Cyan
Write-Host "Press any key to exit..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
