#requires -Version 7.0
# Run the same offline C#5 visual/packet contract against the pre-extraction file and
# the actual standalone plus its actual plugin entry points. No product or game DLL.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$dir = 'src/Gameplay/ItemsAndOther/Runtime'
$scarf = "$dir/EtgMultiplayerScarfMesh.cs"
$bridge = "$dir/EtgMultiplayerCompatAttachedVfxBridge.cs"
$pin = 'bab2465414da'
function Read-Local([string]$path) {
    [IO.File]::ReadAllText((Join-Path $root $path))
}
function Read-Pin([string]$path) {
    $lines = @(git --no-optional-locks -C $root show "${pin}:$path")
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    $lines -join [char]10
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree
}
function One($list, [string]$name) {
    $hit = @(foreach ($node in $list) {
        if ($node.Identifier.ValueText -ceq $name -or
            ($node.Kind().ToString() -ceq 'FieldDeclaration' -and
            $node.Declaration.Variables.Identifier.ValueText -ccontains $name)) { $node }
    })
    if ($hit.Count -ne 1) { throw "Expected one $name, found $($hit.Count)" }
    $hit[0]
}
function TypeNode($tree, [string]$name) {
    One $tree.GetRoot().Members[0].Members $name
}
$source = Read-Local $scarf
$oldSource = Read-Pin $scarf
$liveTree = Tree $source
$domain = TypeNode $liveTree 'ScarfMeshReplication'
if ($liveTree.GetRoot().Members[0].Members.Count -ne 1 -or $domain.Modifiers.ToString() -cne 'internal static') {
    throw 'Scarf source must contain only the standalone domain'
}
foreach ($f in $domain.Members | Where-Object { $_.Kind().ToString() -ceq 'FieldDeclaration' }) {
    if ($f.Modifiers.ToString() -match '\bconst\b') { continue }
    if ($f.Modifiers.ToString() -cne 'private static readonly' -or
        $f.Declaration.Type.ToString() -cnotin 'FieldInfo','int[]') { throw "Shared runtime state: $f" }
}
$oldPlugin = TypeNode (Tree $oldSource) 'EtgMultiplayerPlugin'
$newBridge = Tree (Read-Local $bridge)
$newPlugin = TypeNode $newBridge 'EtgMultiplayerPlugin'
$oldBridge = Tree (Read-Pin $bridge)
$oldHooks = TypeNode $oldBridge 'EtgMultiplayerPlugin'
if (($newBridge.GetRoot().Usings.ToString()) -cne ($oldBridge.GetRoot().Usings.ToString())) {
    throw 'Changed Harmony using context'
}
foreach ($name in 'InstallCompatAttachedVfxHooks','CompatAttachedVfxPostfix') {
    if ((One $newPlugin.Members $name).ToString() -cne (One $oldHooks.Members $name).ToString()) {
        throw "Changed Harmony registration/handler: $name"
    }
}
$oldBox = One $oldPlugin.Members 'ScarfMeshDisplayState'
$newBox = One $newPlugin.Members 'ScarfMeshDisplayState'
$oldFields = @($oldBox.Members | ForEach-Object ToString) -join '|'
$newFields = (@($newBox.Members | ForEach-Object ToString) -join '|').Replace('ScarfMeshReplication.ScarfMeshView','ScarfMeshView')
if ($newFields -cne $oldFields -or (One $newPlugin.Members 'scarfMeshDisplayState').ToString() -cne
    (One $oldPlugin.Members 'scarfMeshDisplayState').ToString()) { throw 'Changed census fields or their initialization' }
$entries = 'ScarfMeshDisplayState','scarfMeshDisplayState','ScarfMeshPort','TickScarfMesh','HandleScarfMesh',
    'HandleScarfMeshUplink','ApplyScarfVisibility','ReleaseScarfMesh','ReleaseAllScarfMesh'
$members = @(foreach ($name in $entries) { (One $newPlugin.Members $name).ToString() }) -join [char]10
$adapter = 'using System; using UnityEngine; using System.Collections.Generic;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $members + '} }'

