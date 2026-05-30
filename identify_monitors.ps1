$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$mmt = Join-Path $scriptDir "multimonitortool-x64\MultiMonitorTool.exe"

if (-not (Test-Path $mmt)) {
    Write-Host "MultiMonitorTool.exe not found in $scriptDir" -ForegroundColor Red
    Write-Host "Download it from: https://www.nirsoft.net/utils/multi_monitor_tool.html"
    pause
    exit
}

$outFile = Join-Path $env:TEMP "monitors_info.txt"
& $mmt /stext $outFile
Start-Sleep -Milliseconds 800

Write-Host "`nDetected Displays:`n" -ForegroundColor Cyan
Get-Content $outFile
Write-Host ""
Write-Host "Update MONITOR1, MONITOR2, and TV in CouchGaming.ahk if the DISPLAY numbers don't match." -ForegroundColor Yellow
Write-Host "Press any key to exit..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
