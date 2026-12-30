# Runs Unity without a window and waits only for Unity itself, not the licensing helper it leaves behind.
# Example: .\Tools\run-unity.ps1 -Name setup -Method QuietHands.EditorTools.ProjectSetup.Run
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$Method = '',
    [string]$Target = '',
    [string[]]$Extra = @(),
    [int]$TimeoutSeconds = 540,
    [switch]$NoQuit
)
$project = Split-Path -Parent $PSScriptRoot
$unity = "$env:ProgramFiles\Unity\Hub\Editor\2021.3.45f1\Editor\Unity.exe"
$logDir = Join-Path $project 'Logs'
New-Item -ItemType Directory -Force $logDir | Out-Null
$log = Join-Path $logDir "$Name.log"

$unityArgs = @('-batchmode', '-projectPath', "`"$project`"", '-logFile', "`"$log`"")
if (-not $NoQuit) { $unityArgs += '-quit' }
if ($Target) { $unityArgs += @('-buildTarget', $Target) }
if ($Method) { $unityArgs += @('-executeMethod', $Method) }
$unityArgs += $Extra

$clock = [Diagnostics.Stopwatch]::StartNew()
$process = Start-Process -FilePath $unity -ArgumentList $unityArgs -PassThru
$null = $process.Handle
if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
    Stop-Process -Id $process.Id -Force -Confirm:$false
    "TIMED OUT after $TimeoutSeconds s (stopped Unity process $($process.Id))"
    Get-Content $log -Tail 30
    exit 124
}
"$Name finished in $([math]::Round($clock.Elapsed.TotalSeconds)) s, exit code $($process.ExitCode)"
Select-String -Path $log -Pattern 'error CS\d+', '\[QH\]', 'Exception:', 'An error occurred while resolving packages', 'Aborting batchmode', 'has no available versions', 'cannot be found' |
    ForEach-Object { $_.Line.Trim() } | Select-Object -Unique -First 60
exit $process.ExitCode
