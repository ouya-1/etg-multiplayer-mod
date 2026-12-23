$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$src = Join-Path $root 'src'
$poof = Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerItemPoof.cs'
$session = Join-Path $src 'Session/EtgMultiplayerSession.cs'
$roslyn = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object {
    $p = Join-Path $PSHOME $_
    [void][Reflection.Assembly]::LoadFrom($p)
    $p
}
$refs = @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName) + @($roslyn)
Add-Type -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1601PoofAudit
{
    const string Target = "playerItemPoofSendNotConnected";
    const string Core = "PlayerItemPoofDisconnectedCountCore";
    const string Plugin = "EtgMultiplayerPlugin";
    public static int Declarations, Writes;
    public static SyntaxNode Parse(string source)
    {
        return CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    public static void Inspect(SyntaxNode root, bool ownerFile)
    {
        // No external reader exists: forbid every external identifier use, including writes and ref/out.
        foreach (var t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || t.ValueText != Target) continue;
            var c = t.Parent.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            var parent = c == null ? null : c.Parent as ClassDeclarationSyntax;
            if (!ownerFile || c == null || c.Identifier.ValueText != Core || parent == null || parent.Identifier.ValueText != Plugin)
                throw new Exception("external field occurrence: " + t.GetLocation().GetLineSpan().StartLinePosition);
            var variable = t.Parent as VariableDeclaratorSyntax;
            if (variable != null)
            {
                var f = (FieldDeclarationSyntax)variable.Parent.Parent;
                if (f.Modifiers.Count != 1 || !f.Modifiers.Any(SyntaxKind.PrivateKeyword) ||
                    f.Declaration.Type.ToString() != "long" || variable.Initializer != null)
                    throw new Exception("field must be private instance long with implicit zero");
                Declarations++;
                continue;
            }
            var a = t.Parent.Parent as AssignmentExpressionSyntax;
            var m = t.Parent.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            if (!(t.Parent is IdentifierNameSyntax) || a == null || !a.IsKind(SyntaxKind.AddAssignmentExpression) ||
                a.Left.Span != t.Parent.Span || a.Right.ToString() != "recordCount" ||
                m == null || m.Identifier.ValueText != "RecordDisconnected")
                throw new Exception("unexpected field access/reset/escape inside core");
            Writes++;
        }
    }
    static ClassDeclarationSyntax Owner(SyntaxNode r)
    {
        return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Plugin);
    }
    public static string ProductMembers(SyntaxNode r)
    {
        var c = Owner(r);
        var nested = new[] { Core, "PlayerItemPoofDisplayState", "HeldPlayerItemPoof" };
        var fields = new[] { "playerItemPoofDisconnects", "playerItemPoofDisplayState", "heldPlayerItemPoofs",
                             "playerItemPoofQueue", "PlayerItemPoofQueueLimit" };
        var methods = new[] { "TickPlayerItemPoof", "HandlePlayerItemPoofUplink", "DiscardDisconnectedPlayerItemPoofs" };
        var parts = nested.Select(n => c.Members.OfType<TypeDeclarationSyntax>().Single(x => x.Identifier.ValueText == n).ToString())
            .Concat(fields.Select(n => c.Members.OfType<FieldDeclarationSyntax>()
                .Single(x => x.Declaration.Variables.Any(v => v.Identifier.ValueText == n)).ToString()))
            .Concat(methods.Select(n => c.Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == n).ToString()));
        return string.Join("\n", parts);
    }
    public static string SessionDrop(SyntaxNode r, string method)
    {
        var m = Owner(r).Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == method);
        var stmt = m.Body.Statements.Single(s => s.ToString() == "DiscardDisconnectedPlayerItemPoofs();");
        var index = m.Body.Statements.IndexOf(stmt);
        if (index + 1 >= m.Body.Statements.Count ||
            !m.Body.Statements[index+1].ToString().StartsWith("ResetCompatWorldPointVfxState(", StringComparison.Ordinal))
            throw new Exception(method + ": changed cleanup order");
        return stmt.ToString();
    }
}
'@

