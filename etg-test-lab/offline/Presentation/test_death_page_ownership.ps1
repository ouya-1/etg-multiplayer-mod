# Standalone production-method projection. No game assemblies, profiles or installed game paths.
param([ValidateSet('None','UnknownGuard','InventoryWrite','SaveWrite')][string]$Mutation = 'None')
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$lines = [IO.File]::ReadAllLines((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerDeathSummary.cs'))
function Get-ProductionMember([string]$name) {
    $pattern = '^        (?:private|public) (?:static |sealed )?[\w<>]+ ' + [regex]::Escape($name) + '(?:\(|$)'
    $hits = @(for ($i=0; $i -lt $lines.Length; $i++) { if ($lines[$i] -match $pattern) { $i } })
    if ($hits.Count -ne 1) { throw "Expected one production declaration for $name, found $($hits.Count)" }
    for ($end=$hits[0]+1; $end -lt $lines.Length; $end++) {
        if ($lines[$end] -match '^        \}$') { return ($lines[($hits[0])..$end] -join [Environment]::NewLine) }
    }
    throw "Unclosed production member $name"
}
$members = @('DeathSummaryState','DeathSummaryCell','DeathSummaryPagePostfix','CaptureDeathSummaryEquipment','ApplyDeathSummary','ApplyDeathSummaryNumbersPage','ApplyDeathSummaryEquipmentPage','RefreshMissingTeammateEquipment','AppendMissingTeammateEquipment','HasEquipmentCells','CountDeathSummaryWrite','UnbindDeathSummary') | ForEach-Object { Get-ProductionMember $_ }
# Negative controls operate on the extracted strings, never the production file.
if ($Mutation -ne 'None') {
    $index = 0..($members.Length-1) | Where-Object { $members[$_] -match '^        private void ApplyDeathSummaryEquipmentPage\(' }
    if (@($index).Count -ne 1) { throw 'Missing or ambiguous mutation target' }
    $needle = 'deathSummaryState.deathSummaryRightOwnershipUnknown ||'
    if ($members[$index].Split(@($needle), [StringSplitOptions]::None).Count -ne 2) { throw 'Missing or ambiguous Unknown guard' }
    if ($Mutation -eq 'UnknownGuard') { $members[$index] = $members[$index].Replace($needle, '') }
    else {
        $call = if ($Mutation -eq 'InventoryWrite') { 'GameManager.Instance.AllPlayers[0].inventory.AllGuns.Remove(-100);' } else { 'SaveManager.Save();' }
        $before = 'if (' + $needle
        if (-not $members[$index].Contains($before)) { throw 'Cannot inject write-attempt control' }
        $members[$index] = $members[$index].Replace($before, "if (deathSummaryState.deathSummaryRightOwnershipUnknown) { $call } " + $before)
    }
}
$head = @'
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
class Transform {
 public Transform parent; public object component; public List<Transform> children=new List<Transform>();
 public Dictionary<string,Transform> names=new Dictionary<string,Transform>();
 public T GetComponent<T>() where T:class { return component as T; }
 public Transform Find(string s) { return names.ContainsKey(s)?names[s]:null; }
 public Transform Node(string s) { Transform t=new Transform(); names.Add(s,t); t.parent=this; return t; }
 public int childCount { get { return children.Count; } }
 public Transform GetChild(int i) { return children[i]; }
}
class GO { public bool activeSelf=true; public int writes; public void SetActive(bool v) { writes++;activeSelf=v; } }
class tk2dBaseSprite { public string tag; public GO gameObject=new GO(); }
class dfPanel { }
class Vector2 { public Vector2(float x,float y){} }
enum PlayableCharacters { Default }
class dfLabel { public string text; public int calls; }
class AmmonomiconDeathPageController {
 public Transform transform=new Transform();
 public readonly dfLabel gungeoneerLabel=new dfLabel(), areaLabel=new dfLabel(), timeLabel=new dfLabel(),
  moneyLabel=new dfLabel(), killsLabel=new dfLabel(), deathNumberLabel=new dfLabel(), coopDeathNumberLabel=new dfLabel();
}
class dfGUIManager { public AmmonomiconDeathPageController page=new AmmonomiconDeathPageController(); public T GetComponent<T>() where T:class{return page as T;} }
class AmmonomiconPageRenderer {
 public Transform transform=new Transform(),host; public dfGUIManager gui=new dfGUIManager(); public int arranges;
 public List<tk2dBaseSprite> last; public AmmonomiconPageRenderer(params string[] ids) {
 transform.parent=new Transform(); transform.parent.component=gui;
 host=gui.page.transform.Node("Scroll Panel").Node("Footer").Node("ScrollItemsPanel").Node("AllItemsPanel");
 host.component=new dfPanel(); foreach(string id in ids) Add(id); }
 public tk2dBaseSprite Add(string id) { var s=new tk2dBaseSprite();s.tag=id;host.children.Add(new Transform{component=s});return s; }
 public tk2dBaseSprite Cell(int i){return host.GetChild(i).GetComponent<tk2dBaseSprite>();}
 public void BoxArrangeItems(dfPanel p,List<tk2dBaseSprite> s,Vector2 a,Vector2 b,ref List<tk2dBaseSprite> prior){arranges++;last=new List<tk2dBaseSprite>(s);}
 public string Snapshot(){string text="";for(int i=0;i<host.childCount;i++){var s=Cell(i);text+=s.tag+":"+s.gameObject.activeSelf+":"+s.gameObject.writes+";";}return text+arranges;}
}
// Capture attempts before mutation, including same-value sets, empty clears and missing removes.
class TrackedItems : IList<int> {
 readonly List<int> data; readonly string name; public static readonly List<string> Writes=new List<string>();
 public TrackedItems(string name,params int[] initial){this.name=name;data=new List<int>(initial);}
 void Note(string op){Writes.Add(name+"."+op);}
 public int Count {get{return data.Count;}} public bool IsReadOnly {get{return false;}}
 public int this[int i] {get{return data[i];}set{Note("set");data[i]=value;}}
 public void Add(int x){Note("Add");data.Add(x);} public void Clear(){Note("Clear");data.Clear();}
 public bool Remove(int x){Note("Remove");return data.Remove(x);} public void RemoveAt(int i){Note("RemoveAt");data.RemoveAt(i);}
 public void Insert(int i,int x){Note("Insert");data.Insert(i,x);} public bool Contains(int x){return data.Contains(x);}
 public int IndexOf(int x){return data.IndexOf(x);} public void CopyTo(int[] a,int i){data.CopyTo(a,i);}
 public IEnumerator<int> GetEnumerator(){return data.GetEnumerator();}
 System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator(){return GetEnumerator();}
}
class Inventory { public readonly TrackedItems AllGuns; public Inventory(int slot){AllGuns=new TrackedItems("p"+slot+".guns",11+slot);} }
class PlayerController {
 public readonly int slot; public readonly Inventory inventory; public readonly TrackedItems activeItems,passiveItems;
 public PlayerController(int slot){this.slot=slot;inventory=new Inventory(slot);activeItems=new TrackedItems("p"+slot+".active");passiveItems=new TrackedItems("p"+slot+".passive");}
}
// Substitute persistence boundary. Record the call even if there is nothing to persist; never open a profile.
class SaveManager { public static readonly List<string> Writes=new List<string>(); public static void Save(){Writes.Add("Save");} }
class GameManager { public enum GameType{SINGLE_PLAYER} public static GameManager Instance=new GameManager(); public PlayerController[] AllPlayers={new PlayerController(0),new PlayerController(1)}; }
class PlayerRunStats { public int character,kills,deaths; public double damageDealt; public float participation; public string cardResources=""; public Guid participantId=Guid.NewGuid(); public List<int> cardItems=new List<int>(); }
class SettlementFlowRules {
 public static int ResolveLocalSlot(bool c,int s){return c?s:0;}
 public static int ResolveDefaultSummarySlot(List<int> l,int s,int local){return l.Contains(s)?s:local;}
 public static bool ShouldRefreshMissingEquipment(bool renderer,bool matches,bool stats,bool items,bool has){return renderer&&matches&&stats&&items&&!has;}
}
class Pages { public AmmonomiconDeathPageController Left,Right; public AmmonomiconDeathPageController Page{get{return Right??Left;}} public bool Unbind(){Left=Right=null;return true;} }
class Projection {
'@
$tail = @'
 static Projection Instance=new Projection(); readonly DeathSummaryState deathSummaryState=new DeathSummaryState(); readonly Pages deathSummaryPages=new Pages();
 int deathSummarySlots, mySlot=0, requested, appended; bool replacementExpected; bool IsClient=false; const int MaxPeers=2; string deathSummaryReport;
 readonly PlayerRunStats[] stats = {
  new PlayerRunStats { character=1, damageDealt=9999, cardResources="3|2|1|4|2|17" },
  new PlayerRunStats { character=2, damageDealt=42, cardResources="3|0|1|0|2|0" },
  new PlayerRunStats { character=3, damageDealt=84, cardResources="3|0|1|9|2" }
 };
 PlayerRunStats DeathSummaryStats(int slot){return stats[slot];} int SlotOfPlayer(PlayerController p){return p.slot;}
 List<int> DeathSummarySlots(){return new List<int>{0,1,2};} string BuildDeathSummaryCounters(List<int>s,bool k){return "";}
 bool PollDeathSummarySwitchInput(List<int>s){deathSummaryState.deathSummarySlot=requested;return false;}
 static string ShortNameOf(int c){return "who"+c;}
 static string DeathSummaryPortrait(PlayableCharacters c){return "portrait";}
 static string FloorShortName(){return "floor";} static string FormatDuration(float f){return "time";}
 static void SetDeathSummaryLabel(dfLabel l,string s,bool markup,bool tape){l.calls++;l.text=s;}
 void TickDeathSummary(float dt){ApplyDeathSummary();}
 static void LogBoth(string s){throw new Exception(s);}
 tk2dBaseSprite AppendTeammatePickup(AmmonomiconPageRenderer r,Transform h,dfPanel p,int id){appended++;return r.Add("ghost"+id);}
 void StartDeathItemsClipping(AmmonomiconPageRenderer r,dfPanel p,List<tk2dBaseSprite>s){}
 void AssertLeftOnly(long before,int slot){
  long delta=deathSummaryState.deathSummaryWrites-before;
  string prefix="slot="+slot+"/"+stats[slot].character+" page=left ";
  bool leftReport=deathSummaryReport!=null&&deathSummaryReport.StartsWith(prefix,StringComparison.Ordinal);
  Check(delta==1&&leftReport,"Unknown must preserve exactly one left write and its current report; delta="+delta+" report="+deathSummaryReport);
 }
 void Open(AmmonomiconPageRenderer r,bool native){
  deathSummaryPages.Left=new AmmonomiconDeathPageController();deathSummaryPages.Right=r.gui.page;
  long before=deathSummaryState.deathSummaryWrites;replacementExpected=!native;DeathSummaryPagePostfix(r,native);
  Check(deathSummaryState.deathSummaryRightOwnershipUnknown==!native,"postfix sets/resets Unknown according to __runOriginal");
  if(replacementExpected) AssertLeftOnly(before,requested);
 }
 void Select(int slot){
  requested=slot;dfLabel left=deathSummaryPages.Left.gungeoneerLabel;int calls=left.calls;
  long before=deathSummaryState.deathSummaryWrites;ApplyDeathSummary();
  Check(left.calls==calls+1&&left.text.EndsWith("] "+ShortNameOf(stats[slot].character),StringComparison.Ordinal),"left statistics track selected player");
  if(replacementExpected) AssertLeftOnly(before,slot);
 }
 static int passed;
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;}
 void Exercise(){
 var native=new AmmonomiconPageRenderer("p0","p1");Open(native,true);
 var money = deathSummaryPages.Left.moneyLabel;
 Check(money.text == "17", "slot 0 moneyLabel expected=17 (collected), wallet=4, actual=" + money.text);
 Select(1);
 Check(money.text == "0", "slot 1 moneyLabel expected=0, actual=" + money.text);
 Check(!native.Cell(0).gameObject.activeSelf&&native.Cell(1).gameObject.activeSelf&&native.last.Count==1&&native.last[0]==native.Cell(1),"native 2p slicing");
 Select(0);Check(native.Cell(0).gameObject.activeSelf&&!native.Cell(1).gameObject.activeSelf,"native switch back");
 Check(money.text == "17", "switching back restores slot 0 money");
 string nativeSnapshot=native.Snapshot();var extra=new AmmonomiconPageRenderer("api","p0","p1");
 extra.Cell(1).gameObject.activeSelf=false;string before=extra.Snapshot();int added=appended;
 Open(extra,false);Select(1);stats[2].cardItems.Add(91);Select(2);
 Check(deathSummaryPages.Left.moneyLabel.text == "", "missing total clears previous player money");
 Select(0);
 Check(nativeSnapshot==native.Snapshot(),"no writes to cached native cells");
 Check(before==extra.Snapshot()&&appended==added,"replacement extra/hidden, late teammate and switches leave grid untouched");
 var st=deathSummaryState;Check(st.deathSummaryRightHost==null&&st.deathSummaryRightPanel==null&&st.deathSummaryRightPageOwner==null&&st.deathSummaryRightRenderer==null&&st.deathSummaryRightSprites.Count==0&&st.deathSummaryEquipment.Count==0&&st.deathSummaryArrangedRenderer==null&&st.deathSummaryArrangedSlot==-1&&st.deathSummaryArrangedCount==-1&&st.deathSummaryEquipmentCells==0&&st.deathSummaryShownCells==0,"stale ownership and arrangement discarded");
 UnbindDeathSummary("closed");var reordered=new AmmonomiconPageRenderer("p1","p0");reordered.Cell(0).gameObject.activeSelf=false;
 string order=reordered.Snapshot();Open(reordered,false);Select(0);Select(1);Check(order==reordered.Snapshot()&&before==extra.Snapshot()&&appended==added,"equal-count reordered replacement survives reopen");
 UnbindDeathSummary("closed");var next=new AmmonomiconPageRenderer("p0","p1");Open(next,true);Select(2);
 Check(next.host.childCount==3&&appended==added+1&&next.last.Count==1&&next.last[0].tag=="ghost91","native reopen restores owned append and layout");
 string after=next.Snapshot();deathSummaryPages.Right=reordered.gui.page;Select(0);
 Check(order==reordered.Snapshot()&&after==next.Snapshot(),"changing page cannot write through foreign cache");
 Check(TrackedItems.Writes.Count==0,"inventory write attempts="+TrackedItems.Writes.Count+" "+string.Join(",",TrackedItems.Writes.ToArray()));
 Check(SaveManager.Writes.Count==0,"save write attempts="+SaveManager.Writes.Count+" "+string.Join(",",SaveManager.Writes.ToArray()));
 Console.WriteLine("Inventory write attempts=0; save write attempts=0");
 }
 public static int Main(){try{Instance.Exercise();Console.WriteLine("Death page ownership: "+passed+" checks passed");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
'@
# Compile only our generated fixture against the system .NET Framework, never load a mod DLL.
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('death-page-own-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tmp)
try {
    $cs = Join-Path $tmp 'Projection.cs'; $exe = Join-Path $tmp 'Projection.exe'
    [IO.File]::WriteAllText($cs, (@($head)+$members+@($tail) -join [Environment]::NewLine), (New-Object Text.UTF8Encoding($true)))
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
    & $csc /nologo /warn:0 /langversion:5 /target:exe "/out:$exe" $cs
    if ($LASTEXITCODE -ne 0) { throw "C#5 projection compilation failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Production-method fixture failed: $LASTEXITCODE" }
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    if ([IO.File]::Exists($cs)) { [IO.File]::Delete($cs) }
    [IO.Directory]::Delete($tmp)
}
