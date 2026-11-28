using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using EtgMultiplayer;
using UnityEngine;
using UObj = UnityEngine.Object;

// No game objects are instantiated through Unity. Read the installed type definitions in place;
// every sink below stands for a game API (or the transport broadcast), never a replay decision.
[AttributeUsage(AttributeTargets.Method)]
internal sealed class GameCallAttribute : Attribute { public GameCallAttribute(string method) { } }

internal static class PoofGameApi
{
    internal const string Stock = "VFX_Item_Spawn_Poof";
    internal static readonly Dictionary<UObj,string> Names = new Dictionary<UObj,string>(new ByReference());
    private sealed class ByReference : IEqualityComparer<UObj>
    {
        public bool Equals(UObj a, UObj b) { return ReferenceEquals(a,b); }
        public int GetHashCode(UObj obj) { return RuntimeHelpers.GetHashCode(obj); }
    }
    internal static readonly Dictionary<UObj,GameObject> Bodies = new Dictionary<UObj,GameObject>(new ByReference());
    internal static GameObject stock, spawned, despawned;
    internal static AIActor target;
    internal static HealthHaver health;
    internal static bool dead;
    internal static int loads, spawns, retires;
    internal static Vector3 at;
    internal static T Model<T>(string name) where T : UObj
    {
        T obj = (T)FormatterServices.GetUninitializedObject(typeof(T));
        Names.Add(obj,name); return obj;
    }
    [GameCall("System.Boolean UnityEngine.Object::op_Equality(UnityEngine.Object,UnityEngine.Object)")]
    internal static bool Eq(UObj a, UObj b) { return ReferenceEquals(a,b); }
    [GameCall("System.Boolean UnityEngine.Object::op_Inequality(UnityEngine.Object,UnityEngine.Object)")]
    internal static bool Ne(UObj a, UObj b) { return !ReferenceEquals(a,b); }
    [GameCall("System.String UnityEngine.Object::get_name()")]
    internal static string Name(UObj obj) { return Names[obj]; }
    [GameCall("UnityEngine.Transform UnityEngine.Component::get_transform()")]
    internal static Transform Transform(Component actor) { return null; }
    [GameCall("UnityEngine.Transform BraveBehaviour::get_transform()")]
    internal static Transform BraveTransform(BraveBehaviour actor) { return null; }
    [GameCall("UnityEngine.Transform UnityEngine.Transform::get_parent()")]
    internal static Transform Parent(Transform transform) { return null; }
    [GameCall("!!0 UnityEngine.Component::GetComponent<DraGunController>()")]
    internal static DraGunController Dragun(Component actor) { return null; }
    [GameCall("SpeculativeRigidbody BraveBehaviour::get_specRigidbody()")]
    internal static SpeculativeRigidbody Body(BraveBehaviour actor) { return Model<SpeculativeRigidbody>("body"); }
    [GameCall("UnityEngine.Vector2 GameActor::get_CenterPosition()")]
    internal static Vector2 Center(GameActor actor) { return new Vector2(3.5f, -8.25f); }
    [GameCall("HealthHaver BraveBehaviour::get_healthHaver()")]
    internal static HealthHaver Health(BraveBehaviour actor) { return health; }
    [GameCall("System.Boolean HealthHaver::get_IsDead()")]
    internal static bool IsDead(HealthHaver body) { return dead; }
    [GameCall("UnityEngine.GameObject UnityEngine.Component::get_gameObject()")]
    internal static GameObject GameObject(Component actor) { return Bodies[actor]; }
    [GameCall("UnityEngine.Object ResourceCache::Acquire(System.String)")]
    internal static UObj Acquire(string path) { loads++; return path == "Global VFX/" + Stock ? stock : null; }
    [GameCall("AIActor EnemyDatabase::GetOrLoadByGuid(System.String)")]
    internal static AIActor Prefab(string guid) { return guid == target.EnemyGuid ? target : null; }
    [GameCall("UnityEngine.GameObject SpawnManager::SpawnVFX(UnityEngine.GameObject,UnityEngine.Vector3,UnityEngine.Quaternion)")]
    internal static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    { spawns++; spawned = prefab; at = position; return prefab; }
    [GameCall("System.UInt32 AkSoundEngine::PostEvent(System.String,UnityEngine.GameObject)")]
    internal static uint Post(string evt, GameObject obj) { return 0; }
    [GameCall("!!0 UnityEngine.GameObject::GetComponent<AIActor>()")]
    internal static AIActor NoActor(GameObject obj) { throw new NotSupportedException("Unexpected clone path"); }
    [GameCall("!!0 UnityEngine.GameObject::GetComponentInChildren<AIActor>(System.Boolean)")]
    internal static AIActor NoChild(GameObject obj, bool inactive) { throw new NotSupportedException("Unexpected clone path"); }
    [GameCall("!!0 UnityEngine.GameObject::GetComponent<EtgMultiplayer.NetworkEnemyReplica>()")]
    internal static NetworkEnemyReplica NoReplica(GameObject obj) { throw new NotSupportedException("Unexpected clone path"); }
    [GameCall("System.Void UnityEngine.Object::Destroy(UnityEngine.Object)")]
    internal static void Destroy(UObj obj) { throw new NotSupportedException("Expected pooled despawn"); }
    [GameCall("System.Boolean SpawnManager::Despawn(UnityEngine.GameObject)")]
    internal static bool Despawn(GameObject obj) { retires++; despawned = obj; return true; }
    [GameCall("UnityEngine.Material UnityEngine.Renderer::get_sharedMaterial()")]
    internal static Material Shared(Renderer renderer) { throw new NotSupportedException("No boss parts on this enemy"); }
    [GameCall("System.Void UnityEngine.Renderer::set_sharedMaterial(UnityEngine.Material)")]
    internal static void SetShared(Renderer renderer, Material m) { throw new NotSupportedException("No boss parts on this enemy"); }
    [GameCall("System.Void UnityEngine.Renderer::set_enabled(System.Boolean)")]
    internal static void RendererEnabled(Renderer renderer, bool enabled) { throw new NotSupportedException("No laser on this enemy"); }
    [GameCall("System.Single UnityEngine.Time::get_unscaledTime()")]
    internal static float Time() { return 1f; }
    [GameCall("System.Int32 UnityEngine.Shader::PropertyToID(System.String)")]
    internal static int Property(string name) { return 1; }
}

