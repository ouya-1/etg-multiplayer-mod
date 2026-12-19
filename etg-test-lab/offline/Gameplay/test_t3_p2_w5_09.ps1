#requires -Version 7.0
# #2686: run only in PowerShell's Roslyn process. There is no Unity process or on-disk assembly.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile (Join-Path $root src))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }

Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W509Audit
{
    const string Core = "ItemPoofCaptureCounterCore", Holder = "itemPoofCaptureCounter";
    static bool Storage(string s) { return s == "playerItemPoofCaptured" || s == "playerItemPoofNextSeq"; }
    static bool Relevant(SyntaxToken t)
    {
        return t.IsKind(SyntaxKind.IdentifierToken) && (Storage(t.ValueText) || t.ValueText == Holder || t.ValueText == Core);
    }
    static Exception Fail(string reason, SyntaxToken t)
    {
        return new InvalidOperationException(reason + ": " + t.GetLocation().GetLineSpan() + " " + t.ValueText);
    }
    public static SyntaxNode Scan(string code, string path, int role)
    {
        var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp5), path);
        foreach (var d in tree.GetDiagnostics()) if (d.Severity == DiagnosticSeverity.Error) throw new Exception(d.ToString());
        var root = tree.GetRoot();
        var core = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Core);
        if ((core != null) != (role == 1)) throw new Exception("Missing or misplaced core in " + path);
        if (core != null && core.DescendantTokens().Any(t => t.IsKind(SyntaxKind.RefKeyword) || t.IsKind(SyntaxKind.OutKeyword)))
            throw new Exception("Core ref/out in " + path);

        // These fields have no legitimate outside reads either; rejecting every outside identifier
        // also catches compound writes, object initializers, parenthesized operands and ref/out.
        foreach (var t in root.DescendantTokens().Where(Relevant))
        {
            var node = t.Parent;
            if (Storage(t.ValueText))
            {
                if (core == null || node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() != core)
                    throw Fail("External storage", t);
                continue;
            }
            var field = node.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            bool holderField = core != null && field != null && field.Parent == core.Parent &&
                field.Declaration.Variables.Count == 1 && field.Declaration.Variables[0].Identifier.ValueText == Holder;
            if (t.ValueText == Core)
            {
                if (core == null || (node != core && !holderField)) throw Fail("Extra owner", t);
                continue;
            }
            if (holderField && node is VariableDeclaratorSyntax) continue;
            var qualifier = node.Parent as MemberAccessExpressionSyntax;
            if (qualifier != null && qualifier.Name == node) node = qualifier; // plugin.holder
            var use = node.Parent as MemberAccessExpressionSyntax;
            var call = use == null ? null : use.Parent as InvocationExpressionSyntax;
            var method = node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            string m = method == null ? "" : method.Identifier.ValueText;
            if (!((role == 1 && m == "CapturePlayerItemPoof") || (role == 2 && m == "TeleporterInstantiateTelefrag")) ||
                use == null || use.Expression != node || call == null || call.Expression != use ||
                (use.Name.Identifier.ValueText != "AllocateSequence" && use.Name.Identifier.ValueText != "RecordEnqueued"))
                throw Fail("Owner escape/reset", t);
        }
        // The normal parse excludes inactive #if branches. They must not hide writers either.
        foreach (var trivia in root.DescendantTrivia().Where(x => x.IsKind(SyntaxKind.DisabledTextTrivia)))
            if (SyntaxFactory.ParseTokens(trivia.ToString()).Any(Relevant)) throw new Exception("Conditional counter reference: " + path);
        return root;
    }
}
'@

