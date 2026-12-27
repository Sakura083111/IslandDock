#requires -Version 5.1
param([switch]$ManagedOnly)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'src'
$output = Join-Path $PSScriptRoot 'dist'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
$metadata = Get-ChildItem $sdk -Recurse -Filter Windows.winmd -ErrorAction SilentlyContinue | Where-Object { $_.Directory.Name -match '^\d+\.\d+\.\d+\.\d+$' } | Sort-Object FullName -Descending | Select-Object -First 1
if (!$metadata) { throw 'Install the Windows 11 SDK with Windows.winmd.' }
New-Item -ItemType Directory -Force -Path $output | Out-Null
$assemblies = @('WPF\PresentationFramework.dll', 'WPF\PresentationCore.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll', 'System.Runtime.WindowsRuntime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll', 'System.Runtime.dll', 'System.Threading.Tasks.dll', 'System.Web.Extensions.dll')
$references = @($assemblies | ForEach-Object { '/r:' + (Join-Path $framework $_) })
$files = @(Get-ChildItem $source -Filter '*.cs' | ForEach-Object FullName)
& (Join-Path $framework 'csc.exe') /nologo /preferreduilang:en-US /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$output\IslandDock.exe" "/r:$($metadata.FullName)" @references @files
if ($LASTEXITCODE -ne 0) { throw 'IslandDock.exe compilation failed.' }
if (!$ManagedOnly) {
    $compiler = Get-Command cl.exe -ErrorAction SilentlyContinue
    if (!$compiler -or $env:VSCMD_ARG_TGT_ARCH -ne 'x64') { throw 'Run this script from an x64 Native Tools Command Prompt for Visual Studio.' }
    Push-Location $output
    try {
        & $compiler.Source /nologo /std:c++20 /EHsc /O2 /MT /LD (Join-Path $source 'IslandGlass.cpp') /link /OUT:IslandGlass.dll user32.lib dwmapi.lib CoreMessaging.lib windowsapp.lib
        if ($LASTEXITCODE -ne 0) { throw 'IslandGlass.dll compilation failed.' }
    } finally {
        Pop-Location
    }
}
Write-Output "Build output: $output"
