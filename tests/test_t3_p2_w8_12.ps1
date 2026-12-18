#requires -Version 7.0
# T3-P2-W8-12 / #2724. All product C# is parsed; only the named real slices are compiled.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$files = @(Get-EtgmSourceFile $src)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W812RackSource
{
    public const string Core = "MagazineRackReplayFloorCore";

    public static SyntaxNode Parse(string text, string path)
    {
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5), path);
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null) throw new Exception(error.ToString());
        return tree.GetRoot();
    }
    static bool Owned(SyntaxToken t)
    {
        if (!t.IsKind(SyntaxKind.IdentifierToken)) return false;
        string s = t.ValueText;
        return s == "replayedMagazineRackFloor" || s == "localMagazineRackIds" || s == "replayedMagazineRackIds";
    }
    // There are no external raw readers to preserve: reject every external access, including
    // unqualified names in partials, increments, assignment targets, ref/out and collection aliases.
    public static string Violation(SyntaxNode root, bool coreFile)
    {
        foreach (var node in root.DescendantNodes().OfType<ClassDeclarationSyntax>()) {
            if (node.Identifier.ValueText != Core) continue;
            if (!coreFile || !node.Modifiers.Any(SyntaxKind.SealedKeyword)) return "wrong core owner";
            foreach (var f in node.Members.OfType<FieldDeclarationSyntax>())
                if (!f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                    return "shared or exposed storage";
            foreach (var m in node.Members.OfType<MethodDeclarationSyntax>())
                if ((m.ReturnType.ToString() != "void" && m.ReturnType.ToString() != "bool" && m.ReturnType.ToString() != "int") ||
                    m.ParameterList.Parameters.Any(p => p.Modifiers.Any() ||
                        (p.Type.ToString() != "int" && p.Type.ToString() != "float"))) return "non-scalar command surface";
            foreach (var p in node.Members.OfType<PropertyDeclarationSyntax>())
                if ((p.Type.ToString() != "bool" && p.Type.ToString() != "int") || p.AccessorList == null ||
                    p.AccessorList.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration))) return "mutable property";
        }
        foreach (var token in root.DescendantTokens().Where(Owned)) {
            var scope = token.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (!coreFile || scope == null || scope.Identifier.ValueText != Core)
                return "external raw storage: " + token.ValueText + " at " + token.GetLocation().GetLineSpan();
            foreach (var n in token.Parent.AncestorsAndSelf()) {
                var a = n as ArgumentSyntax;
                if ((a != null && a.RefKindKeyword.RawKind != 0) || n is RefExpressionSyntax) return "ref/out storage escape";
                if (n is StatementSyntax || n is MemberDeclarationSyntax) break;
            }
        }
        // A disabled branch is not part of the active syntax tree. Do not certify it as writer-free
        // if it names this storage; a new conditional use needs inspection under its own defines.
        foreach (var t in root.DescendantTrivia())
            if (t.IsKind(SyntaxKind.DisabledTextTrivia) && SyntaxFactory.ParseTokens(t.ToString()).Any(Owned))
                return "conditional raw storage";
        return null;
    }
    public static string Type(SyntaxNode root) {
        return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(n => n.Identifier.ValueText == Core).ToString();
    }
    public static string Method(SyntaxNode root, string name) {
        return root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(n => n.Identifier.ValueText == name).ToString();
    }
    public static string Field(SyntaxNode root, string name) {
        return root.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f =>
            f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)).ToString();
    }
}
'@
$coreLeaf = 'EtgMultiplayerMagazineRackReplayFloorCore.cs'
$wanted = @($coreLeaf,'EtgMultiplayerHitCallbacksRoomItems.cs','EtgMultiplayerMasteryCombatReset.cs',
    'EtgMultiplayerEnvironment.cs','EtgMultiplayerMasteryHiddenFloorRules.cs')
$roots = @{}
foreach ($file in $files) {
    $treeRoot = [W812RackSource]::Parse([IO.File]::ReadAllText($file.FullName), $file.FullName)
    $violation = [W812RackSource]::Violation($treeRoot, $file.Name -ceq $coreLeaf)
    if ($violation) { throw "$($file.FullName): $violation" }
    if ($file.Name -cin $wanted) { $roots[$file.Name] = $treeRoot }
}
if ($roots.Count -ne $wanted.Count) { throw 'Missing production projection source' }

