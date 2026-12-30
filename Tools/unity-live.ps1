# Sends steps to the open Unity window. Example: .\Tools\unity-live.ps1 -Compile -Run QuietHands.EditorTools.ProjectSetup.Run
param([string[]]$Run = @(), [switch]$Compile, [int]$Seconds = 55)
$Run = @($Run | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$project = Split-Path -Parent $PSScriptRoot
$queue = "$project\Tools\live\unity"
$log = "$env:LOCALAPPDATA\Unity\Editor\Editor.log", "$project\Logs\editor.log" | Where-Object { Test-Path $_ } | Sort-Object { (Get-Item $_).LastWriteTimeUtc } -Descending | Select-Object -First 1
$clock = [Diagnostics.Stopwatch]::StartNew()

function Read-NewLog([long]$from) {
    $fs = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
    if ($from -gt $fs.Length) { $from = 0 }
    [void]$fs.Seek($from, 'Begin')
    $text = (New-Object IO.StreamReader $fs).ReadToEnd()
    $fs.Dispose()
    $text
}
function Show-Problems([long]$from) {
    (Read-NewLog $from) -split "`n" | Where-Object { $_ -match 'error CS\d+|\[QH\]|Exception|Shader error|rror in ''' } |
        ForEach-Object { $_.Trim() } | Select-Object -Unique -First 40
}
function Send-Step([string]$command) {
    $id = [guid]::NewGuid().ToString('N')
    Set-Content "$queue\$id.tmp" $command -Encoding ascii
    Move-Item "$queue\$id.tmp" "$queue\$id.cmd"
    while (-not (Test-Path "$queue\$id.result.txt")) {
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { return "NO ANSWER after $Seconds s: $command" }
        Start-Sleep -Milliseconds 300
    }
    Start-Sleep -Milliseconds 150
    $text = Get-Content "$queue\$id.result.txt" -Raw
    Remove-Item "$queue\$id.result.txt" -Confirm:$false
    $text
}

$start = (Get-Item $log).Length
if ($Compile) {
    $ready = "$queue\ready.txt"
    $old = (Get-Item $ready).LastWriteTimeUtc
    Send-Step 'refresh'
    $quiet = [Diagnostics.Stopwatch]::StartNew()
    while ((Get-Item $ready).LastWriteTimeUtc -eq $old) {
        if ((Read-NewLog $start) -match 'error CS\d+') { 'COMPILE FAILED'; Show-Problems $start; exit 1 }
        if ($quiet.Elapsed.TotalSeconds -gt 30) { 'No recompile needed'; break }
        Start-Sleep -Milliseconds 300
    }
}
$clock.Restart()
foreach ($step in $Run) {
    $answer = Send-Step $step
    $answer
    if ($answer -notmatch '^OK') { break }
}
Show-Problems $start
"Took $([math]::Round($clock.Elapsed.TotalSeconds)) s"
