# Builds one or more gorillas in the open Blender window: .\Tools\gorilla.ps1 0,1,2
param([int[]]$Which = @(0, 1, 2))
$p = Split-Path -Parent $PSScriptRoot; $q = "$p\Tools\live\blender"
foreach ($w in $Which) {
  $r = "$q\gorilla$w.result.txt"; if (Test-Path $r) { Remove-Item $r -Confirm:$false }
  [IO.File]::WriteAllText("$q\gorilla$w.tmp", "WHICH = $w`n" + [IO.File]::ReadAllText("$p\Tools\models\gorillas.py")); Move-Item "$q\gorilla$w.tmp" "$q\gorilla$w.py" -Force
}
$c = [Diagnostics.Stopwatch]::StartNew()
foreach ($w in $Which) { $r = "$q\gorilla$w.result.txt"; while ($c.Elapsed.TotalSeconds -lt 100 -and -not (Test-Path $r)) { Start-Sleep -Milliseconds 300 }; Start-Sleep -Milliseconds 200; if (Test-Path $r) { Get-Content $r -Raw } else { "$w has no result yet" } }
Add-Type -AssemblyName System.Drawing
$names = @('Silverback', 'Scout', 'Subject9')[$Which]
$sheet = New-Object Drawing.Bitmap (600 * $names.Count), 1200; $g = [Drawing.Graphics]::FromImage($sheet); $i = 0
foreach ($n in $names) { $k = 0; foreach ($s in '', '_face') { $x = "$p\Logs\renders\gorilla_$n$s.png"; if (Test-Path $x) { $im = [Drawing.Image]::FromFile($x); $g.DrawImage($im, $i * 600, $k * 600, 600, 600); $im.Dispose() }; $k++ }; $i++ }
$g.Dispose(); $sheet.Save("$p\Logs\renders\gorilla_sheet.png"); $sheet.Dispose()