$entries = @(Get-ChildItem -LiteralPath $src -Force -Recurse)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'src contains a reparse point' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
if (!$files.Count) { throw 'no sources' }
foreach ($f in $files) {
    $tree = [W1601PoofAudit]::Parse([IO.File]::ReadAllText($f.FullName))
    try { [W1601PoofAudit]::Inspect($tree, $f.FullName -eq $poof) } catch { throw "$($f.FullName): $_" }
    if ($f.FullName -eq $poof) { $product = [W1601PoofAudit]::ProductMembers($tree) }
    if ($f.FullName -eq $session) {
        $reset = [W1601PoofAudit]::SessionDrop($tree,'ResetRemotePoseState')
        $clear = [W1601PoofAudit]::SessionDrop($tree,'ClearRemotePlayers')
    }
}
if ([W1601PoofAudit]::Declarations -ne 1 -or [W1601PoofAudit]::Writes -ne 1 -or !$product -or !$reset -or !$clear) {
    throw 'wrong owner count, write count or missing projection'
}
$negative = 0
foreach ($op in @('p.playerItemPoofSendNotConnected += 2;', '++p.playerItemPoofSendNotConnected;',
                  'M(ref p.playerItemPoofSendNotConnected);', 'M(out p.playerItemPoofSendNotConnected);',
                  'p.@playerItemPoofSendNotConnected = 0;')) {
    try { [W1601PoofAudit]::Inspect([W1601PoofAudit]::Parse("class Other { void Bad(P p) { $op } }"), $false) }
    catch { if ("$_" -notmatch 'external field occurrence') { throw }; $negative++; continue }
    throw "negative escaped: $op"
}

# Only the named product members above and each session method's original cleanup call are compiled.
# The wire map, decoder, transport and replay are controlled boundaries. Nothing opens a socket or loads Unity.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
public class W1601PoofFixture
{
    PRODUCT_MEMBERS
    void ResetRemotePoseProjection() { SESSION_RESET }
    void ClearRemotePlayersProjection() { SESSION_CLEAR }

