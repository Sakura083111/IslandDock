#requires -Version 5.1
param(
    [string]$Version = '0.10.0',
    [string]$MakeNsis = 'makensis.exe'
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part version, for example 0.1.0.' }
$compiler = (Get-Command $MakeNsis -CommandType Application -ErrorAction Stop).Source
& (Join-Path $PSScriptRoot 'build.ps1') -Version $Version
& $compiler '/V3' "/DVERSION=$Version" (Join-Path $PSScriptRoot 'installer\IslandDock.nsi')
if ($LASTEXITCODE -ne 0) { throw 'IslandDock installer compilation failed.' }
$installer = Join-Path $PSScriptRoot "dist\IslandDock-Setup-$Version-x64.exe"
foreach ($file in @($installer, "$PSScriptRoot\dist\IslandDock.exe", "$PSScriptRoot\dist\IslandGlass.dll")) {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($file)
    if ($info.ProductName -ne 'IslandDock' -or $info.ProductVersion -ne "$Version.0") {
        throw "Product metadata mismatch in $file"
    }
}
$algorithm = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead($installer)
try {
    $hash = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '').ToLowerInvariant()
} finally {
    $stream.Dispose()
    $algorithm.Dispose()
}
'{0}  {1}' -f $hash, (Split-Path -Leaf $installer) | Set-Content -Encoding Ascii (Join-Path $PSScriptRoot 'dist\SHA256SUMS.txt')
Write-Output $installer
