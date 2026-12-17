#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = Join-Path (Split-Path $PSScriptRoot -Parent) src
$pickup = (Get-Item (Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs')).FullName
$recovery = Join-Path $src 'Session/EtgMultiplayerRecoveryState.cs'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$target = 'applyingPickupState'
$core = 'PickupStateReplayScopeCore'
$counts = @{ fields=0; writes=0 }
function Tree([string]$s) { [CSharpSyntaxTree]::ParseText($s,$options).GetRoot() }
function Audit([string]$s,[string]$path) {
    # Every identifier use (including escaped spellings) must be inside the one owner.
    $root = Tree $s
    if (!$s.Contains($target) -and $s -cnotmatch '\\[uU]') { return }
    foreach ($tr in $root.DescendantTrivia()) {
        if ($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and
            ($tr.ToString().Contains($target) -or $tr.ToString() -cmatch '\\[uU]')) { throw "Inactive candidate: $path" }
    }
    foreach ($token in $root.DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $token.ValueText -cne $target) { continue }
        $n = $token.Parent
        $anc = @($n.Ancestors())
        $owner = $anc | Where-Object { $_ -is [TypeDeclarationSyntax] } | Select-Object -First 1
        if ($owner.Identifier.ValueText -cne $core -or $path -ne $pickup) { throw "External reference: $path $n" }
        if ($n -is [VariableDeclaratorSyntax]) {
            if ($n.Parent.Parent -isnot [FieldDeclarationSyntax] -or $n.Parent.Parent.Modifiers.ToString() -cne 'private' -or
                $n.Parent.Type.ToString() -cne 'bool') { throw "Storage: $n" }
            $counts.fields++
        }
        foreach ($a in $anc) {
            if (($a -is [ArgumentSyntax] -and $a.RefKindKeyword.ValueText -cin 'ref','out','in') -or
                $a -is [RefExpressionSyntax] -or $a -is [MakeRefExpressionSyntax] -or
                ($a -is [PrefixUnaryExpressionSyntax] -and $a.OperatorToken.Text -ceq '&')) { throw "Escape: $a" }
            if ($a -is [AssignmentExpressionSyntax] -and $a.Left.Span.Contains($token.Span)) { $counts.writes++ }
        }
    }
}
$files = @(Get-ChildItem $src -Recurse -File -Filter '*.cs')
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.FullName }
if ($counts.fields -ne 1 -or $counts.writes -ne 2) { throw "Expected one private field and two internal stores: $($counts | Out-String)" }
$neg = 0
foreach ($entry in @(
    @('class X { void F(){ obj.applyingPickupState = true; } }','External reference:'),
    @('class X { void F(){ G(ref @applyingPickupState); } }','External reference:'),
    @('class X { void F(){ G(out applyingPickup\u0053tate); } }','External reference:'),
    @('class PickupStateReplayScopeCore { void F(){ G(ref applyingPickupState); } }','Escape:')
)) {
    $reason = $entry[1]
    try { Audit $entry[0] $(if ($reason -eq 'Escape:') { $pickup } else { 'synthetic' }) }
    catch { if (!$_.Exception.Message.StartsWith($reason)) { throw }; $neg++; continue }
    throw "Audit missed negative control: $($entry[0])"
}

