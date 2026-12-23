# W17-02: compile production ownership transitions, not a reimplementation.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$v = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerBossDeathView.cs'))
$a = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerBossAssembly.cs'))
function Method($s,$name) {
    $m=[regex]::Match($s,'(?ms)^ +(?:internal|private) (?:static )?\w+ '+$name+'\([^\n]*?\)\s*\{.*?^        \}')
    if (!$m.Success) {throw "missing $name"}
    return $m.Value
}
function Require($ok,$name) {if (!$ok) {throw $name}}
Require ($v -notmatch 'partial class EtgMultiplayerPlugin' -and $v -match 'internal static class BossDeathViewPlayback') 'standalone'
foreach ($n in 'Begin','Broadcast','Handle','Tick','Clear') {Require ($a.Contains("BossDeathViewPlayback.$n(")) "adapter $n"}
Require ($v.Contains('SetLocked(port, false);') -and $v.Contains('port.CaptureZoom(port.Camera)') -and $v.Contains('port.RestoreZoom(port.Camera, yieldedZoom)')) 'native ownership'
Require ($v.Contains('port.Stream.Accept(packet') -and $v.Contains('SetLocked(port, (packet[5] & BossDeathViewWire.Locked) != 0)')) 'packet gate'
Require ($a.Contains('private BossDeathViewStream bossDeathView;') -and $a.Contains('private CameraController bossDeathCamera;') -and $a.Contains('private readonly BossDeathViewState bossDeathViewState')) 'per-plugin reflection owners'
$seq=Method $v NextSequence; $lock=Method $v SetLocked; $ret=Method $v TryRetireBody
$mark=[regex]::Match($a,'(?ms)^            internal bool MarkSilent\(int id\).*?^            \}').Value
Require ($mark.Length -gt 0) 'missing retire adapter'
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
public class AIActor { public DraGunController c; public T GetComponent<T>() where T:class { return c as T; } }
public class DraGunController { public bool isAdvanced; }
public class Player { public HashSet<string> held = new HashSet<string>(); public int writes; public void SetInputOverride(string s){writes++;held.Add(s);} public void ClearInputOverride(string s){writes++;held.Remove(s);} }
public class UI { public HashSet<string> hidden=new HashSet<string>(); public int writes; public void HideCoreUI(string s){writes++;hidden.Add(s);} public void ShowCoreUI(string s){writes++;hidden.Remove(s);} public void ToggleLowerPanels(bool show,bool unused,string reason){if(hidden.Contains(reason)==show)throw new Exception("panel order");} }
public class Manager {public bool PreventPausing;}
public class State {public bool bossDeathViewLocked,bossDeathSavedPause; public Player bossDeathPlayer=new Player(); public Manager bossDeathManager=new Manager(); public UI bossDeathUi=new UI(); public int ReplacedDragunBodiesSilenced;}
public class EtgMultiplayerPlugin { public State bossDeathViewState=new State(); public HashSet<int> silentRetiredEnemyIds=new HashSet<int>(); public struct BossDeathViewPort {public EtgMultiplayerPlugin owner; public State State {get{return owner.bossDeathViewState;}}
$mark
}}
public static class Probe {
private const string BossDeathViewReason="etgm-boss-death-view";
$seq
$lock
$ret
static void Check(bool ok){if(!ok)throw new Exception("ownership regression");}
public static void Run() {
 uint seq=uint.MaxValue;Check(NextSequence(ref seq)==1 && NextSequence(ref seq)==2);
 foreach(bool prior in new bool[]{false,true}) {
 var p=new EtgMultiplayerPlugin.BossDeathViewPort();p.owner=new EtgMultiplayerPlugin();var s=p.State;s.bossDeathSavedPause=prior;s.bossDeathManager.PreventPausing=prior;
 s.bossDeathPlayer.held.Add("other");s.bossDeathUi.hidden.Add("other");
 SetLocked(p,true);SetLocked(p,true);Check(s.bossDeathPlayer.writes==1 && s.bossDeathUi.writes==1 && s.bossDeathManager.PreventPausing);
 SetLocked(p,false);SetLocked(p,false);Check(s.bossDeathPlayer.writes==2 && s.bossDeathUi.writes==2 && s.bossDeathPlayer.held.SetEquals(new string[]{"other"}) && s.bossDeathUi.hidden.SetEquals(new string[]{"other"}) && s.bossDeathManager.PreventPausing==prior);
 AIActor adv=new AIActor();adv.c=new DraGunController();adv.c.isAdvanced=true;AIActor old=new AIActor();old.c=new DraGunController();
 Check(!TryRetireBody(p,5,adv,adv) && !TryRetireBody(p,5,new AIActor(),adv) && TryRetireBody(p,5,old,adv) && !TryRetireBody(p,5,old,adv) && s.ReplacedDragunBodiesSilenced==1);
 }
}}
"@
[Probe]::Run()
Write-Output 'W17-02 PASS: C#5 wrap, duplicate lock, owner-only restore with pause initially on and off, silent retirement once, host adapters'
