#requires -Version 7.0
# #2751: real guarded regions, reset boundary and key-bullet hook; no game, network or disk outputs.
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path (Join-Path $PSScriptRoot '../../../../src')).Path
$cs = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class W1103DoorAudit
{
    const string Raw = "applyingDoorState", Owner = "doorStateApplyScope", Core = "DoorStateApplyScopeCore";
    const string Doors = "World/EtgMultiplayerDoorLock.cs", Keys = "Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeys.cs";
    const string Hook = "World/EtgMultiplayerDoorKeyBulletHooks.cs", Rules = "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs";
    const string Registration = "World/EtgMultiplayerMasteryTrapAndReplayHooks.cs";
    const string Enter = Owner + ".BeginApply();", Leave = Owner + ".EndApply();";
    public readonly Dictionary<string,string> Parts = new Dictionary<string,string>();
    public int InsideWrites, Begins, Ends, HookReads;
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Need(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    static bool Plugin(TypeDeclarationSyntax type) { return type != null && type.Identifier.ValueText == "EtgMultiplayerPlugin"; }
    static bool RealCore(TypeDeclarationSyntax type, string path) {
        return path == Doors && type != null && type.Identifier.ValueText == Core && Plugin(type.Parent as TypeDeclarationSyntax);
    }
    static bool WriteOrAlias(SyntaxNode id) {
        foreach (var n in id.Ancestors()) {
            var assign = n as AssignmentExpressionSyntax;
            var arg = n as ArgumentSyntax;
            if ((assign != null && assign.Left.Span.Contains(id.Span)) || (arg != null && arg.RefKindKeyword.RawKind != 0)
                || n is RefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression)
                || n.IsKind(SyntaxKind.PreIncrementExpression) || n.IsKind(SyntaxKind.PreDecrementExpression)
                || n.IsKind(SyntaxKind.PostIncrementExpression) || n.IsKind(SyntaxKind.PostDecrementExpression)) return true;
            if (n is StatementSyntax) break;
        }
        return false;
    }
    public void Scan(string path, string source) {
        var tree = CSharpSyntaxTree.ParseText(source, Options, path);
        var root = tree.GetRoot();
        if (root.ContainsDiagnostics) {
            var e = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Need(e == null, "C#5 parse: " + e);
        }
        foreach (var tr in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia))) {
            var text = tr.ToString();
            Need(!new[]{Raw,Owner,Core}.Any(text.Contains), "unchecked conditional access: " + path);
        }
        foreach (var t in root.DescendantTokens().Where(t => t.ValueText == Raw || t.ValueText == Owner || t.ValueText == Core)) {
            var n = t.Parent;
            var type = n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            string at = path + ":" + (1+t.GetLocation().GetLineSpan().StartLinePosition.Line);
            string name = t.ValueText;
            if (name == Core) {
                if (n is ClassDeclarationSyntax) {
                    var c = (ClassDeclarationSyntax)n;
                    Need(RealCore(c, path) && c.Modifiers.ToString() == "private sealed", "invalid core: " + at);
                    var members = c.Members.Select(Flat);
                    Need(members.OrderBy(x => x).SequenceEqual(new[]{"privatebool"+Raw+";",
                        "publicboolIsApplying{get{return"+Raw+";}}","publicvoidBeginApply(){"+Raw+"=true;}",
                        "publicvoidEndApply(){"+Raw+"=false;}"}.OrderBy(x => x)), "mutable/incorrect core surface: " + at);
                    Parts.Add("core", c.ToString());
                } else {
                    var field = n.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault();
                    Need(field != null && path == Doors && Plugin(type) && field.Declaration.Variables.Single().Identifier.ValueText == Owner, "core type escape: " + at);
                }
            } else if (name == Owner) {
                if (n is VariableDeclaratorSyntax) {
                    var field = n.Parent.Parent as FieldDeclarationSyntax;
                    Need(field != null && path == Doors && Plugin(type) && Flat(field) == "privatereadonly"+Core+Owner+"=new"+Core+"();", "invalid owner: " + at);
                    Parts.Add("owner", field.ToString());
                } else {
                    var access = n.Parent as MemberAccessExpressionSyntax;
                    Need(access != null && access.Expression == n && (path == Doors || path == Keys) && Plugin(type), "owner escape: " + at);
                    string member = access.Name.Identifier.ValueText;
                    if (member == "IsApplying") {
                        var p = n.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
                        Need(p != null && p.Identifier.ValueText == Raw, "unexpected owner view: " + at);
                    } else {
                        Need(access.Parent is InvocationExpressionSyntax && (member == "BeginApply" || member == "EndApply"), "unexpected owner command: " + at);
                        if (member == "BeginApply") Begins++; else Ends++;
                    }
                }
            } else if (n is VariableDeclaratorSyntax) {
                Need(RealCore(type, path), "field outside core: " + at);
            } else if (n is PropertyDeclarationSyntax) {
                Need(path == Doors && Plugin(type) && Flat(n) == "privatebool"+Raw+"{get{return"+Owner+".IsApplying;}}", "writable/incorrect facade: " + at);
                Parts.Add("view", n.ToString());
            } else if (n is IdentifierNameSyntax && WriteOrAlias(n)) {
                Need(RealCore(type,path), "external write/ref/out: " + at);
                InsideWrites++;
            } else if (n is IdentifierNameSyntax && path == Hook &&
                n.Ancestors().OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "DoorKeyBulletCollisionPostfix")) {
                var arg = n.Ancestors().OfType<ArgumentSyntax>().FirstOrDefault();
                Need(Plugin(type) && arg != null && Flat(arg) == "plugin."+Raw, "key-bullet view no longer a value read: " + at);
                HookReads++;
            }
        }
        if (path == Hook) {
            var helper = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "DoorKeyBulletCollision");
            Need(helper.Modifiers.ToString() == "internal static"
                && helper.Parent is NamespaceDeclarationSyntax, "key-bullet decisions not standalone");
            Parts.Add("collision", helper.ToString());
        }
        if (path != Doors && path != Keys && path != Hook && path != Rules) return;
        foreach (var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>()) {
            var name = m.Identifier.ValueText;
            if (path == Hook && Plugin(m.Parent as TypeDeclarationSyntax)) {
                if (name == "DoorKeyBulletCollisionPrefix") Parts.Add("prefix",m.ToString());
                if (name == "DoorKeyBulletCollisionPostfix") Parts.Add("hook",m.ToString());
            }
            if (path == Rules && name == "ShouldSyncKeyBulletDoorUnlock") Parts.Add("rule",m.ToString());
            if (path == Doors && name == "ClearDoorLockState") {
                var ss = m.Body.Statements; var reset = ss.Single(s => Flat(s) == Leave); int i = ss.IndexOf(reset);
                Need(i > 0 && i+1 < ss.Count && Flat(ss[i-1]) == "doorLockState.doorSnapshotFloor=-1;"
                    && Flat(ss[i+1]) == "doorLockState.doorLockLogLast.Clear();", "clear order");
                Parts.Add("clear", ss[i-1].ToString()+"\n"+reset.ToString()+"\n"+ss[i+1].ToString());
            }
            if (!(path == Doors && (name == "ApplyDoorLockRequest" || name == "TryApplyDoorState" || name == "TryRelockRatDoor"))
                && !(path == Keys && name == "TryOpenSharedKeyLock")) continue;
            var calls = m.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i =>
                new[]{"BreakDoorLock","UnlockDoor","RelockDoor"}.Contains(Flat(i.Expression))).ToArray();
            var scopes = calls.Select(i => i.Ancestors().OfType<TryStatementSyntax>().FirstOrDefault()).Distinct().ToArray();
            Need(scopes.Length == (name == "ApplyDoorLockRequest" ? 2 : 1) && scopes.All(s => s != null)
                && calls.All(i => scopes.Any(s => s.Block.Span.Contains(i.Span))), "unguarded native call: " + name);
            foreach (var s in scopes) {
                var block = s.Parent as BlockSyntax;
                int at = block == null ? -1 : block.Statements.IndexOf(s);
                Need(at > 0 && Flat(block.Statements[at-1]) == Enter && s.Finally != null && s.Catches.Count == 1, "missing guarded try/catch/finally: " + name);
                var last = s.Finally.Block.Statements;
                bool shared = name == "TryOpenSharedKeyLock";
                Need(last.Count == (shared ? 2 : 1) && Flat(last[0]) == Leave && (!shared ||
                    Flat(last[1]) == "if(held)SettleSharedKeys(hold,!DoorIsLocked(target));"), "release/settlement order: " + name);
                string key = name == "ApplyDoorLockRequest" ? Flat(calls.Single(i => s.Block.Span.Contains(i.Span)).Expression) : name;
                Parts.Add(key, block.Statements[at-1].ToString()+"\n"+s.ToString());
            }
        }
    }
}
'@
$audit = [W1103DoorAudit]::new()
foreach ($file in $cs) {
    $audit.Scan([IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/'), [IO.File]::ReadAllText($file.FullName))
}
$p = $audit.Parts
if ($p.Count -ne 13 -or $audit.InsideWrites -ne 2 -or $audit.Begins -ne 5 -or $audit.Ends -ne 6 -or $audit.HookReads -ne 1) {
    throw "Incomplete projection/audit: parts=$($p.Keys -join ',') writes=$($audit.InsideWrites) begin/end=$($audit.Begins)/$($audit.Ends) hook=$($audit.HookReads)"
}
$neg = 0
foreach ($case in @(
    @('negative.cs','class X { void A(){ p.applyingDoorState = true; } }','external write/ref/out:'),
    @('negative.cs','class X { void A(){ p.applyingDoorState ^= true; } }','external write/ref/out:'),
    @('negative.cs','class X { void A(){ Call(ref p.applyingDoorState); } }','external write/ref/out:'),
    @('negative.cs','class X { void A(){ Call(out p.applyingDoorState); } }','external write/ref/out:'),
    @('negative.cs','class X { void A(){ Consume(doorStateApplyScope); } }','owner escape:'),
    @('Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeys.cs','partial class EtgMultiplayerPlugin { void TryOpenSharedKeyLock(){ doorStateApplyScope.BeginApply(); try{UnlockDoor(target);} catch(Exception){} finally{if(held)SettleSharedKeys(hold,!DoorIsLocked(target));doorStateApplyScope.EndApply();}}}','release/settlement order:'))) {
    try { ([W1103DoorAudit]::new()).Scan($case[0],$case[1]) }
    catch { if (!$_.Exception.ToString().Contains($case[2])) { throw }; $neg++; continue }
    throw "Negative control escaped: $($case[1])"
}

# All five native scopes below are unchanged production statements, not modeled assignments.
$model = @"
using System;
using System.Collections.Generic;
class Door { public bool IsLocked = true, IsBusted; }
class DungeonDoorController : Door { public object LockAnimator = new object(), ChainsAnimator = new object(); public bool isLocked { get { return IsLocked; } } public bool lockIsBusted { get { return IsBusted; } } public bool IsSealed; }
class InteractableLock : Door {}
class Entrance { public List<InteractableLock> WorldLocks = new List<InteractableLock>(); }
class KeyState { public Entrance sharedKeyEntrance = new Entrance(); }
class LogIndex { public Action OnClear; public void Clear(){OnClear();} }
class ResetState { public Action<int> OnFloor; public int doorSnapshotFloor {set {OnFloor(value);}} public LogIndex doorLockLogLast = new LogIndex(); }
class KeyBullet {} class KeyProjModifier {}
class CollisionData {
    public CollisionData OtherRigidbody { get { return this; } }
    public bool key = true, modifier;
    public T GetComponent<T>() where T : class,new() { return (typeof(T)==typeof(KeyBullet) ? key : modifier) ? new T() : null; }
}
static class DoorLockWire { public const byte StateLocked = 0, StateUnlocked = 1, StateBusted = 2; }
static class MasteryHiddenFloorRules { $($p['rule']) }
$($p['collision'])
public class EtgMultiplayerPlugin {
    $($p['core'])
    $($p['owner'])
    $($p['view'])
    $($p['prefix'])
    $($p['hook'])
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted = true;
    const int id=7, doorClass=1, revision=1, txn=0, lockMode=1;
    int doorLockRelocks;
    readonly KeyState sharedKeysLocalState = new KeyState();
    readonly ResetState doorLockState = new ResetState();
    readonly List<string> events = new List<string>();
    string fail;
    bool relockResult = true;
    static int checks;
    static void Check(bool ok,string what){ if (!ok) throw new Exception(what); checks++; }
    void Observe(string action) { events.Add(action+(applyingDoorState?"+":"-")); if (fail==action) throw new InvalidOperationException(action); }
    void Expect(string expected) {
        string actual=String.Join(",",events.ToArray()); Check(actual==expected,"expected "+expected+"; got "+actual); events.Clear();
    }
    EtgMultiplayerPlugin(){
        doorLockState.OnFloor=delegate(int floor){Observe("floor"+floor);};
        doorLockState.doorLockLogLast.OnClear=delegate{Observe("clear");};
    }
    static void DoorLockUnlockedPostfix(DungeonDoorController d){Instance.Observe("publish");}
    static bool DoorIsLocked(object t){return ((Door)t).IsLocked;}
    static bool DoorIsBusted(object t){return ((Door)t).IsBusted;}
    void BreakDoorLock(object t){ Observe("break"); ((Door)t).IsBusted=true; }
    void UnlockDoor(object t){ Observe("unlock"); ((Door)t).IsLocked=false; }
    bool RelockDoor(object t,bool forUnlock=false){ Observe(forUnlock?"repair":"relock"); if (relockResult){((Door)t).IsLocked=true; ((Door)t).IsBusted=false;} return relockResult; }
    void PublishLocalDoorChange(object t,byte state){Observe("peer");}
    void SettleSharedKeys(object hold,bool success){Observe(success?"spend":"release");}
    void DoorLog(string channel,string message){ if(channel=="state-failed" || channel=="shared-key") Observe("catch"); }
    void LogBoth(string message){Observe("catch");}
    void HostBreak(object target){ $($p['BreakDoorLock']) }
    void HostUnlock(object target){ $($p['UnlockDoor']) }
    bool Replay(object target,byte state){ $($p['TryApplyDoorState']) return true; }
    bool RelockRat(object target){ $($p['TryRelockRatDoor']) return true; }
    void Shared(InteractableLock target,bool held){ object hold=new object(); InteractableLock latch=target; $($p['TryOpenSharedKeyLock']) }
    void Clear(){ $($p['clear']) }
    public static int Run(){
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var d=new DungeonDoorController();
        Check(!a.applyingDoorState && !b.applyingDoorState && !Object.ReferenceEquals(a.doorStateApplyScope,b.doorStateApplyScope),"instance defaults");
        a.doorStateApplyScope.BeginApply(); Check(a.applyingDoorState && !b.applyingDoorState,"active isolation");
        b.doorStateApplyScope.BeginApply(); a.Clear(); a.Expect("floor-1+,clear-"); Check(!a.applyingDoorState && b.applyingDoorState,"reset isolation");
        a.Clear(); a.Expect("floor-1-,clear-"); b.doorStateApplyScope.EndApply();
        foreach(bool throws in new bool[]{false,true}){
            a.fail=throws?"break":null; a.HostBreak(d); a.Expect(throws?"break+,catch+":"break+"); Check(!a.applyingDoorState,"bust finally");
            a.fail=throws?"unlock":null; a.HostUnlock(d); a.Expect(throws?"unlock+,catch+":"unlock+"); Check(!a.applyingDoorState,"unlock finally");
        }
        a.fail=null; d.IsLocked=true; d.IsBusted=true;
        Check(a.Replay(d,DoorLockWire.StateUnlocked) && !a.applyingDoorState && !d.IsLocked,"replay restores and unlocks"); a.Expect("repair+,unlock+");
        Check(a.Replay(d,DoorLockWire.StateBusted) && !a.applyingDoorState && d.IsBusted,"replay bust after relock"); a.Expect("relock+,break+");
        a.relockResult=false; Check(!a.Replay(d,DoorLockWire.StateLocked) && !a.applyingDoorState,"replay early return"); a.Expect("relock+");
        a.relockResult=true; a.fail="relock"; Check(!a.Replay(d,DoorLockWire.StateLocked) && !a.applyingDoorState,"replay exception"); a.Expect("relock+,catch+");
        Check(!a.RelockRat(d) && !a.applyingDoorState,"rat relock exception"); a.Expect("relock+,catch+");
        a.fail=null; Check(a.RelockRat(d) && !a.applyingDoorState && d.IsLocked && !d.IsBusted,"rat relock success"); a.Expect("relock+");
        var lockA=new InteractableLock(); var lockB=new InteractableLock(); a.sharedKeysLocalState.sharedKeyEntrance.WorldLocks.Add(lockA); a.sharedKeysLocalState.sharedKeyEntrance.WorldLocks.Add(lockB);
        a.Shared(lockA,true); a.Expect("unlock+,spend-"); Check(!a.applyingDoorState && !lockA.IsLocked,"reserved key success");
        lockA.IsLocked=true; a.fail="unlock"; a.Shared(lockA,true); a.Expect("unlock+,catch+,release-"); Check(!a.applyingDoorState && lockA.IsLocked,"failed unlock releases reservation");
        a.fail="spend"; bool surfaced=false; try {a.Shared(lockA,true);} catch(InvalidOperationException){surfaced=true;}
        a.Expect("unlock+,spend-"); Check(surfaced && !a.applyingDoorState,"settlement exception outside guard");
        a.fail=null; lockA.IsLocked=true; a.Shared(lockA,false); a.Expect("unlock+,unlock+,peer+"); Check(!lockA.IsLocked && !lockB.IsLocked && !a.applyingDoorState,"waived locks, no settlement");
        bool wasLocked;
        DoorKeyBulletCollisionPrefix(null,out wasLocked); Check(!wasLocked,"null door");
        d.IsLocked=true; d.IsBusted=false;
        DoorKeyBulletCollisionPrefix(d,out wasLocked); Check(wasLocked,"unlockable door");
        d.IsBusted=true; DoorKeyBulletCollisionPrefix(d,out wasLocked); Check(!wasLocked,"busted door");
        d.IsBusted=false; d.IsSealed=true; DoorKeyBulletCollisionPrefix(d,out wasLocked); Check(!wasLocked,"sealed door");
        d.IsSealed=false; d.IsLocked=false; DoorKeyBulletCollisionPrefix(d,out wasLocked); Check(!wasLocked,"already unlocked");
        Instance=a; var c=new CollisionData(); d.IsLocked=false;
        DoorKeyBulletCollisionPostfix(d,c,true); a.Expect("publish-");
        a.doorStateApplyScope.BeginApply(); DoorKeyBulletCollisionPostfix(d,c,true); a.Expect(""); Check(a.applyingDoorState,"hook read-only");
        a.doorStateApplyScope.EndApply(); c.modifier=true; DoorKeyBulletCollisionPostfix(d,c,true); a.Expect("");
        c.modifier=false; c.key=false; DoorKeyBulletCollisionPostfix(d,c,true); a.Expect("");
        c.key=true; DoorKeyBulletCollisionPostfix(d,c,false); a.Expect(""); d.IsLocked=true; DoorKeyBulletCollisionPostfix(d,c,true); a.Expect("");
        d.IsLocked=false; a.sessionStarted=false; DoorKeyBulletCollisionPostfix(d,c,true); a.Expect("");
        return checks;
    }
}
"@
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model,$opt)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$out = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1103_'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$out)
$ms = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($ms)
    if (!$emit.Success) { throw ($emit.Diagnostics -join [Environment]::NewLine) }
    $n = [Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
} finally { $ms.Dispose() }
Write-Output "PASS W11-03 CSharp5: src=$($cs.Count) coreFields=1 pluginGuardFields=0 writesInside=2 writesOutside=0 refOut=0 mutableEscapes=0 begins=5 finallyEnds=5 clearEnds=1 keyBulletReads=1 negative=$neg/6 runtime=$n"
