#requires -Version 7
# #2678: no game assemblies, disk assemblies, build or deployment.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class ArrivalAudit
{
    static readonly string[] Names = "cachedParadoxInfiniteStarterGunId hasPendingRoomSeal lobbyGameplayBeginSeen lobbyLoadDeadline lobbyLoadMembers lobbyLoadStartedAt nativeFloorLoadDepth pendingArkReset".Split(' ');
    public static int Fields,Views,Instances;
    static SyntaxNode Root(string s) { return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    public static int Errors(string source, bool owner)
    {
        var root = Root(source);
        if (!Names.Any(n => source.IndexOf(n,StringComparison.Ordinal) >= 0) && !source.Contains("FloorArrivalHandoffCore")) return 0;
        int bad = root.ContainsDiagnostics ? 1 : 0;
        var core = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == "FloorArrivalHandoffCore");
        if ((core != null) != owner) bad++;
        if (core != null) {
            var fields = core.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText).ToArray();
            if (fields.Length != Names.Length || Names.Except(fields).Any()) bad++;
            var scalars = new [] {"void","int","byte","float","bool"};
            foreach (var m in core.Members.OfType<MethodDeclarationSyntax>())
                if (!scalars.Contains(m.ReturnType.ToString()) || m.ParameterList.Parameters.Any(p => p.Modifiers.Count != 0 || !scalars.Contains(p.Type.ToString()))) bad++;
            foreach (var p in core.Members.OfType<PropertyDeclarationSyntax>())
                if (!scalars.Contains(p.Type.ToString()) || p.AccessorList == null || p.AccessorList.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration))) bad++;
        }
        foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>()) foreach (var v in f.Declaration.Variables) {
            if (Names.Contains(v.Identifier.ValueText)) {
                if (core == null || f.Parent != core || !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword)) bad++;
                else Fields++;
            }
            if (f.Declaration.Type.ToString() == "FloorArrivalHandoffCore") {
                if (!f.Modifiers.Any(SyntaxKind.PrivateKeyword) || !f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                    v.Identifier.ValueText != "floorArrival" || v.Initializer == null || v.Initializer.Value.ToString() != "new FloorArrivalHandoffCore()") bad++;
                else Instances++;
            }
        }
        foreach (var p in root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p => Names.Contains(p.Identifier.ValueText))) {
            var declaringType = p.Parent as TypeDeclarationSyntax;
            if (p.Identifier.ValueText != "lobbyLoadMembers" || declaringType == null || p.Type.ToString() != "byte" ||
                p.AccessorList == null || p.AccessorList.Accessors.Count != 1 || !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) {
                bad++;
                continue;
            }
            var getter = p.AccessorList.Accessors[0].Body;
            var read = getter != null && getter.Statements.Count == 1 ? getter.Statements[0] as ReturnStatementSyntax : null;
            if (read == null || read.Expression == null) bad++;
            else if (declaringType.Identifier.ValueText == "EtgMultiplayerPlugin" && read.Expression.ToString() == "floorArrival.LobbyMembers") Views++;
            else if (read.Expression.ToString() != "owner.lobbyLoadMembers") bad++;
        }
        foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => Names.Contains(x.Identifier.ValueText))) {
            SyntaxNode x = id;
            for (;;) {
                var m = x.Parent as MemberAccessExpressionSyntax;
                var i = x.Parent as ElementAccessExpressionSyntax;
                if ((m != null && m.Name == x) || x.Parent is ParenthesizedExpressionSyntax || (i != null && i.Expression == x)) x = x.Parent;
                else break;
            }
            var arg = x.Parent as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { bad++; continue; }
            if (core != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core) continue;
            var a = x.Parent as AssignmentExpressionSyntax;
            if (id.Identifier.ValueText != "lobbyLoadMembers" || (a != null && a.Left == x) || x.Parent is PostfixUnaryExpressionSyntax ||
                x.Parent.IsKind(SyntaxKind.PreIncrementExpression) || x.Parent.IsKind(SyntaxKind.PreDecrementExpression)) bad++;
        }
        return bad;
    }
    static MethodDeclarationSyntax Find(string s, string n) { return Root(s).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == n); }
    public static string Method(string s, string n) { return Find(s,n).ToString(); }
    public static string PastReset(string s) { return Find(s,"ResetSequentialPastQueue").Body.Statements.OfType<IfStatementSyntax>().Single(i => i.Condition.ToString() == "!preservePastFlags").ToString(); }
    public static string Reset(string s)
    {
        // Keep the real ordered statements which operate on the handoff and adjacent receipts/input.
        var terms = new [] {"floorArrival.","ReleaseNetworkRestartInput","ReleaseLobbyLoadInput","lobbyLoadAcks","lobbyLoadReadyOwner",
            "lobbyGameplayBegun","floorsState.lobbyBeginBroadcastAt","CancelCheckpointTransactions","hostFloorLoading","clientArkReset"};
        return String.Join("\n",Find(s,"ResetFloorDescriptors").Body.Statements.Select(x => x.ToString()).Where(x => terms.Any(t => x.Contains(t))));
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$owner = [IO.Path]::GetFullPath((Join-Path $src 'World/EtgMultiplayerFloorArrivalHandoffCore.cs'))
foreach ($f in $files) {
    $bad = [ArrivalAudit]::Errors([IO.File]::ReadAllText($f.FullName),$f.FullName -eq $owner)
    if ($bad) { throw "$($f.FullName): $bad ownership/escape/syntax violations" }
}
if ([ArrivalAudit]::Fields -ne 8 -or [ArrivalAudit]::Views -ne 1 -or [ArrivalAudit]::Instances -ne 1) { throw 'Missing private fields, instance or read-only facade' }
$neg = @('p.lobbyLoadMembers = 3;', 'p.lobbyLoadMembers &= 1;', 'p.lobbyLoadMembers++;','--p.lobbyLoadMembers;',
    'F(ref p.lobbyLoadMembers);','F(out p.lobbyLoadMembers);','p.pendingArkReset = 2;', 'F(out p.cachedParadoxInfiniteStarterGunId);')
foreach ($n in $neg) {
    if ([ArrivalAudit]::Errors("class Bad { void M(){ $n } }",$false) -lt 1) { throw "Undetected external access: $n" }
}
if (![ArrivalAudit]::Errors('struct Port { byte lobbyLoadMembers { get { return owner.lobbyLoadMembers; } set { } } }',$false)) { throw 'Writable port escaped' }
function Source([string]$p) { [IO.File]::ReadAllText((Join-Path $src $p)) }
$floors = Source 'World/EtgMultiplayerFloors.cs'
$bridge = Source 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$boss = Source 'Gameplay/Combat/EtgMultiplayerBossRushFloors.cs'
$past = Source 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs'
$rules = Source 'Session/EtgMultiplayerLobbyRules.cs'
$reset = [ArrivalAudit]::Reset($floors)
function Assert-Order([string]$body,[string[]]$steps) {
    $offset = 0
    foreach ($step in $steps) {
        $i = $body.IndexOf($step,$offset,[StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out-of-order handoff: $step" }
        $offset = $i + $step.Length
    }
}
Assert-Order $reset @('ReleaseNetworkRestartInput();','ReleaseLobbyLoadInput();','lobbyLoadAcks = 0;','ReleaseLobbySeats();','lobbyLoadReadyOwner[slot] = Guid.Empty;',
    'lobbyLoadReadyHandle[slot] = default(PeerHandle);','lobbyLoadReadyOrigin[slot] = 0u;','ForgetGameplayBegin();','lobbyGameplayBegun = false;',
    'lobbyBeginBroadcastAt = 0f;', 'CloseLobbyWindow();','CancelCheckpointTransactions();','hostFloorLoading = false;','ResetNativeHandoff();','clientArkReset = 0;','DiscardRoomSeal();')
Assert-Order ([ArrivalAudit]::Method($bridge,'StartSession')) @('ResetFloorDescriptors();','OpenHostLobby(startingMembers, Time.unscaledTime);')
Assert-Order ([ArrivalAudit]::Method($floors,'ApplyRecoveryFloor')) @('if (lobbyFirstLoad)','lobbyGameplayBegun = false;','RestoreLobby(floor.lobbyMembers, mySlot, Time.unscaledTime);')
Assert-Order ([ArrivalAudit]::Method($floors,'AcceptFloorDescriptor')) @('FoyerLobbyRules.Count(floor.lobbyMembers) < 2','return;')
Assert-Order ([ArrivalAudit]::Method($floors,'LoadCustomLevelHook')) @('NativeLoadDepth > 0','BeginHostFloor(floor);','EnterNativeLoad();','__state = true;')
Assert-Order ([ArrivalAudit]::Method($boss,'BossRushFlowPrefix')) @('NativeLoadDepth > 0','BeginHostFloor(floor);','EnterNativeLoad();','__state = true;')
Assert-Order ([ArrivalAudit]::Method($bridge,'LoadNextLevelHook')) @('NativeLoadDepth == 0','OnBeforeLoadNextLevel();','EnterNativeLoad();','__state = true;')
Assert-Order ([ArrivalAudit]::Method($floors,'CaptureParadoxInfiniteStarterGun')) @('StarterGunId >= 0) return;', 'RememberStarterGun(gun.PickupObjectId);','RememberStarterGun(prefab.PickupObjectId);')
Assert-Order ([ArrivalAudit]::Method($past,'AdvanceToNextQueuedPastCR')) @('QueueArkReset(next.isGunslingerPast);','ResetArkPlayer(gm.PrimaryPlayer, floorArrival.ArkReset);','gm.LoadCustomLevel(next.scene);','finally')
Assert-Order ([ArrivalAudit]::Method($bridge,'HandleRoomSeal')) @('QueueRoomSeal();','pendingRoomSealed = data[6] == 1;','return;')
Assert-Order ([ArrivalAudit]::Method($floors,'TickExplicitFloor')) @('if (floorArrival.TakeRoomSeal())','HandleRoomSeal(BuildPacket(MsgRoomSeal')
$core = [IO.File]::ReadAllText($owner)
$fixture = @'
namespace EtgMultiplayer
{
    using System;
    public static class FoyerLobbyRules { __COUNT__ }
    public class ArrivalProbe
    {
        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        static ArrivalProbe Instance;
        readonly FloorArrivalHandoffCore floorArrival = new FloorArrivalHandoffCore();
        const int MaxPeers = 3;
        struct PeerHandle { public int value; }
        byte lobbyLoadAcks = 15, clientArkReset = 2;
        Guid[] lobbyLoadReadyOwner = new Guid[4];
        PeerHandle[] lobbyLoadReadyHandle = new PeerHandle[4];
        uint[] lobbyLoadReadyOrigin = new uint[4];
        bool lobbyGameplayBegun = true, hostFloorLoading = true;
        __TRANSITION__
        readonly SequentialPastTransitionStateCore pastTransition = new SequentialPastTransitionStateCore();
        object preArkLoadoutSnapshot = new object();
        class Floors { public float lobbyBeginBroadcastAt = 55f; }
        Floors floorsState = new Floors();
        int phase;
        void ReleaseNetworkRestartInput() {
            Check(phase == 0 && floorArrival.LobbyMembers == 7 && lobbyLoadAcks == 15 && floorArrival.GameplayBeginSeen,"reset: network input first"); phase++;
        }
        void ReleaseLobbyLoadInput() {
            Check(phase == 1 && floorArrival.LobbyDeadline == 145f && lobbyGameplayBegun,"reset: lobby input first"); phase++;
        }
        void CancelCheckpointTransactions() {
            Check(phase == 2 && floorArrival.LobbyMembers == 0 && lobbyLoadAcks == 0 && !floorArrival.GameplayBeginSeen && !lobbyGameplayBegun,"reset: seats/flags");
            for (int i=0;i<=MaxPeers;i++) Check(lobbyLoadReadyOwner[i] == Guid.Empty && lobbyLoadReadyHandle[i].value == 0 && lobbyLoadReadyOrigin[i] == 0,"reset: receipts");
            Check(floorArrival.LobbyDeadline == 0 && floorsState.lobbyBeginBroadcastAt == 0 && floorArrival.LobbyStartedAt == 25f,"reset: deadline only");
            Check(floorArrival.NativeLoadDepth == 2 && floorArrival.ArkReset == 2 && hostFloorLoading && clientArkReset == 2,"reset: native handoff later"); phase++;
        }
        void Reset() { __RESET__ }
        void ResetPast(bool preservePastFlags) { __PAST__ }
        __FINALIZER__
        static void Defaults(FloorArrivalHandoffCore c) {
            Check(c.StarterGunId == -1 && c.LobbyMembers == 0 && !c.GameplayBeginSeen && c.LobbyDeadline == 0 && c.LobbyStartedAt == 0 &&
                c.NativeLoadDepth == 0 && c.ArkReset == 0 && !c.TakeRoomSeal(),"defaults / independent owner");
        }
        public static int Run() {
            var p = new ArrivalProbe(); var q = new ArrivalProbe(); Instance = p; var c = p.floorArrival;
            Defaults(c); Defaults(q.floorArrival);
            for(int m=0;m<16;m++) {
                c.OpenHostLobby((byte)m, 3.25f);
                bool multi = m != 0 && (m & (m-1)) != 0;
                Check(c.LobbyMembers == (multi ? m : 0) && c.LobbyStartedAt == 3.25f && c.LobbyDeadline == 123.25f, "host membership/clock " + m);
            }
            c.RestoreLobby(7,1,15.5f);
            Check(c.LobbyMembers == 7 && !c.GameplayBeginSeen && c.LobbyStartedAt == 15.5f && c.LobbyDeadline == 135.5f,"returning admitted seat");
            c.RestoreLobby(7,0,17f); Check(!c.GameplayBeginSeen,"host seat");
            c.RetainReservedSeats(1); Check(c.LobbyMembers == 1,"seat departure after freeze does not release barrier");
            c.RetainReservedSeats(15); Check(c.LobbyMembers == 1,"cannot regain dropped reservations");
            c.ObserveGameplayBegin(); Check(c.GameplayBeginSeen,"received begin");
            c.RestoreLobby(7,1,20f); Check(!c.GameplayBeginSeen,"recovery replaces stale begin");
            c.RestoreLobby(7,3,25f); Check(c.GameplayBeginSeen && c.LobbyDeadline == 145f && c.LobbyStartedAt == 25f,"late joiner/clock");
            c.QueueRoomSeal(); c.QueueRoomSeal(); Check(c.TakeRoomSeal() && !c.TakeRoomSeal(),"seal consumed once");
            c.QueueRoomSeal(); c.DiscardRoomSeal(); Check(!c.TakeRoomSeal(),"discard staged seal");
            c.QueueArkReset(false); Check(c.ArkReset == 1,"ordinary Ark");
            c.ClearArkReset(); Check(c.ArkReset == 0,"descriptor takes Ark");
            c.QueueArkReset(true); Check(c.ArkReset == 2,"Gunslinger Ark");
            c.EnterNativeLoad(); c.EnterNativeLoad();
            var ex = new Exception("sentinel");
            Check(NativeFloorLoadFinalizer(false,ex) == ex && c.NativeLoadDepth == 2,"unowned prefix");
            Check(NativeFloorLoadFinalizer(true,ex) == ex && c.NativeLoadDepth == 1,"paired exception");
            Check(NativeFloorLoadFinalizer(true,null) == null && c.NativeLoadDepth == 0,"paired return");
            NativeFloorLoadFinalizer(true,null); Check(c.NativeLoadDepth == 0,"unmatched does not underflow");
            c.EnterNativeLoad(); c.EnterNativeLoad(); c.RememberStarterGun(89); c.QueueRoomSeal(); Defaults(q.floorArrival);
            for(int i=0;i<=MaxPeers;i++) {p.lobbyLoadReadyOwner[i]=Guid.NewGuid(); p.lobbyLoadReadyHandle[i].value=123; p.lobbyLoadReadyOrigin[i]=456u;}
            p.Reset(); Check(p.phase == 3 && c.NativeLoadDepth == 0 && c.ArkReset == 0 && !c.TakeRoomSeal() && !p.hostFloorLoading && p.clientArkReset == 0,"reset: depth/Ark/seal");
            Check(c.LobbyStartedAt == 25f && c.StarterGunId == 89,"descriptor reset preserves start and gun");
            p.pastTransition.RecordClearedLoadout();
            p.ResetPast(true); Check(c.StarterGunId == 89 && p.preArkLoadoutSnapshot != null && p.pastTransition.NeedsLoadoutRestore,"keep past flags");
            p.ResetPast(false); Check(c.StarterGunId == -1 && p.preArkLoadoutSnapshot == null && !p.pastTransition.NeedsLoadoutRestore,"clear past queue");
            Defaults(q.floorArrival); return checks;
        }
    }
}
'@
$transition = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($past).GetRoot().Members.Members.Members |
    Where-Object { $_.Identifier.ValueText -cin 'SequentialPastPhase','SequentialPastTransitionStateCore' } | ForEach-Object ToString
$fixture = $fixture.Replace('__TRANSITION__', ($transition -join "`n"))
$fixture = $fixture.Replace('__COUNT__',[ArrivalAudit]::Method($rules,'Count')).Replace('__PAST__',[ArrivalAudit]::PastReset($past)).Replace('__FINALIZER__',[ArrivalAudit]::Method($floors,'NativeFloorLoadFinalizer')).Replace('__RESET__',$reset)
Add-Type -TypeDefinition ($core + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.ArrivalProbe]::Run()
"PASS #2678: src=$($files.Count) privateFields=8 writerCores=1 externalWrites=0 refOut=0 mutableEscapes=0 facade=1 negative=$($neg.Count) runtime=$checks resetOrder=PASS CSharp5/in-memory"
