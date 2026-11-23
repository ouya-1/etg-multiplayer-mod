using System;
using System.Collections.Generic;
using EtgMultiplayer;

public struct Vector3
{
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}
public sealed class Transform { public Vector3 position; }
public sealed class GameObject
{
    public Transform transform = new Transform();
    public bool activeInHierarchy = true, activeSelf = true;
    public int changes;
    public Action changing;
    public void SetActive(bool active)
    {
        if (changing != null) changing();
        activeInHierarchy = activeSelf = active;
        changes++;
    }
}
public sealed class Renderer { public bool enabled = true; }
public sealed class tk2dBaseSprite { public Renderer renderer = new Renderer(); public GameObject gameObject = new GameObject(); }
public sealed class tk2dSpriteAnimator { }
public sealed class SpeculativeRigidbody { public bool enabled = true, CollideWithOthers = true; }
public sealed class HealthHaver { public bool IsDead; }
public sealed class CompanionController { }
public sealed class AIBeamShooter { }
public sealed class NetworkEnemyReplica { public bool engaged; }
public sealed class AIActor
{
    public bool IsGone, HasBeenEngaged, gunDrawn = true, handDrawn = true;
    public bool enabled = true;
    public object CompanionOwner;
    public HealthHaver healthHaver = new HealthHaver();
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public T GetComponent<T>() where T : class { return null; }
}
public static class Time { public static float unscaledTime = 10f; }
public sealed class PositionSampleHistory
{
    public PositionSampleHistory(float interval) { }
    public void Add(float x, float y, float time, uint sequence) { }
}

