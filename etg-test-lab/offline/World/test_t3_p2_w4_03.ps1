#requires -Version 7
# T3-P2-W4-03 / #2668. Offline: scan every source unit and execute real C# 5 code in memory.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$owner = 'World/EtgMultiplayerNetworkRoomApplyLedgerCore.cs'
$rooms = 'World/EtgMultiplayerRooms.cs'
$life = 'Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$entry = 'World/EtgMultiplayerRoomEntryScope.cs'
$npc = 'World/EtgMultiplayerNpcCoopFixes.cs'
$sites = @($rooms, $life, $entry, $npc, $owner, 'World/EtgMultiplayerMapTeleport.cs', 'World/EtgMultiplayerRoomAdmission.cs',
    'Session/EtgMultiplayerModSessionFloorBridge.cs', 'Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs',
    'Gameplay/Combat/EtgMultiplayerGunSoulResetOwnershipCore.cs', 'Gameplay/Combat/EtgMultiplayerGunSoulReset.cs',
    'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerGripMasterBanish.cs',
    'Gameplay/ItemsAndOther/Environment/EtgMultiplayerPressureDoorState.cs')
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location,
    'System.Runtime', 'System.Linq', 'System.Collections', 'System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RoomLedgerAudit
{
    static readonly HashSet<string> Fields = new HashSet<string>(
        "nextTeleporterReconcileLogAt latestClientRoomSequence clientRoomClearCycle roomStateSequence applyingNetworkRoom remoteRoomEntryDepth".Split(' '));
    public static SyntaxNode Parse(string text)
    {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    public static string Tokens(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    public static MethodDeclarationSyntax Method(SyntaxNode n, string name)
    {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    // No external raw reads are needed: reject *any* of the six identifiers outside the exact owner.
    public static string Leak(SyntaxNode root, bool owner)
    {
        var core = owner ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(t => t.Identifier.ValueText == "NetworkRoomApplyLedgerCore") : null;
        foreach (var t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || !Fields.Contains(t.ValueText)) continue;
            var enclosing = t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (core != null && enclosing == core && !t.Parent.AncestorsAndSelf().OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0)) continue;
            return t.ValueText + " at line " + (1 + t.GetLocation().GetLineSpan().StartLinePosition.Line);
        }
        foreach (var t in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            if (Fields.Any(name => t.ToString().Contains(name))) return "raw name in inactive source";
        return null;
    }
    public static void Shape(SyntaxNode root)
    {
        var core = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var fields = core.Members.OfType<FieldDeclarationSyntax>().ToList();
        var vars = fields.SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText).ToList();
        if (!core.Modifiers.Any(SyntaxKind.SealedKeyword) || vars.Count != 6 || !Fields.SetEquals(vars) ||
            fields.Any(f => f.Modifiers.ToString() != "private")) throw new Exception("six private instance fields");
        foreach (var member in core.Members)
        {
            var m = member as MethodDeclarationSyntax;
            var p = member as PropertyDeclarationSyntax;
            if (member is FieldDeclarationSyntax) continue;
            if (m == null && p == null) throw new Exception("unexpected member");
            string type = Tokens(m != null ? m.ReturnType : p.Type);
            if (type != "void" && type != "bool" && type != "uint" && type != "int" && type != "float")
                throw new Exception("non-scalar return");
            if (p != null && (p.AccessorList == null || p.AccessorList.Accessors.Count != 1 ||
                !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) throw new Exception("writable view");
            if (m != null && m.ParameterList.Parameters.Any(x => x.Modifiers.Count != 0))
                throw new Exception("by-reference parameter");
        }
    }
    public static string OwnerField(SyntaxNode root)
    {
        var f = root.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(x => x.Declaration.Variables.Any(v => v.Identifier.ValueText == "networkRoomLedger"));
        if (Tokens(f) != "privatereadonlyNetworkRoomApplyLedgerCorenetworkRoomLedger=newNetworkRoomApplyLedgerCore();")
            throw new Exception("per-plugin readonly owner");
        return f.ToString();
    }
    // Execute the actual ledger statements from both reset methods in source order.
    // Only unrelated game operations are omitted; two callbacks observe the original boundaries.
    public static string ResetProjection(SyntaxNode n, string name)
    {
        var body = new List<string>();
        foreach (var statement in Method(n, name).Body.Statements)
        {
            string t = Tokens(statement);
            if (t.StartsWith("networkRoomLedger.") || t == "ClearNetworkRooms();") body.Add(statement.ToString());
            if (t == "admittedCombatRooms.Clear();") body.Add("if (afterLogReset != null) afterLogReset();");
            if (t == "pendingClientRoomClearKeys.Clear();") body.Add("if (beforeClientReset != null) beforeClientReset();");
        }
        return "void " + name + "() {" + string.Join("\n", body) + "}";
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
$units = @{}
foreach ($f in $files) {
    $p = [IO.Path]::GetRelativePath($src, $f.FullName).Replace('\','/')
    $source = [IO.File]::ReadAllText($f.FullName)
    $root = [RoomLedgerAudit]::Parse($source)
    $leak = [RoomLedgerAudit]::Leak($root, $p -ceq $owner)
    if ($leak) { throw "$p : $leak" }
    if ($p -cin $sites) {
        if ($root.ContainsDiagnostics) { throw "C# 5 syntax: $p : $($root.GetDiagnostics() -join '; ')" }
        $units[$p] = $root
        if ($p -ceq $owner) { $core = $source; [RoomLedgerAudit]::Shape($root) }
    }
}
if ($units.Count -ne $sites.Count) { throw 'Missing production input' }

$bad = @('peer.latestClientRoomSequence=8;', '++this.clientRoomClearCycle;', 'peer.roomStateSequence++;',
    'nextTeleporterReconcileLogAt+=5f;', 'F(ref peer.applyingNetworkRoom);', 'F(out remoteRoomEntryDepth);')
foreach ($statement in $bad) {
    $root = [RoomLedgerAudit]::Parse("class Bad { void F() { $statement } }")
    if ($root.ContainsDiagnostics -or ![RoomLedgerAudit]::Leak($root, $false)) { throw "Missed negative: $statement" }
}
$badRef = [RoomLedgerAudit]::Parse('class NetworkRoomApplyLedgerCore { private int remoteRoomEntryDepth; void F(){ G(ref remoteRoomEntryDepth); } }')
if ($badRef.ContainsDiagnostics -or ![RoomLedgerAudit]::Leak($badRef, $true)) { throw 'Missed internal ref escape' }

# Reject mutable returns and writable facades as well as direct/backing-field escapes.
$badShapes = @(
    @($core.Replace('internal bool InRemoteEntry', 'internal uint[] LeakBuffer() { return new uint[1]; } internal bool InRemoteEntry'), 'non-scalar return'),
    @($core.Replace('get { return applyingNetworkRoom; }', 'get { return applyingNetworkRoom; } set { applyingNetworkRoom = value; }'), 'writable view')
)
foreach ($case in $badShapes) {
    $root = [RoomLedgerAudit]::Parse($case[0])
    if ($root.ContainsDiagnostics) { throw 'Invalid shape control syntax' }
    $caught = $false
    try { [RoomLedgerAudit]::Shape($root) } catch { if ($_.Exception.GetBaseException().Message -cne $case[1]) { throw }; $caught = $true }
    if (!$caught) { throw "Missed negative: $($case[1])" }
}
$negative = $bad.Count + 1 + $badShapes.Count
$links = 0
function Order($file, $method, [string[]]$parts) {
    $text = [RoomLedgerAudit]::Tokens([RoomLedgerAudit]::Method($units[$file], $method).Body)
    $start = 0
    foreach ($part in $parts) {
        $next = $text.IndexOf($part, $start, [StringComparison]::Ordinal)
        if ($next -lt 0) { throw "$method : missing or reordered $part" }
        $start = $next + $part.Length
    }
    $script:links++
}
function ApplyScope($file, $method, $receiver, $saved) {
    $begin = $receiver + '.BeginApply();try{'
    if ($saved -ne 'false') { $begin = 'bool' + $saved + '=' + $begin }
    Order $file $method @($begin, ('finally{' + $receiver + '.RestoreApply(' + $saved + ');}'))
}
ApplyScope $rooms 'ClientRoomEnteredPostfix' 'plugin.networkRoomLedger' 'wasApplying'
ApplyScope 'World/EtgMultiplayerRoomAdmission.cs' 'SealClientEnteredRoom' 'networkRoomLedger' 'wasApplying'
Order 'Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs' 'GunSoulResetRooms' @('GunSoulResetOwnershipCore.GunSoulResetRooms(room);')
Order 'Gameplay/Combat/EtgMultiplayerGunSoulResetOwnershipCore.cs' 'GunSoulResetRooms' @(
    'boolprevious=host.BeginRoomApply();try{', 'finally{host.RestoreRoomApply(previous);}')
Order 'Gameplay/Combat/EtgMultiplayerGunSoulReset.cs' 'BeginRoomApply' @('{returnowner.networkRoomLedger.BeginApply();}')
Order 'Gameplay/Combat/EtgMultiplayerGunSoulReset.cs' 'RestoreRoomApply' @('{owner.networkRoomLedger.RestoreApply(previous);}')
ApplyScope 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerGripMasterBanish.cs' 'ObserveGripMasterRespawn' 'networkRoomLedger' 'wasApplying'
ApplyScope $rooms 'TickNetworkRooms' 'networkRoomLedger' 'false'
ApplyScope 'Session/EtgMultiplayerModSessionFloorBridge.cs' 'HandleRoomSeal' 'networkRoomLedger' 'false'
Order $rooms 'ObserveNetworkRooms' @('networkRoomLedger.EnterRemoteEntry();try{','finally{networkRoomLedger.LeaveRemoteEntry();}')
$bossPair = @('networkRoomLedger.EnterRemoteEntry();hostTriggeredBossIntros.Add(actor.GetInstanceID());try{','finally{networkRoomLedger.LeaveRemoteEntry();}')
Order $rooms 'ActivateRemoteBossZone' ($bossPair + $bossPair)
Order $npc 'InvokeRemoteRoomEntered' @('remoteRoomEntryScope.InvokeRemoteRoomEntered(room,player,NativeRoomEntered,networkRoomLedger,remoteRoomEntryPhysicsReady);')
Order $npc 'IsSyntheticRemoteRoomEvent' @('returnremoteRoomEntryScope.IsSyntheticRemoteRoomEvent(networkRoomLedger);')
Order $entry 'InvokeRemoteRoomEntered' @('pendingRemoteRoomEntry=newRemoteRoomEntryToken','networkRoomLedger.EnterRemoteEntry();try{','finally{pendingRemoteRoomEntry=previous;networkRoomLedger.LeaveRemoteEntry();}')
Order $rooms 'ClientRoomMutationGuard' @('||plugin.networkRoomLedger.IsApplying;')
Order $rooms 'ClientWillSealOnEntry' @('||plugin.networkRoomLedger.IsApplying)returntrue;')
Order $rooms 'ClientRoomEnteredPostfix' @('||plugin.networkRoomLedger.IsApplying||')
Order $rooms 'HandleRoomState' @('if(sequence==0)return;','if(!IsClient){','return;}networkRoomLedger.ObserveClientSequence(sequence);','sequence-previous.sequence')
Order $rooms 'CaptureClientRoomClearBirth' @('roomBirthSeq=networkRoomLedger.LatestClientSequence,cycle=networkRoomLedger.ClientClearCycle')
Order $rooms 'ConsumeClientRoomClear' @('witness.lastClearSequence=state.sequence;','witness.cycle=networkRoomLedger.AdvanceClientClearCycle();returntrue;')
Order $rooms 'TickNetworkRooms' @('uintsequence=networkRoomLedger.AdvanceHostSequence();for','BroadcastWorldPacket(BuildRoomStatePacket',
    'uintsequence=networkRoomLedger.AdvanceHostSequence();for','SendWorldPacket(BuildRoomStatePacket')
Order 'Gameplay/ItemsAndOther/Environment/EtgMultiplayerPressureDoorState.cs' 'PublishPressureDoorTerminal' @('terminal.value.Sequence=networkRoomLedger.AdvancePressureDoorSequence();',
    'BroadcastWorldPacket(BuildRoomStatePacket(null,0,count,terminal.value.Sequence','BroadcastWorldPacket(PressureDoorWire.Build(Magic,ProtocolRevision,false,terminal.value))')
Order 'World/EtgMultiplayerMapTeleport.cs' 'ReconcileMapTeleporter' @('catch(Exceptionerror){if(!networkRoomLedger.TryLogTeleporterReconcile())return;LogBoth(')
Order $rooms 'ClearNetworkRooms' @('mapPadBindings.Clear();networkRoomLedger.ResetTeleporterLog();admittedCombatRooms.Clear();',
    'ResetRemotePoseSpatialState(peer);','nativeCombatDeathOwners.Clear();networkRoomLedger.ResetHostSequence();roomStateTimer=roomObservationTimer=0f;')
Order $life 'ClearEnemies' @('ClearNetworkRooms();','pendingClientRoomClearKeys.Clear();networkRoomLedger.ResetClientRoomEvidence();pendingEnemyPoses.Clear();')

$declaration = [RoomLedgerAudit]::OwnerField($units[$rooms])
$clearRooms = [RoomLedgerAudit]::ResetProjection($units[$rooms], 'ClearNetworkRooms')
$clearEnemies = [RoomLedgerAudit]::ResetProjection($units[$life], 'ClearEnemies')
$publish = [RoomLedgerAudit]::Method($units[$rooms], 'PublishNetworkRoom').ToString()
$synthetic = [RoomLedgerAudit]::Method($units[$entry], 'IsSyntheticRemoteRoomEvent').ToString()
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
$core
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
public sealed class RoomLedgerCases {
    $declaration
    $clearRooms
    $clearEnemies
    $publish
    $synthetic
    Action afterLogReset, beforeClientReset;
    sealed class RoomHandler { public int signature; public readonly Area area = new Area(); }
    sealed class Area { public int basePosition; }
    sealed class NativeEntry { public bool remote; }
    NativeEntry activeNativeRoomEntry;
    bool IsClient { get { return false; } }
    bool hosting = true, sessionStarted = true, publishingNetworkRoom;
    bool CanCreateEnemyDummies() { return true; }
    int NetworkRoomKey(int key) { return key; }
    readonly Dictionary<int,long> publishedRoomSignatures = new Dictionary<int,long>();
    readonly List<uint> sent = new List<uint>();
    Action onBuild;
    byte[] BuildRoomStatePacket(object rooms, int start, int count, uint seq, bool reconcile, RoomHandler room) {
        if (onBuild != null) { var f = onBuild; onBuild = null; f(); }
        byte[] p = new byte[21];
        BitConverter.GetBytes(seq).CopyTo(p, 8); BitConverter.GetBytes(room.signature).CopyTo(p, 16);
        return p;
    }
    void BroadcastWorldPacket(byte[] bytes) { sent.Add(BitConverter.ToUInt32(bytes, 8)); }
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    static FieldInfo Field(string n) {
        return typeof(NetworkRoomApplyLedgerCore).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic);
    }
    static T Value<T>(NetworkRoomApplyLedgerCore c, string n) { return (T)Field(n).GetValue(c); }
    static void Defaults(NetworkRoomApplyLedgerCore c) {
        Check(c.LatestClientSequence == 0 && c.ClientClearCycle == 0, "client defaults");
        Check(c.PeekNextHostSequence() == 1 && Value<uint>(c,"roomStateSequence") == 0, "host default");
        Check(!c.IsApplying && !c.InRemoteEntry && Value<int>(c,"remoteRoomEntryDepth") == 0, "scope defaults");
        Check(Value<float>(c,"nextTeleporterReconcileLogAt") == 0f, "clock default");
    }
    public static int Run() {
        checks = 0;
        var p = new RoomLedgerCases(); var c = p.networkRoomLedger; var other = new RoomLedgerCases().networkRoomLedger;
        Defaults(c); Defaults(other); Check(!object.ReferenceEquals(c,other), "owner per instance");
        c.ObserveClientSequence(0xfffffffeu); Check(c.LatestClientSequence == 0xfffffffeu, "initial serial sentinel");
        c.ObserveClientSequence(0x7ffffffeu); Check(c.LatestClientSequence == 0xfffffffeu, "ambiguous half range");
        c.ObserveClientSequence(uint.MaxValue); Check(c.LatestClientSequence == uint.MaxValue, "forward near wrap");
        c.ObserveClientSequence(1); c.ObserveClientSequence(uint.MaxValue); c.ObserveClientSequence(1);
        Check(c.LatestClientSequence == 1, "wrap, stale and duplicate");
        Check(c.AdvanceClientClearCycle() == 1 && c.ClientClearCycle == 1, "client clear cycle");
        Field("clientRoomClearCycle").SetValue(c,uint.MaxValue);
        Check(c.AdvanceClientClearCycle() == 0 && c.AdvanceClientClearCycle() == 1, "cycle wraps through zero");

        var a = new RoomHandler(); var b = new RoomHandler(); b.area.basePosition = 1;
        p.PublishNetworkRoom(a); p.PublishNetworkRoom(a);
        Check(p.sent.Count == 1 && p.sent[0] == 1 && c.PeekNextHostSequence() == 2, "dedup does not commit preview");
        a.signature++; p.onBuild = delegate { p.PublishNetworkRoom(b); }; p.PublishNetworkRoom(a);
        Check(p.sent.Count == 3 && p.sent[1] == 2 && p.sent[2] == 2 && c.PeekNextHostSequence() == 4 &&
            !p.publishingNetworkRoom, "reentrant build peeks first and commits on each actual publication");
        p.onBuild = delegate { throw new InvalidOperationException(); };
        try { p.PublishNetworkRoom(a); throw new Exception("exception swallowed"); } catch (InvalidOperationException) {}
        Check(!p.publishingNetworkRoom && c.PeekNextHostSequence() == 4, "failed build consumes nothing");
        Field("roomStateSequence").SetValue(c,uint.MaxValue);
        a.signature++; p.PublishNetworkRoom(a);
        Check(p.sent.Count == 4 && p.sent[3] == 0 && c.PeekNextHostSequence() == 1, "ordinary publish allows zero");
        Field("roomStateSequence").SetValue(c,uint.MaxValue);
        Check(c.AdvancePressureDoorSequence() == 1 && c.AdvanceHostSequence() == 2 &&
            c.AdvancePressureDoorSequence() == 3, "pressure skips zero on the shared cursor");

        bool outer = c.BeginApply(); Check(!outer && c.IsApplying, "apply begins");
        try { bool prior = c.BeginApply(); try { throw new InvalidOperationException(); } finally { c.RestoreApply(prior); } }
        catch (InvalidOperationException) {}
        Check(c.IsApplying, "nested exception restores true");
        c.RestoreApply(outer); Check(!c.IsApplying, "outer restores false");
        c.BeginApply(); try { c.BeginApply(); } finally { c.RestoreApply(false); }
        Check(!c.IsApplying, "unconditional sites finish false even if already applying");
        c.BeginApply(); c.EnterRemoteEntry();
        try { c.EnterRemoteEntry(); try { throw new InvalidOperationException(); } finally { c.LeaveRemoteEntry(); } }
        catch (InvalidOperationException) {}
        Check(c.InRemoteEntry && Value<int>(c,"remoteRoomEntryDepth") == 1 && p.IsSyntheticRemoteRoomEvent(c), "balanced nested entry");
        p.activeNativeRoomEntry = new NativeEntry(); Check(!p.IsSyntheticRemoteRoomEvent(c), "local token overrides depth");
        p.activeNativeRoomEntry.remote = true; Check(p.IsSyntheticRemoteRoomEvent(c), "remote token wins");
        p.activeNativeRoomEntry = null;

        Time.unscaledTime = 0f; Check(c.TryLogTeleporterReconcile(), "first unscaled log");
        Time.unscaledTime = 4.999f; Check(!c.TryLogTeleporterReconcile() && !c.TryLogTeleporterReconcile(), "suppression does not slide");
        Time.unscaledTime = 5f; Check(c.TryLogTeleporterReconcile() && !c.TryLogTeleporterReconcile(), "exact 5s boundary");
        Defaults(other);
        // These callbacks occur between the original reset statements, not in an invented reset sequence.
        int stages = 0;
        p.afterLogReset = delegate { Check(stages++ == 0 && Value<float>(c,"nextTeleporterReconcileLogAt") == 0f &&
            c.PeekNextHostSequence() == 4 && c.LatestClientSequence == 1 && c.ClientClearCycle == 1, "log reset before host and client"); };
        p.beforeClientReset = delegate { Check(stages++ == 1 && c.PeekNextHostSequence() == 1 &&
            c.LatestClientSequence == 1 && c.ClientClearCycle == 1, "host reset before enemy evidence"); };
        p.ClearEnemies();
        Check(stages == 2 && c.LatestClientSequence == 0 && c.ClientClearCycle == 0, "enemy evidence reset together");
        Check(c.IsApplying && c.InRemoteEntry && Value<int>(c,"remoteRoomEntryDepth") == 1, "resets do not close live scopes");
        Check(c.TryLogTeleporterReconcile(), "floor reset reopens log immediately");
        c.LeaveRemoteEntry(); c.RestoreApply(false);
        Check(!p.IsSyntheticRemoteRoomEvent(c) && !c.IsApplying, "outer scopes close");
        Defaults(other);
        return checks;
    }
}}
"@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
$n = [EtgMultiplayer.RoomLedgerCases]::Run()
Write-Output "PASS T3-P2-W4-03: src=$($files.Count); privateFields=6; externalRawRefs=0; refOutEscapes=0; mutableReturns=0; negative=$negative/$negative; callsiteGroups=$links; C#5 in-memory checks=$n/$n."
