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
$dt=$asm.GetType('Dock')
$dt.GetField('preview',$st).SetValue($null,'qa')
$d=[Activator]::CreateInstance($dt,$true)
$d.Left=60;$d.Top=$w.Top+$w.Height-105;$d.Show();Pump
try{
$type.GetField('dock',$ins).SetValue($w,$d)
function Drop-OnDock{
 $plate=$dt.GetField('plate',$ins).GetValue($d)
 $pt=$w.PointFromScreen($plate.PointToScreen([Windows.Point]::new(10,30)))
 Drag-To 0 $pt.X $pt.Y
}
$exe="$env:windir\System32\notepad.exe"
$link="$dir\IslandPortableQA.lnk"
$lnk=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
$lnk.TargetPath=$exe;$lnk.Save()
$files=[object[]]::new(1);$files[0]=[string[]]@($link,$exe,$link,"$dir\missing.exe")
Call-Pad AddManual $files;Pump
if((Read-Pad manual).Count -ne 2){throw 'Portable validation failed'}
$search.Text='IslandPortableQA';Pump
if((Read-Pad tiles).Count -ne 1){throw 'Portable search failed'}
Drop-OnDock
Drop-OnDock
$state=Get-Content "$dir\dock-layout.json" -Raw -Encoding UTF8|ConvertFrom-Json
if($state.order[2] -ne 'notepad' -or @($state.pins|Where-Object launcher -eq $link).Count -ne 1){throw 'Portable pin failed'}
'PASS search drag to Dock, repeat, placement and shortcut'
$w.Close()
$w=[Activator]::CreateInstance($type,$ins,$null,$arg,$null)
$w.Show();[void]$w.Activate();Pump 800
$type.GetField('dock',$ins).SetValue($w,$d)
(Read-Pad search).Text='IslandPortableQA';Pump
$slot=(Read-Pad tiles)[0].Tag
$apps=$model.GetType().GetField('apps',$ins).GetValue((Read-Pad layout))
Call-Pad RemoveManual @($apps[$slot.id]);Pump
if((Read-Pad tiles).Count -or !(Test-Path $link) -or (Read-Pad manual).Count -ne 1){throw 'Manual removal failed'}
'PASS portable restore and remove without deleting shortcut'
(Read-Pad search).Clear();Pump
Call-Pad Enter @((Read-Pad tiles)[0].Tag,$false);Pump
$entry=(Read-Pad tiles)[0].Tag
Drop-OnDock
if(!(Read-Pad folder) -or (Read-Pad tiles)[0].Tag -ne $entry){throw 'Pin removed folder item'}
$state=Get-Content "$dir\dock-layout.json" -Raw -Encoding UTF8|ConvertFrom-Json
if(!($state.pins|Where-Object { $_.catalog -eq $entry.id -or $_.launcher -eq ('shell:AppsFolder\'+$entry.id)})){throw 'System pin failed'}
'PASS registered application from folder to Dock'
$restored=[Activator]::CreateInstance($dt,$true)
try{
 $pins=$dt.GetField('builtins',$ins).GetValue($restored)
 if($pins['notepad'].launcher -ne $link -or !$pins.ContainsKey($state.order[2])){throw 'Dock restore failed'}
 'PASS Dock pin persistence'
}finally{$restored.Close()}
}finally{$d.Close()}
}finally{$w.Close()}