// Record the exact per-peer datagram accepted by the adapter, after any version-specific fanout.
internal sealed class PoofTransport : ITransport, IReadySendBatch
{
    internal readonly Dictionary<int,byte[]> Sent = new Dictionary<int,byte[]>();
    internal int Batches;
    public void TrySendBatch(SteamSocketSend[] entries, int count)
    {
        Batches++;
        for (int i=0; i<count; i++) { var e = entries[i]; entries[i].Result = TrySend(e.Peer,e.Policy,e.Buffer,e.Offset,e.Count); }
    }
    public TransportState State { get { return TransportState.Connected; } }
    public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
    public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
    public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
    {
        byte[] copy = new byte[count];
        Buffer.BlockCopy(buffer,offset,copy,0,count);
        Sent.Add(peer.id,copy); // a second send for this event and seat fails
        return SendResult.Sent;
    }
    public void Close(PeerHandle peer, DisconnectReason reason) { }
    public void Dispose() { }
}

internal static class PoofEndpoints
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file = new AssemblyName(request.Name).Name + ".dll";
            foreach (string dir in new[] { args[0], args[1] }) {
                string path = Path.Combine(dir,file); if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        try { return Drive(args); }
        catch (Exception error) { Console.WriteLine(error); return 2; }
    }
    // Install AssemblyResolve before the CLR JITs anything referencing the plugin base type.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Drive(string[] args) { return EtgMultiplayerPlugin.TestEndpoint(args[2],args[3],args[4]); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int endpointFailures;
        private static void CheckEndpoint(bool ok, string name) { if (!ok) { endpointFailures++; Console.WriteLine("FAIL " + name); } }
        internal static int TestEndpoint(string phase, string scratch, string mode)
        {
            string side = phase.Substring(phase.Length-1);
            bool host = side == "A", legacyHost = mode == "legacy-A", twoSeats = mode == "legacy-C";
            bool legacyClient = mode == "legacy-B" || side == "C";
            bool mixed = legacyHost || legacyClient || twoSeats;
            int seatId = side == "C" ? 2 : 1, seats = twoSeats ? 2 : 1;
            // Skip Unity/BepInEx construction, not the tested plugin methods. Seed empty managed
            // ledgers needed by the actual old-ID cleanup, including unrelated boss visual maps.
            var p = (EtgMultiplayerPlugin)FormatterServices.GetUninitializedObject(typeof(EtgMultiplayerPlugin));
            foreach (FieldInfo field in typeof(EtgMultiplayerPlugin).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)) {
                Type t = field.FieldType;
                if (field.Name == "broadcastSends" || field.Name == "playerShotAcceptedRecipients")
                    field.SetValue(p,Array.CreateInstance(t.GetElementType(),MaxPeers));
                if (field.Name == "connectionProcessId") field.SetValue(p,Guid.NewGuid());
                if ((t.IsGenericType && t.Namespace == "System.Collections.Generic" && t.GetConstructor(Type.EmptyTypes) != null)
                    || t.Name == "Replay" || t == typeof(EnemyTransmogrifyTracker) || t == typeof(TombstoneLedger)
                    || field.Name == "originBindings" || field.Name == "spectrePhaseLedger")
                    field.SetValue(p, Activator.CreateInstance(t,true));
            }
            Instance = p; p.hosting = host; p.HasManualPeer = !host; p.sessionStarted = true;
            var transport = new PoofTransport(); p.activeTransport = transport;
            PeerHandle handle = new PeerHandle { id = seatId };
            p.hostFloorCounter = p.myFloor = 3; p.sessionEpoch = 1;
            p.wireSessionId = new Guid("9c473573-cdb9-4e76-8fb7-738c6cd69b13");
            p.participantId = new Guid(host ? 101 : seatId,0,0,new byte[8]);
            p.localIncarnationId = Guid.NewGuid(); p.admissionAttemptId = p.participantId;
            // Setup an already-known matching content table and an existing seat. Do not set either
            // side's poof capability: the product must negotiate it from real Hello/assignment bytes.
            p.contentFingerprint = 123; p.contentFingerprintReady = p.contentGateReadyLogged = true;
            p.pickupWireMap = new CompatPickupWireMap(); p.teamEntryCommitted = true;
            if (host) {
                for (int id=1; id<=seats; id++) {
                    var remote = new PeerHandle { id = id };
                    byte[] hello = File.ReadAllBytes(Path.Combine(scratch,"hello-"+id));
                    p.peers.Add(remote,new Peer { handle = remote, assignedSlot = id, admissionAttempt = ReadParticipantId(hello,ContentManifest.HelloAttemptOffset) });
                    p.HandleParticipantHello(hello,remote);
                    byte[] reply = transport.Sent[id];
                    if (!TeamEntryWire.Valid(reply,ProtocolRevision) || reply[5] != id) throw new Exception("Seat not admitted: " + id);
                    Console.WriteLine("seat={0} Hello[7]={1} assignment[47]={2}",id,hello[7],reply[47]);
                    if (twoSeats) CheckEndpoint(((hello[7] & 4) != 0) == (id == 1) && reply[47] == (id == 1 ? 1 : 0),
                        "seat " + id + " negotiated its own poof capability");
                    else if (mixed) CheckEndpoint(reply[47] == 0, "no stable poof on mixed connection");
                    File.WriteAllBytes(Path.Combine(scratch,"assign-"+id),reply);
                }
            } else {
                p.manualPeer = handle;
                if (phase.StartsWith("hello-",StringComparison.Ordinal)) {
                    p.TickParticipantHello(1f);
                    File.WriteAllBytes(Path.Combine(scratch,"hello-"+seatId),transport.Sent[seatId]);
                    Console.WriteLine("ENDPOINT " + phase + " complete"); return 0;
                }
                byte[] reply = File.ReadAllBytes(Path.Combine(scratch,"assign-"+seatId));
                // Refresh an existing seat in this session; no first-load or recovery replay is in scope.
                p.mySlot = (byte)seatId; p.localOriginBinding = BitConverter.ToUInt32(reply,40);
                p.HandlePacket(reply,handle);
                if (!p.peers.ContainsKey(handle) || !p.peers[handle].checkpointDeflate) throw new Exception("Assignment not consumed");
            }
            PoofGameApi.stock = PoofGameApi.Model<GameObject>(PoofGameApi.Stock);
            PoofGameApi.target = PoofGameApi.Model<AIActor>("Chicken");
            PoofGameApi.target.EnemyGuid = "chicken-guid"; PoofGameApi.target.ActorName = "Chicken";
            PoofGameApi.health = PoofGameApi.Model<HealthHaver>("health");
            string[] cases = { "key96", "key97", "key128", "unknown", "unknown97", "stock", "bare-key", "bare-stock", "stock-alias" };
            // Both releases can produce and consume a genuine stock effect. In a mixed pair also
            // exercise a normally authored custom effect, without fabricating bytes or lookup paths.
            if (legacyHost) cases = new[] { "custom", "same-label", "stock", "stock-twin" };
            if (legacyClient || twoSeats) cases = new[] { "key96", "key97", "stock", "stock-alias" };
            string originalStockToken = null;
            for (int i = 0; i < cases.Length; i++) {
                string label = cases[i];
                int length = label == "key96" ? 96 : label == "key128" ? 128 : label == "key97" || label == "unknown97" ? 97 : 20;
                bool unknown = label == "unknown" || label == "unknown97";
                string key = label == "same-label" ? "fixture:confetti" : "mod:" + new string((char)('a'+i), length-4);
                // An ordinary C384 asset label and a candidate's local registration can coincide.
                string localName = host && label == "same-label" ? key : side + "-local-" + label;
                GameObject local = PoofGameApi.Model<GameObject>(localName);
                bool stock = label == "stock" || label == "stock-alias", bare = label.StartsWith("bare-",StringComparison.Ordinal);
#if HAS_VISUAL_REGISTRY
                if (host && label == "stock-alias" && !CompatApi.RegisterVisualAsset(key,PoofGameApi.stock)) throw new Exception("Cannot alias stock");
                if (!stock && label != "bare-stock" && (host || !unknown))
                    if (!CompatApi.RegisterVisualAsset(key, local)) throw new Exception("Cannot seed registry: " + label);
#else
                if (!mixed && label != "stock" && label != "bare-stock") { Console.WriteLine("N/A no registration API: " + label); continue; }
#endif
                bool legacyStockTwin = legacyHost && label == "stock-twin";
                GameObject effect = legacyStockTwin ? PoofGameApi.Model<GameObject>(PoofGameApi.Stock) : stock ? PoofGameApi.stock : bare ? PoofGameApi.Model<GameObject>(label == "bare-key" ? key : PoofGameApi.Stock) : local;
                int oldId = 100+i, newId = 200+i;
                string packetFile = Path.Combine(scratch,label + "-" + seatId);
                AIActor old = PoofGameApi.Model<AIActor>(side + "-original"); old.ActorName = "Original";
                p.enemyStates.Add(oldId,new EnemyState { actor = old, guid = "old-guid" });
                if (host) {
                    transport.Sent.Clear(); transport.Batches = 0;
                    PoofGameApi.dead = false;
                    var capture = new EnemyTransmogrifyCapture();
                    if (!EnemyTransmogrifyPrefix(old,PoofGameApi.target,effect,ref capture) || !capture.active) throw new Exception("Host did not capture " + label);
                    NoteTransmogrifySpawnedEnemy(newId,PoofGameApi.target.EnemyGuid);
                    PoofGameApi.dead = true; // native transformation retired the old actor during the hook
                    EnemyTransmogrifyPostfix(old,capture);
                    EnemyTransmogrifyFinalizer(capture,null);
                    Console.WriteLine(label + " source=" + PoofGameApi.Name(effect) + " recipients=" + transport.Sent.Count + " batches=" + transport.Batches);
                    CheckEndpoint(transport.Sent.Count == seats,label + " missing transform broadcast");
                    if (twoSeats) CheckEndpoint(transport.Batches == 1,label + " one batch for both seats");
                    foreach (var packet in transport.Sent) File.WriteAllBytes(Path.Combine(scratch,label + "-" + packet.Key),packet.Value);
                } else {
                    if (!File.Exists(packetFile)) { Console.WriteLine(label + " NO_PACKET; client calls not compared"); continue; }
                    byte[] bytes = File.ReadAllBytes(packetFile); WireEnvelope envelope; string error;
                    if (!EnvelopeCodec.TryRead(bytes,bytes.Length,out envelope,out error) || envelope.Scope != WireProtocol.ScopeFloor || envelope.Floor != 3) throw new Exception("World envelope: " + error);
                    byte[] inner = new byte[envelope.InnerLength]; Buffer.BlockCopy(bytes,envelope.InnerOffset,inner,0,inner.Length);
                    EnemyTransmogrifyFrame frame;
                    if (inner[4] != 0x1F || !EnemyTransmogrifyWire.TryRead(inner,ProtocolRevision,out frame)) throw new Exception("Not 0x1F");
                    CheckEndpoint(frame.EntityId == oldId && frame.HasNewEntityId && frame.NewEntityId == newId && frame.NewGuid == PoofGameApi.target.EnemyGuid,label + " enemy identity");
                    if (twoSeats) CheckEndpoint(frame.Sequence == (uint)i + 1 && frame.PosX == 3.5f && frame.PosY == -8.25f
                        && envelope.WireSessionId == p.wireSessionId && envelope.SessionEpoch == p.sessionEpoch
                        && ((inner[5] & 8) != 0) == (side == "B" && !stock), label + " same event; per-seat flags");
                    bool digest = length > 96;
                    if (legacyHost && stock) originalStockToken = frame.VfxName;
                    if (legacyStockTwin) CheckEndpoint(originalStockToken == PoofGameApi.Stock && frame.VfxName == originalStockToken,
                        "legacy stock token cannot distinguish two host objects");
                    else if (legacyHost && !stock) CheckEndpoint(System.Text.Encoding.ASCII.GetString(inner,25+inner[6],inner[24]) == (label == "same-label" ? key : "A-local-" + label), label + " frozen host name");
                    else if (legacyClient && !stock) CheckEndpoint(!frame.HasVfx, label + " optional VFX omitted for C384");
                    else CheckEndpoint(bare ? !frame.HasVfx : frame.HasVfx && (digest ? frame.VfxName.Length == 17 && frame.VfxName[0] == '#' : frame.VfxName == (stock ? PoofGameApi.Stock : key)),label + " wire token");
                    AIActor replacement = PoofGameApi.Model<AIActor>("B-existing-replacement");
                    p.enemyStates.Add(newId,new EnemyState { actor = replacement, guid = frame.NewGuid }); // birth already arrived
                    GameObject oldBody = PoofGameApi.Model<GameObject>("B-old-body");
                    PoofGameApi.Bodies.Add(old, oldBody);
                    PoofGameApi.Bodies.Add(replacement, PoofGameApi.Model<GameObject>("B-replacement-body"));
                    PoofGameApi.despawned = null;
                    PoofGameApi.spawns = PoofGameApi.loads = PoofGameApi.retires = 0; PoofGameApi.spawned = null;
                    p.HandleEnemyTransmogrify(inner);
                    GameObject expected = stock || legacyStockTwin ? PoofGameApi.stock : legacyHost || legacyClient || bare || unknown ? null : local;
                    Console.WriteLine("{0} flags=0x{7:X2} tokenBytes={1} SpawnVFX={2}:{3} loads={4} Despawn={5} replacement={6}",label,inner[24],PoofGameApi.spawns,
                        ReferenceEquals(PoofGameApi.spawned,null) ? "none" : PoofGameApi.Name(PoofGameApi.spawned),PoofGameApi.loads,PoofGameApi.retires,replacement.IsTransmogrified, inner[5]);
                    CheckEndpoint(PoofGameApi.spawns == (ReferenceEquals(expected,null) ? 0 : 1) && ReferenceEquals(PoofGameApi.spawned,expected)
                        && (ReferenceEquals(expected,null) || (PoofGameApi.at.x == 3.5f && PoofGameApi.at.y == -8.25f)),label + " local SpawnVFX");
                    CheckEndpoint(PoofGameApi.loads == (stock || legacyStockTwin ? 1 : 0),label + " ResourceCache calls");
                    CheckEndpoint(replacement.IsTransmogrified && ReferenceEquals(p.enemyStates[newId].actor,replacement)
                        && !p.enemyStates.ContainsKey(oldId) && p.IsEnemyTombstoned(oldId) && PoofGameApi.retires == 1 && ReferenceEquals(PoofGameApi.despawned,oldBody),label + " replacement and old retirement");
                }
            }
            Console.WriteLine("ENDPOINT " + side + " complete failures=" + endpointFailures);
            return endpointFailures == 0 ? 0 : 1;
        }
    }
}