$poof = 'EtgMultiplayerPlayerItemPoof.cs'
$tele = 'EtgMultiplayerTeleporterPrototype.cs'
$wire = 'EtgMultiplayerPlayerItemPoofWire.cs'
$session = 'EtgMultiplayerSession.cs'
$protocol = 'EtgMultiplayerProtocol.cs'
$transport = 'EtgMultiplayerTransport.cs'
$units = @{}
foreach ($f in $files) {
    $role = if ($f.Name -ceq $poof) { 1 } elseif ($f.Name -ceq $tele) { 2 } else { 0 }
    $tree = [W509Audit]::Scan([IO.File]::ReadAllText($f.FullName), $f.FullName, $role)
    if ($f.Name -cin @($poof,$tele,$wire,$session,$protocol,$transport)) { $units[$f.Name] = $tree }
}
if ($units.Count -ne 6) { throw 'Missing product inputs' }
$bad = [ordered]@{
    'void F(){playerItemPoofCaptured = 0;}' = 'External storage:'
    'void F(){p.playerItemPoofCaptured += 2;}' = 'External storage:'
    'void F(){++(p.\u0070layerItemPoofNextSeq);}' = 'External storage:'
    'void F(){M(ref playerItemPoofNextSeq);}' = 'External storage:'
    'void F(){M(out p.@playerItemPoofCaptured);}' = 'External storage:'
    'long F(){return p.playerItemPoofCaptured;}' = 'External storage:'
    'object F(){return itemPoofCaptureCounter;}' = 'Owner escape/reset:'
    'void Reset(){itemPoofCaptureCounter.RecordEnqueued();}' = 'Owner escape/reset:'
}
$nl = [Environment]::NewLine
$bad["$($nl)#if FUTURE$($nl)void F(){playerItemPoofNextSeq++;}$($nl)#endif$nl"] = 'Conditional counter reference:'
foreach ($snippet in $bad.Keys) {
    try { $null = [W509Audit]::Scan("class Other { $snippet }", 'negative.cs', 0) }
    catch { if ($_.Exception.GetBaseException().Message.StartsWith($bad[$snippet])) { continue }; throw }
    throw "Negative control escaped: $snippet"
}

function OwnedType($file, $name) {
    $hit = @($units[$file].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($hit.Count -ne 1) { throw "Not one $file : $name" }
    $hit[0]
}
function Member($owner, $name) {
    $hit = @($owner.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        } else { $_.Identifier.ValueText -ceq $name }
    })
    if ($hit.Count -ne 1) { throw "Not one member $($owner.Identifier).$name" }
    $hit[0]
}
function QueueResetSlice($owner, $name) {
    # Run the real queue accounting and clear in their real order; the other subsystems are not projected.
    $parts = @((Member $owner $name).Body.Statements | Where-Object {
        $_.ToString() -ceq 'DiscardDisconnectedPlayerItemPoofs();'
    })
    if ($parts.Count -ne 1) { throw "Missing queue reset statements: $name" }
    $parts -join $nl
}
$p = OwnedType $poof EtgMultiplayerPlugin
$x = OwnedType $tele EtgMultiplayerPlugin
$w = OwnedType $wire PlayerItemPoofWire
$s = OwnedType $session EtgMultiplayerPlugin
$production = @('ItemPoofCaptureCounterCore','itemPoofCaptureCounter','PlayerItemPoofQueueLimit','playerItemPoofQueue','playerItemPoofDisplayState','PlayerItemPoofDisconnectedCountCore','playerItemPoofDisconnects','DiscardDisconnectedPlayerItemPoofs','CapturePlayerItemPoof','LocalPlayerItemPoofSlot' | ForEach-Object { (Member $p $_).ToString() }) -join $nl
$display = @('playerItemPoofUnidentified','playerItemPoofSendFailed' | ForEach-Object { (Member (Member $p 'PlayerItemPoofDisplayState') $_).ToString() }) -join $nl
$teleporter = (Member $x 'TeleporterInstantiateTelefrag').ToString()
$wireClass = $w.ToString()
$proto = OwnedType $protocol WireProtocol
$constants = @('Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload','Magic' | ForEach-Object { (Member $proto $_).ToString() }) -join $nl
$sendEnum = @($units[$transport].DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SendResult' })
if ($sendEnum.Count -ne 1) { throw 'Missing or ambiguous send results' }
# The held remote relay is a different queue. Run every statement of the local send path unchanged.
$statements = @((Member $p 'TickPlayerItemPoof').Body.Statements)
if ($statements[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.WhileStatementSyntax] -or $statements[0].Condition.ToString() -cne 'heldPlayerItemPoofs.Count > 0') { throw 'Unknown local send boundary' }
$sendBody = ($statements | Select-Object -Skip 1) -join $nl
$poseReset = QueueResetSlice $s ResetRemotePoseState
$peerClear = QueueResetSlice $s ClearRemotePlayers

# Substitute Unity, identification, mapping and transport boundaries; inject enqueue failures in the queue.
# Capture, wire, local send, counters and both session cleanup call sites use production statements.
$fixture = @"
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine {
    public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} }
    public struct Quaternion {}
    public class Transform { public Vector3 position; }
    public class GameObject { public readonly Transform transform = new Transform(); }
    public static class Object {
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation) {
            var effect = new GameObject(); effect.transform.position = position; return effect;
        }
    }
}
namespace EtgMultiplayer {
    public class GameActor {}
    public class PlayerController : GameActor { public int id = 640; public string field = "BlinkpoofVfx"; }
    public class TeleporterPrototypeItem { public int PickupObjectId = 573; }
    $wireClass
    public static class WireProtocol { $constants }
    $($sendEnum[0].ToString())
    sealed class EnqueueFault : Exception {}
    sealed class Queue<T> : System.Collections.Generic.Queue<T> {
        internal bool FailNext;
        public new void Enqueue(T record) {
            if (FailNext) { FailNext = false; throw new EnqueueFault(); }
            base.Enqueue(record);
        }
    }
    public class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted, hosting, IsClient;
        static bool PlayerItemPoofIdentify(PlayerController p, GameObject e, out int id, out string field) {
            id = p.id; field = p.field; return id > 0;
        }
        void PlayerItemPoofLog(string text) {}
        sealed class PickupMap { internal int ToWirePickupId(int id) { return id; } }
        readonly PickupMap pickupWireMap = new PickupMap();
        byte ProtocolRevision { get { return WireProtocol.Revision; } }
        int mySlot = 1, manualPeer = 1, sendCalls; uint sessionEpoch = 1;
        Guid wireSessionId = Guid.NewGuid();
        bool HasManualPeer = true;
        SendResult sendResult;
        SendResult TrySendWorldPacketToPeer(byte[] packet, int peer) { sendCalls++; return sendResult; }
        bool BroadcastWorldPacket(byte[] packet) { return false; }
        void SendLocalPoofs() { $sendBody }
        private sealed class PlayerItemPoofDisplayState { $display }
        $production
        $teleporter
        void PoseResetPoofs() { $poseReset }
        void PeerClearPoofs() { $peerClear }
"@ + @'

