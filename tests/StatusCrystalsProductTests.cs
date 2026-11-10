using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        internal readonly List<byte[]> packets = new List<byte[]>();
        internal readonly List<string> logs = new List<string>();
        internal bool allowBroadcast = true;
        internal int hostCount { get { return statusCrystalHost.Count; } }
        internal int clientCount { get { return statusCrystalClient.Count; } }

        internal EtgMultiplayerPlugin(bool host) { hosting = host; Instance = this; }
        private int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (ReferenceEquals(entry.Value.actor, actor)) return entry.Key;
            return -1;
        }
        private bool IsEnemyTombstoned(int enemyId) { return tombstones.Contains(enemyId); }
        private void LogBoth(string text) { logs.Add(text); }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (!allowBroadcast) return false;
            packets.Add(packet);
            return true;
        }
        internal AIActor AddEnemy(int enemyId, Vector3 position)
        {
            GameObject root = new GameObject("enemy" + enemyId);
            AIActor actor = root.AddComponent<AIActor>();
            actor.sprite = root.AddComponent<tk2dSprite>();
            root.transform.position = position;
            enemyStates.Add(enemyId, new EnemyState { actor = actor });
            return actor;
        }
        internal void RemoveEnemy(int enemyId) { enemyStates.Remove(enemyId); tombstones.Add(enemyId); }
        internal GameObject NativeSpawn(AIActor actor, RuntimeGameActorEffectData data, StatusCrystalKind kind,
            int resource)
        {
            Instance = this;
            return StatusCrystalSpawn(StatusCrystalResources()[(int)kind - 1][resource], actor.transform.position,
                Quaternion.identity, true, actor, data, kind);
        }
        internal void CompleteTick(GameActor actor, RuntimeGameActorEffectData data)
        {
            Instance = this;
            StatusCrystalEffectTickPostfix(actor, data);
        }
        internal void Detach(RuntimeGameActorEffectData data) { Instance = this; StatusCrystalDetachPostfix(data); }
        internal void Tick(float elapsed) { Instance = this; TickStatusCrystals(elapsed); }
        internal bool Receive(byte[] packet)
        {
            if (!StatusCrystalsWire.Validate(packet, ProtocolRevision)) return false;
            Instance = this;
            HandleStatusCrystals(packet);
            return true;
        }
        internal GameObject Replica(uint instance)
        {
            StatusCrystalClient crystal;
            return statusCrystalClient.TryGetValue(instance, out crystal) ? crystal.instance : null;
        }
        internal void Clear() { ClearStatusCrystals(); }
        internal void Install(Harmony harmony) { InstallStatusCrystalHooks(harmony); }
        internal static List<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions, MethodBase method)
        {
            return new List<CodeInstruction>(StatusCrystalSpawnTranspiler(instructions, method));
        }
    }
}

