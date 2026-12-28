# Run manually from the repo root with Windows PowerShell -STA on an interactive desktop.
# This uses only disposable windows from a second process. Do not interact until it exits.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$asm=[Reflection.Assembly]::LoadFrom("$PWD\dist\IslandDock.exe")
$st=[Reflection.BindingFlags]'Public,NonPublic,Static'
$ins=[Reflection.BindingFlags]'Public,NonPublic,Instance'
$type=$asm.GetType('Dock')
$type.GetField('preview',$st).SetValue($null,'test')
$dock=[Activator]::CreateInstance($type,$true)
$testFile=Join-Path $PWD 'dist/StageFixture.ps1'
@"
Add-Type -AssemblyName PresentationFramework
`$app=[Windows.Application]::new()
foreach(`$n in 1..3){
 `$f=[Windows.Window]::new()
 `$f.Title="Island QA `$n";`$f.Width=520;`$f.Height=340;`$f.Left=110+`$n*150;`$f.Top=100+`$n*40
 `$f.Background=@('SkyBlue','LightSeaGreen','Salmon')[`$n-1]
 `$text=[Windows.Controls.TextBlock]::new();`$text.Text="IslandDock    /    0`$n";`$text.FontSize=32;`$text.HorizontalAlignment="Center";`$text.VerticalAlignment="Center";`$text.Foreground='White';`$f.Content=`$text
 `$f.Show()
}
`$t=New-Object Windows.Threading.DispatcherTimer;`$t.Interval=[timespan]::FromSeconds(26);`$t.add_Tick({`$app.Shutdown()});`$t.Start()
`$null=`$app.Run()
"@|Set-Content $testFile -Encoding utf8
$proc=Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile -STA -ExecutionPolicy Bypass -File dist/StageFixture.ps1' -PassThru
Start-Sleep 2
$read=$asm.GetType("WindowList").GetMethod("Read",$st)
$list=$read.Invoke($null,@($false))
[void]$list.RemoveAll([Predicate[object]]{param($a) $a.pid -ne $proc.Id -or $a.title -notlike 'Island QA *'})
if($list.Count -ne 3){throw 'Wrong number of test windows'}
$all=$list|Sort-Object title
$a,$b,$c=$all
$a.key='test1';$b.key='test2';$c.key='test3'
$shell=$asm.GetType('Shell')
function Show-TestApp($x,$n){$null=$shell.GetMethod('ShowWindow',$st).Invoke($null,@($x.hwnd,[int]$n))}
function Is-Mini($x){$shell.GetMethod('IsIconic',$st).Invoke($null,@($x.hwnd))}
function Pump { $frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds(450);$timer.add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
try{
$null=$shell.GetMethod('SetForegroundWindow',$st).Invoke($null,@($a.hwnd))
Show-TestApp $c 7
Pump
$type.GetMethod("SwitchGroup",$ins).Invoke($dock,@($a.psobject.BaseObject,$list))
Pump
"parked "+(Is-Mini $b)+" prior minimized "+(Is-Mini $c)
if(!(Is-Mini $b) -or !(Is-Mini $c) -or (Is-Mini $a)){throw 'Stage park failed'}
$type.GetMethod("StopStage",$ins).Invoke($dock,@())
Pump
if((Is-Mini $b) -or !(Is-Mini $c)){throw 'Restore failed'}
'PASS stage restore and manual minimize'
Show-TestApp $b 3
Pump
$null=$shell.GetMethod('SetForegroundWindow',$st).Invoke($null,@($a.hwnd))
Pump
$type.GetMethod("SwitchGroup",$ins).Invoke($dock,@($a.psobject.BaseObject,$list))
Pump
if(!(Is-Mini $b)){throw 'Zoomed window failed to minimize'}
$gr=$type.GetField('groups',$ins).GetValue($dock)
$gr['test2']='test1'
"Focus before group restore "+($type.GetMethod("FrontApp",$st).Invoke($null,@()) -eq $a.hwnd)
$type.GetMethod("SwitchGroup",$ins).Invoke($dock,@($a.psobject.BaseObject,$list))
Pump
if((Is-Mini $b) -or !$type.GetMethod('IsZoomed',$st).Invoke($null,@($b.hwnd))){throw 'Zoom restore failed'}
if($type.GetMethod("FrontApp",$st).Invoke($null,@()) -ne $a.hwnd){throw 'Focus changed during group restore'}
'PASS maximized group and keyboard focus'
$type.GetMethod('Separate',$ins).Invoke($dock,@())
if($gr.Count){throw 'Separate failed'}
Show-TestApp $b 9
Pump
$deck=$asm.GetType('WindowDeck')
$choice=$deck.GetField('pick',$ins).FieldType
$icon=$deck.GetField('icon',$ins).FieldType
$pick=[Delegate]::CreateDelegate($choice,$dock,$type.GetMethod('SelectStage',$ins))
$img=[Delegate]::CreateDelegate($icon,$dock,$type.GetMethod('DeckIcon',$ins))
foreach($rail in @($false,$true)){
$w=[Activator]::CreateInstance($deck,@($rail,$pick,$img))
$w.Present($list);$w.Show();Pump
$cards=$deck.GetField('cards',$ins).GetValue($w)
$valid=@($cards|Where-Object {$_.GetType().GetField('thumb',$ins).GetValue($_).ToInt64() -ne 0}).Count
"rail=$rail registered=$valid"
if($valid -ne 3){throw 'Missing preview'}
$w.Close();Pump
if($cards.Count){throw 'Preview leak'}
}
}finally{
foreach($a in $list){if($a.pid -eq $proc.Id){$null=$asm.GetType('IslandMenu').GetMethod('PostMessageW',$st).Invoke($null,@($a.hwnd,16,[IntPtr]::Zero,[IntPtr]::Zero))}}
}