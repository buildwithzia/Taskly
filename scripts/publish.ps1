# Build in a clean staging directory. A failed run leaves the previous release intact.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$local = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (Test-Path -LiteralPath $local) { $sdk=$local }
elseif ($env:DOTNET_ROOT -and (Test-Path -LiteralPath "$env:DOTNET_ROOT\dotnet.exe")) { $sdk="$env:DOTNET_ROOT\dotnet.exe" }
else { $sdk=(Get-Command dotnet.exe -ErrorAction Stop).Source }
$env:DOTNET_ROOT=Split-Path -Parent $sdk
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
function Invoke-TasklyDotNet([string[]]$Arguments) {
    & $sdk @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed ($LASTEXITCODE)" }
}
Push-Location -LiteralPath $root
try {
    $project='src/Taskly/Taskly.csproj'
    $tests='tests/Taskly.Tests/bin/Release/net10.0-windows10.0.19041.0/Taskly.Tests.dll'
    Invoke-TasklyDotNet @('restore','Taskly.slnx')
    foreach ($config in 'Debug','Release') {
        Invoke-TasklyDotNet @('build','Taskly.slnx','-c',$config,'--no-restore')
    }
    Invoke-TasklyDotNet @($tests)
    Invoke-TasklyDotNet @($tests,'--visual')
    $artifacts=[IO.Directory]::CreateDirectory((Join-Path $root 'artifacts')).FullName
    $staging=[IO.Directory]::CreateDirectory((Join-Path $artifacts ('publish-'+[guid]::NewGuid().ToString('N')))).FullName
    $release=Join-Path $artifacts 'release'
    $version=([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
    $base="Taskly-$version"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    foreach ($flavor in 'win-x64','win-x64-folder','framework-dependent') {
        $name="$base-$flavor"
        $out=Join-Path $staging $name
        $single=$flavor -eq 'win-x64'
        $self=$flavor -ne 'framework-dependent'
        $options=@('publish',$project,'-c','Release','-r','win-x64','-o',$out,
            "-p:SelfContained=$self","-p:PublishSingleFile=$single","-p:PublishReadyToRun=$single",
            "-p:IncludeNativeLibrariesForSelfExtract=$single",'-p:EnableCompressionInSingleFile=false',
            '-p:PublishTrimmed=false','-p:DebugSymbols=false','-p:DebugType=None')
        Invoke-TasklyDotNet $options
        $exe=Get-Item -LiteralPath (Join-Path $out 'Taskly.exe')
        if ($exe.VersionInfo.ProductVersion -ne $version -or !$exe.Length) {throw 'Version or executable check failed'}
        $files=@(Get-ChildItem -LiteralPath $out -Recurse -Force -File)
        if ($single -and $files.Count -ne 1) {throw 'Unexpected single-file output'}
        if (!$single -and !(Test-Path -LiteralPath "$out\e_sqlite3.dll")) {throw 'Missing SQLite native library'}
        if (!$single -and (Test-Path -LiteralPath "$out\coreclr.dll") -ne $self) {throw 'Unexpected runtime layout'}
        if ($files | Where-Object { $_.Name -match '\.(pdb|cs|xaml|csproj|db|db-wal|db-shm|log|bak|tmp|partial|user)$|^Taskly.Tests' }) { throw 'Unexpected distribution content' }
        # Require a working desktop app, native SQLite and a successful restart before promotion.
        $checks = & (Join-Path $PSScriptRoot 'measure.ps1') -Exe $exe.FullName -Runs 2 -Verify -Settle 1
        if ($checks.Count -ne 2 -or ($checks | Where-Object { !$_.Verified -or $_.Tasks -ne 1 })) {
            throw "Packaged application verification failed for $flavor"
        }
        Write-Output "Verified $flavor startup, SQLite, transfer, restart and shutdown"
        $zip=Join-Path $staging "$name.zip"
        [IO.Compression.ZipFile]::CreateFromDirectory($out,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
        $archive=[IO.Compression.ZipFile]::OpenRead($zip)
        try {
            if ($archive.Entries.Count -ne $files.Count -or !$archive.GetEntry('Taskly.exe')) { throw 'Archive validation failed' }
        } finally { $archive.Dispose() }
    }
    & (Join-Path $PSScriptRoot 'installer.ps1') -ReleaseDirectory $staging
    $sums=Get-ChildItem -LiteralPath $staging -Recurse -File | Sort-Object FullName | ForEach-Object {
        $relative=$_.FullName.Substring($staging.Length+1).Replace('\','/')
        $hash=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $relative"
    }
    $sums | Set-Content -LiteralPath (Join-Path $staging 'SHA256SUMS.txt') -Encoding ASCII
    if (Test-Path -LiteralPath $release) {
        if ((Resolve-Path -LiteralPath $release).Path -ne (Join-Path $root 'artifacts\release')) { throw 'Unexpected output directory' }
        Rename-Item -LiteralPath $release -NewName ('previous-'+[guid]::NewGuid().ToString('N'))
    }
    Rename-Item -LiteralPath $staging -NewName 'release'
    Write-Output "Verified release files in $release"
} finally { Pop-Location }