public static class StatusCrystalsProductTests
{
    private const byte Revision = WireProtocol.Revision;
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.Error.WriteLine("FAIL " + name);
    }

    private static StatusCrystalsWire.Record Latest(EtgMultiplayerPlugin host)
    {
        byte[] packet = host.packets[host.packets.Count - 1];
        return StatusCrystalsWire.Read(packet, packet[5] - 1);
    }

    private static byte[] Packet(StatusCrystalsWire.Record record)
    {
        return StatusCrystalsWire.Build(new[] { record }, 0, 1, Revision);
    }

    public static int Main()
    {
        GameActorFreezeEffect freeze = new GameActorFreezeEffect();
        GameActorCheeseEffect cheese = new GameActorCheeseEffect();
        for (int resource = 0; resource < 3; resource++)
        {
            GameObject icePrefab = new GameObject("ice" + resource);
            icePrefab.AddComponent<tk2dSprite>().spriteId = resource;
            freeze.FreezeCrystals.Add(icePrefab);
            GameObject cheesePrefab = new GameObject("cheese" + resource);
            cheesePrefab.AddComponent<tk2dSprite>().spriteId = resource + 3;
            cheese.CheeseCrystals.Add(cheesePrefab);
        }
        Gun cold45 = new Gun();
        cold45.DefaultModule.projectiles.Add(new Projectile { freezeEffect = freeze });
        PickupObjectDatabase.guns.Add(223, cold45);
        Gun elimentaler = new Gun();
        elimentaler.DefaultModule.projectiles.Add(new Projectile { cheeseEffect = cheese });
        PickupObjectDatabase.guns.Add(626, elimentaler);

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true);
        AIActor hostEnemy = host.AddEnemy(0, new Vector3(10f, 20f, 0f));
        RuntimeGameActorEffectData freezeData = new RuntimeGameActorEffectData();
        GameObject ice = host.NativeSpawn(hostEnemy, freezeData, StatusCrystalKind.Freeze, 2);
        Check(SpawnManager.spawns == 1 && SpawnManager.lastPrefab == freeze.FreezeCrystals[2]
            && SpawnManager.lastIgnoresPools, "native spawn receives the original selected prefab and pool flag");
        ice.transform.parent = hostEnemy.transform;
        ice.transform.localPosition = new Vector3(0.25f, -0.5f, 0.125f);
        ice.transform.localRotation = new Quaternion(0f, 0f, 0.6f, 0.8f);
        ice.transform.localScale = new Vector3(0.75f, 1.25f, 1f);
        tk2dSprite iceSprite = ice.GetComponent<tk2dSprite>();
        hostEnemy.sprite.AttachRenderer(iceSprite);
        iceSprite.HeightOffGround = 0.1f;
        iceSprite.spriteId = 7;
        iceSprite.FlipX = true;
        iceSprite.color = new Color32(22, 67, 199, 210);
        iceSprite.renderer.sortingLayerID = 471;
        iceSprite.SortingOrder = 2;
        freezeData.vfxObjects.Add(Tuple.Create(ice, 135f));
        host.CompleteTick(hostEnemy, freezeData);
        host.Tick(0f);
        Check(host.packets.Count == 0, "partial freeze cannot publish a crystal before complete freezing");
        hostEnemy.IsFrozen = true;
        host.CompleteTick(hostEnemy, freezeData);
        host.Tick(0f);
        StatusCrystalsWire.Record attached = Latest(host);
        Check(attached.enemyId == 0 && attached.kind == StatusCrystalKind.Freeze && attached.resource == 2,
            "legal zero enemy id and exact native resource index are preserved");
        Check(attached.instance == 1u && attached.phase == StatusCrystalPhase.Attached,
            "a born crystal has one floor scoped instance id and attached phase");
        Check(attached.positionX == 0.25f && attached.positionY == -0.5f && attached.positionZ == 0.125f
            && attached.rotationZ == 0.6f && attached.rotationW == 0.8f && attached.scaleY == 1.25f,
            "capture reads the final post tick local pose not the spawn call initial pose");
        Check(attached.spriteId == 7 && attached.height == 0.1f && attached.red == 22 && attached.alpha == 210,
            "authored sprite frame height and color are carried");
        Check((attached.flags & (StatusCrystalsWire.Visible | StatusCrystalsWire.FlipX
            | StatusCrystalsWire.RendererAttached | StatusCrystalsWire.Active))
            == (StatusCrystalsWire.Visible | StatusCrystalsWire.FlipX | StatusCrystalsWire.RendererAttached
                | StatusCrystalsWire.Active), "renderer binding and visibility are explicit facts");
        Check(StatusCrystalsWire.Validate(Packet(attached), Revision), "host attached record validates");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false);
        AIActor clientEnemy = client.AddEnemy(0, new Vector3(100f, 200f, 0f));
        Check(client.Receive(Packet(attached)), "receive accepts the externally validated crystal frame");
        GameObject replica = client.Replica(attached.instance);
        tk2dSprite replicaSprite = replica.GetComponent<tk2dSprite>();
        Check(replica.transform.parent == clientEnemy.transform && replicaSprite.attachParent == clientEnemy.sprite,
            "replica is bound to its enemy transform and renderer");
        Check(replica.transform.position.x == 100.25f && replica.transform.position.y == 199.5f
            && replica.transform.localRotation.z == 0.6f && replica.transform.localScale.y == 1.25f,
            "attached pose follows the local replica root without host world translation");
        Check(replicaSprite.spriteId == 7 && replicaSprite.HeightOffGround == 0.1f && replicaSprite.FlipX,
            "the host sprite pose is drawn without starting an independent animator");
        Check(replica.GetComponent<tk2dSpriteAnimator>() == null
            && replica.GetComponent<StatusCrystalGameplayStub>() == null && replicaSprite.enabled,
            "client keeps the sprite and strips local animation and gameplay components");
        Check(!clientEnemy.IsFrozen && !clientEnemy.IsCheezen,
            "crystal rendering does not apply freeze or cheese gameplay to the replica");
        int clones = UnityEngine.Object.clones;
        client.Receive(Packet(attached));
        StatusCrystalsWire.Record older = attached;
        older.sequence = attached.sequence - 1u;
        older.spriteId = 1;
        client.Receive(Packet(older));
        Check(ReferenceEquals(replica, client.Replica(attached.instance)) && UnityEngine.Object.clones == clones
            && replicaSprite.spriteId == 7, "duplicate and older updates neither recreate nor rewind the instance");

        RuntimeGameActorEffectData cheeseData = new RuntimeGameActorEffectData();
        GameObject cheeseCrystal = host.NativeSpawn(hostEnemy, cheeseData, StatusCrystalKind.Cheese, 1);
        cheeseCrystal.transform.parent = hostEnemy.transform;
        cheeseCrystal.transform.localPosition = new Vector3(-0.75f, 0.5f, 0f);
        hostEnemy.sprite.AttachRenderer(cheeseCrystal.GetComponent<tk2dSprite>());
        cheeseData.vfxObjects.Add(Tuple.Create(cheeseCrystal, 90f));
        hostEnemy.IsCheezen = true;
        host.CompleteTick(hostEnemy, cheeseData);
        host.Tick(0f);
        StatusCrystalsWire.Record cheeseAttached = Latest(host);
        client.Receive(Packet(cheeseAttached));
        Check(cheeseAttached.kind == StatusCrystalKind.Cheese && cheeseAttached.resource == 1
            && cheeseAttached.instance != attached.instance && client.clientCount == 2,
            "freeze and cheese crystal collections coexist without replacing each other");
        Check(client.Replica(attached.instance) == replica && client.Replica(cheeseAttached.instance) != null,
            "adding cheese leaves the existing freeze crystal alive");

        ice.transform.parent = SpawnManager.Instance.VFX;
        ice.AddComponent<DebrisObject>().HasBeenTriggered = true;
        ice.transform.position = new Vector3(14f, 23f, -2f);
        ice.transform.rotation = new Quaternion(0f, 0f, -0.8f, 0.6f);
        iceSprite.HeightOffGround = 1.5f;
        iceSprite.IsPerpendicular = true;
        freezeData.vfxObjects.Clear();
        host.Detach(freezeData);
        host.Tick(0f);
        StatusCrystalsWire.Record detached = Latest(host);
        client.Receive(Packet(detached));
        Check(detached.instance == attached.instance && detached.phase == StatusCrystalPhase.Debris
            && detached.positionX == 14f && detached.height == 1.5f,
            "native clear detaches the same tracked instance with its actual debris pose");
        Check(ReferenceEquals(replica, client.Replica(attached.instance))
            && replica.transform.parent == SpawnManager.Instance.VFX && replica.transform.position.y == 23f,
            "normal release moves the existing drawing into the VFX debris root instead of destroying it");
        Check(replica.GetComponent<DebrisObject>() == null && replicaSprite.IsPerpendicular && replica.layer == 23,
            "debris replay is visual only and does not invoke client debris physics or random trigger");
        Check(client.Replica(cheeseAttached.instance) != null,
            "normal freeze release cannot erase a coexisting cheese instance");
        ice.transform.position = new Vector3(15.25f, 22.125f, -3f);
        iceSprite.HeightOffGround = 0.4f;
        iceSprite.spriteId = 11;
        iceSprite.renderer.sortingLayerID = 601;
        iceSprite.SortingOrder = 0;
        host.Tick(0.06f);
        foreach (byte[] frame in host.packets)
            if (frame != null) client.Receive(frame);
        Check(replica.transform.position.x == 15.25f && replicaSprite.HeightOffGround == 0.4f
            && replicaSprite.spriteId == 11, "debris motion and sprite changes follow host samples after effect data clears");
        Check(replicaSprite.renderer.sortingLayerID == 601 && replicaSprite.SortingOrder == 0,
            "native debris sorting layer and grounded order follow the authoritative drawing");
        host.packets.Clear();
        UnityEngine.Object.Destroy(ice);
        host.Tick(0.06f);
        foreach (byte[] frame in host.packets) client.Receive(frame);
        Check(client.Replica(attached.instance) == null && replica.destroyed && replicaSprite.attachParent == null,
            "the host disappearance closes only that instance and unlinks its renderer");
        Check(host.hostCount == 1 && client.Replica(cheeseAttached.instance) != null,
            "gone debris is removed from host tracking while the other status remains");
        client.Receive(Packet(detached));
        Check(client.Replica(attached.instance) == null,
            "late debris packets cannot resurrect a terminal crystal");

        EtgMultiplayerPlugin delayed = new EtgMultiplayerPlugin(false);
        delayed.Receive(Packet(cheeseAttached));
        Check(delayed.clientCount == 1 && delayed.Replica(cheeseAttached.instance) == null,
            "a record arriving before the enemy definition retains its typed current state");
        AIActor delayedEnemy = delayed.AddEnemy(0, new Vector3(8f, 9f, 0f));
        delayed.Tick(0f);
        Check(delayed.Replica(cheeseAttached.instance).transform.parent == delayedEnemy.transform,
            "the next client tick binds deferred crystals when the enemy becomes available");
        EtgMultiplayerPlugin terminalFirst = new EtgMultiplayerPlugin(false);
        StatusCrystalsWire.Record gone = cheeseAttached;
        gone.phase = StatusCrystalPhase.Gone;
        gone.sequence += 100u;
        terminalFirst.Receive(Packet(gone));
        terminalFirst.Receive(Packet(cheeseAttached));
        terminalFirst.AddEnemy(0, new Vector3());
        terminalFirst.Tick(0f);
        Check(terminalFirst.Replica(gone.instance) == null,
            "a terminal received before the entity cannot be replaced by an older birth");
        StatusCrystalsWire.Record orphanDebris = detached;
        orphanDebris.instance = 99u;
        terminalFirst.Receive(Packet(orphanDebris));
        Check(terminalFirst.Replica(99u).transform.position.x == detached.positionX,
            "a detached first record can render without requiring the old enemy body");

        EtgMultiplayerPlugin reconnecting = new EtgMultiplayerPlugin(false);
        reconnecting.AddEnemy(0, new Vector3());
        reconnecting.Receive(Packet(detached));
        reconnecting.Receive(Packet(cheeseAttached));
        host.packets.Clear();
        host.Tick(0.06f);
        foreach (byte[] frame in host.packets) reconnecting.Receive(frame);
        Check(reconnecting.Replica(attached.instance) != null,
            "same-process outage can miss a debris terminal while keeping its old drawing");
        reconnecting.Clear();
        host.packets.Clear();
        host.Tick(0.06f);
        foreach (byte[] frame in host.packets) reconnecting.Receive(frame);
        Check(reconnecting.Replica(attached.instance) == null && reconnecting.Replica(cheeseAttached.instance) != null,
            "renewed binding discards old drawings and rebuilds only the host's currently live set");

        host.RemoveEnemy(0);
        host.packets.Clear();
        host.Tick(0.06f);
        foreach (byte[] frame in host.packets) client.Receive(frame);
        Check(host.hostCount == 0 && client.Replica(cheeseAttached.instance) == null && cheeseCrystal != null,
            "enemy retirement closes attached replicas without destroying or changing the authoritative crystal");
        delayed.Clear();
        Check(delayed.clientCount == 0 && delayedEnemy.sprite.attachments.Count == 0,
            "floor cleanup releases replica instances and renderer links");
        host.Clear();
        AIActor nextEnemy = host.AddEnemy(5, new Vector3());
        RuntimeGameActorEffectData nextData = new RuntimeGameActorEffectData();
        GameObject nextCrystal = host.NativeSpawn(nextEnemy, nextData, StatusCrystalKind.Freeze, 0);
        nextCrystal.transform.parent = nextEnemy.transform;
        nextData.vfxObjects.Add(Tuple.Create(nextCrystal, 0f));
        nextEnemy.IsFrozen = true;
        host.CompleteTick(nextEnemy, nextData);
        host.allowBroadcast = false;
        host.packets.Clear();
        host.Tick(0f);
        Check(host.packets.Count == 0, "a temporarily unavailable broadcast does not acknowledge queued facts");
        host.allowBroadcast = true;
        host.Tick(0f);
        Check(Latest(host).instance == 1u && StatusCrystalsWire.Validate(host.packets[0], Revision),
            "cleanup resets floor instance allocation and unsent facts resume normally");
        host.Clear();
        Check(nextCrystal != null && host.hostCount == 0,
            "host cleanup drops observation state only and never destroys native game objects");

        List<StatusCrystalsWire.Record> records = new List<StatusCrystalsWire.Record>();
        for (int index = 0; index < StatusCrystalsWire.MaxRecords; index++) records.Add(attached);
        byte[] full = StatusCrystalsWire.Build(records, 0, records.Count, Revision);
        Check(full.Length <= WireProtocol.MaxInnerPayload && StatusCrystalsWire.Validate(full, Revision),
            "full record chunks stay within the existing datagram budget");
        Check(BitConverter.ToUInt32(Packet(attached), 12) == attached.instance
            && Packet(attached).Length == StatusCrystalsWire.HeaderSize + StatusCrystalsWire.RecordSize,
            "record offsets and exact encoded length match the production layout");
        Check(!StatusCrystalsWire.Validate(null, Revision) && !StatusCrystalsWire.Validate(new byte[8], Revision),
            "the single ingress boundary rejects missing and empty input");
        byte[] malformed = Packet(attached);
        malformed[11] = 3;
        Check(!client.Receive(malformed), "an unknown resource index is rejected before rendering");
        malformed = Packet(attached);
        malformed[20] = 0;
        Check(!StatusCrystalsWire.Validate(malformed, Revision), "an unknown lifecycle phase is rejected");
        malformed = Packet(attached);
        Array.Copy(BitConverter.GetBytes(float.NaN), 0, malformed, 28, 4);
        Check(!StatusCrystalsWire.Validate(malformed, Revision), "nonfinite incoming transform is rejected once");
        malformed = Packet(attached);
        Array.Clear(malformed, 40, 16);
        Check(!StatusCrystalsWire.Validate(malformed, Revision), "an invalid quaternion is rejected at ingress");
        Check(!StatusCrystalsWire.Validate(Packet(attached), (byte)(Revision - 1)),
            "a different candidate protocol cannot silently mix with this record format");
        malformed = new byte[Packet(attached).Length - 1];
        Array.Copy(Packet(attached), malformed, malformed.Length);
        Check(!StatusCrystalsWire.Validate(malformed, Revision), "a truncated record cannot be partially applied");
        StatusCrystalsWire.Record unknownSprite = attached;
        unknownSprite.instance = 100u;
        unknownSprite.spriteId = ushort.MaxValue;
        Check(client.Receive(Packet(unknownSprite)) && client.Replica(unknownSprite.instance) == null
            && client.logs.Count > 0, "local resource lookup rejects an impossible sprite without guessing");

        EtgMultiplayerPlugin manyHost = new EtgMultiplayerPlugin(true);
        AIActor manyEnemy = manyHost.AddEnemy(18, new Vector3());
        RuntimeGameActorEffectData manyData = new RuntimeGameActorEffectData();
        for (int index = 0; index < StatusCrystalsWire.MaxRecords + 3; index++)
        {
            GameObject manyCrystal = manyHost.NativeSpawn(manyEnemy, manyData, StatusCrystalKind.Freeze, index % 3);
            manyCrystal.transform.parent = manyEnemy.transform;
            manyCrystal.transform.localPosition = new Vector3(index * 0.125f, 0f, 0f);
            manyData.vfxObjects.Add(Tuple.Create(manyCrystal, 0f));
        }
        manyEnemy.IsFrozen = true;
        manyHost.CompleteTick(manyEnemy, manyData);
        manyHost.Tick(0f);
        EtgMultiplayerPlugin manyClient = new EtgMultiplayerPlugin(false);
        manyClient.AddEnemy(18, new Vector3(50f, 60f, 0f));
        bool bounded = true;
        foreach (byte[] frame in manyHost.packets)
        {
            bounded &= frame.Length <= WireProtocol.MaxInnerPayload && manyClient.Receive(frame);
        }
        Check(bounded && manyHost.packets.Count >= 2
            && manyClient.clientCount == StatusCrystalsWire.MaxRecords + 3,
            "more than one packet of actual runtime instances is chunked without truncating the set");
        Check(manyClient.Replica(1u).GetComponent<tk2dSprite>().spriteId == 0
            && manyClient.Replica((uint)(StatusCrystalsWire.MaxRecords + 3)).transform.localPosition.x
                == (StatusCrystalsWire.MaxRecords + 2) * 0.125f,
            "multiple same-resource instances preserve individual ids and poses");
        manyHost.RemoveEnemy(18);
        UnityEngine.Object.Destroy(manyEnemy.gameObject);
        manyHost.packets.Clear();
        manyHost.Tick(0.06f);
        foreach (byte[] frame in manyHost.packets) manyClient.Receive(frame);
        Check(manyHost.hostCount == 0 && manyClient.Replica(1u) == null,
            "destroyed parent and child references still produce explicit terminal facts");

        EtgMultiplayerPlugin fallHost = new EtgMultiplayerPlugin(true);
        AIActor fallingEnemy = fallHost.AddEnemy(7, new Vector3(5f, 6f, 0f));
        RuntimeGameActorEffectData fallingData = new RuntimeGameActorEffectData();
        GameObject fallingCrystal = fallHost.NativeSpawn(fallingEnemy, fallingData, StatusCrystalKind.Cheese, 0);
        fallingCrystal.transform.parent = fallingEnemy.transform;
        fallingData.vfxObjects.Add(Tuple.Create(fallingCrystal, 0f));
        fallingEnemy.IsCheezen = true;
        fallHost.CompleteTick(fallingEnemy, fallingData);
        fallHost.Tick(0f);
        StatusCrystalsWire.Record fallingAttached = Latest(fallHost);
        EtgMultiplayerPlugin fallClient = new EtgMultiplayerPlugin(false);
        fallClient.AddEnemy(7, new Vector3());
        fallClient.Receive(Packet(fallingAttached));
        fallingCrystal.transform.parent = SpawnManager.Instance.VFX;
        fallingCrystal.AddComponent<DebrisObject>().HasBeenTriggered = true;
        fallingCrystal.transform.position = new Vector3(7.5f, 8.25f, -1f);
        fallingData.vfxObjects.Clear();
        fallHost.RemoveEnemy(7);
        fallHost.Detach(fallingData);
        fallHost.Tick(0f);
        StatusCrystalsWire.Record fallingDetached = Latest(fallHost);
        fallClient.RemoveEnemy(7);
        fallClient.Receive(Packet(fallingDetached));
        Check(fallingDetached.phase == StatusCrystalPhase.Debris
            && fallClient.Replica(fallingAttached.instance).transform.position.x == 7.5f,
            "fall or body retirement cannot suppress already detached native crystals");
        GameObject destroyedReplica = fallClient.Replica(fallingAttached.instance);
        UnityEngine.Object.Destroy(destroyedReplica);
        fallClient.Tick(0f);
        Check(!ReferenceEquals(destroyedReplica, fallClient.Replica(fallingAttached.instance))
            && fallClient.Replica(fallingAttached.instance).layer == 23,
            "a destroyed local drawing is restored with the same wire instance and debris layer");
        UnityEngine.Object.Destroy(fallingCrystal);
        fallHost.packets.Clear();
        fallHost.Tick(0.06f);
        foreach (byte[] frame in fallHost.packets) fallClient.Receive(frame);
        Check(fallClient.Replica(fallingAttached.instance) == null,
            "detached fall debris receives the host disappearance endpoint");

        EtgMultiplayerPlugin excludedHost = new EtgMultiplayerPlugin(true);
        AIActor boss = excludedHost.AddEnemy(25, new Vector3());
        boss.healthHaver.IsBoss = true;
        RuntimeGameActorEffectData excludedData = new RuntimeGameActorEffectData();
        excludedHost.NativeSpawn(boss, excludedData, StatusCrystalKind.Freeze, 0);
        AIActor nonnormal = excludedHost.AddEnemy(26, new Vector3());
        nonnormal.IsNormalEnemy = false;
        excludedHost.NativeSpawn(nonnormal, excludedData, StatusCrystalKind.Freeze, 0);
        AIActor dead = excludedHost.AddEnemy(27, new Vector3());
        dead.healthHaver.IsAlive = false;
        excludedHost.NativeSpawn(dead, excludedData, StatusCrystalKind.Freeze, 0);
        Check(excludedHost.hostCount == 0,
            "the capture boundary excludes bosses nonnormal actors and dead bodies without changing native spawn");
        EtgMultiplayerPlugin nonhost = new EtgMultiplayerPlugin(false);
        AIActor localEnemy = nonhost.AddEnemy(30, new Vector3());
        nonhost.NativeSpawn(localEnemy, new RuntimeGameActorEffectData(), StatusCrystalKind.Cheese, 0);
        Check(nonhost.hostCount == 0, "a client native call remains native and never authors host crystal records");

        Harmony harmony = new Harmony();
        host.Install(harmony);
        Check(harmony.patched.Count == 4 && harmony.patched[0].Name == "EffectTick"
            && harmony.patched[1].Name == "DestroyCrystals", "both effect birth and native detach sites are installed");
        MethodInfo spawn = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        foreach (Type effectType in new[] { typeof(GameActorFreezeEffect), typeof(GameActorCheeseEffect) })
        {
            CodeInstruction original = new CodeInstruction(OpCodes.Call, spawn);
            original.labels.Add(default(Label));
            List<CodeInstruction> patched = EtgMultiplayerPlugin.Transpile(new[] { original },
                AccessTools.Method(effectType, "EffectTick"));
            Check(patched.Count == 4 && patched[0].opcode == OpCodes.Ldarg_1
                && patched[1].opcode == OpCodes.Ldarg_2 && patched[2].opcode == OpCodes.Ldc_I4,
                effectType.Name + " spawn replacement passes the actual actor and runtime data");
            Check((int)patched[2].operand == (effectType == typeof(GameActorFreezeEffect) ? 1 : 2)
                && ((MethodInfo)patched[3].operand).Name == "StatusCrystalSpawn"
                && patched[0].labels.Count == 1 && patched[3].labels.Count == 0,
                effectType.Name + " retains branch labels and the correct crystal kind");
        }
        Console.WriteLine("STATUS_CRYSTALS_PRODUCT checks=" + checks + " failures=" + failures + " native=false");
        return failures == 0 ? 0 : 1;
    }
}
