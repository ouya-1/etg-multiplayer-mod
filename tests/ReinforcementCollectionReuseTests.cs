using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using Dungeonator;
using UnityEngine;

// Offline, ordinary single-main-thread model only. The runner supplies complete
// product methods/fields and the full real reinforcement wire, not copies of the
// business logic. These fakes expose only native presentation/room/resource,
// Unity clock, peer RTT, enemy resource and transport boundaries. Environment's
// monotonic millisecond clock remains real. No native, Steam, pixel or GC claim.
namespace UnityEngine
{
    public class Object
    {
        public static int Instantiations, Destructions;
        public static Object Instantiate(Object original)
        {
            GameObject template = (GameObject)original;
            GameObject effect = new GameObject(template.ResourceName);
            Instantiations++;
            return effect;
        }
        public static void Destroy(Object value)
        {
            GameObject effect = (GameObject)value;
            effect.activeInHierarchy = false;
            Destructions++;
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public sealed class Transform
    {
        public Transform parent;
        public Vector3 position, localScale = new Vector3(1, 1, 1);
    }
    public sealed class GameObject : Object
    {
        public readonly string ResourceName;
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        public readonly tk2dSpriteAnimator Animator;
        public GameObject(string resourceName)
        {
            ResourceName = resourceName;
            Animator = new tk2dSpriteAnimator(this);
        }
        public T GetComponent<T>() where T : class { return Animator as T; }
    }
    public static class Time
    {
        public static int frameCount;
        public static float unscaledTime, timeScale = 1;
    }
}
namespace Dungeonator
{
    public struct IntVector2 { public int x, y; }
    public sealed class RoomArea { public IntVector2 basePosition; }
    public sealed class RoomHandler
    {
        public readonly RoomArea area = new RoomArea();
        public readonly Transform hierarchyParent = new Transform();
    }
}
public sealed class tk2dSpriteAnimationClip
{
    public float fps = 16;
    public object[] frames = new object[160];
}
public sealed class tk2dBaseSprite
{
    public readonly GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public float HeightOffGround;
    public int DepthUpdates;
    public tk2dBaseSprite(GameObject owner) { gameObject = owner; }
    public void UpdateZDepth() { DepthUpdates++; }
}
public sealed class tk2dSpriteAnimator
{
    public static bool g_Paused;
    public readonly GameObject gameObject;
    public readonly tk2dBaseSprite Sprite;
    public tk2dSpriteAnimationClip DefaultClip = new tk2dSpriteAnimationClip();
    public tk2dSpriteAnimationClip CurrentClip;
    public float clipTime, ClipFps, LastPlayFps;
    public bool Paused, enabled = true, ignoreTimeScale, deferNextStartClip;
    public int LastFrame, Plays;
    public tk2dSpriteAnimator(GameObject owner)
    {
        gameObject = owner; Sprite = new tk2dBaseSprite(owner);
    }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool loop)
    {
        CurrentClip = clip; LastPlayFps = fps; Plays++;
    }
    public void SetFrame(int frame, bool trigger) { LastFrame = frame; }
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public sealed class PlayerController { public RoomHandler CurrentRoom; }
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public static class ResourceCache
{
    public static readonly List<string> Requests = new List<string>();
    public static UnityEngine.Object Acquire(string name)
    {
        Requests.Add(name); return new GameObject(name);
    }
}
public sealed class AIActor
{
    public enum ReinforceType { None, FullVfx }
    public ReinforceType reinforceType;
    public string OverrideSpawnReticleAudio, OverrideSpawnAppearAudio;
}
namespace EtgMultiplayer
{
    // Only the external authored-audio frame fields read by the actual method.
    public static class AuthoredAudioDeliveryWire
    {
        public const byte Event = 1;
        public sealed class Frame
        {
            public byte Kind, Site;
            public string Guid, Name;
            public ulong CaptureSequence;
            public uint CreatedMs;
        }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { public int rttMs; }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private int manualPeer;
        private bool IsClient, hosting, sessionStarted;
        private int hostFloorCounter;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly AIActor prefab = new AIActor { reinforceType = AIActor.ReinforceType.FullVfx };
        public readonly List<byte[]> Packets = new List<byte[]>();
        public Action<byte[]> PacketObserver;
        private void BroadcastWorldPacket(byte[] packet)
        {
            Packets.Add(packet);
            if (PacketObserver != null) PacketObserver(packet);
        }
        private AIActor ResolveEnemyResourcePrefab(string guid) { return guid == "enemy" ? prefab : null; }
        public static EtgMultiplayerPlugin Host()
        {
            return new EtgMultiplayerPlugin { hosting = true, sessionStarted = true, hostFloorCounter = 1 };
        }
        public static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = true };
            plugin.peers.Add(plugin.manualPeer, new Peer { rttMs = 0 });
            return plugin;
        }
        public GameObject AddSource(ulong sequence, byte kind)
        {
            GameObject effect = new GameObject("native-source");
            effect.transform.position = new Vector3(sequence, 2, 3);
            effect.transform.localScale = new Vector3(2, 3, 4);
            effect.Animator.clipTime = 4;
            effect.Animator.Sprite.HeightOffGround = 1.25f;
            reinforcementSources.Add(sequence, new ReinforcementVfxSource {
                sprite = effect.Animator.Sprite, animator = effect.Animator,
                record = new ReinforcementVfxWire.Record { AudioSequence = sequence,
                    Enemy = 7, Kind = kind, RoomX = 10, RoomY = 20 } });
            return effect;
        }
        public void Tick() { TickReinforcementVfx(); }
        public void Receive(byte[] packet) { HandleReinforcementVfx(packet); }
        public void Apply() { ApplyReinforcementVfx(); }
        // Invoke the existing cleanup entry, without modelling other network/floor code.
        public void NetworkFloorCleanup() { ClearReinforcementVfx(); }
        public int Audio(AuthoredAudioDeliveryWire.Frame frame) { return ReinforcementAudioDisposition(frame); }
        public ReinforcementVfxWire.Snapshot Current { get { return reinforcementReceiver.Current; } }
        public int SourceCount { get { return reinforcementSources.Count; } }
        public int ViewCount { get { return reinforcementViews.Count; } }
        public tk2dSpriteAnimator Animator(ulong sequence) { return reinforcementViews[sequence].animator; }
        public uint LocalMs { get { return reinforcementSnapshotLocalMs; } }
        public float Arrived { get { return reinforcementSnapshotArrived; } }
        public bool Seeded { get { return reinforcementClockSeeded; } }
        public double Offset { get { return reinforcementClockOffset; } }
        public float Age { get { return reinforcementSnapshotAge; } }
        public void ConfigureHost(bool active, bool started, int floor)
        {
            hosting = active; sessionStarted = started; hostFloorCounter = floor;
        }
        public void SetSnapshotSequence(uint sequence) { reinforcementSnapshotSequence = sequence; }
        public void CaptureForCleanup(AIActor actor) { reinforcementAudioCaptures.Add(actor, 99); }
        public int CaptureCount { get { return reinforcementAudioCaptures.Count; } }
    }
}
public static class ReinforcementCollectionReuseTests
{
    private static int checks;
    private const string MissingReuse = "MISSING_REUSE: reinforcementSnapshotRecords";
    private static readonly string[] ScratchNames = {
        "reinforcementSnapshotRecords", "reinforcementEndedSources",
        "reinforcementLiveSequences", "reinforcementViewKeys" };
    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) throw new Exception(label);
    }
    private static object Scratch(EtgMultiplayerPlugin plugin, string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(plugin);
    }
    private static ReinforcementVfxWire.Snapshot Decode(byte[] packet)
    {
        ReinforcementVfxWire.Snapshot snapshot; int start;
        Check(ReinforcementVfxWire.TryRead(packet, WireProtocol.Revision, out snapshot, out start), "actual packet parses");
        return snapshot;
    }
    private static byte[] TickPacket(EtgMultiplayerPlugin host)
    {
        int before = host.Packets.Count;
        Time.frameCount++; host.Tick();
        Check(host.Packets.Count == before + 1, "one packet per ordinary frame including empty");
        return host.Packets[before];
    }
    private static byte[] Packet(uint sequence, uint ms, float rate, params ReinforcementVfxWire.Record[] records)
    {
        return ReinforcementVfxWire.Encode(new ReinforcementVfxWire.Snapshot {
            Sequence = sequence, HostMs = ms, TimeScale = rate, ScaledTime = 10, Records = records }, 0, WireProtocol.Revision);
    }
    private static AuthoredAudioDeliveryWire.Frame AudioFrame(ulong sequence, uint created)
    {
        return new AuthoredAudioDeliveryWire.Frame { Kind = AuthoredAudioDeliveryWire.Event,
            Site = 3, Guid = "enemy", Name = "Play_ENM_spawn_reticle_01",
            CaptureSequence = sequence, CreatedMs = created };
    }
    private static void RunBehaviorCases()
    {
        Time.frameCount = 0; Time.unscaledTime = 100; Time.timeScale = 1;
        BraveTime.ScaledTimeSinceStartup = 10;
        tk2dSpriteAnimator.g_Paused = false;
        RoomHandler room = new RoomHandler(); room.area.basePosition = new IntVector2 { x = 10, y = 20 };
        GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = room };
        EtgMultiplayerPlugin host = EtgMultiplayerPlugin.Host(), client = EtgMultiplayerPlugin.Client();
        byte[] empty = TickPacket(host);
        ReinforcementVfxWire.Snapshot emptySnapshot = Decode(empty);
        Check(empty.Length == ReinforcementVfxWire.HeaderSize && emptySnapshot.Records.Length == 0, "initial empty remains real packet");
        Check(emptySnapshot.Sequence == 1 && emptySnapshot.ScaledTime == 10 && emptySnapshot.TimeScale == 1, "empty header retains sequence/time");
        host.Tick(); Check(host.Packets.Count == 1, "same Unity frame host gate");
        client.Receive(empty); client.Apply();
        Check(client.Current.Records.Length == 0 && client.Seeded, "empty seeds clock and becomes current");
        Check(client.Audio(AudioFrame(999, unchecked(emptySnapshot.HostMs - 1))) == 2, "empty audio HostMs forward retires absent event");
        Check(client.Audio(AudioFrame(999, emptySnapshot.HostMs)) == -1, "empty equal HostMs waits");
        Check(client.Audio(AudioFrame(999, unchecked(emptySnapshot.HostMs + 1))) == -1, "empty audio HostMs backward waits");
        GameObject source = host.AddSource(11, 0);
        byte[] active = TickPacket(host);
        ReinforcementVfxWire.Record record = Decode(active).Records[0];
        Check(record.AudioSequence == 11 && record.Phase == 4 && record.Fps == 16 && record.Frames == 160, "host samples actual animator");
        Check(record.X == 11 && record.Y == 2 && record.Z == 3 && record.Height == 1.25f
            && record.ScaleX == 2 && record.ScaleY == 3 && record.ScaleZ == 4, "source transform resource semantics");
        Check(!record.Paused && Decode(active).Sequence == 2, "active header sequence and pause");
        int instantiated = UnityEngine.Object.Instantiations;
        client.Receive(active); client.Tick();
        tk2dSpriteAnimator animator = client.Animator(11);
        Check(client.ViewCount == 1 && UnityEngine.Object.Instantiations == instantiated + 1, "active creates one view");
        Check(ResourceCache.Requests[ResourceCache.Requests.Count - 1] == "Global VFX/VFX_SpawnEnemy_Reticle"
            && animator.gameObject.transform.parent == room.hierarchyParent, "reticle resource and room parent retained");
        Check(animator.Sprite.transform.position.x == 11 && animator.Sprite.HeightOffGround == 1.25f
            && animator.ignoreTimeScale && animator.deferNextStartClip && animator.LastPlayFps == 16, "native presentation settings retained");
        ReinforcementVfxWire.Snapshot retained = client.Current;
        float phase = animator.clipTime;
        Time.unscaledTime += 0.25f; client.Tick();
        Check(object.ReferenceEquals(retained, client.Current) && object.ReferenceEquals(animator, client.Animator(11))
            && animator.clipTime > phase, "apply without new packets advances phase with unchanged Current/view");
        uint localMs = client.LocalMs; float arrived = client.Arrived;
        client.Receive(active); client.Apply();
        Check(object.ReferenceEquals(retained, client.Current) && client.LocalMs == localMs && client.Arrived == arrived
            && UnityEngine.Object.Instantiations == instantiated + 1, "repeated snapshot rejected without reseeding/recreating");
        AuthoredAudioDeliveryWire.Frame voice = AudioFrame(11, retained.HostMs);
        Check(client.Audio(voice) == 1 && client.Audio(voice) == 1, "active unique capture voice is ready, classification does not create another voice");
        Check(UnityEngine.Object.Instantiations == instantiated + 1, "audio disposition does not instantiate");
        Check(client.Audio(AudioFrame(12, unchecked(retained.HostMs - 1))) == 2, "different capture not matched to active voice");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = null;
        Check(client.Audio(voice) == -1, "active audio waits without room");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler();
        Check(client.Audio(voice) == 2, "active audio retires outside source room");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
        voice.Site = 2; Check(client.Audio(voice) == 0, "unrelated audio site untouched"); voice.Site = 3;
        source.activeInHierarchy = false;
        byte[] firstEndedEmpty = TickPacket(host);
        Check(host.SourceCount == 0 && Decode(firstEndedEmpty).Records.Length == 0, "ended removed and sends empty");
        // Drop this packet in the transport model; current view remains until next empty.
        client.Apply(); Check(client.ViewCount == 1, "missed first empty retains current view");
        byte[] nextEmpty = TickPacket(host);
        Check(Decode(nextEmpty).Sequence == 4, "subsequent empty remains per-frame sequenced");
        int destroyed = UnityEngine.Object.Destructions;
        client.Receive(nextEmpty); client.Apply();
        Check(client.ViewCount == 0 && UnityEngine.Object.Destructions == destroyed + 1, "next empty clears missed-end view");
        Check(client.Audio(AudioFrame(11, unchecked(client.Current.HostMs - 1))) == 2, "empty retains audio absence retirement function");
        GameObject second = host.AddSource(22, 1); second.Animator.Paused = true;
        byte[] activeAgain = TickPacket(host); client.Receive(activeAgain); client.Apply();
        Check(host.SourceCount == 1 && client.ViewCount == 1 && client.Current.Records[0].AudioSequence == 22, "empty active ended empty active has no stale records");
        tk2dSpriteAnimator secondAnimator = client.Animator(22);
        Check(ResourceCache.Requests[ResourceCache.Requests.Count - 1] == "Global VFX/VFX_Bullet_Spawn", "appear resource retained");
        float pausedPhase = secondAnimator.clipTime;
        Time.unscaledTime += 0.5f; client.Apply();
        Check(secondAnimator.Paused && secondAnimator.clipTime == pausedPhase && secondAnimator.LastPlayFps == 16, "paused phase/rate retained");
        record.Paused = false; record.Phase = 159;
        client.Receive(Packet(6, unchecked((uint)Environment.TickCount), 0, record)); client.Apply();
        Check(client.Animator(11).Paused && client.Animator(11).clipTime == 159, "zero time scale freezes phase");
        record.Phase = 160;
        client.Receive(Packet(7, unchecked((uint)Environment.TickCount), 1, record)); client.Apply();
        Check(client.Audio(AudioFrame(11, client.Current.HostMs)) == 2, "exact phase expiry retires audio");
        byte[] bad = (byte[])nextEmpty.Clone(); bad[4] = 0;
        retained = client.Current; client.Receive(bad);
        Check(object.ReferenceEquals(retained, client.Current), "invalid packet leaves Current intact");
        EtgMultiplayerPlugin clockClient = EtgMultiplayerPlugin.Client();
        Check(clockClient.Audio(AudioFrame(11, 0)) == -1, "audio waits before snapshot/clock");
        clockClient.Receive(Packet(1, unchecked((uint)Environment.TickCount - 100), 1, record));
        Check(!clockClient.Seeded, "Handle alone does not seed clock");
        clockClient.Apply();
        Check(clockClient.Offset == unchecked((int)(clockClient.LocalMs - clockClient.Current.HostMs))
            && clockClient.Age == 0, "zero RTT clock seed formula retained");
        double oldOffset = clockClient.Offset;
        clockClient.Receive(Packet(2, unchecked((uint)Environment.TickCount), 1, record));
        Check(clockClient.Offset < oldOffset, "later smaller offset adjusts seeded clock");
        host.SetSnapshotSequence(uint.MaxValue);
        Check(Decode(TickPacket(host)).Sequence == 1, "host sequence zero still skipped");
        int count = host.Packets.Count;
        host.ConfigureHost(false, true, 1); Time.frameCount++; host.Tick();
        host.ConfigureHost(true, false, 1); Time.frameCount++; host.Tick();
        host.ConfigureHost(true, true, 0); Time.frameCount++; host.Tick();
        Check(host.Packets.Count == count, "existing host session/floor gates preserved");
        host.CaptureForCleanup(new AIActor()); host.NetworkFloorCleanup(); client.NetworkFloorCleanup();
        Check(host.SourceCount == 0 && host.CaptureCount == 0 && client.ViewCount == 0
            && client.Current == null && !client.Seeded, "existing network/floor cleanup resets resources and receiver");
        host.ConfigureHost(true, true, 1); host.Tick();
        Check(host.Packets.Count == count + 1, "cleanup resets same-frame gate");
    }
    private static void AssertScratchEmpty(EtgMultiplayerPlugin plugin)
    {
        List<ReinforcementVfxWire.Record> records = (List<ReinforcementVfxWire.Record>)Scratch(plugin, ScratchNames[0]);
        List<ulong> ended = (List<ulong>)Scratch(plugin, ScratchNames[1]);
        HashSet<ulong> live = (HashSet<ulong>)Scratch(plugin, ScratchNames[2]);
        List<ulong> keys = (List<ulong>)Scratch(plugin, ScratchNames[3]);
        Check(records.Count == 0 && ended.Count == 0 && live.Count == 0 && keys.Count == 0, "scratch cleared after return");
        FieldInfo items = records.GetType().GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(items != null, "Framework List backing array available");
        foreach (ReinforcementVfxWire.Record record in (ReinforcementVfxWire.Record[])items.GetValue(records))
            Check(record.Equals(default(ReinforcementVfxWire.Record)), "cleared record storage holds no stale payload");
        foreach (List<ulong> list in new List<ulong>[] { ended, keys })
            foreach (ulong sequence in (ulong[])list.GetType().GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(list))
                Check(sequence == 0, "cleared key storage holds no stale identity");
    }
    private static void RunReuseCases()
    {
        EtgMultiplayerPlugin host = EtgMultiplayerPlugin.Host(), client = EtgMultiplayerPlugin.Client();
        EtgMultiplayerPlugin other = EtgMultiplayerPlugin.Host();
        object[] hostFields = new object[4], clientFields = new object[4];
        for (int index = 0; index < ScratchNames.Length; index++)
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(ScratchNames[index], BindingFlags.Instance | BindingFlags.NonPublic);
            Check(field != null, index == 0 ? MissingReuse : "MISSING_REUSE: " + ScratchNames[index]);
            Check(!field.IsStatic && field.IsInitOnly, "scratch is readonly plugin instance field");
            hostFields[index] = field.GetValue(host); clientFields[index] = field.GetValue(client);
            Check(!object.ReferenceEquals(hostFields[index], field.GetValue(other))
                && !object.ReferenceEquals(hostFields[index], clientFields[index]), "no cross-plugin scratch references");
        }
        // Seed stale storage at the fixture boundary, never re-enter a product method.
        ((List<ReinforcementVfxWire.Record>)hostFields[0]).Add(new ReinforcementVfxWire.Record { AudioSequence = 999 });
        ((List<ulong>)hostFields[1]).Add(77);
        host.AddSource(77, 0);
        byte[] active = TickPacket(host);
        Check(Decode(active).Records.Length == 1 && host.SourceCount == 1, "host clears collectors before use");
        AssertScratchEmpty(host);
        ((HashSet<ulong>)clientFields[2]).Add(77);
        ((List<ulong>)clientFields[3]).Add(999);
        client.Receive(active); client.Apply(); AssertScratchEmpty(client);
        client.Receive(TickPacket(EtgMultiplayerPlugin.Host())); // This sequence is older; remains unchanged.
        client.Apply(); AssertScratchEmpty(client);
        client.Receive(Packet(20, unchecked((uint)Environment.TickCount), 1)); client.Apply();
        Check(client.ViewCount == 0, "client clears stale live/key scratch before empty retirement");
        AssertScratchEmpty(client);
        // During a fake synchronous transport send, alter a collector value (no
        // nested product call). The second chunk must use the independent actual
        // source records.ToArray snapshot rather than the reused collector.
        EtgMultiplayerPlugin chunkHost = EtgMultiplayerPlugin.Host();
        for (int index = 0; index <= ReinforcementVfxWire.MaxRecords; index++) chunkHost.AddSource((ulong)(100 + index), 0);
        List<ReinforcementVfxWire.Record> collector = (List<ReinforcementVfxWire.Record>)Scratch(chunkHost, ScratchNames[0]);
        ReinforcementVfxWire.Record[] savedArray = null;
        chunkHost.PacketObserver = delegate(byte[] packet) {
            if (chunkHost.Packets.Count != 1) return;
            savedArray = collector.ToArray();
            ReinforcementVfxWire.Record changed = collector[ReinforcementVfxWire.MaxRecords]; changed.X = -1234;
            collector[ReinforcementVfxWire.MaxRecords] = changed;
        };
        Time.frameCount++; chunkHost.Tick(); chunkHost.PacketObserver = null;
        Check(chunkHost.Packets.Count == 2, "existing chunk packet cadence retained");
        ReinforcementVfxWire.Snapshot tail = Decode(chunkHost.Packets[1]);
        Check(tail.Records[0].X == 100 + ReinforcementVfxWire.MaxRecords && savedArray[ReinforcementVfxWire.MaxRecords].X == tail.Records[0].X,
            "actual sourceRecordArray independent from reused collector");
        AssertScratchEmpty(chunkHost);
        byte[] retainedPacket = chunkHost.Packets[1];
        chunkHost.NetworkFloorCleanup(); TickPacket(chunkHost);
        Check(Decode(retainedPacket).Records[0].X == tail.Records[0].X && savedArray[0].AudioSequence == 100,
            "subsequent collector reuse cannot mutate retained array/wire bytes");
        foreach (EtgMultiplayerPlugin plugin in new EtgMultiplayerPlugin[] { host, client })
        {
            ((List<ReinforcementVfxWire.Record>)Scratch(plugin, ScratchNames[0])).Add(new ReinforcementVfxWire.Record { AudioSequence = 888 });
            ((List<ulong>)Scratch(plugin, ScratchNames[1])).Add(888);
            ((HashSet<ulong>)Scratch(plugin, ScratchNames[2])).Add(888);
            ((List<ulong>)Scratch(plugin, ScratchNames[3])).Add(888);
            plugin.NetworkFloorCleanup(); AssertScratchEmpty(plugin);
        }
        TickPacket(host); client.Receive(Packet(30, unchecked((uint)Environment.TickCount), 1)); client.Apply();
        for (int index = 0; index < ScratchNames.Length; index++)
            Check(object.ReferenceEquals(hostFields[index], Scratch(host, ScratchNames[index]))
                && object.ReferenceEquals(clientFields[index], Scratch(client, ScratchNames[index])), "same field instances across calls and cleanup");
        AssertScratchEmpty(host); AssertScratchEmpty(client); AssertScratchEmpty(other);
        CheckConstructorCalls("TickReinforcementVfx", typeof(List<ReinforcementVfxWire.Record>), true);
        CheckConstructorCalls("TickReinforcementVfx", typeof(List<ulong>), false);
        CheckConstructorCalls("ApplyReinforcementVfx", typeof(HashSet<ulong>), false);
        CheckConstructorCalls("ApplyReinforcementVfx", typeof(List<ulong>), false);
    }
    private static void CheckConstructorCalls(string methodName, Type collection, bool requireToArray)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        Dictionary<short, OpCode> codes = new Dictionary<short, OpCode>();
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public))
        {
            OpCode code = (OpCode)field.GetValue(null); codes[code.Value] = code;
        }
        int constructors = 0; bool toArray = false;
        for (int at = 0; at < il.Length; )
        {
            short value = il[at++];
            if (value == 0xFE) value = unchecked((short)(0xFE00 | il[at++]));
            OpCode code = codes[value];
            if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase called = method.Module.ResolveMethod(BitConverter.ToInt32(il, at));
                if (code == OpCodes.Newobj && called.DeclaringType == collection) constructors++;
                if (called.DeclaringType == collection && called.Name == "ToArray") toArray = true;
            }
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: at++; break;
                case OperandType.InlineVar: at += 2; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: at += 8; break;
                case OperandType.InlineSwitch: at += 4 + 4 * BitConverter.ToInt32(il, at); break;
                default: at += 4; break;
            }
        }
        Check(constructors == 0, "only exact targeted hot collection constructor removed: " + methodName + " " + collection);
        if (requireToArray) Check(toArray, "actual Tick retains List<Record>.ToArray independent snapshot");
    }
    public static int Main(string[] args)
    {
        try
        {
            int oldChecks = ReinforcementVfxWireTests.Run();
            Check(oldChecks == 294, "entire unchanged old wire suite retains 294 assertions");
            Console.WriteLine("REINFORCEMENT-VFX-WIRE PASS checks=" + oldChecks + " nativeNetworkExecution=False");
            if (args.Length == 1 && args[0] == "oldwireonly") return 0;
            RunBehaviorCases();
            Console.WriteLine("REINFORCEMENT-COLLECTION LOCAL-BEHAVIOR PASS ordinarySingleMainThread=True");
            RunReuseCases();
            Console.WriteLine("REINFORCEMENT-COLLECTION-REUSE PASS checks=" + checks
                + " nativeNetworkExecution=False measuredGC=False");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error.Message);
            return 1;
        }
    }
}
