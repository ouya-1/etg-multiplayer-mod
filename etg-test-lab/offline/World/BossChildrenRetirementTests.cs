using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static class BraveTime
{
    public static float? gameTime;
    public static float ScaledTimeSinceStartup { get { return gameTime ?? Time.unscaledTime; } }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
    }
    public sealed class GameObject : Object
    {
        private static int next;
        private readonly int token = ++next;
        public int GetInstanceID() { return token; }
    }
    public struct Vector2 { public static Vector2 zero { get { return new Vector2(); } } }
    public static class Time { public static float unscaledTime; }
    public sealed class Material : Object { }
}
public sealed class DraGunDeathController { }
public sealed class AdvancedDraGunDeathController { }
public sealed class DragunCracktonMap { }
public struct IntVector2 { }
public sealed class RoomArea { public IntVector2 basePosition; }
public sealed class Room { public readonly RoomArea area = new RoomArea(); }
public sealed class SpeculativeRigidbody
{
    public Vector2 Velocity;
    public bool CollideWithOthers = true, CollideWithTileMap = true, enabled = true;
}
public sealed class Renderer { public Material sharedMaterial; }
public sealed class AIActor
{
    public Room ParentRoom;
    public bool eligible = true;
    public readonly GameObject gameObject = new GameObject();
    public readonly SpeculativeRigidbody[] bodies = { new SpeculativeRigidbody(), new SpeculativeRigidbody() };
    public T GetComponent<T>() where T : class, new() { return eligible ? new T() : null; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) { return (T[])(object)bodies; }
}
public sealed class tk2dSprite
{
    public readonly GameObject gameObject = new GameObject();
    public readonly Renderer renderer = new Renderer();
}