$protocol = TypeNode (Tree (Read-Local 'src/Networking/EtgMultiplayerProtocol.cs')) 'WireProtocol'
$transport = TypeNode (Tree (Read-Local 'src/Networking/EtgMultiplayerTransport.cs')) 'SendResult'
$identity = TypeNode (Tree (Read-Local 'src/Session/EtgMultiplayerIdentity.cs')) 'ParticipantIdentityFlow'
$identityHost = TypeNode (Tree (Read-Local 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs')) 'EtgMultiplayerPlugin'
$projectiles = TypeNode (Tree (Read-Local 'src/Gameplay/Combat/EtgMultiplayerProjectiles.cs')) 'EtgMultiplayerPlugin'
$constants = 'namespace EtgMultiplayer {' + $transport.ToString() + ' public static class WireProtocol {' +
    (One $protocol.Members 'Magic').ToString() + (One $protocol.Members 'Revision').ToString() +
    '} internal sealed class ParticipantIdentityFlow {' + (One $identity.Members 'ProtocolRevision').ToString() +
    '} public partial class EtgMultiplayerPlugin {' + (One $identityHost.Members 'ProtocolRevision').ToString() +
    (One $projectiles.Members 'ProjectileSnapshotInterval').ToString() + '} }'
$wire = Read-Local 'src/Networking/EtgMultiplayerScarfMeshWire.cs'
$cadence = Read-Local "$dir/EtgMultiplayerIdleBroadcastCadence.cs"
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine {
    public class Object {
        public string name;
        public int destroys;
        public static void Destroy(Object value) { value.destroys++; }
    }
    public struct Vector2 { public float x, y; }
    public struct Vector3 {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Transform { public Transform parent; public Vector3 position; }
    public class GameObject : Object {
        public int layer;
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : Component, new() {
            var c = new T(); c.gameObject = this; return c;
        }
    }
    public class Component : Object { public GameObject gameObject; }
    public class Material : Object { }
    public class MeshRenderer : Component { public bool enabled = true; public Material sharedMaterial; }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class Mesh : Object {
        public Vector3[] points = new Vector3[0];
        public Vector3[] lastWrite;
        public List<Vector3> lastRead;
        public int bounds, normals, reads;
        public int[] triangles;
        public Vector2[] uv;
        public Vector3[] vertices {
            get { throw new Exception("capture used allocating mesh.vertices getter"); }
            set { lastWrite = value; points = (Vector3[])value.Clone(); }
        }
        public int vertexCount { get { return points.Length; } }
        public void GetVertices(List<Vector3> buffer) {
            reads++; lastRead = buffer; buffer.Clear(); buffer.AddRange(points);
        }
        public void RecalculateBounds() { bounds++; }
        public void RecalculateNormals() { normals++; }
    }
    public static class Time { public static float unscaledTime; }
}
public class PickupObject { public int PickupObjectId; }
public class PassiveItem : PickupObject { }
public class BlinkPassiveItem : PassiveItem { internal ScarfAttachmentDoer m_scarf; public ScarfAttachmentDoer ScarfPrefab; }
public class ScarfAttachmentDoer {
    internal Mesh m_mesh;
    internal MeshRenderer m_mr;
    public Material ScarfMaterial;
}
public class PlayerController { public List<PassiveItem> passiveItems = new List<PassiveItem>(); }
public class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; }
public static class PickupObjectDatabase {
    public static PickupObject template;
    public static int lookups;
    public static PickupObject GetById(int id) {
        if (id != 436) throw new Exception("wrong template ID"); lookups++; return template;
    }
}

namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        struct PeerHandle { public int id; }
        sealed class Peer { public int assignedSlot; }
        sealed class RemotePresentation { public bool visible; }
        bool sessionStarted, hosting, IsClient;
        byte mySlot;
        uint sessionEpoch;
        Guid wireSessionId;
        readonly PeerHandle manualPeer = new PeerHandle { id = 37 };
        readonly Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
        readonly Dictionary<int,RemotePresentation> remotePresentations = new Dictionary<int,RemotePresentation>();
        readonly List<byte[]> upstream = new List<byte[]>(), broadcast = new List<byte[]>();
        readonly List<string> logs = new List<string>();
        SendResult sendResult = SendResult.Sent;
        bool canBroadcast = true;
        SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle target) {
            if (target.id != 37) throw new Exception("wrong upstream route");
            upstream.Add(data); return sendResult;
        }
        bool BroadcastWorldPacket(byte[] data) { broadcast.Add(data); return canBroadcast; }
        void LogBoth(string line) { logs.Add(line); }

        static int checks;
        static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label); checks++;
        }
        static Vector3 Point(int i, float delta) {
            return new Vector3(-80.125f + i + delta, 17.5f - 0.25f * i, -4.75f + 0.5f * i - delta);
        }
        static void VerifyPoint(Vector3 p, int i, float delta, string label) {
            Vector3 q = Point(i, delta); Check(p.x == q.x && p.y == q.y && p.z == q.z, label);
        }
        static Vector3[] Points(float delta, int count) {
            var a = new Vector3[count]; for (int i = 0; i < count; i++) a[i] = Point(i, delta); return a;
        }
        static byte[] Frame(byte slot, uint seq, bool present, bool visible, byte layer, float delta) {
            float[] raw = present ? new float[60] : null;
            if (present) for (int i = 0; i < 20; i++) {
                var p = Point(i, delta); raw[3*i] = p.x; raw[3*i+1] = p.y; raw[3*i+2] = p.z;
            }
            return ScarfMeshWire.Build(slot, 436, (byte)(visible ? 1 : 0), layer, seq, raw, present ? 20 : 0, ProtocolRevision);
        }
        static void VerifyPacket(byte[] data, int slot, uint seq, bool present, bool visible, int layer, float delta) {
            Check(data.Length == (present ? 256 : 16) && BitConverter.ToUInt32(data,0) == 0x4D475445 &&
                data[4] == 0xDB && data[5] == (present ? 20 : 0) && data[6] == slot && data[7] == 255 &&
                BitConverter.ToUInt16(data,8) == 436 && data[10] == (visible ? 1 : 0) &&
                data[11] == layer && BitConverter.ToUInt32(data,12) == seq && ScarfMeshWire.Validate(data,255),
                "wire header/count/revision");
            if (!present) return;
            for (int i = 0; i < 20; i++) {
                int o = 16 + i*12; VerifyPoint(new Vector3(BitConverter.ToSingle(data,o),
                    BitConverter.ToSingle(data,o+4), BitConverter.ToSingle(data,o+8)), i, delta, "wire world position");
            }
        }
        void Tick(float t) { Time.unscaledTime = t; TickScarfMesh(); }
        static void Census(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b) {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var f = typeof(EtgMultiplayerPlugin).GetField("scarfMeshDisplayState", flags);
            Check(f != null && f.IsPrivate && f.IsInitOnly &&
                f.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+ScarfMeshDisplayState", "real census path");
            Check(f.FieldType.GetFields(flags).Length == 21 && f.GetValue(a) == a.scarfMeshDisplayState &&
                !ReferenceEquals(f.GetValue(a), f.GetValue(b)), "per-plugin census box/21 fields");
            var sa = a.scarfMeshDisplayState; var sb = b.scarfMeshDisplayState;
            Check(!ReferenceEquals(sa.scarfMeshViews,sb.scarfMeshViews) && !ReferenceEquals(sa.scarfMeshSeen,sb.scarfMeshSeen)
                && !ReferenceEquals(sa.scarfMeshPoints,sb.scarfMeshPoints) && !ReferenceEquals(sa.scarfMeshVertices,sb.scarfMeshVertices)
                && sa.scarfMeshPoints.Capacity == 20 && sa.scarfMeshVertices.Length == 60, "isolated collection and scratch buffers");
        }
        static List<byte[]> Capture() {
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin(); Census(a,b);
            var mesh = new Mesh { points = Points(0f,20) };
            var renderer = new GameObject("native").AddComponent<MeshRenderer>(); renderer.gameObject.layer = 17;
            var scarf = new ScarfAttachmentDoer { m_mesh = mesh, m_mr = renderer };
            var blink = new BlinkPassiveItem { PickupObjectId = 436, m_scarf = scarf };
            var player = new PlayerController();
            player.passiveItems.Add(new PassiveItem { PickupObjectId = 436 });
            player.passiveItems.Add(new BlinkPassiveItem { PickupObjectId = 1 });
            player.passiveItems.Add(blink); GameManager.Instance = new GameManager { PrimaryPlayer = player };
            var s = a.scarfMeshDisplayState; var floatScratch = s.scarfMeshVertices; var listScratch = s.scarfMeshPoints;

            a.Tick(1f); a.sessionStarted = true; a.Tick(1f); a.IsClient = true; a.Tick(1f);
            a.mySlot = 2; a.sessionEpoch = 1; a.Tick(1f);
            a.wireSessionId = Guid.NewGuid(); a.sessionEpoch = 0; a.Tick(1f); a.sessionEpoch = 1; a.Tick(0.049f);
            Check(a.upstream.Count == 0 && mesh.reads == 0 && s.scarfMeshAt == 0f, "session/seat/wire/interval gates");
            a.Tick(0.05f);
            VerifyPacket(a.upstream[0],2,1,true,true,17,0f); a.Tick(0.06f);
            Check(a.upstream.Count == 1 && mesh.reads == 1 && mesh.lastRead == listScratch, "0.05 capture interval and direct list");
            mesh.points = Points(7f,20); renderer.gameObject.activeInHierarchy = false;
            a.sendResult = SendResult.BufferConsumed; a.Tick(1.1f);
            VerifyPacket(a.upstream[1],2,2,true,false,17,7f);
            VerifyPacket(a.upstream[0],2,1,true,true,17,0f);
            Check(s.scarfMeshSent == 2 && s.scarfMeshCaptured == 2 && s.scarfMeshSendFailed == 0 &&
                ReferenceEquals(floatScratch,s.scarfMeshVertices) && ReferenceEquals(mesh.lastRead,listScratch)
                && listScratch.Count == 20 && listScratch.Capacity == 20, "updated values/owned bytes/stable capture scratch");
            renderer.gameObject.activeInHierarchy = true; renderer.enabled = false; a.sendResult = SendResult.WouldBlock;
            a.Tick(1.2f); VerifyPacket(a.upstream[2],2,3,true,false,17,7f);
            Check(s.scarfMeshSendFailed == 1 && s.scarfMeshSent == 2 && !a.broadcast.Contains(a.upstream[2]), "upstream failure not delivered");
            a.sendResult = SendResult.Sent; mesh.points = Points(0,19);
            a.Tick(1.3f); VerifyPacket(a.upstream[3],2,4,false,false,0,0);
            mesh.points = Points(7,20); player.passiveItems.Remove(blink);
            a.Tick(1.4f); VerifyPacket(a.upstream[4],2,5,false,false,0,0);
            a.Tick(2f); Check(a.upstream.Count == 5, "idle suppressed after terminal retries");
            a.Tick(3.5f); VerifyPacket(a.upstream[5],2,6,false,false,0,0);
            Check(s.scarfMeshAbsent == 3 && s.scarfMeshSent == 5 && s.scarfMeshNextSeq == 6, "absent cadence/accounting");
            player.passiveItems.Add(blink); renderer.enabled = true;
            b.hosting = b.sessionStarted = true; b.wireSessionId = a.wireSessionId; b.sessionEpoch = 1;
            b.scarfMeshDisplayState.scarfMeshNextSeq = UInt32.MaxValue; b.canBroadcast = false; b.Tick(4f);
            VerifyPacket(b.broadcast[0],0,1,true,true,17,7);
            Check(b.scarfMeshDisplayState.scarfMeshSendNotConnected == 1 && b.scarfMeshDisplayState.scarfMeshSent == 0 &&
                b.upstream.Count == 0 && mesh.lastRead == b.scarfMeshDisplayState.scarfMeshPoints, "host/sequence wrap/private scratch");
            b.canBroadcast = true; scarf.m_mr = null; b.Tick(4.1f); VerifyPacket(b.broadcast[1],0,2,true,false,0,7);
            mesh.points[4].z = Single.NaN; b.Tick(4.2f);
            Check(b.broadcast.Count == 2 && b.scarfMeshDisplayState.scarfMeshSendFailed == 1 &&
                b.scarfMeshDisplayState.scarfMeshCaptured == 2, "bad vertex not sent");
            return a.upstream;
        }
        static void Display() {
            var h = new EtgMultiplayerPlugin(); var s = h.scarfMeshDisplayState;
            var sender = new Peer { assignedSlot = 2 };
            var mat = new Material { name = "template-1" };
            var blink = new BlinkPassiveItem { ScarfPrefab = new ScarfAttachmentDoer { ScarfMaterial = mat } };
            PickupObjectDatabase.template = blink; PickupObjectDatabase.lookups = 0;
            byte[] first = Frame(2,10,true,true,23,2);
            h.HandleScarfMesh(null); h.HandleScarfMeshUplink(null,sender);
            h.hosting = h.IsClient = true; h.HandleScarfMeshUplink(null,sender);
            h.IsClient = false; h.HandleScarfMeshUplink(null,null);
            Check(s.scarfMeshReceived == 0 && h.broadcast.Count == 0, "role/null guards before decode");
            h.HandleScarfMeshUplink(first,new Peer { assignedSlot = 3 });
            h.HandleScarfMeshUplink(Frame(0,10,true,true,1,0),new Peer { assignedSlot = 0 });
            Check(s.scarfMeshRejected == 2 && h.broadcast.Count == 0 && s.scarfMeshReceived == 0 &&
                s.scarfMeshSeen.Count == 0 && s.scarfMeshViews.Count == 0, "wrong seat rejected without any relay");

            h.ghosts[2] = new GameObject("ghost far from origin");
            h.ghosts[2].transform.position = new Vector3(900,-500,75);
            h.remotePresentations[2] = new RemotePresentation { visible = true };
            h.canBroadcast = false; h.HandleScarfMeshUplink(first,sender); h.canBroadcast = true;
            var v = s.scarfMeshViews[2]; var scratch = v.pointScratch;
            Check(h.broadcast.Count == 1 && ReferenceEquals(h.broadcast[0],first) && s.scarfMeshSendNotConnected == 1 &&
                s.scarfMeshReceived == 1 && s.scarfMeshApplied == 1 && s.scarfMeshSeen[2] == 10, "apply and relay original packet");
            Check(v.root.name == "EtgmScarf_slot2" && v.root.transform.parent == null &&
                v.root.transform.position.x == 0 && v.root.transform.position.y == 0 && v.root.transform.position.z == 0,
                "unparented world-space view at origin");
            Check(v.filter.sharedMesh == v.mesh && v.filter.gameObject == v.root && v.renderer.gameObject == v.root &&
                v.renderer.sharedMaterial == mat && PickupObjectDatabase.lookups == 1 && v.root.layer == 23 &&
                v.renderer.enabled && v.mesh.bounds == 1 && v.mesh.normals == 1, "mesh renderer/material/layer");
            Check(v.mesh.points.Length == 20 && v.mesh.uv.Length == 20 && scratch.Length == 20 &&
                v.mesh.lastWrite == scratch && v.mesh.triangles.Length == 54, "20 world points / 54 indices");
            for (int i = 0; i < 20; i++) {
                VerifyPoint(v.mesh.points[i],i,2,"world-space display coordinate");
                Check(v.mesh.uv[i].x == 0 && v.mesh.uv[i].y == 0,"zero UV");
            }
            int[] offsets = { 0,2,1,2,3,1 };
            for (int n = 0; n < 54; n++) Check(v.mesh.triangles[n] == 2*(n/6) + offsets[n%6],"fixed topology");

            h.ApplyScarfVisibility(2,false); Check(!v.renderer.enabled,"presentation hides a visible source");
            h.ApplyScarfVisibility(2,true); Check(v.renderer.enabled,"presentation restores a visible source");
            h.HandleScarfMeshUplink(Frame(2,11,true,false,3,5),sender); h.ApplyScarfVisibility(2,true);
            Check(!v.renderer.enabled && !v.sourceVisible && v.root.layer == 3,"hidden source stays hidden");
            Check(s.scarfMeshViews[2] == v && v.pointScratch == scratch && v.mesh.lastWrite == scratch,
                "view scratch reused on subsequent frame");
            for (int i = 0; i < 20; i++) VerifyPoint(v.mesh.points[i],i,5,"new positions replace all 20 points");
            Check(v.mesh.bounds == 2 && v.mesh.normals == 2,"bounds/normals each applied frame");
            h.remotePresentations[2].visible = false;
            h.HandleScarfMeshUplink(Frame(2,12,true,true,3,5),sender);
            Check(v.sourceVisible && !v.renderer.enabled,"source visible, presentation hidden");
            h.remotePresentations[2].visible = true; h.ghosts.Remove(2);
            h.HandleScarfMeshUplink(Frame(2,13,true,true,3,5),sender);
            Check(!v.renderer.enabled,"no ghost suppresses presentation");

            byte[] absent = Frame(2,14,false,false,0,0);
            h.HandleScarfMeshUplink(absent,sender);
            Check(v.root.destroys == 1 && v.mesh.destroys == 1 && mat.destroys == 0 && !s.scarfMeshViews.ContainsKey(2) &&
                s.scarfMeshSeen.ContainsKey(2) && s.scarfMeshSeen[2] == 14 && s.scarfMeshAbsentApplied == 1,
                "absence destroys only the view and retains watermark");
            int relays = h.broadcast.Count;
            byte[] old = Frame(2,13,true,true,2,0);
            h.HandleScarfMeshUplink(old,sender); h.HandleScarfMeshUplink(absent,sender);
            Check(s.scarfMeshDuplicate == 2 && !s.scarfMeshViews.ContainsKey(2) && s.scarfMeshSeen[2] == 14 &&
                h.broadcast.Count == relays+2 && h.broadcast[relays] == old,
                "old/duplicate cannot resurrect; valid-sender uplinks still relay");
            h.ReleaseScarfMesh(2);
            Check(!s.scarfMeshSeen.ContainsKey(2),"slot release drops watermark");
            h.HandleScarfMeshUplink(Frame(2,1,true,true,1,9),sender);
            var restart = s.scarfMeshViews[2];
            Check(s.scarfMeshSeen[2] == 1 && restart != v && restart.pointScratch != scratch &&
                restart.mesh.triangles != v.mesh.triangles && restart.renderer.sharedMaterial == mat &&
                PickupObjectDatabase.lookups == 1, "slot sequence restarts with new view and cached material");

            var third = new Peer { assignedSlot = 3 };
            h.HandleScarfMeshUplink(Frame(3,UInt32.MaxValue,true,true,1,0),third);
            h.HandleScarfMeshUplink(Frame(3,1,true,true,2,1),third);
            var other = s.scarfMeshViews[3]; h.HandleScarfMeshUplink(Frame(3,UInt32.MaxValue,true,true,3,0),third);
            Check(other.pointScratch != restart.pointScratch && s.scarfMeshSeen[3] == 1 && other.root.layer == 2 &&
                s.scarfMeshSeen[2] == 1 && s.scarfMeshDuplicate == 3, "per-seat serial arithmetic and geometry");
            h.ReleaseScarfMesh(2);
            Check(restart.root.destroys == 1 && restart.mesh.destroys == 1 && other.root.destroys == 0 &&
                !s.scarfMeshSeen.ContainsKey(2) && s.scarfMeshSeen.ContainsKey(3),"slot release does not clear neighbours");
            h.HandleScarfMeshUplink(Frame(1,8,false,false,0,0),new Peer { assignedSlot = 1 });
            s.scarfMeshBroadcast.ShouldSend(50f,false);
            Check(!s.scarfMeshBroadcast.ShouldSend(50.1f,false),"idle armed before reset");
            s.scarfMeshNextSeq = 75; s.scarfMeshAt = 21f; h.ReleaseAllScarfMesh();
            Check(other.root.destroys == 1 && other.mesh.destroys == 1 && s.scarfMeshViews.Count == 0 &&
                s.scarfMeshSeen.Count == 0 && s.scarfMeshBroadcast.ShouldSend(50.1f,false) &&
                s.scarfMeshNextSeq == 75 && s.scarfMeshAt == 21f && s.scarfMeshMaterial == mat,
                "release-all clears views, absent-only slots and cadence, not sender/configuration");
            h.HandleScarfMeshUplink(Frame(1,9,false,false,0,0),new Peer { assignedSlot = 1 });
            h.ReleaseAllScarfMesh(); Check(s.scarfMeshSeen.Count == 0,"release-all empty-view path");

            var c = new EtgMultiplayerPlugin { IsClient = true, mySlot = 2 };
            var cs = c.scarfMeshDisplayState; c.HandleScarfMesh(first);
            Check(cs.scarfMeshOwnSlot == 1 && cs.scarfMeshReceived == 0 && cs.scarfMeshViews.Count == 0,"own downlink ignored");
            PickupObjectDatabase.template = null; byte[] missing = Frame(0,5,true,true,4,4);
            c.HandleScarfMesh(missing);
            Check(cs.scarfMeshViews.Count == 0 && cs.scarfMeshMissingMaterial == 1 && cs.scarfMeshSeen[0] == 5,
                "missing material: no substitute view");
            var mat2 = new Material { name = "template-2" };
            PickupObjectDatabase.template = new BlinkPassiveItem { ScarfPrefab = new ScarfAttachmentDoer { ScarfMaterial = mat2 } };
            c.HandleScarfMesh(missing); Check(cs.scarfMeshViews.Count == 0,"missing material cannot replay same sequence");
            c.HandleScarfMesh(Frame(0,6,true,true,4,6));
            Check(cs.scarfMeshViews[0].renderer.sharedMaterial == mat2 && s.scarfMeshMaterial == mat && !cs.scarfMeshViews[0].renderer.enabled &&
                c.broadcast.Count == 0 && c.upstream.Count == 0,"next downlink retries per-plugin template; never relays");
            c.ghosts[0] = new GameObject("host-without-presentation");
            c.HandleScarfMesh(Frame(0,7,true,true,4,7)); Check(!cs.scarfMeshViews[0].renderer.enabled,"no presentation stays hidden");
            c.remotePresentations[0] = new RemotePresentation { visible = true };
            c.HandleScarfMesh(Frame(0,8,true,true,4,8)); Check(cs.scarfMeshViews[0].renderer.enabled,"downlink can reveal presentation");
        }
        public static string[] VerifyScarf() {
            checks = 0; var packets = Capture(); Display();
            var values = new List<string>(); values.Add(checks.ToString());
            foreach (var packet in packets) values.Add(Convert.ToBase64String(packet));
            return values.ToArray();
        }
    }
}
'@
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    Get-ChildItem -File -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
function Run-Scarf([string[]]$productUnits) {
    $units = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in (@($wire,$cadence,$constants,$fixture) + $productUnits)) {
        Tree $unit
    })
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        'W1510_' + [Guid]::NewGuid().ToString('N'), $units, $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $compilation.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($stream.ToArray())
        $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('VerifyScarf').Invoke($null,$null)
    } finally { $stream.Dispose() }
}
$before = @(Run-Scarf @($oldSource))
$after = @(Run-Scarf @($source, $adapter))
if ($after.Count -ne 7 -or ($before -join '|') -cne ($after -join '|')) {
    throw 'Baseline and current captures differ (six complete packets, same assertions)'
}
"PASS baseline/current: $($after[0]) runtime checks each; six byte-identical capture packets; C#5, real wire + cadence"
$mutations = @(
    @('ownerSlot == 0 || ownerSlot != assignedSlot','ownerSlot == 0','wrong seat rejected without any relay'),
    @('view.sourceVisible && presentationVisible','view.sourceVisible || presentationVisible','presentation hides a visible source'),
    @('state.scarfMeshAbsentApplied++;','state.scarfMeshSeen.Remove(ownerSlot); state.scarfMeshAbsentApplied++;','absence destroys only the view and retains watermark'),
    @('state.scarfMeshSeen.Remove(ownerSlot);',';','slot release drops watermark'),
    @('view.pointScratch == null || view.pointScratch.Length != pointCount','pointCount > 0','view scratch reused on subsequent frame'),
    @('array[segment * 6 + 1] = index + 2;','array[segment * 6 + 1] = index + 1;','fixed topology')
)
foreach ($m in $mutations) {
    if ([regex]::Matches($source,[regex]::Escape($m[0])).Count -ne 1) { throw "Missing/ambiguous mutation: $($m[0])" }
    try {
        $null = Run-Scarf @($source.Replace($m[0],$m[1]),$adapter)
        throw "Mutation survived: $($m[0])"
    } catch {
        if ($_.Exception.GetBaseException().Message -cne $m[2]) { throw }
        "REJECTED: $($m[2])"
    }
}
"PASS W15-10: $($mutations.Count) negative controls; cache census/Unity stand-ins checked; native Unity/network not run."
