# Run manually from repository root with Windows PowerShell -STA after building.
# Reads AppsFolder without launching any app. Uses an isolated, temporary layout.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$asm=[Reflection.Assembly]::LoadFrom("$PWD\dist\IslandDock.exe")
$st=[Reflection.BindingFlags]'NonPublic,Public,Static'
$ins=[Reflection.BindingFlags]'NonPublic,Public,Instance,DeclaredOnly'
$type=$asm.GetType('Launchpad')
$dir=Join-Path $env:TEMP ('IslandLaunch-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$asm.GetType('Shell').GetField('root',$st).SetValue($null,$dir)
if($type.GetField('path',$st).GetValue($null) -ne "$dir\launchpad.json"){throw 'Wrong settings path'}
function Pump([int]$ms=260){$frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds($ms);$timer.add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
function Read-Pad($field){return ,$type.GetField($field,$ins).GetValue($w)}
function Call-Pad($name,$params){Write-Verbose $name;for($i=0;$i -lt $params.Length;$i++){$params[$i]=$params[$i].PSObject.BaseObject};$type.GetMethod($name,$ins).Invoke($w,$params)}
function Drag-To($i,[double]$x,[double]$y){
 $t=(Read-Pad tiles)[$i];$slot=$t.Tag
 $type.GetField('pressed',$ins).SetValue($w,$slot)
 $type.GetField('down',$ins).SetValue($w,[Windows.Point]::new(0,0))
 $point=[Windows.Point]::new($x,$y)
 Call-Pad Track @($point);Call-Pad Finish @($point);Pump
}
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$arg=[object[]]::new(1);$arg[0]=[string[]]@('Google Chrome','ChatGPT','Microsoft Edge','Visual Studio Code','Steam')
$w=[Activator]::CreateInstance($type,$ins,$null,$arg,$null)
try{
$w.Show();[void]$w.Activate()
for($i=0;$i -lt 45 -and !$type.GetField('layout',$ins).GetValue($w);$i++){Pump}
if(!$w.IsVisible){throw 'closed before test'}
"initial load ms "+($i*260)
Pump 2200
$tiles=Read-Pad tiles
"page items "+$tiles.Count+" icons ready "+$type.GetField("cache",$st).GetValue($null).Count
if($tiles.Count -lt 3){throw 'Empty launcher'}

$pos=$tiles[1].TranslatePoint([Windows.Point]::new(0,0),$w)
$first=$tiles[0].Tag
Drag-To 0 ($pos.X+$tiles[1].Width-10) ($pos.Y+$tiles[1].Height/2)
if((Read-Pad tiles)[1].Tag -ne $first){throw 'Reorder failed'}
Drag-To 0 ($pos.X+$tiles[1].Width/2) ($pos.Y+$tiles[1].Height/2-10)
if(!(Read-Pad folder)){throw 'Group failed'}
(Read-Pad folderName).Text='QA'
Call-Pad Back @();Pump
$json=Get-Content "$dir\launchpad.json" -Raw -Encoding UTF8|ConvertFrom-Json
if($json[0].title -ne 'QA' -or $json[0].children.Count -ne 2){throw 'Saved folder invalid'}
"PASS reorder, create, rename and save"
$w.Close()
$w=[Activator]::CreateInstance($type,$ins,$null,$arg,$null)
$w.Show();[void]$w.Activate();Pump 1100
if((Read-Pad tiles)[0].Tag.title -ne "QA" -or (Read-Pad tiles)[0].Tag.children.Count -ne 2){throw 'Reopen did not restore folder'}
'PASS persisted folder after reopen'
$search=Read-Pad search
$model=Read-Pad layout
$map=$model.GetType().GetField('apps',$ins).GetValue($model)
$search.Text=$map[$first.id].name;Pump
if((Read-Pad tiles).Tag.id -notcontains $first.id){throw 'Search failed'}
$search.Clear();Pump
Call-Pad Enter @((Read-Pad tiles)[0].Tag,$false);Pump
Drag-To 0 50 90
if((Read-Pad folder) -or (Read-Pad tiles)[0].Tag.children.Count -ne 1){throw 'Extract failed'}
if($map.Count -gt ((Read-Pad capacity)+1)){
    Call-Pad Flip @([int]1);Pump
    if((Read-Pad page) -ne 1){throw 'Page failed'}
}
'PASS search, drag out and page'
}finally{$w.Close()}