public partial class EtgMultiplayerPlugin
{
    private sealed class EnemyState { public AIActor actor; }
    private sealed class BossChildView
    {
        public tk2dSprite sprite;
        public Material material;
        public Material phantomMaterial;
        public Material statusMaterial;
        public Material overrideColorMaterial;
        public Material overrideColorBaseline;
    }
    private sealed class BossChildren
    {
        public AIActor actor;
        public bool valid = true;
        public readonly Dictionary<uint, BossChildView> parts = new Dictionary<uint, BossChildView>();
    }
    private sealed class BossChildrenFrame
    {
        public byte[] packet;
        public uint sequence;
        public float receivedAt;
        public readonly BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
    }
    private sealed class BossChildrenRetirement
    {
        public AIActor actor;
        public BossPresentationLifetime lifetime;
        public int token;
        public IntVector2 room;
    }
    private const byte ProtocolRevision = WireProtocol.Revision;
    private const uint Magic = WireProtocol.Magic;
    private const byte MsgEnemyRemove = 0x11, DeathFlagsBoss = 1, DeathFlagsStreamedBoss = 2;
    private bool IsClient = true;
    private uint bossChildrenSequence;
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
    private readonly Dictionary<int, BossChildrenFrame> bossChildrenFrames = new Dictionary<int, BossChildrenFrame>();
    private readonly Dictionary<int, BossChildrenRetirement> bossChildrenRetirements =
        new Dictionary<int, BossChildrenRetirement>();
    private readonly List<int> bossChildrenExpired = new List<int>();
    private readonly HashSet<int> tombstones = new HashSet<int>();
    private readonly TombstoneLedger silentRetiredEnemyIds = new TombstoneLedger();
    private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
    private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
    private void LogBoth(string text) { }
    private void BeginBossDeathView(int id, AIActor actor) { }
    private BossChildren GetBossChildren(int id, AIActor actor)
    {
        BossChildren children;
        if (!bossChildren.TryGetValue(id, out children))
            bossChildren[id] = children = new BossChildren { actor = actor };
        return children;
    }
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { Console.Error.WriteLine("FAIL " + name); throw new Exception(name); }
    }
    private static byte[] Frame(int id, uint sequence, int count)
    {
        byte[] frame = new byte[BossChildrenWire.HeaderSize + count * BossChildrenWire.RecordSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), frame, 4);
        frame[4] = BossChildrenWire.MsgBossChildren; frame[5] = (byte)count; frame[6] = (byte)count;
        frame[7] = ProtocolRevision;
        frame[15] = (byte)Math.Max(1, (count + BossChildrenWire.PartsPerPacket - 1)
            / BossChildrenWire.PartsPerPacket);
        Array.Copy(BitConverter.GetBytes(sequence), 0, frame, 8, 4);
        Array.Copy(BitConverter.GetBytes((ushort)id), 0, frame, 12, 2);
        for (int i = 0; i < count; i++)
            Array.Copy(BitConverter.GetBytes(i + 1), 0, frame,
                BossChildrenWire.HeaderSize + i * BossChildrenWire.RecordSize, 4);
        return frame;
    }
    private void Receive(int id, uint sequence, int count)
    {
        foreach (byte[] packet in BossChildrenWire.Split(Frame(id, sequence, count))) HandleBossChildren(packet);
    }
    private AIActor Retain(int id, bool replica)
    {
        AIActor actor = new AIActor();
        Check(RetainBossChildrenForDeath(id, actor, replica), "eligible retained");
        return actor;
    }

    private static void CheckOrdinaryChildWaves()
    {
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
        uint sequence = 100;
        Time.unscaledTime = 200f;
        for (int wave = 0; wave < 8; wave++)
        {
            List<BossChildView> views = new List<BossChildView>();
            List<AIActor> actors = new List<AIActor>();
            for (int i = 0; i < 12; i++)
            {
                int id = 100 + wave * 12 + i;
                AIActor actor = new AIActor { eligible = false };
                actors.Add(actor);
                p.enemyStates[id] = new EnemyState { actor = actor };
                Check(!p.RetainBossChildrenForDeath(id, actor, true),
                    "ordinary countdown does not consume boss death retirement");
                BossChildren children = p.GetBossChildren(id, actor);
                BossChildView part = new BossChildView { sprite = new tk2dSprite(), material = new Material(), phantomMaterial = new Material() };
                children.parts[1] = part;
                views.Add(part);
                p.Receive(id, ++sequence, 1);
                uint accepted = p.bossChildrenFrames[id].sequence;
                p.Receive(id, accepted - 1, 0);
                Check(p.bossChildrenFrames[id].sequence == accepted
                    && p.bossChildrenFrames[id].packet[6] == 1, "ordinary stale frame rejected");
            }
            Check(p.bossChildrenFrames.Count == 12 && p.bossChildren.Count == 12
                && p.bossChildrenRetirements.Count == 0, "each countdown wave has bounded live views");
            for (int i = 0; i < 12; i++)
            {
                int id = 100 + wave * 12 + i;
                p.tombstones.Add(id);
                p.enemyStates.Remove(id);
            }
            p.PruneBossChildren();
            Check(p.bossChildrenFrames.Count == 0 && p.bossChildren.Count == 0,
                "countdown death reclaims frame and view capacity");
            foreach (BossChildView part in views)
                Check(part.sprite.gameObject.destroyed && part.material.destroyed,
                    "countdown death destroys owned display");
            foreach (AIActor actor in actors)
                Check(!actor.gameObject.destroyed, "ordinary native actor is not display-owned");
            p.Receive(100 + wave * 12, ++sequence, 1);
            Check(p.bossChildrenFrames.Count == 0, "late countdown frame cannot recreate display");
            Time.unscaledTime += 1f;
        }

        AIActor previous = new AIActor { eligible = false };
        p.enemyStates[300] = new EnemyState { actor = previous };
        BossChildView replaced = new BossChildView { sprite = new tk2dSprite(), material = new Material() };
        p.GetBossChildren(300, previous).parts[1] = replaced;
        p.Receive(300, ++sequence, 1);
        p.enemyStates[300].actor = new AIActor { eligible = false };
        p.PruneBossChildren();
        Check(!p.bossChildren.ContainsKey(300) && !p.bossChildrenFrames.ContainsKey(300)
            && replaced.sprite.gameObject.destroyed && replaced.material.destroyed,
            "actor replacement discards old countdown frame and view");
        Check(!previous.gameObject.destroyed, "replacement does not destroy native actor");
        for (int i = 0; i < 40; i++) p.Receive(400 + i, ++sequence, 1);
        Check(p.bossChildrenFrames.Count == 32, "orphan countdown frames respect admission capacity");
        Time.unscaledTime += 11f;
        p.PruneBossChildren();
        Check(p.bossChildrenFrames.Count == 0, "orphan countdown frames expire and free capacity");
        p.Receive(500, ++sequence, 1);
        Check(p.bossChildrenFrames.Count == 1, "countdown capacity reusable after expiry");
        p.ClearBossChildren();
        Check(p.bossChildrenFrames.Count == 0 && p.bossChildrenRetirements.Count == 0,
            "world reset removes all countdown frames");
    }

    private static void SlowDeathClocks()
    {
        Time.unscaledTime = 0f;
        BraveTime.gameTime = 100f;
        var client = new EtgMultiplayerPlugin();
        var replica = client.Retain(25, true);
        client.tombstones.Add(25);
        var host = new EtgMultiplayerPlugin { IsClient = false };
        var actor = host.Retain(25, false);
        for (uint sequence = 1; sequence <= 70; sequence++)
        {
            Time.unscaledTime = sequence;
            BraveTime.gameTime = 100f + sequence * .01f;
            client.Receive(25, sequence, 1);
            client.PruneBossChildren();
            host.PruneBossChildren();
        }
        Check(!replica.gameObject.destroyed && client.bossChildrenRetirements.ContainsKey(25),
            "slow streamed death retains replica beyond 45 wall seconds");
        Check(host.bossChildrenRetirements.ContainsKey(25) && !host.bossChildrenRetirements[25].lifetime.Ended,
            "slow streamed death retains native host source");
        Time.unscaledTime = 72.99f;
        client.PruneBossChildren();
        Check(!replica.gameObject.destroyed, "paused client remains before stale wall deadline");
        Time.unscaledTime = 73f;
        client.Receive(25, 71, 1);
        client.PruneBossChildren();
        Check(replica.gameObject.destroyed, "paused late frame cannot revive three-wall-second stale owner");
        host.bossChildrenRetirements[25].actor = null;
        host.PruneBossChildren();
        Time.unscaledTime = 74.99f;
        host.PruneBossChildren();
        Check(host.bossChildrenRetirements.ContainsKey(25), "native end repeats before two wall seconds while paused");
        Time.unscaledTime = 75f;
        host.PruneBossChildren();
        Check(!host.bossChildrenRetirements.ContainsKey(25) && !actor.gameObject.destroyed,
            "native end closes at two wall seconds without destroying native actor");
        BraveTime.gameTime = null;
    }

    public static void Main()
    {
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
        Check(!p.RetainBossChildrenForDeath(1, null, true), "null not retained");
        Check(!p.RetainBossChildrenForDeath(1, new AIActor { eligible = false }, true), "other boss not retained");
        Check(!p.TryRetainStreamedBossTerminal(1, new AIActor(), 0),
            "ordinary removal cannot retain death show");
        Check(!p.TryRetainStreamedBossTerminal(1, new AIActor(), DeathFlagsBoss),
            "legacy boss show cannot retain streamed death");
        AIActor terminal = new AIActor();
        Check(p.TryRetainStreamedBossTerminal(2, terminal, DeathFlagsStreamedBoss),
            "explicit host terminal retains compatible boss");
        byte[] built = p.BuildEnemyRemovalPacket(new List<int> { 2, 3 }, 0, 2, new List<int> { 3 }, null);
        Check(built[10] == 0 && built[13] == DeathFlagsBoss, "replica retirement cannot author terminal");
        p.ClearBossChildren();
        Check(terminal.gameObject.destroyed, "terminal probe reclaimed");
        AIActor actor = p.Retain(7, true);
        foreach (SpeculativeRigidbody body in actor.bodies)
            Check(!body.enabled && !body.CollideWithOthers && !body.CollideWithTileMap, "all gameplay collision off");
        p.tombstones.Add(7);
        AIActor resolved;
        Check(p.TryGetBossChildrenActor(7, out resolved) && resolved == actor && p.enemyStates.Count == 0,
            "retirement is not gameplay resurrection");
        Check(p.RetainBossChildrenForDeath(7, actor, true) && p.bossChildrenRetirements.Count == 1,
            "duplicate terminal does not allocate");
        p.Receive(7, 1, 1);
        p.Receive(7, 1, 0);
        Check(p.bossChildrenFrames[7].packet[6] == 1, "stale end rejected");
        p.Receive(7, 2, 0);
        Check(!p.TryGetBossChildrenActor(7, out resolved), "end stops display immediately");
        p.PruneBossChildren();
        Check(actor.gameObject.destroyed && p.bossChildrenRetirements.Count == 0
            && p.bossChildren.Count == 0 && p.bossChildrenFrames.Count == 0, "end releases entire display");
        p.Receive(7, 3, 1);
        Check(p.bossChildrenFrames.Count == 0, "late state cannot recreate retired display");
        Check(p.retiringVisuals.Count(RetiringVisualReason.ClipDone) == 1, "one completed retirement");

        Time.unscaledTime = 10f;
        actor = p.Retain(8, true); p.tombstones.Add(8);
        p.Receive(8, 4, 1);
        Time.unscaledTime = 13f;
        p.Receive(8, 5, 1);
        p.PruneBossChildren();
        Check(actor.gameObject.destroyed && !p.bossChildrenRetirements.ContainsKey(8), "late packet cannot bypass timeout");

        Time.unscaledTime = 20f;
        p.Receive(9, 6, 0);
        actor = p.Retain(9, true);
        p.PruneBossChildren();
        Check(actor.gameObject.destroyed, "end overtakes terminal");

        Time.unscaledTime = 30f;
        actor = p.Retain(10, true);
        byte[][] partial = BossChildrenWire.Split(Frame(10, 7, 29));
        Time.unscaledTime = 32f;
        p.HandleBossChildren(partial[0]);
        Time.unscaledTime = 33f;
        p.PruneBossChildren();
        Check(actor.gameObject.destroyed, "partial stream does not extend lifetime");

        Time.unscaledTime = 40f;
        actor = p.Retain(11, false);
        p.IsClient = false;
        Check(actor.bodies[0].enabled, "host native physics untouched");
        built = p.BuildEnemyRemovalPacket(new List<int> { 11, 12 }, 0, 2, null, null);
        Check(built[10] == DeathFlagsStreamedBoss && built[13] == 0, "host retention marks terminal");
        p.silentRetiredEnemyIds.Add(11);
        built = p.BuildEnemyRemovalPacket(new List<int> { 11, 12 }, 0, 2, new List<int> { 11, 12 }, null);
        Check(built[10] == CompanionAdmission.DeathFlagsSilentRetire && built[13] == DeathFlagsBoss,
            "silent retirement overrides both boss death flags without affecting neighbours");
        p.silentRetiredEnemyIds.Clear();
        Time.unscaledTime = 85f;
        p.PruneBossChildren();
        Check(!actor.gameObject.destroyed && p.bossChildrenRetirements.ContainsKey(11), "host watchdog only ends display");
        Time.unscaledTime = 87f;
        p.PruneBossChildren();
        Check(!actor.gameObject.destroyed && !p.bossChildrenRetirements.ContainsKey(11), "host native actor never destroyed");

        Time.unscaledTime = 100f;
        actor = p.Retain(12, true);
        BossChildView part = new BossChildView { sprite = new tk2dSprite(), material = new Material(), phantomMaterial = new Material() };
        p.bossChildren[12].parts[1] = part;
        p.ClearBossChildren();
        Check(actor.gameObject.destroyed && part.sprite.gameObject.destroyed && part.material.destroyed
                && part.phantomMaterial.destroyed,
            "reset reclaims actor sprite and owned material even after role change");
        Check(p.bossChildren.Count == 0 && p.bossChildrenRetirements.Count == 0 && p.bossChildrenFrames.Count == 0,
            "reset clears all display state");
        CheckOrdinaryChildWaves();
        SlowDeathClocks();
        Console.WriteLine("BOSS_CHILDREN_RETIREMENT PASS checks=" + checks);
    }
}
