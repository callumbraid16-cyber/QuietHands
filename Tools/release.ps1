# Runs every check in order, then builds and verifies the Quest app. Stops at the first failure.
param([string]$Version)
$p = Split-Path -Parent $PSScriptRoot; $e = 'QuietHands.EditorTools.'; $live = "$p\Tools\unity-live.ps1"
function Stamp($what) { "=== $what $(Get-Date -Format HH:mm:ss)" }
function Stop-Here($why) { "STOPPED: $why"; exit 1 }
function Invoke-Live([string]$run, [int]$seconds, [switch]$Compile) {
  $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $live); if ($Compile) { $a += '-Compile' }
  powershell @a -Run $run -Seconds $seconds
}

# The account's organisation name is often a real name, so it must not be inside anything that is shared.
$owner = (Select-String -Path "$p\ProjectSettings\ProjectSettings.asset" -Pattern '^\s*organizationId:\s*(\S+)' | Select-Object -First 1).Matches.Groups[1].Value
if (-not $owner) { Stop-Here 'the project is not linked, so online rooms would not work' }
function Test-Owner([byte[]]$bytes) { [Text.Encoding]::ASCII.GetString($bytes).IndexOf($owner, [StringComparison]::OrdinalIgnoreCase) -ge 0 }

Stamp 'Map checks'
$names = 'facility-check', 'walk-test', 'journey-test', 'hole-test'
$began = Get-Date
$o = Invoke-Live "${e}ProjectSetup.Run,${e}GameBuilder.Run,${e}WalkTest.Run,${e}JourneyTest.Run,${e}HoleTest.Run" 280 -Compile
$o | Where-Object { $_ -match '^(FAILED|NO|Took)|QH|error CS|Exception' } | Select-Object -First 15
foreach ($n in $names) {
  $f = Get-Item "$p\Logs\$n.txt" -ErrorAction SilentlyContinue
  if (-not $f -or $f.LastWriteTime -lt $began) { Stop-Here "$n has no new result" }
  $bad = Get-Content $f.FullName | Where-Object { $_ -match '^FAIL' }
  if ($bad) { $bad | Select-Object -First 8; Stop-Here "$n failed" }
}

Stamp 'Play test'
Remove-Item "$p\Logs\round-test.txt" -ErrorAction SilentlyContinue -Confirm:$false
Invoke-Live 'QuietHands.Testing.RoundBot.Launch' 40 | Select-Object -Last 1
$c = [Diagnostics.Stopwatch]::StartNew()
while ($c.Elapsed.TotalSeconds -lt 480 -and -not (Test-Path "$p\Logs\round-test.txt")) { Start-Sleep -Milliseconds 500 }
if (-not (Test-Path "$p\Logs\round-test.txt")) { Stop-Here 'the play test gave no result' }
Start-Sleep 2
$t = Get-Content "$p\Logs\round-test.txt"
"$(@($t -match '^PASS').Count) passed, $(@($t -match '^FAIL').Count) failed"
$t | Where-Object { $_ -match '^FAIL|^ERROR|Drawing per' }
if ($t -match '^FAIL|^ERROR') { Stop-Here 'the play test failed' }

foreach ($set in 'pairs', 'crowd', 'online') {
  Stamp "Multiplayer: $set"
  $o = if ($set -eq 'pairs') { powershell -NoProfile -ExecutionPolicy Bypass -File "$p\Tools\net-test.ps1" -Build } else { powershell -NoProfile -ExecutionPolicy Bypass -File "$p\Tools\net-test.ps1" $(if ($set -eq 'crowd') { '-Crowd' } else { '-Online' }) }
  $o
  if (@($o -match '^DONE 0 failed').Count -ne $(if ($set -eq 'online') { 2 } else { 4 }) -or $o -match '^(FAIL|ERROR|Stopped)') { Stop-Here "multiplayer $set did not pass" }
}

if (Test-Owner ([IO.File]::ReadAllBytes("$p\Builds\WindowsTest\QuietHands_Data\globalgamemanagers"))) { Stop-Here 'the account name is inside the test build' }
'The account name is not in the test build'

Stamp 'Quest build'
$began = Get-Date
Invoke-Live "${e}ProjectSetup.Run,${e}BuildGame.Quest" 1200 | Where-Object { $_ -match '^(OK|FAILED|NO|Took)|QH|error CS' }
$apk = Get-Item "$p\Builds\QuietHands.apk"
if ($apk.LastWriteTime -lt $began) { Stop-Here 'no new Quest app' }
Get-Content "$p\Logs\build.txt" -TotalCount 5 | ForEach-Object { $_.Substring(0, [math]::Min(300, $_.Length)) }
"App: $([math]::Round($apk.Length / 1MB)) MB, $($apk.LastWriteTime)"
$android = "$env:ProgramFiles\Unity\Hub\Editor\2021.3.45f1\Editor\Data\PlaybackEngines\AndroidPlayer"
$tools = Get-ChildItem "$android\SDK\build-tools" -Directory | Sort-Object Name | Select-Object -Last 1
$badge = & "$($tools.FullName)\aapt.exe" dump badging $apk.FullName
$badge | Where-Object { $_ -match '^package|EYE|eye' }
if (-not ($badge -match "versionName='$Version'")) { Stop-Here 'the app has the wrong version' }
$env:JAVA_HOME = "$android\OpenJDK"
$signed = & "$($tools.FullName)\apksigner.bat" verify --verbose $apk.FullName
$code = $LASTEXITCODE; $signed | Select-Object -First 4
if ($code -ne 0) { Stop-Here 'the signature check failed' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($apk.FullName)
$found = foreach ($z in $zip.Entries) { if ($z.FullName -match 'assets/bin/Data' -and $z.Length -lt 300MB) { $m = New-Object IO.MemoryStream; $st = $z.Open(); $st.CopyTo($m); $st.Dispose(); if (Test-Owner $m.ToArray()) { $z.FullName } } }
$zip.Dispose()
if ($found) { Stop-Here "the account name is inside the app: $found" }
'The account name is not in the app'

$v = "$p\Tools\backup-v" + $Version.Substring(0, 3)
if (-not (Test-Path $v)) {
  New-Item -ItemType Directory $v | Out-Null
  foreach ($d in 'Scripts', 'Editor', 'Shaders', 'Models') { Copy-Item "$p\Assets\$d" "$v\$d" -Recurse }
  Copy-Item "$p\HOW-TO-PLAY.md" $v
  Copy-Item $apk.FullName "$v\QuietHands-$Version.apk"
  "Kept a copy in $v"
}
Stamp 'ALL DONE'
