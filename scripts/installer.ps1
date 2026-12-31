param([string]$ReleaseDirectory = (Join-Path $PSScriptRoot '..\artifacts\release'))
$ErrorActionPreference = 'Stop'
$release = (Resolve-Path -LiteralPath $ReleaseDirectory).Path
$project = Join-Path $PSScriptRoot '..\src\Taskly\Taskly.csproj'
$version = ([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
$exe = Get-Item -LiteralPath (Join-Path $release "Taskly-$version-win-x64\Taskly.exe")
if ($exe.VersionInfo.ProductVersion -ne $version) { throw 'Publish the matching single-file executable first.' }

# Keep build tools out of the distribution. Verify the pinned archive before extraction.
$tools = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '..\artifacts\installer-tools')).FullName
$package = Join-Path $tools 'tools.innosetup.6.7.3.nupkg'
if (!(Test-Path -LiteralPath $package)) {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile $package
}
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4') {
    throw 'Unexpected Inno Setup package hash.'
}
$compiler = Join-Path $tools '6.7.3\tools\ISCC.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, (Join-Path $tools '6.7.3'))
}
& $compiler '/Qp' "/DAppVersion=$version" "/DAppExe=$($exe.FullName)" "/O$release" (Join-Path $PSScriptRoot 'Taskly.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
$setup = Get-Item -LiteralPath (Join-Path $release "Taskly-Setup-$version.exe")
$manifest = Join-Path $release 'SHA256SUMS.txt'
if (Test-Path -LiteralPath $manifest) {
    $lines = @(Get-Content -LiteralPath $manifest | Where-Object { !$_.EndsWith("  $($setup.Name)") })
    $hash = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    ($lines + "$hash  $($setup.Name)") | Set-Content -LiteralPath $manifest -Encoding ASCII
}
Write-Output "Created $($setup.FullName)"