public sealed class Tests
{
    private bool IsClient = true, listenFailed, spawningDummy;
    private int myFloor = 2;
    private const byte MsgEnemySnap = 0x10;
    private const int MaxPendingEnemyPoses = 4096, MaxMissingEnemyIds = 1024;
    private int snapRxCount, snapInvalidCount, snapUndefinedFlagCount, enemyPoseRejects,
        enemyMissingClears, enemyStaleRejects, unseenSnapWarnings;
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
    private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
    private readonly HashSet<int> missingEnemyIds = new HashSet<int>(), tombstones = new HashSet<int>();
    private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
    private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
    private float SampleArrivalTime() { return Time.unscaledTime; }
    private void ProfileEntityRecords(int value) { }
    private void ProfileInvalidPacket(byte value) { }
    private void ProfileMergedSample() { }
    private void ProfileStaleSample(int value) { }
    private void LogBoth(string value) { }
    private static void ApplyEnemyVisibility(EnemyState state) { }
    private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor a, out bool gunDrawn, out bool handDrawn)
    { gunDrawn = a.gunDrawn; handDrawn = a.handDrawn; return new EnemyGunPose(); }

    /* PRODUCT */

    private static bool CombatActorIncluded(AIActor actor) { return !(/* COMBAT FILTER */); }
    private byte Encode(AIActor a, bool flip)
    {
        var pkt = new byte[14]; int off = 0;
        /* ENCODER */
        return pkt[6];
    }
    private void Adopt(int id, EnemyState st)
    {
        ApplyPendingEnemyPoseAfterSpawn(id, st, st.actor.gameObject);
    }
    private static int checks;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }
    private static byte[] Packet(int id, uint seq, byte flags)
    {
        var data = new byte[8 + EnemySnapshotRecordSize]; data[6] = 1;
        Array.Copy(BitConverter.GetBytes((ushort)id), 0, data, 8, 2);
        data[14] = flags; data[17] = 255;
        Array.Copy(BitConverter.GetBytes(seq), 0, data, 18, 4);
        return data;
    }
    private EnemyState Add(int id)
    {
        var state = new EnemyState { actor = new AIActor(), replica = new NetworkEnemyReplica(), floor = myFloor };
        enemyStates[id] = state; return state;
    }
    private static void Cases()
    {
        var t = new Tests();
        var dormant = new AIActor();
        dormant.gameObject.SetActive(false);
        Check((t.Encode(dormant, false) & 64) != 0, "inactive authority is not published as active");
        Check(EnemySnapFlagGone == 32 && EnemySnapFlagInactive == 64
            && EnemySnapFlagEngaged == 128 && EnemySnapDefinedFlags == 255,
            "presence bit and strict mask");
        for (int bits = 0; bits < 256; bits++)
        {
            var actor = new AIActor { IsGone = (bits & 32) != 0, HasBeenEngaged = (bits & 128) != 0,
                gunDrawn = (bits & 8) == 0, handDrawn = (bits & 16) == 0 };
            actor.gameObject.SetActive((bits & 64) == 0);
            actor.specRigidbody.CollideWithOthers = (bits & 2) != 0;
            actor.sprite.renderer.enabled = (bits & 4) != 0;
            actor.sprite.gameObject.activeInHierarchy = actor.gameObject.activeInHierarchy;
            byte flags = t.Encode(actor, (bits & 1) != 0);
            int expected = actor.IsGone ? bits & ~2 : bits;
            if ((bits & 64) != 0) expected &= ~6;
            Check(flags == expected, "encoder preserves independent authority bits " + bits);
            var state = t.Add(1000 + bits);
            t.HandleEnemySnap(Packet(1000 + bits, 1, flags));
            t.ApplyEnemyPresence(state);
            Check(state.actor.IsGone == actor.IsGone, "live presence round trip " + bits);
            Check(state.visible == ((expected & 4) != 0) && state.hittable == ((expected & 2) != 0),
                "render and collision remain independent " + bits);
            Check(state.actor.gameObject.activeSelf == actor.gameObject.activeInHierarchy,
                "live activity round trip " + bits);
            Check(state.engaged == actor.HasBeenEngaged && state.replica.engaged == actor.HasBeenEngaged,
                "engaged remains independent " + bits);
        }
        var s = t.Add(70);
        s.actor.IsGone = true;
        t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone, "no sample preserves native state");
        t.HandleEnemySnap(Packet(70, 10, 6)); t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone, "host awakened restores target validity");
        s.actor.IsGone = true; t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone, "later native Start drift is repaired");
        t.HandleEnemySnap(Packet(70, 11, 36)); t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone && s.visible && !s.hittable, "native gone transition remains visible when authority says so");
        t.HandleEnemySnap(Packet(70, 10, 6)); t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone && s.sampleSeq == 11, "stale sample cannot resurrect");
        t.HandleEnemySnap(Packet(70, 11, 6)); t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone, "duplicate cannot resurrect");
        t.HandleEnemySnap(Packet(70, 12, 4)); t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone && !s.hittable, "collision disabled does not mean gone");
        t.HandleEnemySnap(Packet(70, 13, 32)); t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone && !s.visible, "gone and hidden can coexist");
        t.HandleEnemySnap(Packet(70, 14, 0)); t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone && !s.visible, "hidden does not mean gone");
        t.HandleEnemySnap(Packet(70, 15, 192));
        t.HandleEnemySnap(Packet(70, 15, 128));
        Check(s.sampleSeq == 15 && s.inactive && s.replica.engaged && t.snapUndefinedFlagCount == 0,
            "all eight defined bits accepted without duplicate overwrite");
        s.sampleSeq = uint.MaxValue;
        t.HandleEnemySnap(Packet(70, 1, 32)); t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone && s.sampleSeq == 1, "sequence wrap preserves presence ordering");

        t.HandleEnemySnap(Packet(100, 20, 38));
        Check(t.pendingEnemyPoses[100].gone, "pending pose carries gone");
        t.HandleEnemySnap(Packet(100, 19, 6));
        Check(t.pendingEnemyPoses[100].gone, "pending stale cannot clear gone");
        var spawned = t.Add(100); t.Adopt(100, spawned);
        Check(spawned.actor.IsGone && spawned.gone && spawned.sampleSeq == 20,
            "late spawn adopts native presence");
        Check(!t.pendingEnemyPoses.ContainsKey(100), "adopt removes pending entry");
        t.HandleEnemySnap(Packet(100, 21, 6)); t.ApplyEnemyPresence(spawned);
        Check(!spawned.actor.IsGone, "live sample after pending clears gone");
        t.HandleEnemySnap(Packet(101, 2, 32));
        t.HandleEnemySnap(Packet(101, 3, 6));
        var awakened = t.Add(101); awakened.actor.IsGone = true; t.Adopt(101, awakened);
        Check(!awakened.actor.IsGone, "newest pending awakening overrides prefab");
        t.tombstones.Add(102); t.HandleEnemySnap(Packet(102, 1, 32));
        Check(!t.pendingEnemyPoses.ContainsKey(102), "terminal blocks pending resurrection");

        s.gone = true; s.actor.IsGone = false;
        t.IsClient = false; t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone, "host state is never overwritten");
        t.IsClient = true; s.floor = 1; t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone, "old floor is never applied");
        s.floor = 2; s.lastPacket = -99f; t.ApplyEnemyPresence(s);
        Check(!s.actor.IsGone, "default state cannot override without sample");
        t.ApplyEnemyPresence(null);
        t.ApplyEnemyPresence(new EnemyState { floor = 2, lastPacket = 10f });
        Check(true, "missing state and actor are harmless");
        s.lastPacket = 10f; s.actor.sprite = null; s.actor.specRigidbody = null;
        t.ApplyEnemyPresence(s);
        Check(s.actor.IsGone, "presence does not require renderer or collider");
    }
    private static void ActivityCases()
    {
        var t = new Tests();
        var host = new AIActor();
        host.gameObject.activeInHierarchy = false;
        Check((t.Encode(host, false) & 64) != 0, "inactive parent is authoritative");
        host.gameObject.activeInHierarchy = true;
        host.enabled = false;
        Check((t.Encode(host, false) & 64) == 0, "disabled AI component is not inactive game object");
        var s = t.Add(200);
        s.inactive = true;
        t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.activeSelf, "unsampled activity is not applied");
        s.actor.gameObject.changing = delegate { Check(t.spawningDummy, "activation uses replica spawn guard"); };
        t.HandleEnemySnap(Packet(200, 10, 64));
        s.collisionPrimed = true;
        t.ApplyEnemyPresence(s);
        Check(!s.actor.gameObject.activeSelf && !s.actor.IsGone, "inactive is not gone");
        Check(!CombatActorIncluded(s.actor), "inactive native object excluded from combat");
        Check(!t.spawningDummy && !s.collisionPrimed, "activity restores scope and reprimes collision");
        int changes = s.actor.gameObject.changes;
        t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.changes == changes, "unchanged activity does not repeat lifecycle");
        t.HandleEnemySnap(Packet(200, 9, 6)); t.ApplyEnemyPresence(s);
        t.HandleEnemySnap(Packet(200, 10, 6)); t.ApplyEnemyPresence(s);
        Check(!s.actor.gameObject.activeSelf && s.sampleSeq == 10, "older or duplicate cannot activate");
        t.HandleEnemySnap(Packet(200, 11, 0)); t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.activeSelf && !s.actor.IsGone && !s.visible && !s.hittable,
            "hidden noncolliding activity can resume");
        s.actor.sprite.renderer.enabled = false;
        Check(CombatActorIncluded(s.actor), "active invisible enemy still blocks combat");
        s.sampleSeq = uint.MaxValue;
        t.HandleEnemySnap(Packet(200, 1, 64)); t.ApplyEnemyPresence(s);
        Check(!s.actor.gameObject.activeSelf && s.sampleSeq == 1, "activity sequence wraps");

        t.HandleEnemySnap(Packet(201, 20, 64));
        Check(t.pendingEnemyPoses[201].inactive, "pending carries activity");
        t.HandleEnemySnap(Packet(201, 19, 6));
        Check(t.pendingEnemyPoses[201].inactive, "pending old activity cannot replace latest");
        var late = t.Add(201); t.Adopt(201, late);
        Check(late.inactive && !late.actor.gameObject.activeSelf && late.sampleSeq == 20,
            "pending spawn adopts inactivity");
        Check(!t.pendingEnemyPoses.ContainsKey(201), "activity adoption consumes pending");
        t.HandleEnemySnap(Packet(201, 21, 6)); t.ApplyEnemyPresence(late);
        Check(late.actor.gameObject.activeSelf && !late.inactive, "pending actor can reactivate");
        t.HandleEnemySnap(Packet(202, 20, 64));
        t.HandleEnemySnap(Packet(202, 21, 6));
        var awake = t.Add(202); t.Adopt(202, awake);
        Check(!awake.inactive && awake.actor.gameObject.activeSelf, "newest pending active state wins");
        t.tombstones.Add(203); t.HandleEnemySnap(Packet(203, 1, 64));
        Check(!t.pendingEnemyPoses.ContainsKey(203), "inactive is not a tombstone resurrection");

        s.actor.gameObject.changing = null;
        s.actor.gameObject.SetActive(true);
        t.IsClient = false; t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.activeSelf, "activity never changes host");
        t.IsClient = true; s.floor = 1; t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.activeSelf, "activity never changes old world");
        s.floor = 2;
        t.spawningDummy = true; t.ApplyEnemyPresence(s);
        Check(t.spawningDummy, "nested spawn guard is restored");
        t.spawningDummy = false;
        s.inactive = false;
        s.actor.gameObject.changing = delegate { throw new InvalidOperationException("lifecycle"); };
        bool threw = false;
        try { t.ApplyEnemyPresence(s); } catch (InvalidOperationException) { threw = true; }
        Check(threw && !t.spawningDummy && !s.actor.gameObject.activeSelf,
            "lifecycle exception restores guard without pretending activation");
        s.actor.gameObject.changing = null;
        t.ApplyEnemyPresence(s);
        Check(s.actor.gameObject.activeSelf, "failed lifecycle can retry");
    }
    public static int Main()
    {
        try { Cases(); ActivityCases(); Console.WriteLine("PASS checks=" + checks); return 0; }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