        const BindingFlags members = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static readonly FieldInfo seq = typeof(ItemPoofCaptureCounterCore).GetField("playerItemPoofNextSeq", members);
        static readonly FieldInfo total = typeof(ItemPoofCaptureCounterCore).GetField("playerItemPoofCaptured", members);
        static readonly FieldInfo disconnected = typeof(PlayerItemPoofDisconnectedCountCore).GetField("playerItemPoofSendNotConnected", members);
        static int checks;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        void State(uint n, long captures, int queued, string label) {
            Check((uint)seq.GetValue(itemPoofCaptureCounter) == n, label + " sequence");
            Check((long)total.GetValue(itemPoofCaptureCounter) == captures, label + " captured");
            Check(playerItemPoofQueue.Count == queued, label + " queue length");
        }
        static void MustFault(Action a, string label) {
            try { a(); } catch (EnqueueFault) { Check(true, label); return; }
            throw new Exception("Fixture did not inject fault: " + label);
        }

        public static int Run() {
            var c = typeof(ItemPoofCaptureCounterCore);
            var h = typeof(EtgMultiplayerPlugin).GetField("itemPoofCaptureCounter", members);
            Check(c.IsSealed && c.IsNestedPrivate && c.GetFields(members).Length == 2, "private owner and only two stored values");
            Check(seq != null && seq.FieldType == typeof(uint) && seq.IsPrivate && !seq.IsStatic, "private instance sequence");
            Check(total != null && total.FieldType == typeof(long) && total.IsPrivate && !total.IsStatic, "private instance count");
            Check(h != null && h.FieldType == c && h.IsPrivate && h.IsInitOnly && !h.IsStatic, "single readonly instance owner");
            var commands = c.GetMethods(members);
            Check(commands.Length == 2 && Array.TrueForAll(commands, m => m.IsAssembly && !m.IsStatic && m.GetParameters().Length == 0 &&
                ((m.Name == "AllocateSequence" && m.ReturnType == typeof(uint)) || (m.Name == "RecordEnqueued" && m.ReturnType == typeof(void)))),
                "no raw setter, reset, ref, collection, or mutable return");

            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            Check(!ReferenceEquals(a.itemPoofCaptureCounter,b.itemPoofCaptureCounter), "instance isolation");
            a.State(0,0,0,"A default"); b.State(0,0,0,"B default");
            var actor = new PlayerController(); var prefab = new GameObject(); var pos = new Vector3(1,2,3);
            var invalid = new Vector3(float.NaN,2,3); var rot = new Quaternion(); var item = new TeleporterPrototypeItem();
            a.CapturePlayerItemPoof(new GameActor(),prefab,pos); a.CapturePlayerItemPoof(actor,null,pos);
            actor.id = 0; a.CapturePlayerItemPoof(actor,prefab,pos); actor.id = 640;
            a.State(0,0,0,"early rejections");
            a.CapturePlayerItemPoof(actor,prefab,pos); a.State(1,1,1,"first valid ordinary");
            var first = a.playerItemPoofQueue.Peek();
            Check(first.eventSeq == 1 && first.itemId == 640 && first.field == actor.field && first.x == 1 && first.y == 2 && first.z == 3, "ordinary record");
            a.CapturePlayerItemPoof(actor,prefab,invalid); a.State(2,1,1,"invalid record spends sequence");
            Check(a.playerItemPoofDisplayState.playerItemPoofUnidentified == 2, "unidentified and invalid diagnostics");

            Instance = null; Check(TeleporterInstantiateTelefrag(prefab,pos,rot,item) != null, "native effect without session owner");
            Instance = a; a.hosting = true; TeleporterInstantiateTelefrag(prefab,pos,rot,item);
            a.sessionStarted = true; a.hosting = false; TeleporterInstantiateTelefrag(prefab,pos,rot,item);
            a.hosting = true; a.IsClient = true; TeleporterInstantiateTelefrag(prefab,pos,rot,item);
            a.State(2,1,1,"host guards do not allocate");
            a.IsClient = false;
            var spawned = TeleporterInstantiateTelefrag(prefab,pos,rot,item); a.State(3,2,2,"shared host sequence after gap");
            var host = a.playerItemPoofQueue.ToArray()[1];
            Check(host.eventSeq == 3 && host.itemId == (uint)item.PickupObjectId && host.field == "TelefragVFXPrefab" &&
                host.x == spawned.transform.position.x && host.y == 2 && host.z == 3, "host record");

            a.playerItemPoofQueue.FailNext = true;
            MustFault(delegate { a.CapturePlayerItemPoof(actor,prefab,pos); },"ordinary enqueue fault"); a.State(4,2,2,"ordinary failed enqueue");
            a.playerItemPoofQueue.FailNext = true;
            MustFault(delegate { TeleporterInstantiateTelefrag(prefab,pos,rot,item); },"host enqueue fault"); a.State(5,2,2,"host failed enqueue");
            a.CapturePlayerItemPoof(actor,prefab,pos); a.State(6,3,3,"ordinary after faults");
            Check(a.playerItemPoofQueue.ToArray()[2].eventSeq == 6, "neither rejected sequence reused");

            a.PoseResetPoofs(); a.State(6,3,0,"epoch queue clear preserves both values");
            Check((long)disconnected.GetValue(a.playerItemPoofDisconnects) == 3, "epoch accounts before clear");
            a.sessionStarted = false; TeleporterInstantiateTelefrag(prefab,pos,rot,item); a.State(6,3,0,"between sessions");
            a.sessionStarted = true; TeleporterInstantiateTelefrag(prefab,pos,rot,item); a.State(7,4,1,"next session continues");
            a.PeerClearPoofs(); a.State(7,4,0,"peer clear preserves both values");
            Check((long)disconnected.GetValue(a.playerItemPoofDisconnects) == 4, "peer clear accounts before clear");
            b.State(0,0,0,"other instance untouched"); Instance = b; b.sessionStarted = b.hosting = true;
            TeleporterInstantiateTelefrag(prefab,pos,rot,item); b.CapturePlayerItemPoof(actor,prefab,pos); b.State(2,2,2,"other instance uses own sequence");
            Check(b.playerItemPoofQueue.Peek().eventSeq == 1 && b.playerItemPoofQueue.ToArray()[1].eventSeq == 2,"reverse producer order");
            a.State(7,4,0,"A remains unchanged");

            var tx = new EtgMultiplayerPlugin(); tx.IsClient = tx.sessionStarted = true;
            long sent = 0, failed = 0; int calls = 0;
            foreach (SendResult outcome in Enum.GetValues(typeof(SendResult))) {
                tx.CapturePlayerItemPoof(actor,prefab,pos); tx.CapturePlayerItemPoof(actor,prefab,pos);
                tx.sendResult = outcome; tx.SendLocalPoofs(); tx.SendLocalPoofs();
                if (outcome == SendResult.Sent || outcome == SendResult.BufferConsumed) sent += 2; else failed += 2;
                Check(tx.playerItemPoofDisplayState.playerItemPoofSent == sent && tx.playerItemPoofDisplayState.playerItemPoofSendFailed == failed
                    && tx.playerItemPoofQueue.Count == 0 && tx.sendCalls == ++calls, "two records, one attempt, no retry: " + outcome);
            }
            tx.mySlot = PlayerItemPoofWire.MaxOwnerSlot + 1;
            tx.CapturePlayerItemPoof(actor,prefab,pos); tx.SendLocalPoofs();
            Check(tx.playerItemPoofDisplayState.playerItemPoofSendFailed == failed + 1 && tx.sendCalls == calls
                && tx.playerItemPoofQueue.Count == 0, "rejected packet stays discarded before transport");
            tx.IsClient = false;
            tx.CapturePlayerItemPoof(actor,prefab,pos); tx.SendLocalPoofs();
            Check((long)disconnected.GetValue(tx.playerItemPoofDisconnects) == 1 && tx.playerItemPoofDisplayState.playerItemPoofSent == sent
                && tx.playerItemPoofQueue.Count == 0, "failed host broadcast records a disconnect");

            var full = new EtgMultiplayerPlugin(); const int limit = PlayerItemPoofQueueLimit;
            for (int i=0;i<limit;i++) full.CapturePlayerItemPoof(actor,prefab,pos);
            full.CapturePlayerItemPoof(actor,prefab,invalid);
            full.State(limit+1,limit,limit-1,"ordinary eviction still precedes validation");
            Check(full.playerItemPoofQueue.Peek().eventSeq == 2 && full.playerItemPoofDisplayState.playerItemPoofQueueFull == 1,"oldest evicted once");
            full.CapturePlayerItemPoof(actor,prefab,pos); full.State(limit+2,limit+1,limit,"queue refilled without rolling back");
            seq.SetValue(b.itemPoofCaptureCounter, uint.MaxValue);
            b.CapturePlayerItemPoof(actor,prefab,pos); b.State(0,2,2,"ordinary wrapped zero fails real validator");
            TeleporterInstantiateTelefrag(prefab,pos,rot,item); b.State(1,3,3,"shared sequence continues after wrap");
            seq.SetValue(b.itemPoofCaptureCounter, uint.MaxValue);
            TeleporterInstantiateTelefrag(prefab,pos,rot,item); b.State(0,4,4,"host keeps direct enqueue semantics at wrap");
            Check(b.playerItemPoofQueue.ToArray()[3].eventSeq == 0,"no new skip-zero policy");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
if ([EtgMultiplayer.EtgMultiplayerPlugin].Assembly.Location) { throw 'Expected an in-memory projection' }
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output ("PASS T3-P2-W5-09 C#5/in-memory: src={0}; plugin-direct-fields=0; core-private-fields=2; external-raw-reads/writes=0/0; ref/out=0; mutable-escapes=0; negative-controls={1}/{1}; runtime={2}/{2}" -f $files.Count,$bad.Count,$checks)
