# Builds the Microsoft Store package: publish\store\Tayfly-<version>-x64.msix (unsigned; the Store signs it).
# -Tools: the folder with makeappx.exe and makepri.exe, from the Windows SDK or the
#         NuGet package Microsoft.Windows.SDK.BuildTools (bin\<version>\x64).
param([Parameter(Mandatory)][string]$Tools, [string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = "$root\publish\store"
$layout = "$out\layout"
function Run([string]$exe, [string[]]$arguments) {
    & $exe @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $exe -Leaf) failed with code $LASTEXITCODE" }
}

if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
Run $Dotnet @('publish', "$root\src\Tayfly", '-c', 'Release', '-f', 'net10.0-windows10.0.19041.0', '-r', 'win-x64', '--self-contained',
    '-p:DebugType=none', '-p:DebugSymbols=false', '-v', 'q', '-o', $layout)
Get-ChildItem $layout -Filter *.pdb -Recurse | Remove-Item

$version = (Get-Item "$layout\Tayfly.exe").VersionInfo.FileVersion
if ($version -notmatch '^[1-9]\d*\.\d+\.\d+\.0$') { throw "The Store needs a version like 1.2.3.0, not $version" }
[xml]$manifest = Get-Content "$PSScriptRoot\AppxManifest.xml" -Raw
$manifest.Package.Identity.Version = $version
$manifest.Save("$layout\AppxManifest.xml")
Copy-Item "$PSScriptRoot\Assets" $layout -Recurse
Copy-Item "$root\LICENSE" "$layout\LICENSE.txt"

# resources.pri tells Windows which size of each logo to use. Built from the logos only, not the program files.
$logos = "$out\logos"
if (Test-Path $logos) { Remove-Item $logos -Recurse -Force }
[void](New-Item $logos -ItemType Directory)
Copy-Item "$PSScriptRoot\Assets" $logos -Recurse
$config = "$out\priconfig.xml"
Run "$Tools\makepri.exe" @('createconfig', '/cf', $config, '/dq', 'en-US', '/o')
[xml]$pri = Get-Content $config -Raw
$pri.SelectNodes('//packaging') | ForEach-Object { [void]$_.ParentNode.RemoveChild($_) } # one package for all scales
$pri.Save($config)
Run "$Tools\makepri.exe" @('new', '/pr', $logos, '/cf', $config, '/mn', "$layout\AppxManifest.xml", '/of', "$layout\resources.pri", '/o')
Remove-Item $config
Remove-Item $logos -Recurse

$package = "$out\Tayfly-$($version -replace '\.0$')-x64.msix"
Run "$Tools\makeappx.exe" @('pack', '/d', $layout, '/p', $package, '/o')
"Created $package ({0:N1} MB)" -f ((Get-Item $package).Length / 1MB)
