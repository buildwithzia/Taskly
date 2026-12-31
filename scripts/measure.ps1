param(
    [Parameter(Mandatory)][string]$Exe,
    [Guid]$Profile = [Guid]::NewGuid(),
    [int]$Runs = 1,
    [int]$Settle = 2,
    [int]$Idle = 0,
    [switch]$Verify,
    [switch]$Minimized,
    [switch]$Hardware,
    [switch]$Activation
)
$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path -LiteralPath $Exe).Path
$id = $Profile.ToString('N')
$folder = Join-Path $env:TEMP "TasklyChecks\$id"
$arguments = @('--temporary',$id,'--probe')
if ($Verify) { $arguments += '--verify' }
if ($Minimized -or $Activation) { $arguments += '--minimized' }
if ($Hardware) { $arguments += '--hardware' }
for ($i=1;$i -le $Runs;$i++) {
    $p = Start-Process -FilePath $exePath -WorkingDirectory (Split-Path $exePath) -ArgumentList $arguments -PassThru
    $marker = Join-Path $folder "$($p.Id)"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path -LiteralPath "$marker.ready")) {
        if ($p.HasExited -or $watch.Elapsed.TotalSeconds -gt 40 -or (Test-Path -LiteralPath "$marker.failed")) {
            throw "Probe did not complete for PID $($p.Id) in $folder"
        }
        Start-Sleep -Milliseconds 40
    }
    $data = Get-Content -LiteralPath "$marker.ready" -Raw | ConvertFrom-Json
    if ($Activation) {
        $second = Start-Process -FilePath $exePath -ArgumentList @('--temporary',$id,'--probe') -PassThru
        if (!$second.WaitForExit(8000) -or $second.ExitCode -ne 0 -or $p.HasExited) { throw "Second instance failed to exit" }
        Start-Sleep -Milliseconds 400
        if ((Get-Content -LiteralPath "$marker.state" -Raw) -ne 'Normal') { throw 'Existing window did not restore' }
    }
    Start-Sleep -Seconds $Settle
    $p.Refresh()
    $cpu = $p.TotalProcessorTime
    $watch.Restart()
    if ($Idle) { Start-Sleep -Seconds $Idle }
    $p.Refresh()
    $ms = $watch.Elapsed.TotalMilliseconds
    $delta = ($p.TotalProcessorTime - $cpu).TotalMilliseconds
    if ($p.Path -ne $exePath -or !$p.Responding -or $p.MainWindowTitle -ne 'Taskly') { throw "Unexpected or unresponsive window" }
    $ws = $p.WorkingSet64
    $privateBytes = $p.PrivateMemorySize64
    if (!$p.CloseMainWindow() -or !$p.WaitForExit(15000) -or $p.ExitCode -ne 0) { throw "Probe failed to shut down" }
    if ($Verify -and !$data.verified) { throw "Release verification failed" }
    [pscustomobject]@{
        Profile=$id; Run=$i; ReadyMs=[math]::Round($data.elapsed,1)
        WorkingMiB=[math]::Round($ws/1MB,2); PrivateMiB=[math]::Round($privateBytes/1MB,2)
        HeapMiB=[math]::Round($data.heap/1MB,2)
        Nodes=$data.nodes; Editors=$data.editors; Tasks=$data.count; Dark=$data.dark; Verified=$data.verified
        IdleSeconds=$Idle; CpuMs=$delta
        OneCorePct=$(if ($Idle) { [math]::Round(100*$delta/$ms,4) })
        MachinePct=$(if ($Idle) { [math]::Round(100*$delta/$ms/[Environment]::ProcessorCount,4) })
    }
}
