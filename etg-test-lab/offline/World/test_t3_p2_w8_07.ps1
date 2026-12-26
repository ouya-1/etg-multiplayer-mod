#requires -Version 7.0
# #2719: production owner + real host-ready branch and queue reset, without Unity or disk assemblies.
param([string]$DecompiledRoot)
$ErrorActionPreference = 'Stop'
$refs = @((Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File).FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W807Audit
{
    const string Phase = "sequentialPastPhase", Flag = "preArkLoadoutClearedByPriorPast";
    const string Owner = "SequentialPastTransitionStateCore";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Tokens(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Target(SyntaxToken t) {
        return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Phase || t.ValueText == Flag);
    }
    // No compatibility reader is needed in this wave: any target identifier outside this core is a leak.
    static int Violations(SyntaxNode root, ClassDeclarationSyntax core) {
        int bad = 0;
        foreach (var t in root.DescendantTokens().Where(Target)) {
            if (core == null || t.Parent.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() != core ||
                t.Parent.AncestorsAndSelf().Any(n => n is RefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression)
                || (n is ArgumentSyntax && ((ArgumentSyntax)n).RefKindKeyword.RawKind != 0))) bad++;
        }
        foreach (var tr in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            bad += SyntaxFactory.ParseTokens(tr.ToString()).Count(Target);
        return bad;
    }
    static MethodDeclarationSyntax M(SyntaxNode n, string name) {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    static void InOrder(string s, params string[] needles) {
        int at = 0;
        foreach (string needle in needles) {
            at = s.IndexOf(needle, at, StringComparison.Ordinal);
            Need(at >= 0, "missing or reordered: " + needle);
            at += needle.Length;
        }
    }
    // Run the Ark statements in production order, with the fixture supplying scene cleanup.
    public static string ClientArk(string source) {
        var floors = CSharpSyntaxTree.ParseText(source, C5).GetRoot();
        var accept = M(floors,"ApplyRecoveryFloor").Body.Statements.Where(s => {
            var text = Tokens(s);
            return text.StartsWith("boolnewSession=") || text.Contains("arkReset") ||
                text.Contains("CapturePreArkLoadoutSnapshot(") || text.Contains("domainRoutes.Cleanup(");
        });
        var load = M(floors,"TickExplicitFloor").DescendantNodes().OfType<TryStatementSyntax>()
            .Single(t => Tokens(t.Block).Contains("ResetArkPlayer(")).Block.Statements
            .Where(s => Tokens(s).Contains("arkReset") || Tokens(s).Contains("arkPlayer") || Tokens(s).Contains("clientArkReset"));
        return "void AcceptFloor(FloorDescriptor floor) { var gm = GameManager.Instance;\n" +
            String.Join("\n", accept) + "\n}\nvoid FollowFloor() { var gm = GameManager.Instance;\n" + String.Join("\n", load) + "\n}";
    }
    public static string Project(string src, string harness) {
        string seq = Path.GetFullPath(Path.Combine(src,"Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs"));
        string floor = Path.GetFullPath(Path.Combine(src,"World/EtgMultiplayerFloors.cs"));
        SyntaxNode sequence = null, floors = null;
        ClassDeclarationSyntax owner = null;
        int files = 0, activations = 0;
        foreach (string path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            files++;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), C5, path);
            var root = tree.GetRoot();
            ClassDeclarationSyntax here = null;
            if (path == seq) {
                sequence = root;
                owner = here = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Owner);
            }
            if (path == floor) floors = root;
            if (path == seq || path == floor)
                Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "C#5 syntax: " + path);
            Need(Violations(root, here) == 0, "outside field reference or byref escape: " + path);
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i =>
                i.Expression.GetLastToken().ValueText == "OnHostFloorReady" &&
                i.Expression.DescendantTokens().Any(t => t.ValueText == "pastTransition"))) {
                Need(path == floor && call.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText == "TickExplicitFloor",
                    "host activation bypass: " + path);
                activations++;
            }
        }
        Need(activations == 1 && owner != null && floors != null, "owner or host readiness site missing");
        var fields = owner.Members.OfType<FieldDeclarationSyntax>().Select(Tokens).OrderBy(x => x).ToArray();
        Need(owner.Modifiers.ToString() == "private sealed" && fields.Length == 2 &&
            fields.Contains("privateSequentialPastPhase"+Phase+"=SequentialPastPhase.Idle;") &&
            fields.Contains("privatebool"+Flag+";"), "expected two private, per-instance scalar fields");
        foreach (var member in owner.Members.Where(m => !(m is FieldDeclarationSyntax))) {
            var p = member as PropertyDeclarationSyntax;
            var m = member as MethodDeclarationSyntax;
            Need((p != null && p.Type.ToString() == "bool" && p.AccessorList.Accessors.Count == 1 &&
                  p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) ||
                 (m != null && m.ReturnType.ToString() == "void" &&
                  m.ParameterList.Parameters.All(a => a.Modifiers.Count == 0 && a.Type.ToString() == "bool")),
                 "non-scalar getter, setter or escaping command: " + member);
        }
        var holder = sequence.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f =>
            f.Declaration.Variables.Any(v => v.Identifier.ValueText == "pastTransition"));
        Need(Tokens(holder) == "privatereadonly"+Owner+"pastTransition=new"+Owner+"();", "per-plugin owner");
        string bad = "class External { void Bad() { x.sequentialPastPhase=0; F(ref x.preArkLoadoutClearedByPriorPast); G(out x.sequentialPastPhase); }}";
        Need(Violations(CSharpSyntaxTree.ParseText(bad,C5).GetRoot(),null) == 3, "missed external negative controls");
        var reset = M(sequence,"ResetSequentialPastQueue");
        InOrder(Tokens(reset),"hostSequentialPastQueue.Clear();","pastTransition.ResetTransition();","hasLastAdvancedSequentialPast=false;",
            "ClearSequentialPastTransitionOverlay(true);","if(!preservePastFlags){preArkLoadoutSnapshot=null;pastTransition.ForgetClearedLoadout();floorArrival.ForgetPastStarterGun();}");
        InOrder(Tokens(M(sequence,"TryAdvanceToNextQueuedPast")),"pastTransition.BeginOverlay();","hostSequentialPastTransitionToken++;","StartCoroutine(");
        var advance = M(sequence,"AdvanceToNextQueuedPastCR").DescendantNodes().OfType<TryStatementSyntax>().Single(t => t.Finally != null);
        InOrder(Tokens(advance.Block),"ShowSequentialPastTransitionOverlay(","while(waitElapsed<1.9f","if(!IsSequentialPastEntryEligible(next))",
            "pastTransition.BeginTargetLoad();","ClearPastScene();","gm.LoadCustomLevel(next.scene);","loadedNextLevel=true;");
        InOrder(Tokens(advance.Finally),"if(!loadedNextLevel&&seqPastState.hostSequentialPastTransitionToken==token)",
            "hostSeqTransitionPackets=null;","pastTransition.ResetTransition();","seqPastState.hasLastAdvancedSequentialPast=false;");
        InOrder(Tokens(M(sequence,"TickSequentialPastTransition")),"ResetPixelatorForSequentialPastExit(true,true);",
            "if(!IsClient)pastTransition.OnHostOverlayTimeout(hostFloorLoading);","BeginFadeOutSequentialPastTransitionOverlay(allowReleaseInput);");
        InOrder(Tokens(M(sequence,"CapturePreArkLoadoutSnapshot")),"preArkLoadoutSnapshot=snap;","pastTransition.ForgetClearedLoadout();");
        InOrder(Tokens(M(sequence,"RestorePreArkLoadoutSnapshot")),"||!pastTransition.NeedsLoadoutRestore)return;","try{","pastTransition.ForgetClearedLoadout();","catch(","finally{");
        InOrder(Tokens(M(floors,"ArkResetPlayersPrefix")),"plugin.hosting&&!plugin.IsClient)","QueueArkReset(isGunslingerPast);","if(!isGunslingerPast)plugin.pastTransition.RecordClearedLoadout();");
        InOrder(Tokens(M(floors,"ResetArkPlayer")),"try{if(reset==1)","player.ResetToFactorySettings(true,true);","plugin.pastTransition.RecordClearedLoadout();","plugin.ApplyCoopPastLoadoutAndCleanup(player);","finally{");
        var host = M(floors,"TickExplicitFloor").Body.Statements.OfType<IfStatementSyntax>()
            .Single(i => Tokens(i.Condition) == "!IsClient" && Tokens(i.Statement).Contains("pastTransition.OnHostFloorReady();"));
        var phaseEnum = sequence.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SequentialPastPhase");
        Console.WriteLine("Roslyn src={0}; private fields=2; external direct reads/writes=0; ref/out=0; mutable returns=0; negative write/ref/out=3/3",files);
        return harness.Replace("/*CORE*/",phaseEnum.ToString()+"\n"+owner+"\n"+holder)
                      .Replace("/*HOST*/",host.ToString()).Replace("/*RESET*/",reset.ToString());
    }
}
'@
$harness = @'
using System;
using System.Collections.Generic;
using System.Reflection;
public class W807Fixture
{
    /*CORE*/
    /*RESET*/
    sealed class Floor { public int generation = 1; public string scene = "past"; }
    sealed class Observer {
        public Action OnRelease, OnForget;
        public void ReleaseWithoutRestore() { OnRelease(); }
        public void ForgetPastStarterGun() { OnForget(); }
    }
    sealed class QueueState {
        public object hostSequentialPastCoroutine;
        public readonly List<int> hostSequentialPastQueue = new List<int>();
        public bool hasLastAdvancedSequentialPast, hasClientSeqActiveEpoch, hasClientSeqLastCompletedEpoch;
        public int lastAdvancedSourceFloor, clientSeqActiveTransitionId, clientSeqExpectedTargetFloor, clientSeqSourceFloor, clientSeqLastCompletedTransitionId;
        public uint clientSeqActiveEpoch, clientSeqLastCompletedEpoch;
        public readonly Observer seqPastSuppression = new Observer();
    }
    readonly QueueState seqPastState = new QueueState();
    readonly Observer floorArrival = new Observer();
    readonly Floor currentFloorDescriptor = new Floor();
    readonly List<string> trace = new List<string>();
    object preArkLoadoutSnapshot, hostSeqTransitionPackets;
    bool IsClient, hostFloorLoading, ready;
    int readyChecks, fades;
    public W807Fixture() {
        seqPastState.seqPastSuppression.OnRelease = delegate { Observe("release"); };
        floorArrival.OnForget = delegate { Observe("forget"); };
    }
    SequentialPastPhase Phase {
        get {
            return (SequentialPastPhase)typeof(SequentialPastTransitionStateCore)
                .GetField("sequentialPastPhase", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pastTransition);
        }
    }
    void Observe(string tag) {
        trace.Add(tag+":"+Phase+":"+(pastTransition.NeedsLoadoutRestore?1:0)+":"+(preArkLoadoutSnapshot!=null?1:0)+":"+seqPastState.hostSequentialPastQueue.Count);
    }
    void StopCoroutine(object ignored) { Observe("stop"); }
    void ResetPixelatorForSequentialPastExit(bool a,bool b) { Observe("pixel"); }
    void ClearSequentialPastTransitionOverlay(bool release) { Observe("clear"); }
    bool NativeFloorReady(Floor f) { readyChecks++; return ready; }
    void BeginFadeOutSequentialPastTransitionOverlay(bool release) { fades++; Observe("fade"); }
    void LogBoth(string msg) {} void LogHostFloorTiming() {} void TickLayoutBarrier() {} void TickLobbyLoadBarrier() {}
    void TickHostBranch() { /*HOST*/ }
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    void CheckReset(bool keep) {
        object snap = new object();
        preArkLoadoutSnapshot = snap;
        hostSeqTransitionPackets = new object();
        pastTransition.RecordClearedLoadout();
        pastTransition.BeginOverlay();
        pastTransition.BeginTargetLoad();
        seqPastState.hostSequentialPastCoroutine = new object();
        seqPastState.hostSequentialPastQueue.Add(7);
        trace.Clear();
        if (keep) ResetSequentialPastQueue(true); else ResetSequentialPastQueue();
        string expected = "stop:LoadingTarget:1:1:1,release:Idle:1:1:0,pixel:Idle:1:1:0,clear:Idle:1:1:0";
        if (!keep) expected += ",forget:Idle:0:0:0";
        Check(String.Join(",",trace)==expected,"ordered callbacks: "+String.Join(",",trace));
        Check(Phase==SequentialPastPhase.Idle && !pastTransition.TransitionLocked,"reset phase");
        Check(keep ? Object.ReferenceEquals(preArkLoadoutSnapshot,snap) : preArkLoadoutSnapshot==null,"snapshot identity/discard");
        Check(pastTransition.NeedsLoadoutRestore==keep && hostSeqTransitionPackets==null && seqPastState.hostSequentialPastCoroutine==null,"queue reset and loadout flag");
    }
    public static string Run() {
        checks = 0;
        var a = new W807Fixture(); var b = new W807Fixture();
        Check(a.Phase==SequentialPastPhase.Idle && !a.pastTransition.NeedsLoadoutRestore && !a.pastTransition.TransitionLocked,"defaults");
        a.hostFloorLoading=true; a.ready=true; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.Idle,"ready while idle");
        a.pastTransition.BeginOverlay(); a.pastTransition.RecordClearedLoadout();
        Check(a.Phase==SequentialPastPhase.TransitionOverlay && a.pastTransition.TransitionLocked,"overlay");
        a.hostFloorLoading=true; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.TransitionOverlay,"ready before target");
        a.pastTransition.BeginTargetLoad();
        Check(a.Phase==SequentialPastPhase.LoadingTarget && a.pastTransition.TransitionLocked,"await native");
        Check(b.Phase==SequentialPastPhase.Idle && !b.pastTransition.NeedsLoadoutRestore,"two owners");
        a.hostFloorLoading=true; a.IsClient=true; a.readyChecks=a.fades=0; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.LoadingTarget && a.readyChecks==0 && a.fades==0,"client cannot activate");
        a.IsClient=false; a.hostFloorLoading=false; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.LoadingTarget && a.readyChecks==0 && a.fades==0,"not loading");
        a.hostFloorLoading=true; a.ready=false; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.LoadingTarget && a.hostFloorLoading && a.readyChecks==1 && a.fades==0,"not ready");
        a.pastTransition.OnHostOverlayTimeout(true);
        Check(a.Phase==SequentialPastPhase.LoadingTarget,"loading watchdog");
        a.ready=true; a.TickHostBranch();
        Check(a.Phase==SequentialPastPhase.ActivePast && !a.hostFloorLoading && a.readyChecks==2 && a.fades==1 &&
            a.trace[a.trace.Count-1]=="fade:ActivePast:1:0:0" && !a.pastTransition.TransitionLocked,"ready activates before fade");
        a.pastTransition.OnHostOverlayTimeout(false);
        Check(a.Phase==SequentialPastPhase.ActivePast,"watchdog preserves active");
        a.pastTransition.BeginOverlay(); a.pastTransition.OnHostOverlayTimeout(false);
        Check(a.Phase==SequentialPastPhase.Idle && a.pastTransition.NeedsLoadoutRestore,"expired overlay");
        b.CheckReset(true); b.CheckReset(false);
        Check(a.pastTransition.NeedsLoadoutRestore,"second owner reset cannot clear first");
        a.pastTransition.ForgetClearedLoadout();
        Check(!a.pastTransition.NeedsLoadoutRestore,"capture/restore flag cleared");
        return "PASS T3-P2-W8-07: C#5 in-memory checks="+checks+"; host ready, ordering, both resets and isolation";
    }
}
'@
$project = [W807Audit]::Project([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src')),$harness)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $project
[W807Fixture]::Run()

$src = Join-Path $PSScriptRoot '../../../src'
$members = @{
    'Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs' = 'SavedGunEntry PreArkLoadoutSnapshot SequentialPastPhase SequentialPastTransitionStateCore SequentialPastEntry pastTransition preArkLoadoutSnapshot CapturePreArkLoadoutSnapshot RestorePreArkLoadoutSnapshot IsSequentialPastEntryEligible HasEligibleQueuedSequentialPast NotifyHostCustomLevelLoadedForSequentialPast IsSequentialPastTransitionLocked TryAdvanceToNextQueuedPast AdvanceToNextQueuedPastCR'
    'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs' = 'PickupState PickupStateReplayScopeCore pickupStateReplay ActivePickedThisRun PassivePickedThisRun EquipmentKind EquipmentModifiers AppendedCurse WasPlayerEquipment CapturePickupStateCore ApplyPickupState RestoreChargeCapacityAfterStart'
    'World/EtgMultiplayerFloors.cs' = 'ResetArkPlayer'
    'World/EtgMultiplayerFloorArrivalHandoffCore.cs' = 'pendingArkReset ArkReset QueueArkReset'
}
$production = foreach ($path in $members.Keys) {
    $names = $members[$path].Split(' ')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path)))
    $tree.GetRoot().Members[0].Members[0].Members | Where-Object {
        $_.Identifier.ValueText -in $names -or ($_.Declaration.Variables.Identifier.ValueText | Where-Object { $_ -in $names })
    } | ForEach-Object ToString
}
$production += [W807Audit]::ClientArk([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerFloors.cs')))
$loadout = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'SequentialPastLoadoutTests.cs')
if ($DecompiledRoot) {
    $bottle = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $DecompiledRoot 'EmptyBottleItem.cs'))).GetRoot().Members[0]
    $contract = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($loadout).GetRoot().Members[0].Members | Where-Object {$_.Identifier.ValueText -eq 'EmptyBottleItem'}
    foreach ($name in 'EmptyBottleContents','MidGameSerialize','MidGameDeserialize') {
        $source = $bottle.Members | Where-Object {$_.Identifier.ValueText -eq $name}
        $target = $contract.Members | Where-Object {$_.Identifier.ValueText -eq $name}
        $loadout = $loadout.Replace($target.ToString(),$source.ToString())
    }
    $native = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $DecompiledRoot 'PlayerItem.cs'))).GetRoot().Members[0]
    $active = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($loadout).GetRoot().Members[0].Members | Where-Object {$_.Identifier.ValueText -eq 'PlayerItem'}
    $pickup = ($native.Members | Where-Object {$_.Identifier.ValueText -eq 'Pickup'}).Body.Statements
    $first = $pickup | Where-Object {$_.Condition -and $_.Condition.ToString() -eq '!m_pickedUpThisRun'}
    $extant = $pickup | Where-Object {$_.Condition -and $_.Condition.ToString().Contains('ForceAsExtant')}
    $mount = $extant.Statement.Statements | Where-Object {$_.ToString() -match '^(m_pickedUp|player.GetEquippedWith)'} | ForEach-Object ToString
    $body = @($pickup[0].ToString(),"if ($($first.Condition)) $($first.Statement)",
        ($pickup | Where-Object {$_.ToString().StartsWith('LastOwner =')}).ToString(),
        ($pickup | Where-Object {$_.ToString().StartsWith('DebrisObject ')}).ToString(),
        "if ($($extant.Condition)) { $($mount -join ' ') }") -join "`n"
    $loadout = $loadout.Replace(($active.Members | Where-Object {$_.Identifier.ValueText -eq 'Pickup'}).Body.ToString(),"{ $body }")
    $cache = ($native.Members | Where-Object {$_.Identifier.ValueText -eq 'Start'}).Body.Statements | Where-Object {$_.ToString().StartsWith('m_cachedNumberOfUses =')}
    $loadout = $loadout.Replace(($active.Members | Where-Object {$_.Identifier.ValueText -eq 'Start'}).Body.ToString(),"{ $($cache.ToString()) }")
    'Using original EmptyBottleItem serialization, PlayerItem.Pickup reward/extant branches and Start charge cache in memory'
}
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169' -TypeDefinition ($loadout + "`npublic partial class PastLoadoutFixture {`n" + ($production -join "`n") + "`n}")
[PastLoadoutFixture]::Run()
