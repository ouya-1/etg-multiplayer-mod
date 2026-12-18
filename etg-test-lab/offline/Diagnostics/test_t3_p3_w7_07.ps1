#requires -Version 7.0
param([switch]$ProjectionOnly)
# Called by N4 as a checked, live reconstruction of the pre-extraction partial.
function Get-W707Projection([string]$Root) {
    $ErrorActionPreference='Stop'
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $folder='src/Gameplay/ItemsAndOther/UI'
    $file="$folder/EtgMultiplayerKeyConflictNotice.cs"
    $optfile="$folder/EtgMultiplayerKeyOptions.cs"
    $rev='6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
    function Parse707([string]$s) {
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw 'C#5 syntax'}
        $tree.GetRoot()
    }
    function Member707($type,$name) {
        $members=@($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if($members.Count -ne 1){throw "Expected exactly one $($type.Identifier.ValueText).$name"}
        $members[0]
    }
    function Token707($m){ ($m.DescendantTokens() | ForEach-Object Text) -join '' }
    $lines=git --no-optional-locks -C $Root show ("${rev}:"+$file)
    if($LASTEXITCODE -ne 0){throw 'Cannot read pinned W7 source'}
    $historic=$lines -join [char]10
    $before=(Parse707 $historic).Members[0].Members[0]
    $now=(Parse707 ([IO.File]::ReadAllText((Join-Path $Root $file)))).Members[0]
    . (Join-Path $PSScriptRoot '../Gameplay/helpers/DropInfoProjection.ps1') -HelpersOnly
    $w1009=Get-W1009Parts $Root
    $ui=(Parse707 $w1009.Key.Replace($w1009.Ports,"")).Members[0].Members[0]
    $ifc=$now.Members[0]; $live=$now.Members[1]
    if($now.Name.ToString() -cne 'EtgMultiplayer' -or $now.Members.Count -ne 2 -or
        $ifc.Identifier.Text -cne 'IKeyConflictHost' -or $ifc.Modifiers.ToString() -cne 'internal' -or
        $live.Identifier.Text -cne 'KeyConflictDisplayState' -or $live.Modifiers.ToString() -cne 'internal sealed' -or
        $ui.BaseList.Types.Type.ToString() -cne 'IKeyConflictHost'){throw 'namespace, class or port surface'}
    $expect=@{
        Key='KeyCodeIKeyConflictHost.Key(inttarget){returnMultiplayerKey(target);}'
        Label='stringIKeyConflictHost.Label(inttarget){returnMultiplayerKeyLabel(target);}'
        Text='stringIKeyConflictHost.Text(stringenglish,stringchinese){returnMenuText(english,chinese);}'
        TryInput='boolIKeyConflictHost.TryInput(PlayerControllerplayer,outBraveInputinput){returnTryGetBraveInput(player,outinput);}'
        Log='voidIKeyConflictHost.Log(stringmessage){LogBoth(message);}'
        Scale='floatIKeyConflictHost.Scale(){returnHudScale();}'
        RefreshKeyConflicts='privatevoidRefreshKeyConflicts(){keyConflictDisplay.RefreshKeyConflicts(this);}'
        ShowKeyConflict='privatevoidShowKeyConflict(inttarget){keyConflictDisplay.ShowKeyConflict(this,target);}'
        DrawKeyConflictNotice='privatevoidDrawKeyConflictNotice(){keyConflictDisplay.DrawKeyConflictNotice(this);}'
        keyConflictRescanClock='privateKeyConflictDisplayStatekeyConflictRescanClock{get{returnkeyConflictDisplay;}}'
    }
    foreach($name in $expect.Keys){if((Token707 (Member707 $ui $name)) -cne $expect[$name]){throw "port $name"}}
    $wiring=@{
        TargetCount='internalintTargetCount{get{returnmultiplayerKeyConflicts.Length;}}'
        ConflictAt='internalstringConflictAt(inttarget){returnmultiplayerKeyConflicts[target];}'
        IsDue='internalboolIsDue(floatnow){returnkeyConflictRescanClock.IsDue(now);}'
        ResetForLanguageChange='internalvoidResetForLanguageChange(){keyConflictRescanClock.ResetForLanguageChange();}'
    }
    foreach($name in $wiring.Keys){if((Token707 (Member707 $live $name)) -cne $wiring[$name]){throw "state entry $name"}}
    $originalOpts=git --no-optional-locks -C $Root show ("${rev}:"+$optfile)
    if($LASTEXITCODE -ne 0){throw 'Cannot read pinned W7 options'}
    $oldUI=(Parse707 ($originalOpts -join [char]10)).Members[0].Members[0]
    # Every original KeyOptions member, including Harmony installer, handlers, and call order.
    $optsAdded=@($expect.Keys)+@('keyConflictDisplay','MultiplayerKeyLabel','MultiplayerKey','TickKeyConflictNotice')
    $kept=@($ui.Members | Where-Object { $id=if($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){$_.Declaration.Variables[0].Identifier.Text}else{$_.Identifier.Text}; $id -cnotin $optsAdded })
    if($kept.Count -ne $oldUI.Members.Count){throw 'KeyOptions member count'}
    for($i=0;$i -lt $kept.Count;$i++){
        $body=$kept[$i].ToString()
        if($kept[$i].Identifier.ValueText -ceq 'OnMultiplayerKeyRowClicked'){
            if([regex]::Matches($body,'keyConflictDisplay\.ConflictAt\(target\)').Count -ne 2){throw 'Modal read wiring'}
            $body=$body.Replace('keyConflictDisplay.ConflictAt(target)','multiplayerKeyConflicts[target]')
        }
        if($body.Replace([string][char]13,'') -cne $oldUI.Members[$i].ToString()){throw "KeyOptions member $i"}
    }
    $all=$historic
    $nExpected=0
    foreach($old in @($before.Members) | Sort-Object {$_.Span.Start} -Descending){
        $isField=$old -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
        $name=if($isField){$old.Declaration.Variables[0].Identifier.Text}else{$old.Identifier.ValueText}
        if($name -ceq 'KeyConflictDisplayState'){
            # Three real fields, in original order, are now private directly on the namespace helper.
            $storage=@($live.Members | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables[0].Identifier.Text -cin 'keyConflictScratchNames','keyConflictNotice','keyConflictNoticeStyle'})
            if($storage.Count -ne 3){throw 'display storage'}
            $lines=@(foreach($field in $storage){
                if($field.Modifiers[0].Text -cne 'private'){throw 'escaped display storage'}
                '            '+($field.ToString() -creplace '^private ','public ')
            })
            $s='private sealed class KeyConflictDisplayState'+[char]10+'        {'+[char]10+($lines -join [char]10)+[char]10+'        }'
            $nExpected+=3
        } else {
            $onPlugin=$name -cin 'MultiplayerKeyLabel','MultiplayerKey','TickKeyConflictNotice','keyConflictDisplay'
            $node=if($onPlugin){Member707 $ui $name}else{Member707 $live $name}
            $s=$node.ToString().Replace([string][char]13,'')
            if(!$onPlugin){$nExpected++}
            if($name -ceq 'TickKeyConflictNotice'){$s=$s.Replace('keyConflictDisplay.TargetCount','multiplayerKeyConflicts.Length')}
            if($name -cin 'NativeKeyActionName','RefreshKeyConflicts','ShowKeyConflict','DrawKeyConflictNotice'){
                $s=$s.Replace('internal void ','private void ').Replace('IKeyConflictHost host, ','').Replace('IKeyConflictHost host)',')')
                $s=$s.Replace('NativeKeyActionName(host, ','NativeKeyActionName(')
                foreach($pair in @(@('host.Key(','MultiplayerKey('),@('host.Label(','MultiplayerKeyLabel('),@('host.Text(','MenuText('),
                    @('host.TryInput(','TryGetBraveInput('),@('host.Scale(','HudScale('),@('host.Log(','LogBoth('))){$s=$s.Replace($pair[0],$pair[1])}
                $s=[regex]::Replace($s,'\b(keyConflictScratchNames|keyConflictNoticeStyle|keyConflictNotice)\b','keyConflictDisplay.$1')
            }
        }
        if($s -cne $old.ToString()){throw "Pinned member changed: $name"}
        $all=$all.Remove($old.Span.Start,$old.Span.Length).Insert($old.Span.Start,$s)
    }
    if($live.Members.Count -ne $nExpected+$wiring.Count){throw 'Unaccounted state or methods'}
    $all
}
if($ProjectionOnly){return}
$root=(Join-Path $PSScriptRoot '../../..')
$null=Get-W707Projection $root
# Compile both complete live services; only ETG, input and renderer endpoints below are test doubles.
$ui=Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
$actual=[IO.File]::ReadAllText((Join-Path $ui 'EtgMultiplayerKeyConflictNotice.cs'))
$matcher=[IO.File]::ReadAllText((Join-Path $ui 'EtgMultiplayerKeyConflict.cs'))
$code=$actual+$matcher.Substring($matcher.IndexOf('namespace EtgMultiplayer'))+@'
namespace UnityEngine {
    public enum KeyCode { None,A,B,C,D,E,BackQuote,LeftShift,RightShift,LeftControl,RightControl,LeftAlt,RightAlt,LeftCommand,RightCommand }
    public static class Time { public static float unscaledTime; }
    public enum TextAnchor { MiddleCenter }
    public struct Color { public Color(float r,float g,float b) {} }
    public struct Rect { public readonly float x,y,w,h; public Rect(float x,float y,float w,float h) {this.x=x;this.y=y;this.w=w;this.h=h;} }
    public class GUIContent { public GUIContent(string s) {} }
    public class GUIStyle { public GUIStyle normal {get{return this;}} public Color textColor; public TextAnchor alignment; public bool wordWrap; public int fontSize; public GUIStyle(GUIStyle style){} public float CalcHeight(GUIContent c,float w){return 12f;} }
    public class Skin { public GUIStyle box=new GUIStyle(null); }
    public static class GUI { public static Skin skin=new Skin(); public static string text; public static int calls; public static GUIStyle style; public static Rect rect;
        public static void Box(Rect r,string s,GUIStyle g){calls++;text=s;rect=r;style=g;} }
    public static class Mathf {public static int Max(int a,int b){return Math.Max(a,b);} public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);} public static int RoundToInt(float a){return (int)Math.Round(a);} }
    public static class Screen {public static int width=1000,height=600;}
}
namespace InControl {
    public enum Key { None,A,B,C,D,E,Backquote,Shift,Control,Alt,Command }
    public struct KeyCombo {public Key[] Includes,Excludes; public int IncludeCount {get{return Includes==null?0:Includes.Length;}} public int ExcludeCount {get{return Excludes==null?0:Excludes.Length;}} public Key GetInclude(int i){return Includes[i];} public Key GetExclude(int i){return Excludes[i];} }
    public class KeyBindingSource { public KeyCombo Control; }
    public class PlayerAction { public string Name; public List<object> Bindings=new List<object>(); }
}
public class PlayerController {public BraveInput Input;}
public class BraveInput {public static BraveInput PlayerlessInstance; public GungeonActions ActiveActions;}
public class GameManager {public static bool HasInstance {get{return Instance!=null;}} public static GameManager Instance; public bool IsLoadingLevel; public PlayerController PrimaryPlayer;}
public class GungeonActions {
    public enum GungeonActionType { Interact,Shoot,DodgeRoll,Reload,UseItem,Map,Left,Right,Up,Down,Pause,DropGun,DropItem,EquipmentMenu,Blank,GunQuickEquip,MinimapZoomIn,MinimapZoomOut,SwapDualGuns,MenuConfirm }
    public readonly Dictionary<GungeonActionType,PlayerAction> entries=new Dictionary<GungeonActionType,PlayerAction>();
    public PlayerAction GetActionFromType(GungeonActionType t){PlayerAction a;entries.TryGetValue(t,out a);return a;}
}
namespace EtgMultiplayer {
    internal sealed class W707Host : IKeyConflictHost {
        internal KeyCode[] keys={KeyCode.A,KeyCode.A,KeyCode.C,KeyCode.None,KeyCode.None}; internal bool chinese; internal int logs,inputs; internal string last;
        public KeyCode Key(int target){return keys[target];} public string Label(int target){return "L"+target;}
        public string Text(string en,string zh){return chinese?zh:en;} public bool TryInput(PlayerController p,out BraveInput input){inputs++;input=p.Input;return input!=null;}
        public float Scale(){return 1f;} public void Log(string msg){last=msg;logs++;}
    }
    public static class W707Run {
        static int checks; static void Check(bool val,string what){if(!val)throw new Exception(what);checks++;}
        static InControl.KeyBindingSource Bind(InControl.Key include,InControl.Key exclude){
            return new InControl.KeyBindingSource {Control=new InControl.KeyCombo {Includes=new[]{include},Excludes=new[]{exclude}}};
        }
        public static int Run(){
            var one=new KeyConflictDisplayState();var two=new KeyConflictDisplayState();var a=new W707Host();var b=new W707Host();
            Check(one.TargetCount==5 && two.ConflictAt(0)==null && one.IsDue(0f),"default");
            var gm=GameManager.Instance=new GameManager {PrimaryPlayer=new PlayerController(),IsLoadingLevel=true};
            Time.unscaledTime=4f;one.RefreshKeyConflicts(a);
            Check(!one.IsDue(4.49f) && one.IsDue(4.5f) && a.inputs==0,"defer before looking up controls");
            var actions=new GungeonActions();var native=new PlayerAction {Name="native"};native.Bindings.Add(new object());native.Bindings.Add(Bind(InControl.Key.A,InControl.Key.C));native.Bindings.Add(Bind(InControl.Key.A,InControl.Key.C));
            actions.entries[GungeonActions.GungeonActionType.Interact]=native;actions.entries[GungeonActions.GungeonActionType.MenuConfirm]=native;
            BraveInput.PlayerlessInstance=new BraveInput {ActiveActions=actions};gm.IsLoadingLevel=false;
            Time.unscaledTime=5f;one.RefreshKeyConflicts(a);
            Check(a.inputs==1 && !one.IsDue(5.99f) && one.IsDue(6f),"playerless fallback and cadence");
            Check(one.ConflictAt(0)=="Key conflict: A is bound to [L0] and [L1, Interact]" && one.ConflictAt(1)=="Key conflict: A is bound to [L1] and [L0, Interact]","ordered conflicts, same action once, menu excluded");
            Check(one.ConflictAt(2)==null && one.ConflictAt(3)==null && one.ConflictAt(4)==null && two.ConflictAt(0)==null,"exclude, None, independent cache");
            one.ShowKeyConflict(a,-1);one.ShowKeyConflict(a,5);one.ShowKeyConflict(a,2);Check(a.logs==0,"invalid/unbound target");
            one.ShowKeyConflict(a,0);Check(a.logs==1 && a.last==one.ConflictAt(0),"logging");
            two.DrawKeyConflictNotice(b);Check(GUI.calls==0,"no shared notice");
            Time.unscaledTime=6.99f;one.DrawKeyConflictNotice(a);var style=GUI.style;
            Check(GUI.calls==1 && GUI.text.StartsWith(a.last) && style.wordWrap && style.fontSize==15 && GUI.rect.w==800 && GUI.rect.h==64 && GUI.rect.y==518,"draw at lifetime end");
            one.DrawKeyConflictNotice(a);Check(Object.ReferenceEquals(style,GUI.style),"style retained");
            Time.unscaledTime=7f;one.DrawKeyConflictNotice(a);Check(GUI.calls==2,"inclusive expiry");
            one.ResetForLanguageChange();a.chinese=true;a.keys[1]=KeyCode.B;gm.PrimaryPlayer.Input=new BraveInput {ActiveActions=new GungeonActions()};
            one.RefreshKeyConflicts(a);Check(one.ConflictAt(0)==null && one.ConflictAt(1)==null,"real player controls and stale conflict removal");
            gm.PrimaryPlayer=null;one.RefreshKeyConflicts(a);Check(one.ConflictAt(0)=="快捷键冲突：A 同时绑定【L0】与【交互／拾取】" && a.inputs==2,"localized playerless scan");
            two.RefreshKeyConflicts(b);two.ShowKeyConflict(b,1);two.DrawKeyConflictNotice(b);Check(GUI.calls==3 && !Object.ReferenceEquals(style,GUI.style) && GUI.text.StartsWith(b.last),"separate notice style, language and log");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count=[EtgMultiplayer.W707Run]::Run()
"PASS W7-07 C#5 exact pre/post methods, original options/Harmony and six adapters; real scan/matcher/notice runtime checks=$count, two instances."
