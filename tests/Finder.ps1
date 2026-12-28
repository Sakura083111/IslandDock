# Run in Windows PowerShell -STA from the repository root after package.ps1.
# Uses unique fixtures in TEMP. -Recycle also moves one disposable item to the Recycle Bin.
param([switch]$Recycle)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Drawing
$asm=[Reflection.Assembly]::LoadFrom("$PWD\dist\IslandDock.exe")
$st=[Reflection.BindingFlags]'Public,NonPublic,Static'
$ins=[Reflection.BindingFlags]'Public,NonPublic,Instance'
$type=$asm.GetType('Finder',$true)
$dir=Join-Path $env:TEMP ('IslandFinder-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$asm.GetType('Shell').GetField('root',$st).SetValue($null,$dir)
function Pump { $frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds(540);$timer.add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
function Run-Method($method,$values){for($i=0;$i -lt $values.Length;$i++){$values[$i]=$values[$i].PSObject.BaseObject}; $type.GetMethod($method,$ins).Invoke($w,$values)}
function Get-FieldValue($name){$type.GetField($name,$ins).GetValue($w)}
function Operate([int]$n,[string[]]$items,[string]$dest,[string]$name){
 $parameters=[object[]]::new(6)
 $parameters[0]=[IntPtr]::Zero;$parameters[1]=$n;$parameters[2]=$items;$parameters[3]=$items.Length;$parameters[4]=$dest;$parameters[5]=$name
 $hr=$type.GetMethod("FinderChange",$st).Invoke($null,$parameters)
 if($hr -ne 0){throw "operation $n failed $hr"}
}
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$w=[Activator]::CreateInstance($type,$true)
try{
foreach($name in 'Design','Research','Photos','Music'){[void][IO.Directory]::CreateDirectory((Join-Path $dir $name))}
[IO.File]::WriteAllText("$dir\Notes.txt","IslandDock")
[IO.File]::WriteAllText("$dir\README.md","Finder")
[IO.File]::WriteAllText("$dir\Schedule.csv","1,2,3")
$w.Show();Run-Method Navigate @($dir);Pump;Pump
$list=Get-FieldValue files
"visible "+$list.Items.Count
if($list.Items.Count -ne 7){throw "Folder not loaded: $((Get-FieldValue info).Text)"}
$list.SelectedIndex=0;Pump

$valid=$type.GetMethod("GoodName",$st)
foreach($bad in @('..','NUL.txt','a:stream','x/escape','a.','x\path','con')){if($valid.Invoke($null,@($bad))){throw 'Invalid name accepted'}}
'PASS invalid names and path traversal'
Run-Method View @($false)
(Get-FieldValue find).Text="Notes";Pump
if($list.Items.Count -ne 1){throw 'Search failed'}
$list.SelectedIndex=0
Run-Method ToggleInspect @();Pump
Run-Method NewPage @("$dir\Design");Pump
Run-Method ClosePage @((Get-FieldValue current));Pump
if($list.Items.Count -ne 1){throw 'Lost tab state'}
Run-Method Travel @($false);Pump
Run-Method Travel @($true);Pump
if((Get-FieldValue current).folder -ne $dir){throw 'History failed'}
'PASS navigation, tabs, list, search and inspector'
Operate 4 @() $dir "Fixture"
Operate 0 @("$dir\Notes.txt") "$dir\Fixture" ""
Operate 3 @("$dir\Fixture\Notes.txt") "" 'Renamed.txt'
Operate 1 @("$dir\Fixture\Renamed.txt") "$dir\Design" ""
if([IO.File]::ReadAllText("$dir\Design\Renamed.txt") -ne "IslandDock" -or !(Test-Path "$dir\Notes.txt") -or (Test-Path "$dir\Fixture\Renamed.txt")){throw 'File content mismatch'}
'PASS create, copy, rename, move'
if($Recycle){
$unique='IslandFinder-test-'+[Guid]::NewGuid().ToString('N')+'.txt'
$trash=Join-Path $dir $unique
[IO.File]::WriteAllText($trash,'IslandDock fixture')
Operate 2 @($trash) '' ''
if(Test-Path $trash){throw 'Fixture not recycled'}
$shell=New-Object -ComObject Shell.Application
$bin=$shell.NameSpace(10)
if(!($bin.Items() | Where-Object { $_.Name -eq $unique -or $_.Name -eq [IO.Path]::GetFileNameWithoutExtension($unique) }|Select-Object -First 1)){throw 'Recycle bin verification inconclusive'}
'PASS disposable file present in recycle bin'
}
}finally{$w.Close()}