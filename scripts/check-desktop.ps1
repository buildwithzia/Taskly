param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
if (!$env:DOTNET_ROOT -and (Test-Path -LiteralPath "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe")) {
    $env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"
}
$path = (Resolve-Path -LiteralPath $Exe).Path
$id = [guid]::NewGuid().ToString('N')
$folder = Join-Path $env:TEMP "TasklyChecks\$id"
foreach ($startup in $false,$true) {
    $arguments = @('--temporary',$id,'--probe','--check-desktop')
    if ($startup) { $arguments += '--startup' }
    $p = Start-Process -FilePath $path -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (!$p.WaitForExit(20000)) { throw "Taskly desktop check timed out in $folder" }
    $report = Get-Content -Raw -LiteralPath (Join-Path $folder "$($p.Id).desktop")
    Write-Output $report
    if ($p.ExitCode -ne 0 -or $report -match 'FAIL' -or ($startup -and $report -notmatch 'PASS tray')) {
        throw "Desktop probe failed in $folder"
    }
}
Write-Output 'PASS tray Exit terminated the process'
