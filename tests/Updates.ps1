#requires -Version 5.1
param([switch]$Live)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $root 'dist\IslandDock.exe'))
$type=$assembly.GetType('DockRelease',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$parse=$type.GetMethod('Parse',$static)
$asset=[ordered]@{
    name='IslandDock-Setup-0.10.0-x64.exe'
    browser_download_url='https://github.com/Sakura083111/IslandDock/releases/download/v0.10.0/IslandDock-Setup-0.10.0-x64.exe'
    size=256
    digest='sha256:'+('0'*64)
    state='uploaded'
}
$release=[ordered]@{tag_name='v0.10.0';draft=$false;prerelease=$false;assets=@($asset)}
function Read-Release([version]$current){
    $json=ConvertTo-Json $release -Depth 5 -Compress
    $parse.Invoke($null,@($json.psobject.BaseObject,$current))
}
function Assert-Rejected {
    try{ $null=Read-Release '0.9.0' }catch{
        if($_.Exception.GetBaseException() -is [IO.InvalidDataException]){return}
        throw
    }
    throw 'Untrusted release was accepted'
}
$new=Read-Release '0.9.0'
if(!$new -or (Read-Release '0.10.0') -or (Read-Release '1.0.0')){throw 'Version comparison failed'}
foreach($key in 'draft','prerelease'){
    $release[$key]=$true
    if(Read-Release '0.9.0'){throw "Unexpected $key"}
    $release[$key]=$false
}
foreach($key in 'name','browser_download_url','digest','size','state'){
    $value=$asset[$key]
    $asset[$key]=if($key -eq 'size'){0}else{'invalid'}
    Assert-Rejected
    $asset[$key]=$value
}
$release.tag_name='v0.10.0-beta'
Assert-Rejected
$file=[IO.Path]::GetTempFileName()
try{
    [IO.File]::WriteAllBytes($file,[byte[]]::new(256))
    $stream=[IO.File]::OpenRead($file)
    try{
        $type.GetMethod('Verify',$instance).Invoke($new,@($stream))
        throw 'Modified package was accepted'
    }catch{
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
    }finally{$stream.Dispose()}
}finally{[IO.File]::Delete($file)}
'PASS version order, drafts, pre-releases, invalid URLs, incomplete assets and corrupt packages'
$manifest=$type.GetMethod('ParseSums',$static)
$redirect='https://github.com/Sakura083111/IslandDock/releases/download/v0.10.0/SHA256SUMS.txt'
$sum=('a'*64)+'  IslandDock-Setup-0.10.0-x64.exe'
if(!$manifest.Invoke($null,@($sum,$redirect,[version]'0.9.9')) -or
    $manifest.Invoke($null,@($sum,$redirect,[version]'0.10.0'))){throw 'Manifest version mismatch'}
foreach($case in @(
    @($sum,$redirect.Replace('github.com','example.org')),
    @($sum,$redirect.Replace('0.10.0','0.10.1')),
    @($sum.Substring(1),$redirect),
    @($sum.Replace('x64','arm64'),$redirect),
    @($sum+"`n"+$sum,$redirect)
)){
    try{
        $null=$manifest.Invoke($null,@($case[0],$case[1],[version]'0.9.9'))
        throw 'Invalid release manifest accepted'
    }catch{
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
    }
}
'PASS official manifest, version binding, malformed hashes, wrong hosts, architectures and duplicate entries'
if($Live){
    $latest=$type.GetMethod('Check',$static).Invoke($null,@([version]'0.0.0'))
    $file=Join-Path ([IO.Path]::GetTempPath()) ("island-test-"+[guid]::NewGuid()+".exe")
    try{
        $type.GetMethod('Download',$instance).Invoke($latest,@($file.psobject.BaseObject,[Action[int]]{param($n)}))
        $stream=[IO.File]::OpenRead($file)
        try{$type.GetMethod('Verify',$instance).Invoke($latest,@($stream))}
        finally{$stream.Dispose()}
        'PASS live GitHub latest, download, SHA-256 and metadata v'+$type.GetField('Version',$instance).GetValue($latest)
    }finally{[IO.File]::Delete($file)}
}