    class Peer { internal int assignedSlot = 1; internal uint originBinding = 7; }
    class Frame { internal int phase = 3; }
    class Reset { internal bool worldStarted; internal Frame frame = new Frame(); }
    class Keys {
        internal readonly object Key = new object();
        internal bool MatchesPoofResetKey(object key) { return key == Key; }
        internal object CapturePoofResetKey() { return Key; }
    }
    class Map { internal int ToWirePickupId(int local) { return local; } }
    class PlayerItemPoofWire
    {
        internal struct Record { internal uint itemId; }
        internal const int MaxRecords = 4;
        internal static bool FailBuild;
        internal static byte[] Build(byte slot, Record[] records, int start, int n, int rev)
        { return FailBuild ? null : new byte[] {0,0,0,0,0,(byte)n,slot}; }
        internal static bool TryRead(byte[] data, int rev, out byte slot, out Record[] rows)
        { slot = data[6]; rows = new Record[data[5]]; return true; }
    }
    enum SendResult { Failed, Sent, BufferConsumed }
    const int ProtocolRevision = 255;
    bool hosting = true, IsClient, HasManualPeer = true, sessionStarted = true, envelope = true, broadcast, changeBinding;
    int sessionEpoch = 1, mySlot = 1, hostFloorCounter = 1, replayCalls, relayCalls;
    uint currentEnvelopeBinding = 7;
    long beforeReplay = -1;
    Guid wireSessionId = new Guid("00000000-0000-0000-0000-000000000001");
    readonly Peer manualPeer = new Peer();
    readonly Reset gunSoulReset = new Reset();
    readonly Keys gunSoulResetOwnership = new Keys();
    readonly Map pickupWireMap = new Map();
    SendResult result = SendResult.Failed;
    int LocalPlayerItemPoofSlot() { return IsClient ? mySlot : 0; }
    bool IsWorldSessionEnvelopeReady() { return envelope; }
    Peer FindPeerBySlot(int n) { return n == manualPeer.assignedSlot ? manualPeer : null; }
    void RelayWrappedPoseForOrigin(byte[] packet, ushort floor, Peer origin) { relayCalls++; }
    bool BroadcastWorldPacket(byte[] packet) { return broadcast; }
    SendResult TrySendWorldPacketToPeer(byte[] packet, Peer peer) { return result; }
    void PlayerItemPoofReplay(PlayerItemPoofWire.Record[] records, byte slot, uint binding)
    { replayCalls++; beforeReplay = Total(); if (changeBinding) manualPeer.originBinding++; }
    long Total()
    {
        return (long)typeof(PlayerItemPoofDisconnectedCountCore)
            .GetField("playerItemPoofSendNotConnected", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(playerItemPoofDisconnects);
    }
    void Queue(params uint[] ids)
    { foreach (uint id in ids) playerItemPoofQueue.Enqueue(new PlayerItemPoofWire.Record { itemId = id }); }
    static byte[] Packet(byte n, byte slot) { return new byte[] {0,0,0,0,0,n,slot,0,0,0,0}; }
    void Held(byte n, byte slot, uint binding)
    { heldPlayerItemPoofs.Enqueue(new HeldPlayerItemPoof { Packet=Packet(n,slot), Binding=binding, ResetKey=gunSoulResetOwnership.Key }); }
    static int checks;
    static void Eq(string what, long got, long want)
    { if (got != want) throw new Exception(what + ": expected " + want + " got " + got); checks++; }
    public static int Run()
    {
        var a = new W1601PoofFixture(); var b = new W1601PoofFixture();
        Eq("a default",a.Total(),0); Eq("b default",b.Total(),0);
        a.Held(3,2,7); a.Held(5,1,99); a.Held(4,1,7);
        a.TickPlayerItemPoof();
        Eq("missing origin and rebound packets use header counts",a.Total(),8);
        Eq("valid held packet forwarded",a.relayCalls,1); Eq("held queue emptied",a.heldPlayerItemPoofs.Count,0);
        a.Queue(1,2,3); a.sessionStarted=false; a.TickPlayerItemPoof();
        Eq("unconnected counted before clear",a.Total(),11); Eq("unconnected clear",a.playerItemPoofQueue.Count,0);
        a.Queue(1,2); a.ResetRemotePoseProjection(); Eq("pose reset counted",a.Total(),13); Eq("pose reset clear",a.playerItemPoofQueue.Count,0);
        a.Queue(1,2,3,4); a.ClearRemotePlayersProjection(); Eq("players reset counted",a.Total(),17); Eq("players reset clear",a.playerItemPoofQueue.Count,0);
        a.ClearRemotePlayersProjection(); a.ResetRemotePoseProjection(); Eq("empty cleanups retain total",a.Total(),17);
        a.sessionStarted=true; a.Queue(1,0,2,3,4); a.TickPlayerItemPoof();
        Eq("host lost only ready records from capped batch",a.Total(),20); Eq("host leaves remainder",a.playerItemPoofQueue.Count,1);
        a.broadcast=true; a.TickPlayerItemPoof(); Eq("host accepted",a.Total(),20); Eq("host sent",a.playerItemPoofDisplayState.playerItemPoofSent,1);
        a.IsClient=true; a.hosting=false; a.Queue(1,0,2); a.TickPlayerItemPoof();
        Eq("client failure separate",a.playerItemPoofDisplayState.playerItemPoofSendFailed,2); Eq("client no disconnect",a.Total(),20);
        a.Queue(1); PlayerItemPoofWire.FailBuild=true; a.TickPlayerItemPoof(); PlayerItemPoofWire.FailBuild=false;
        Eq("null build separate",a.playerItemPoofDisplayState.playerItemPoofSendFailed,3); Eq("null build no disconnect",a.Total(),20);
        a.result=SendResult.BufferConsumed; a.Queue(1,2); a.TickPlayerItemPoof();
        a.result=SendResult.Sent; a.Queue(1); a.TickPlayerItemPoof();
        Eq("both client success outcomes",a.playerItemPoofDisplayState.playerItemPoofSent,4); Eq("sending leaves disconnects",a.Total(),20);
        a.hosting=true; a.IsClient=false; a.envelope=false;
        a.HandlePlayerItemPoofUplink(Packet(6,1),a.manualPeer);
        Eq("envelope loss: replay first",a.beforeReplay,20); Eq("envelope loss counts rows",a.Total(),26);
        a.envelope=true; a.changeBinding=true; a.HandlePlayerItemPoofUplink(Packet(3,1),a.manualPeer);
        Eq("binding loss: replay first",a.beforeReplay,26); Eq("binding loss counts rows",a.Total(),29);
        a.HandlePlayerItemPoofUplink(Packet(4,1),a.manualPeer);
        Eq("stale input not replayed",a.replayCalls,2); Eq("pre-replay rejection not disconnected",a.Total(),29);
        a.manualPeer.originBinding=7; a.changeBinding=false; a.HandlePlayerItemPoofUplink(Packet(2,1),a.manualPeer);
        Eq("healthy uplink relays",a.relayCalls,2); Eq("healthy uplink no charge",a.Total(),29);
        a.gunSoulReset.worldStarted=true; a.gunSoulReset.frame.phase=2; a.HandlePlayerItemPoofUplink(Packet(2,1),a.manualPeer);
        a.TickPlayerItemPoof(); Eq("current held packet waits",a.heldPlayerItemPoofs.Count,1);
        a.envelope=false; a.TickPlayerItemPoof(); Eq("stale held packet charged once",a.Total(),31); a.TickPlayerItemPoof(); Eq("no replayed drop",a.Total(),31);
        Eq("b isolated",b.Total(),0); b.playerItemPoofDisconnects.RecordDisconnected(int.MaxValue); b.playerItemPoofDisconnects.RecordDisconnected(9);
        Eq("64-bit total",b.Total(),(long)int.MaxValue+9); Eq("a isolated",a.Total(),31);
        return checks;
    }
}
'@
$fixture = $fixture.Replace('PRODUCT_MEMBERS',$product).Replace('SESSION_RESET',$reset).Replace('SESSION_CLEAR',$clear)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture -WarningAction SilentlyContinue -IgnoreWarnings
$n = [W1601PoofFixture]::Run()
"PASS W16-01: src=$($files.Count) fields=1 coreWrites=1 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$negative runtime=$n CSharp5/in-memory"
