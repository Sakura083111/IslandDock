#requires -Version 5.1
# Run with Windows PowerShell -STA after build.ps1. Leave the user's desktop alone.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore
$asm=[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $PSScriptRoot) 'dist\IslandDock.exe'))
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
$member=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$tile=$asm.GetType('Tile',$true)
$city=[Activator]::CreateInstance($asm.GetType('WeatherCity',$true))
$city.name='Test'
$city.latitude=25.04
$city.longitude=102.71
$web=$tile.GetMethod('WebPage',$static)
function Assert-Desktop([bool]$passed,[string]$label){
    if(!$passed){throw "Failed: $label"}
    "PASS $label"
}
Assert-Desktop ($web.Invoke($null,@(2,$null)) -eq $null) 'choose city before navigating'
Assert-Desktop ($web.Invoke($null,@(2,$city)) -eq 'https://www.windy.com/25.04/102.71') 'selected city'
$city.latitude=-33
$city.longitude=0
Assert-Desktop ($web.Invoke($null,@(2,$city)) -eq 'https://www.windy.com/-33.0/0.0') 'signed coordinates with decimal point'
$sites=@(0,1,2,3) | ForEach-Object { ([uri]$web.Invoke($null,@([int]$_,$city))).Host }
Assert-Desktop (($sites -join ',') -eq 'time.now,www.haorili.cn,www.windy.com,support.microsoft.com') 'widget sites'
$drag=$tile.GetMethod('IsDrag',$static)
Assert-Desktop (!$drag.Invoke($null,@([Windows.Vector]::new(0,0))) -and $drag.Invoke($null,@([Windows.Vector]::new(-100,0)))) 'click versus drag'
$dir=Join-Path ([IO.Path]::GetTempPath()) ('IslandDock-tests-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$asm.GetType('Shell').GetField('root',$static).SetValue($null,$dir)
$dock=$asm.GetType('Dock',$true)
$dock.GetField('preview',$static).SetValue($null,'test')
$launchers=$dock.GetField('actions',$static).GetValue($null)
function New-TestDock { [Activator]::CreateInstance($dock,$true) }
function Get-Keys($d) { ($dock.GetField('slots',$member).GetValue($d) | ForEach-Object {$_.key}) -join ',' }
try{
    # Exercise the offline fallback against a missing local file without contacting a weather service.
    $forecast=$asm.GetType('Forecast',$true)
    $report=[Activator]::CreateInstance($forecast,@($city))
    $missing=[uri]::new((Join-Path $dir 'unavailable.json'))
    $forecast.GetField('url',$member).SetValue($report,$missing.AbsoluteUri)
    $hint='右键刷新天气'
    Assert-Desktop (!$report.Fetch($true) -and $report.range -eq $hint) 'offline weather right-click hint'
    $d=New-TestDock
    'Local pins: '+(Get-Keys $d)
    Assert-Desktop ((Get-Keys $d).Split(',') -notcontains 'openwith') 'no Windows app chooser pinned'
    $layout=$dock.GetField('layoutPath',$static).GetValue($null)
    if($layout -ne (Join-Path $dir 'dock-layout.json')){throw 'Unsafe test directory'}
    [Array]::Clear($launchers,2,7)
    $dock.GetField('order',$member).GetValue($d).Clear()
    $dock.GetMethod('SetDefaults',$member).Invoke($d,@($null))
    $dock.GetMethod('AddDefaultsInOrder',$member).Invoke($d,@())
    $only=$dock.GetField('order',$member).GetValue($d) -join ','
    Assert-Desktop ($only -eq '@desktop,@apps,@downloads,@trash') 'no optional programs installed'
    $note=[IO.Path]::Combine([Environment]::SystemDirectory,'notepad.exe')
    $saved=@{order=@('notepad','qqmusic','@apps','chrome','@trash');pins=@(
        @{key='notepad';launcher=$note;iconPath=$note;label='Note'},
        @{key='qqmusic'},@{key='chrome'},@{key='@trash'}
    )}
    [IO.File]::WriteAllText($layout,(ConvertTo-Json $saved -Depth 4))
    Assert-Desktop ((Get-Keys (New-TestDock)) -eq '@desktop,@apps,notepad,@trash') 'custom order and missing legacy defaults'
}finally{
    [IO.File]::Delete((Join-Path $dir 'dock-layout.json'))
    [IO.Directory]::Delete($dir)
}

# Half and quarter layouts share exact edges even at fractional DPI.
$menu=$asm.GetType('IslandMenu',$true)
$rect=$menu.GetNestedType('RECT',[Reflection.BindingFlags]'NonPublic')
$region=$menu.GetMethod('Region',$static)
foreach($left in @(0,-1921)){
    $area=[Activator]::CreateInstance($rect)
    $area.x=$left;$area.r=$left+1921;$area.y=47;$area.b=1014
    $boxes=0..7|ForEach-Object {$region.Invoke($null,@($area,[int]$_))}
    foreach($set in @(@(0,1),@(2,3),@(4,5,6,7))){
        $sum=0
        foreach($i in $set){
            $b=$boxes[$i]
            if($b.x -lt $area.x -or $b.r -gt $area.r -or $b.y -lt $area.y -or $b.b -gt $area.b){throw 'Outside work area'}
            $sum+=($b.r-$b.x)*($b.b-$b.y)
        }
        Assert-Desktop ($sum -eq 1921*967) "area $left / $set"
    }
    Assert-Desktop ($boxes[4].r -eq $boxes[5].x -and $boxes[4].b -eq $boxes[6].y -and $boxes[7].x -eq $boxes[6].r -and $boxes[7].y -eq $boxes[5].b) 'shared edges'
}
