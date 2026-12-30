param([switch]$Build, [switch]$Crowd, [switch]$Online)
# Builds the Windows copy if asked, then runs both two-player tests side by side.
$p = Split-Path -Parent $PSScriptRoot
if ($Build) {
  $b = powershell -NoProfile -ExecutionPolicy Bypass -File "$p\Tools\unity-live.ps1" -Run 'QuietHands.EditorTools.BuildGame.WindowsTest' -Seconds 300 | Where-Object { $_ -match '^(OK Q|FAILED|NO ANSWER|Took|COMPILE)|error CS' }
  $b
  if (-not ($b -match '^OK Q')) { exit 1 }
}
$roles = 'host','client','latehost','lateclient'
if ($Crowd) { $roles = @('crowdhost') + (1..3 | ForEach-Object { "crowd$_" }) }
if ($Online) { $roles = 'onlinehost', 'onlineclient'; Remove-Item "$p\Logs\net-code.txt" -ErrorAction SilentlyContinue -Confirm:$false }
$runs = foreach ($r in $roles) {
  Remove-Item "$p\Logs\net-$r.txt" -ErrorAction SilentlyContinue -Confirm:$false
  Start-Process "$p\Builds\WindowsTest\QuietHands.exe" -ArgumentList "-batchmode -nographics -qhnet $r -qhout `"$p\Logs\net-$r.txt`" -logFile `"$p\Logs\net-$r.log`"" -PassThru
}
$c = [Diagnostics.Stopwatch]::StartNew()
while (@($runs | Where-Object { -not $_.HasExited }).Count -and $c.Elapsed.TotalSeconds -lt 130) { Start-Sleep -Milliseconds 400 }
foreach ($r in $runs) { if (-not $r.HasExited) { "Stopped test copy $($r.Id), still running after 130 s"; Stop-Process -Id $r.Id -Force -Confirm:$false } }
foreach ($r in $roles) { "--- $r"; Get-Content "$p\Logs\net-$r.txt" -ErrorAction SilentlyContinue }
"Both tests took $([math]::Round($c.Elapsed.TotalSeconds)) s"