$negatives = 0
function Reject([string]$code, [bool]$inCore, [string]$reason) {
    $found = [W812RackSource]::Violation([W812RackSource]::Parse($code,'negative.cs'),$inCore)
    if (!$found -or !$found.StartsWith($reason)) { throw "Negative control expected '$reason': $code (got '$found')" }
    $script:negatives++
}
foreach ($op in 'p.replayedMagazineRackFloor = 3;','++replayedMagazineRackFloor;','p.replayedMagazineRackFloor += 2;',
    'F(ref p.replayedMagazineRackFloor);','F(out p.replayedMagazineRackFloor);','p.replayedMagazineRackIds.Clear();',
    'object leak = p.localMagazineRackIds;') {
    Reject "class Other { void M() { $op } }" $false 'external raw storage'
}
Reject 'sealed class MagazineRackReplayFloorCore { void M() { F(ref replayedMagazineRackFloor); } }' $true 'ref/out storage escape'
Reject 'sealed class MagazineRackReplayFloorCore { object Leak() { return replayedMagazineRackIds; } }' $true 'non-scalar command surface'
Reject @'
class Other {
#if UNUSED
    void M() { replayedMagazineRackFloor = 2; }
#endif
}
'@ $false 'conditional raw storage'

$core = [W812RackSource]::Type($roots[$coreLeaf])
$hit = $roots['EtgMultiplayerHitCallbacksRoomItems.cs']
$reset = $roots['EtgMultiplayerMasteryCombatReset.cs']
$envRoot = $roots['EtgMultiplayerEnvironment.cs']
$rulesRoot = $roots['EtgMultiplayerMasteryHiddenFloorRules.cs']
$members = @(
    [W812RackSource]::Field($hit,'magazineRackReplay')
    [W812RackSource]::Field($hit,'MagazineRackSpawnTrapAction')
    foreach ($n in 'EnvironmentPacketSize','EnvironmentTrap','EnvironmentFlipDirectionOffset') { [W812RackSource]::Field($envRoot,$n) }
    foreach ($n in 'MagazineRackDoEffectPostfix','TryReplayMagazineRackTrapPrefix') { [W812RackSource]::Method($hit,$n) }
) -join [Environment]::NewLine
$rules = @('ShouldSyncMagazineRackUse','ShouldReplayMagazineRackTrap') | ForEach-Object { [W812RackSource]::Method($rulesRoot,$_) }
$ruleMembers = $rules -join [Environment]::NewLine
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
$($reset.ToString())
namespace UnityEngine {
    public static class Object {
        public static int Spawns;
        public static Action BeforeSpawn;
        public static void Instantiate(object prefab, object pos, object rotation, object parent) {
            if (BeforeSpawn != null) BeforeSpawn();
            Spawns++;
        }
    }
}
namespace EtgMultiplayer {
$core
public sealed class EtgMultiplayerPlugin {
    static class MasteryHiddenFloorRules {
$ruleMembers
    }
$members
    struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public object ToVector3ZisY() { return this; }
    }
    static class Quaternion { public static readonly object identity=new object(); }
    static class Time { public static float unscaledTime; }
    sealed class Transform { public int id; public Vector2 position=new Vector2(); }
    sealed class GameObject { public Transform transform=new Transform(); }
    sealed class MagazineRackItem { public GameObject rack=new GameObject(); }
    sealed class PlayerController {}
    sealed class Env { public bool replayingTrap; }
    static readonly FieldInfo MagazineRackInstanceField=typeof(MagazineRackItem).GetField("rack");
    static EtgMultiplayerPlugin Instance;
    readonly Env environmentState=new Env();
    bool IsClient=true, sessionStarted=true, hosting;
    int myFloor, sends, publishes;
    static int lookups, checks;
    static GameObject prefab=new GameObject();
    static GameObject ResolveMagazineRackPrefab() { lookups++; return prefab; }
    static int EnvironmentId(byte kind, Transform t) { return t.id; }
    void SendEnvironmentTrapRequest(Transform t, byte action) {
        Check(action==MagazineRackSpawnTrapAction && magazineRackReplay.IsLocalEcho(t.id,Time.unscaledTime),"local use recorded before request");
        sends++;
    }
    void PublishTransientMagazineRack(Vector2 pos,int id) { publishes++; }
    static void Check(bool ok,string what) { if(!ok) throw new Exception(what); checks++; }
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static FieldInfo Field(string n) { return typeof(MagazineRackReplayFloorCore).GetField(n,Hidden); }
    static int Floor(MagazineRackReplayFloorCore c) { return (int)Field("replayedMagazineRackFloor").GetValue(c); }
    static int LocalCount(MagazineRackReplayFloorCore c) {
        return ((Dictionary<int,float>)Field("localMagazineRackIds").GetValue(c)).Count;
    }
    static byte[] Packet(int id) {
        byte[] data=new byte[EnvironmentPacketSize]; data[25]=EnvironmentTrap;
        data[EnvironmentFlipDirectionOffset]=MagazineRackSpawnTrapAction; BitConverter.GetBytes(id).CopyTo(data,8);
        return data;
    }
    static void PassThrough(EtgMultiplayerPlugin p,byte[] packet) {
        bool result=false; Check(TryReplayMagazineRackTrapPrefix(p,packet,ref result) && !result,"invalid packet passed through untouched");
    }
    static bool Handle(EtgMultiplayerPlugin p,byte[] packet) {
        bool result=false; Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref result),"matching packet handled"); return result;
    }
    static void ExpectMissingCollection(Action call,string label) {
        try { call(); } catch (NullReferenceException) { checks++; return; }
        throw new Exception(label);
    }
    // Instance-only test fault seams distinguish intermediate states that two successful Clears conceal.
    // The executed methods and BCL collection implementations are the unmodified production ones.
    static void CheckOrder() {
        var first=new MagazineRackReplayFloorCore();
        first.EnterReplayFloor(12); first.MarkReplayed(1);
        Field("localMagazineRackIds").SetValue(first,null);
        ExpectMissingCollection(first.Reset,"local clear must execute");
        Check(Floor(first)==12 && first.HasReplayed(1),"failed first clear leaves sentinel and replay IDs intact");

        var last=new MagazineRackReplayFloorCore();
        last.EnterReplayFloor(13); last.RecordLocalUse(2,1f);
        Field("replayedMagazineRackIds").SetValue(last,null);
        last.EnterReplayFloor(13);
        ExpectMissingCollection(delegate { last.EnterReplayFloor(14); },"changed floor must clear replay IDs");
        Check(Floor(last)==14 && LocalCount(last)==1,"write new floor before replay clear; preserve local IDs");
        ExpectMissingCollection(last.Reset,"final replay clear must execute");
        Check(LocalCount(last)==0 && Floor(last)==int.MinValue,"local IDs and sentinel cleared before final replay IDs");
    }
    public static int Run() {
        var a=Instance=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var x=a.magazineRackReplay; var y=b.magazineRackReplay;
        var holder=typeof(EtgMultiplayerPlugin).GetField("magazineRackReplay",Hidden);
        Check(holder.IsPrivate && holder.IsInitOnly && !holder.IsStatic && Field("replayedMagazineRackFloor").IsPrivate &&
            Field("replayedMagazineRackFloor").FieldType==typeof(int),"single per-instance owner with private int");
        Check(!Object.ReferenceEquals(x,y) && Floor(x)==int.MinValue && Floor(y)==int.MinValue,"independent sentinel defaults");
        Check(LocalCount(x)==0 && LocalCount(y)==0 && !x.HasReplayed(7) && !y.HasReplayed(7),"empty defaults");
        a.myFloor=b.myFloor=11; x.EnterReplayFloor(10); x.MarkReplayed(8);
        var use=new MagazineRackItem(); use.rack.transform.id=7; Time.unscaledTime=100f;
        a.environmentState.replayingTrap=true; MagazineRackDoEffectPostfix(use,null);
        Check(a.sends==0 && LocalCount(x)==0,"replaying local use ignored");
        a.environmentState.replayingTrap=false; MagazineRackDoEffectPostfix(use,null);
        Check(a.sends==1 && LocalCount(x)==1 && LocalCount(y)==0,"local timestamp not shared");
        var packet=Packet(7); var wrong=Packet(7);
        PassThrough(null,packet); PassThrough(a,null); PassThrough(a,new byte[EnvironmentPacketSize-1]);
        wrong[25]++; PassThrough(a,wrong); wrong=Packet(7); wrong[EnvironmentFlipDirectionOffset]++; PassThrough(a,wrong);
        Check(Floor(x)==10 && x.HasReplayed(8) && lookups==0,"invalid input cannot enter a new floor");
        Time.unscaledTime=115f;
        Check(Handle(a,packet) && Floor(x)==11 && !x.HasReplayed(8) && !x.HasReplayed(7) &&
            LocalCount(x)==1 && lookups==0 && UnityEngine.Object.Spawns==0,"15s inclusive echo survives floor change");
        Check(Handle(b,packet) && y.HasReplayed(7) && !x.HasReplayed(7) && UnityEngine.Object.Spawns==1,"other instance replays same ID");
        Time.unscaledTime=115.001f; prefab=null;
        Check(!Handle(a,packet) && LocalCount(x)==0 && !x.HasReplayed(7) && UnityEngine.Object.Spawns==1,"expired echo, missing prefab retryable");
        prefab=new GameObject(); UnityEngine.Object.BeforeSpawn=delegate { Check(x.HasReplayed(7),"mark ID before native instantiation"); };
        Check(Handle(a,packet) && UnityEngine.Object.Spawns==2,"retry creates one replica"); UnityEngine.Object.BeforeSpawn=null;
        int before=lookups;
        Check(Handle(a,packet) && lookups==before && UnityEngine.Object.Spawns==2,"same-floor duplicate skips prefab lookup");
        a.myFloor=12;
        Check(Handle(a,packet) && Floor(x)==12 && Floor(y)==11 && UnityEngine.Object.Spawns==3,"same ID replayable on next floor");
        x.RecordLocalUse(99,120f); y.RecordLocalUse(88,120f);
        MasteryCombatReset.ClearMagazineRacks(a.magazineRackReplay);
        Check(LocalCount(x)==0 && Floor(x)==int.MinValue && !x.HasReplayed(7),"mastery reset clears all three");
        Check(LocalCount(y)==1 && Floor(y)==11 && y.HasReplayed(7),"reset does not touch another instance");
        MasteryCombatReset.ClearMagazineRacks(a.magazineRackReplay);
        Check(Handle(a,packet) && Floor(x)==12 && UnityEngine.Object.Spawns==4,"reset is repeatable; same floor can replay again");
        a.sessionStarted=false; a.myFloor=13; before=lookups;
        Check(Handle(a,packet) && Floor(x)==13 && !x.HasReplayed(7) && lookups==before,"matching packet updates floor before session gate");
        a.sessionStarted=true; a.IsClient=false; a.hosting=true;
        MagazineRackDoEffectPostfix(use,null);
        Check(a.publishes==1 && a.sends==1 && LocalCount(x)==0,"host publishes, never records local echo");
        Check(Handle(a,packet) && !x.HasReplayed(7) && lookups==before,"host does not instantiate client replay");
        var prune=new MagazineRackReplayFloorCore();
        prune.RecordLocalUse(1,10f); prune.RecordLocalUse(2,25f);
        Check(LocalCount(prune)==2,"record preserves entry exactly 15s old");
        prune.RecordLocalUse(2,25.125f);
        Check(LocalCount(prune)==1 && prune.IsLocalEcho(2,40.125f),"record prunes older IDs and refreshes same ID");
        Check(!prune.IsLocalEcho(2,40.25f) && LocalCount(prune)==0,"lookup prunes strictly expired timestamps");
        CheckOrder();
        ExpectMissingCollection(delegate { MasteryCombatReset.ClearBlinkIterators(null); }, "blink clear propagates faults");
        ExpectMissingCollection(delegate { MasteryCombatReset.ClearMagazineRacks(null); }, "rack reset propagates faults");
        var blink=new HashSet<object>();
        blink.Add(a); x.MarkReplayed(1);
        MasteryCombatReset.ClearBlinkIterators(blink);
        Check(blink.Count==0 && x.HasReplayed(1),"blink reset does not reset rack");
        blink.Add(a); MasteryCombatReset.ClearMagazineRacks(x);
        Check(blink.Contains(a) && !x.HasReplayed(1),"rack reset does not clear blink");
        for(int i=0;i<8192;i++) { MasteryCombatReset.ClearBlinkIterators(blink); MasteryCombatReset.ClearMagazineRacks(x); }
        long beforeBytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<32768;i++) { MasteryCombatReset.ClearBlinkIterators(blink); MasteryCombatReset.ClearMagazineRacks(x); }
        Check(GC.GetAllocatedBytesForCurrentThread()==beforeBytes,"warmed combat reset commands allocate nothing");
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W8-12 #2724: C#5 in-memory $count/$count checks; Roslyn $($files.Count) src files; external raw writes/ref/out/collection escapes=0; negative controls $negatives/$negatives."
