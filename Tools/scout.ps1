# Builds the game's gorilla in the open Blender window and makes one picture of it.
$p = Split-Path -Parent $PSScriptRoot; $q = "$p\Tools\live\blender"; $r = "$q\scout_game.result.txt"
if (Test-Path $r) { Remove-Item $r -Confirm:$false }
Copy-Item "$p\Tools\models\scout_game.py" "$q\scout_game.py"
$c = [Diagnostics.Stopwatch]::StartNew()
while ($c.Elapsed.TotalSeconds -lt 280 -and -not (Test-Path $r)) { Start-Sleep -Milliseconds 300 }
Start-Sleep -Milliseconds 300
if (Test-Path $r) { $t = Get-Content $r -Raw; $t.Substring(0, [math]::Min(2500, $t.Length)) } else { 'No result yet' }
Add-Type -AssemblyName System.Drawing
$sheet = New-Object Drawing.Bitmap 2100, 700; $g = [Drawing.Graphics]::FromImage($sheet); $i = 0
foreach ($n in 'body', 'face', 'back') { $x = "$p\Logs\renders\scout_$n.png"; if (Test-Path $x) { $im = [Drawing.Image]::FromFile($x); $g.DrawImage($im, $i * 700, 0, 700, 700); $im.Dispose() }; $i++ }
$g.Dispose(); $sheet.Save("$p\Logs\renders\scout_sheet.png"); $sheet.Dispose()
