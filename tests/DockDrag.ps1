# Run in Windows PowerShell -STA on an interactive desktop. No changes to real pins.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$asm=[Reflection.Assembly]::LoadFrom("$PWD\dist\IslandDock.exe")
$st=[Reflection.BindingFlags]'NonPublic,Public,Static'
$ins=[Reflection.BindingFlags]'NonPublic,Public,Instance,DeclaredOnly'
$t=$asm.GetType('Dock')
$dir=Join-Path $env:TEMP ('IslandDrag-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($dir)
$asm.GetType('Shell').GetField('root',$st).SetValue($null,$dir)
$t.GetField('preview',$st).SetValue($null,'test')
if($t.GetField('layoutPath',$st).GetValue($null) -ne "$dir\dock-layout.json"){throw 'Unexpected path'}
$keys=@('alpha','beta','gamma')
$pins=@($keys|ForEach-Object {@{key=$_;label=$_;launcher="$env:windir\System32\notepad.exe"}})
@{pins=$pins;order=$keys}|ConvertTo-Json -Depth 4|Set-Content "$dir\dock-layout.json"
function Pump([int]$ms=350){$frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds($ms);$timer.add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
function Read-Dock($name){return ,$t.GetField($name,$ins).GetValue($d)}
function Call-Dock($name,$point){$a=@();if($point){$a=@($point.PSObject.BaseObject)};$t.GetMethod($name,$ins).Invoke($d,$a)}
function Pos($i,$y=125){[Windows.Point]::new((Read-Dock centers)[$i],$y)}
$d=[Activator]::CreateInstance($t,$true)
try{
$d.Left=120;$d.Top=300;$d.Show();Pump
Call-Dock Press (Pos 2);Call-Dock TrackDrag (Pos 2 -140);Pump 150
if(!(Read-Dock prompt).IsVisible -or (Read-Dock ly) -gt -80){throw 'Lift failed'}
Call-Dock TrackDrag (Pos 3);Call-Dock Release (Pos 3);Pump
if((Read-Dock slots)[3].key -ne 'alpha'){throw 'Return and reorder'}
Call-Dock Press (Pos 3);Call-Dock TrackDrag (Pos 3 -170);Call-Dock CancelDrag;Pump
if(!(Read-Dock builtins).ContainsKey('alpha') -or (Read-Dock lift)){throw 'Cancel failed'}
'PASS lift, return, reorder, cancel'
$window=[Activator]::CreateInstance($asm.GetType('AppWindow'),$true)
(Read-Dock slots)[2].windows.Add($window)
Call-Dock Press (Pos 2);Call-Dock TrackDrag (Pos 2 -140);Call-Dock Release (Pos 2 -140);Pump
if((Read-Dock builtins).ContainsKey('beta') -or (Read-Dock slots)[2].key -ne 'beta'){throw 'Running app lost'}
Call-Dock Press (Pos 3);Call-Dock TrackDrag (Pos 3 -140);Call-Dock Release (Pos 3 -140);Pump
if((Read-Dock slots).Count -ne 4 -or (Read-Dock builtins).ContainsKey('alpha')){throw 'Unpin failed'}
$state=Get-Content "$dir\dock-layout.json" -Raw -Encoding UTF8|ConvertFrom-Json
if($state.pins.key -contains 'alpha' -or $state.pins.key -contains 'beta' -or $state.pins.key -notcontains 'gamma'){throw 'Persistence failed'}
'PASS running and closed apps, saved layout'
}finally{$d.Close()}
