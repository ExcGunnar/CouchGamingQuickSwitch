# Emergency recovery: force desk layout without the AHK script.
# Uses the same helper as the hotkeys (Windows SetDisplayConfig, monitors matched by EDID ID).
$exe = Join-Path $PSScriptRoot "displayswitch\DisplaySwitch.exe"
if (-not (Test-Path $exe)) {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /optimize "/out:$exe" (Join-Path $PSScriptRoot "displayswitch\DisplaySwitch.cs")
}
& $exe apply "DELA1E4:3440x1440@175,0,0" "DELA0B2:1920x1080@60,-1920,0"
if ($LASTEXITCODE -eq 0) { Write-Host "Desk layout restored." -ForegroundColor Green }
else { Write-Host "Failed (exit $LASTEXITCODE). Use Win+P or Settings > Display." -ForegroundColor Red }