function Plugin([string]$path) { (Tree ([IO.File]::ReadAllText($path))).Members[0].Members | Where-Object Identifier -Match '^EtgMultiplayerPlugin$' }
function Member($klass,[string]$name) {
    $m = @($klass.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or ($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($m.Count -ne 1) { throw "Expected one source member: $name" }; $m[0]
}
$p = Plugin $pickup
$q = Member (Plugin $recovery) 'ApplyRecoveryInventory'
# Keep the production recovery guard, saved values, entry sequence and nested finally.
# Replace only inventory/game work and clone cleanup with injectable callbacks.
$outer = $q.Body.Statements[-1]
$inner = $outer.Finally.Block.Statements[0]
if ($outer -isnot [TryStatementSyntax] -or $inner -isnot [TryStatementSyntax] -or
    $outer.Finally.Block.Statements.Count -ne 1 -or $null -eq $inner.Finally) { throw 'Recovery finally structure changed' }
function WithTrace($st) {
    $txt = $st.ToString()
    if ($txt -cmatch '^(pickupsLocalState\.spawn\.|pickupStateReplay\.|pickupGrantAndIdentity\.|applyingRecovery\s*=)') { return "$txt Trace();" }
    $txt
}
$pre = @(
    foreach ($st in $q.Body.Statements) {
        if ($st -is [TryStatementSyntax]) { break }
        if ($st.ToString() -cmatch '^(RequireRecovery\(!applyingRecovery|bool old(?:Grant|Native|Recovery)\s*=|pickupsLocalState\.spawn\.|pickupStateReplay\.|pickupGrantAndIdentity\.|applyingRecovery\s*=|MidGameSaveData\.IsInitializingPlayerData\s*=|suppress(?:Encounter|Recovery))') { WithTrace $st }
    }
)
$finally = '{' + (($inner.Finally.Block.Statements | ForEach-Object { WithTrace $_ }) -join [Environment]::NewLine) + '}'
$scoped = $outer.ToString().Replace($outer.Block.ToString(),'{ body(); }').Replace($inner.Block.ToString(),'{ cleanup(); }').Replace($inner.Finally.Block.ToString(),$finally)
$members = @('pickupStateReplay',$core,'PassivePickedThisRun','ActivePickedThisRun','PickupState','ApplyPickupState','SharedPassiveDeserializePrefix' |
    ForEach-Object { (Member $p $_).ToString() })
$code = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace Ticket2746 {
public class EtgMultiplayerPlugin {
'@ + ($members -join [Environment]::NewLine) +
    ("void Recover(Action body,Action cleanup) {" + ($pre -join [Environment]::NewLine) + $scoped + '}') + @'
    class PickupObject {
        public bool HasBeenStatProcessed,HasProcessedStatMods;
        public Action<List<object>> Native;
        public void MidGameDeserialize(List<object> v) { Native(v); }
    }
    class PassiveItem:PickupObject { private bool m_pickedUpThisRun; }
    class MetronomeItem:PassiveItem {}
    class ChestTeleporterItem:PlayerItem {}
    class PlayerItem:PickupObject { private bool m_pickedUpThisRun; public float CurrentTimeCooldown,CurrentDamageCooldown; public int CurrentRoomCooldown,numberOfUses; }
    class Gun:PickupObject { public bool HasBeenPickedUp,HasEverBeenAcquiredByPlayer,IsMinusOneGun,CanBeDropped,CanBeSold; public int ammo,ClipShotsRemaining,ClipCapacity; }
    class HealthPickup:PickupObject { public float healAmount; public int armorAmount; }
    class CurrencyPickup:PickupObject { public int currencyValue; }
    class KeyBulletPickup:PickupObject { public int numberKeyBullets; }
    class AmmoPickup:PickupObject { public enum AmmoPickupMode {} public AmmoPickupMode mode; }
    static void ReconstructMergedVolley(Gun g, PickupState s) {}
    void TakeOverChestCarry(ChestTeleporterItem p) {}
    static EtgMultiplayerPlugin Instance;
    class Flag { public bool value; public void Enter(){value=true;} public void Restore(bool v){value=v;} public void BeginGrant(){value=true;} public void RestoreGrant(bool v){value=v;} }
    class Local { public Flag spawn=new Flag(); }
    readonly Local pickupsLocalState=new Local(); readonly Flag pickupGrantAndIdentity=new Flag();
    bool applyingPickupGrant {get{return pickupGrantAndIdentity.value;}}
    bool spawningSharedPickup {get{return pickupsLocalState.spawn.value;}}
    bool applyingRecovery;
    static class MidGameSaveData { public static bool IsInitializingPlayerData; }
    static class EncounterTrackable { public static bool SuppressNextNotification; }
    int suppressEncounterRecordDepth,suppressEncounterNotifyDepth,suppressRecoveryCustomNotifyDepth;
    static void RequireRecovery(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    readonly List<int> trace=new List<int>();
    int Phase(){return (spawningSharedPickup?1:0)|(pickupStateReplay.IsReplaying?2:0)|(applyingPickupGrant?4:0)|(applyingRecovery?8:0);}
    void Trace(){trace.Add(Phase());}
    static int checks;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg); checks++;}
    static void Throws(Action f){try{f();}catch(InvalidOperationException){checks++;return;}throw new Exception("Expected injected failure");}
    static void Fail(){throw new InvalidOperationException("injected");}
    void CheckTrace(params int[] phases){Check(string.Join(",",trace)==string.Join(",",phases),"order: "+string.Join(",",trace));trace.Clear();}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.Phase()==0 && b.Phase()==0 && !object.ReferenceEquals(a.pickupStateReplay,b.pickupStateReplay),"false and isolated");
        Check(SharedPassiveDeserializePrefix(),"null instance passes");Instance=a;Check(SharedPassiveDeserializePrefix(),"idle passes");
        var core=typeof(PickupStateReplayScopeCore);var flags=BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
        var fs=core.GetFields(flags);Check(fs.Length==1 && fs[0].IsPrivate && !fs[0].IsStatic && fs[0].FieldType==typeof(bool),"private instance storage");
        var ps=core.GetProperties(flags);Check(ps.Length==1 && ps[0].CanRead && !ps[0].CanWrite,"read-only view");
        foreach(var m in core.GetMethods(flags)){
            Check(!m.IsStatic && (m.ReturnType==typeof(bool)||m.ReturnType==typeof(void)),"no mutable return");
            foreach(var v in m.GetParameters())Check(v.ParameterType==typeof(bool),"no ref/out or mutable parameters");
        }
        var state=new PickupState();state.extra.Add(7);var ground=new Gun();var metro=new MetronomeItem();int hits=0;
        metro.Native=delegate(List<object> v){hits++;Check(a.Phase()==2 && !SharedPassiveDeserializePrefix(),"nested metronome guarded");Fail();};
        ground.Native=delegate(List<object> v){
            hits++;Check(a.Phase()==2 && b.Phase()==0 && !SharedPassiveDeserializePrefix(),"ground guarded, other instance untouched");
            Check(!object.ReferenceEquals(v,state.extra) && (int)v[0]==7,"native argument copy");v.Clear();
            Throws(delegate{a.ApplyPickupState(metro,state,true);});Check(a.Phase()==2 && !SharedPassiveDeserializePrefix(),"nested failure restores outer");
        };
        a.ApplyPickupState(ground,state,false);Check(hits==2 && state.extra.Count==1 && SharedPassiveDeserializePrefix(),"ground reset");
        a.ApplyPickupState(ground,state,true);Check(hits==2,"normal inventory skips native");
        Throws(delegate{a.ApplyPickupState(metro,state,true);});Check(a.Phase()==0 && SharedPassiveDeserializePrefix(),"outer exception restores false");
        a.Recover(delegate{
            Check(a.Phase()==15 && b.Phase()==0 && !SharedPassiveDeserializePrefix(),"recovery body");
            Throws(delegate{a.Recover(Fail,Fail);});Check(a.Phase()==15,"nested recovery rejected");
        },delegate{Check(a.Phase()==15,"cleanup still protected");});
        a.CheckTrace(1,3,7,15,7,3,1,0);Check(a.Phase()==0 && SharedPassiveDeserializePrefix(),"successful recovery reset");
        for(int mode=0;mode<2;mode++){
            bool cleanupFailed=mode!=0,cleaned=false;
            Throws(delegate{a.Recover(delegate{if(!cleanupFailed)Fail();},delegate{cleaned=true;Check(a.Phase()==15,"throwing recovery still protected");if(cleanupFailed)Fail();});});
            a.CheckTrace(1,3,7,15,7,3,1,0);Check(cleaned && a.Phase()==0 && b.Phase()==0,"body/cleanup exception reset");
        }
        a.pickupsLocalState.spawn.Enter();a.pickupGrantAndIdentity.BeginGrant();
        ground.Native=delegate{
            Throws(delegate{a.Recover(Fail,delegate{Check(a.Phase()==15,"nested/old true cleanup");});});
            a.CheckTrace(7,7,7,15,7,7,7,7);Check(a.Phase()==7 && !SharedPassiveDeserializePrefix(),"restored outer replay and preexisting guards");
        };
        a.ApplyPickupState(ground,state,false);Check(a.Phase()==5 && SharedPassiveDeserializePrefix() && b.Phase()==0,"only outer replay ended");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$checks = [Ticket2746.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W10-10 #2746 src=$($files.Count) pluginFields=0 coreFields=$($counts.fields) coreWrites=$($counts.writes) externalWrites=0 refOut=0 mutableEscapes=0 negative=$neg runtime=$checks C#5 in-memory"
