param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference='Stop'
$path=(Resolve-Path -LiteralPath $Exe).Path
$test='tests/Taskly.Tests/bin/Release/net10.0-windows10.0.19041.0/Taskly.Tests.dll'
$cases = @('visible','minimized','large','empty')
$samples=foreach ($slot in 0..3) {
    $case=$cases[$slot]
    $key=[guid]::NewGuid().ToString('N')
    if ($case -ne 'empty') {
        $size = if ($case -eq 'large') {10000} else {12}
        & "$env:DOTNET_ROOT\dotnet.exe" $test --seed $key $size | Out-Host
        if ($LASTEXITCODE -ne 0) {throw 'Fixture setup failed'}
    }
    $parameters=@('--temporary',$key,'--probe',"--idle=$slot")
    if ($case -eq 'minimized') { $parameters+='--minimized' }
    $process=Start-Process -FilePath $path -ArgumentList $parameters -PassThru
    $marker = Join-Path $env:TEMP "TasklyChecks\$key\$($process.Id)"
    $limit=[Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path "$marker.ready")) {
        if ($process.HasExited -or $limit.Elapsed.TotalSeconds -gt 40) { throw "Startup failed $marker" }
        Start-Sleep -Milliseconds 50
    }
    [pscustomobject]@{Name=$case;Process=$process;Marker=$marker;Cpu=0.0;Clock=$null}
}
Start-Sleep -Seconds 5
foreach ($s in $samples) {
    $s.Process.Refresh()
    $s.Cpu=$s.Process.TotalProcessorTime.TotalMilliseconds
    $s.Clock=[Diagnostics.Stopwatch]::StartNew()
}
Start-Sleep -Seconds 60
foreach ($s in $samples) {
    $p=$s.Process
    $p.Refresh()
    $ms=$s.Clock.Elapsed.TotalMilliseconds
    if ($p.HasExited -or $p.Path -ne $path -or $p.MainWindowTitle -notlike 'Taskly *idle test*') {
        Write-Warning "Invalid interval for $($s.Name)"
        continue
    }
    $cpu=$p.TotalProcessorTime.TotalMilliseconds-$s.Cpu
    $data=Get-Content -Raw -LiteralPath "$($s.Marker).ready" | ConvertFrom-Json
    [pscustomobject]@{Case=$s.Name;Milliseconds=$ms;Tasks=$data.count;CpuMs=$cpu;CorePct=100*$cpu/$ms;
        HostPct=100*$cpu/$ms/[Environment]::ProcessorCount;WorkingMiB=$p.WorkingSet64/1MB;PrivateMiB=$p.PrivateMemorySize64/1MB}
}
foreach ($s in $samples) {
    $p=$s.Process
    if (!$p.HasExited -and $p.Path -eq $path -and $p.MainWindowTitle -like 'Taskly *idle test*') {
        [void]$p.CloseMainWindow()
        if (!$p.WaitForExit(12000) -or $p.ExitCode -ne 0) { throw "Failed test shutdown" }
    }
}
