$mmt = "C:\Users\gunna\VsCodeRepos\CouchGaming\multimonitortool-x64\MultiMonitorTool.exe"

Write-Host "Re-enabling AW3423DW (primary) at 0,0..." -ForegroundColor Cyan
& $mmt /EnableAtPosition "\\.\DISPLAY1" 0 0
Start-Sleep -Seconds 3

Write-Host "Setting AW3423DW as primary monitor..." -ForegroundColor Cyan
& $mmt /SetPrimary "\\.\DISPLAY1"
Start-Sleep -Seconds 3

Write-Host "Moving Q90A TV back to its desk position (3440, 0)..." -ForegroundColor Cyan
& $mmt /EnableAtPosition "\\.\DISPLAY2" 3440 0
Start-Sleep -Seconds 3

Write-Host "Ensuring U2414H is at -1920, 0..." -ForegroundColor Cyan
& $mmt /EnableAtPosition "\\.\DISPLAY5" -1920 0

Write-Host "`nDone. Verify all monitors are in the right position and orientation." -ForegroundColor Green
Write-Host "If anything is off, open Windows Display Settings to manually fix." -ForegroundColor Yellow
