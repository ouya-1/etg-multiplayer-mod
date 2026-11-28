using System;
using System.Collections.Generic;
using UnityEngine;

// Unity/resource boundaries only. Receiver, lease, model eligibility and render methods
// are compiled unchanged from product source by test_player_shot_delay_step.ps1.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
    }
    public struct Quaternion
    {
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform { public Vector3 position; public Quaternion rotation; }
    public class GameObject { public bool destroyed; }
    public static class Object { public static void Destroy(GameObject value) { value.destroyed = true; } }
    public class Component { }
    public class Collider { public bool enabled; }
    public class Renderer { public bool enabled; }
    public class Collection { public int[] spriteDefinitions = new int[4]; }
    public class tk2dBaseSprite { }
    public class tk2dSprite : tk2dBaseSprite
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public Collection Collection = new Collection();
        public Renderer renderer = new Renderer();
        public Vector3 scale;
        public bool FlipX, FlipY, IsPerpendicular;
        public float HeightOffGround;
        public Color32 color;
        public int spriteId;
        public void SetSprite(int id) { spriteId = id; }
        public void UpdateZDepth() { }
        public void GetComponents<T>(List<T> values) { values.Clear(); }
    }
    public static class Time { public static float unscaledTime; }
    public static class BraveTime { public static float DeltaTime; }
    public static class Mathf
    {
        public static float Abs(float x) { return Math.Abs(x); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
    }
}
public class Projectile
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public T[] GetComponents<T>() { return new T[0]; }
}
// The real eligibility method rejects a derived projectile before model warmup.
public sealed class CurvedProjectile : Projectile { }
public class ProjectileModule
{
    public enum ShootStyle { Charged }
    public ShootStyle shootStyle;
    public ProjectileVolleyData finalVolley;
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class PickupObject { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject
{
    public ProjectileVolleyData Volley, alternateVolley;
    public ProjectileModule DefaultModule;
    public ProjectileVolleyData RawSourceVolley { get { return Volley; } }
    public ProjectileModule singleModule { get { return DefaultModule; } }
}
public static class PickupObjectDatabase { public static object GetById(int id) { return null; } }

namespace EtgMultiplayer
{
    internal sealed class ReplaySpriteMesh
    {
        internal void Apply(tk2dSprite sprite, bool enabled) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        // Session and recipient availability are fixture inputs. Batch admission, relay and queue insertion are product slices.
        private bool hosting=true;
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private sealed class PlayerShotProductionContext { }
        private readonly PlayerShotProductionContext playerShotProductionContext=new PlayerShotProductionContext();
        private bool PreparePlayerShotProduction(){return true;}
        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer){return new PlayerShotProductionTarget {peer=peer,slot=peer.assignedSlot};}
        private bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target){return target!=null && remotePlayers[target.slot]==target.peer;}
        private void CapturePlayerShotTargets(PlayerShotProductionEntry entry,Peer except){ }
        private bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry e){return PlayerShotOwnerCurrent(e.owner);}
        private void RemovePlayerShotProduction(PlayerShotProductionEntry e){throw new InvalidOperationException("unexpected retirement");}
        private static bool SamePlayerShotTarget(PlayerShotProductionTarget a,PlayerShotProductionTarget b){return a.peer==b.peer;}
        private static readonly CompatPickupWireMap pickupWireMap=FixtureGunMap();
        private static CompatPickupWireMap FixtureGunMap() {
            var slots=new List<PickupObject>(); for(int i=0;i<=940;i++)slots.Add(null);
            foreach(int gunId in new[]{0,38,39,940}) slots[gunId]=new Gun{PickupObjectId=gunId};
            slots[73]=new PickupObject{PickupObjectId=73};
            var catalog=new CompatPickupCatalog();catalog.Register("test:remote",940);
            return CompatPickupWireMap.Build(slots,catalog);
        }
        // Wire DTO fields used by the unchanged receiver/render slices.
        private sealed class NetworkProjectile
        {
            public uint id, sequence, sourceMillis;
            public int owner;
            public ushort template, spriteId;
            public byte module, variant, kind, flags;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float lastPacket, angle;
        }
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly HashSet<uint> loggedEndedLatchIds = new HashSet<uint>();
        private readonly SourceOffsetEstimator[] playerShotSourceOffset = new SourceOffsetEstimator[MaxPeers + 1];
        private readonly List<KeyValuePair<ulong, PlayerShot>> scratchTeammateShotSnapshot = new List<KeyValuePair<ulong, PlayerShot>>();
        private readonly List<Collider> scratchTeammateShotColliders = new List<Collider>();
        private bool teammateShotScratchInUse;
        private long shotHeaderRejected, shotFrameRejected, shotEndedLatchDrops, shotStaleSequenceDrops, shotDescriptionDrops, shotCapacityDrops;
        private long playerShotSnapshotsReceived, teammateShotsCreated, projectileSnapshotShapeRejected;
        private long playerShotModelFramesRendered, playerShotModelCorrectionsApplied, playerShotModelDemotionsObserved;
        private long playerShotModelExtrapFrames, playerShotModelHoldFrames;
        private int shotEndArrivalLogs;
        private float replicaPresentationTime = -1f;
        private double currentDatagramQueueDelay;
        private static readonly bool replicaJumpCap = true;
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return new CurvedProjectile(); }
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return projectile.sprite; }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite sprite, string name) { return new tk2dSprite(); }
        private void NotePlayerShotVisualMissing(NetworkProjectile frame, string reason) { throw new Exception(reason); }
        private void TickTeammateTrailZone(PlayerShot shot, Vector3 displayed) { }
        private void ChallengeFriendlyFireVisualEnded(ulong key) { }
        private void SpawnRemoteFireCasing(PlayerShot shot) { }
        private void ShotDropLog(string kind, string message) { }
        private void ShotMakeLog(bool sending, NetworkProjectile frame) { }
        private void LogBoth(string message) { }

        private const int PacketCount = 64;
        private const uint ShotId = 29;
        private const float Start = 10f, Dt = 1f / 60f, Speed = 10f;
        private static int checks, failures;
        private static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < .002f; }
        private static uint SourceAt(int index) { return 10000u + (uint)index * 50u; }
        private static byte[] Packet(uint sequence, uint source, float x, bool ending)
        {
            byte[] packet = new byte[PlayerShotHeaderSize + (ending ? 4 : PlayerShotRecordSize)];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = ending ? MsgPlayerShotEnds : MsgPlayerShots;
            packet[5] = 1; packet[6] = 1; packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            ProjectileWire.WriteUInt32(packet, 12, 4);
            ProjectileWire.WriteUInt32(packet, 16, 11);
            ProjectileWire.WriteUInt32(packet, PlayerShotSourceOffset, source);
            int o = PlayerShotHeaderSize;
            ProjectileWire.WriteUInt32(packet, o, ShotId);
            if (ending) return packet;
            ProjectileWire.WriteUInt16(packet, o + 4, 38);
            packet[o + 8] = 1; packet[o + 9] = 1;
            ProjectileWire.WriteSingle(packet, o + 12, x);
            ProjectileWire.WriteSingle(packet, o + 24, Speed);
            ProjectileWire.WriteSingle(packet, o + 36, 1);
            ProjectileWire.WriteSingle(packet, o + 40, 1);
            for (int i = 48; i < 52; i++) packet[o + i] = 255;
            return packet;
        }
        private PlayerShot Current { get { return teammateShots[PlayerShotKey(1, ShotId)]; } }
        private bool Receive(uint sequence, uint source, float x)
        {
            currentDatagramQueueDelay = 0;
            return HandlePlayerShots(Packet(sequence, source, x, false));
        }
        private void Render(float time)
        {
            Time.unscaledTime = time;
            BraveTime.DeltaTime = Dt;
            TickTeammateShots(Dt);
        }

        // 20 Hz sender timestamps; delivery precedes the next 60 Hz render tick.
        // SampleArrivalTime subtracts only the simulated pump queue wait, not network delay.
        private static EtgMultiplayerPlugin NetworkRun(string name, int initialDelay, int laterDelay, bool client)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.IsClient = client; p.mySlot = client ? (byte)2 : (byte)0;
            int next = 0, advancingUpdates = 0;
            bool accepted = true, history = true, nonModel = true, monotonic = true, bounded = true;
            float previousRender = 0, previousUpdate = 0;
            float lastArrival = SourceAt(PacketCount - 1) / 1000f + laterDelay / 1000f;
            int endFrame = (int)Math.Ceiling((lastArrival - Start) * 60) + 6;
            for (int frame = 0; frame <= endFrame; frame++)
            {
                float now = Start + frame / 60f;
                Time.unscaledTime = now;
                bool delivered = false;
                while (next < PacketCount)
                {
                    int delay = next < SourceClock.SeedPackets ? initialDelay : laterDelay;
                    uint source = SourceAt(next);
                    float arrival = source / 1000f + delay / 1000f;
                    if (arrival > now + .00001f) break;
                    p.currentDatagramQueueDelay = now - arrival;
                    accepted &= p.HandlePlayerShots(Packet((uint)next + 1, source, next * .5f, false));
                    PlayerShot shot = p.Current;
                    accepted &= shot.frame.sequence == (uint)next + 1 && Near(shot.frame.lastPacket, arrival);
                    history &= Near(shot.motion.NewestTime, source / 1000f + initialDelay / 1000f);
                    nonModel &= !shot.modelEligible && !shot.modelLinear;
                    next++; delivered = true;
                }
                p.Render(now);
                if (p.teammateShots.Count == 0) continue;
                PlayerShot current = p.Current;
                float displayed = current.visual.transform.position.x;
                monotonic &= displayed >= previousRender - .002f;
                bounded &= displayed <= current.frame.position.x + Speed * SourceSampleClock.ExtrapolationLimit + .002f;
                if (delivered)
                {
                    if (next > 16 && displayed > previousUpdate + .2f) advancingUpdates++;
                    previousUpdate = displayed;
                }
                previousRender = displayed;
            }
            Check(next == PacketCount && accepted && history, name + " accepts every ordered sample and advances history");
            Check(nonModel && p.Current.motion.Count == 8 && p.playerShotSourceOffset[1].Samples == 8
                && Near(p.playerShotSourceOffset[1].Offset, initialDelay / 1000f), name + " uses real non-model eligibility and fixed eight-packet offset");
            Check(advancingUpdates == PacketCount - 16 && p.Current.visual.transform.position.x > 30f
                && monotonic && bounded, name + " rendered position keeps advancing within 120ms authority bound");
            Check(p.sourceClockAnomalies == 0, name + " latency is not a positive clock anomaly");
            Console.WriteLine("TRACE " + name + " accepted=" + next + " advancingUpdates=" + advancingUpdates
                + " lastSeq=" + p.Current.frame.sequence + " newest=" + p.Current.motion.NewestTime
                + " displayedX=" + p.Current.visual.transform.position.x + " holdFrames=" + p.Current.clock.holdFrames);
            return p;
        }

        private static void RejectionChecks(EtgMultiplayerPlugin p)
        {
            PlayerShot shot = p.Current;
            uint seq = shot.frame.sequence, source = shot.frame.sourceMillis;
            float newest = shot.motion.NewestTime, arrived = shot.frame.lastPacket, x = shot.frame.position.x;
            Time.unscaledTime += .01f;
            bool handled = p.Receive(seq, source, 90) && p.Receive(seq - 1, source - 50, 91);
            Check(handled && p.shotStaleSequenceDrops == 2 && shot.frame.sequence == seq
                && shot.frame.position.x == x && shot.motion.NewestTime == newest && shot.frame.lastPacket == arrived,
                "duplicate/older seq cannot update history, state or TTL");
            byte[] wrong = Packet(seq + 1, source + 50, 92, false);
            ProjectileWire.WriteUInt16(wrong, PlayerShotHeaderSize + 4, 39);
            handled = p.HandlePlayerShots(wrong);
            Check(handled && p.shotDescriptionDrops == 1 && shot.frame.sequence == seq && shot.frame.lastPacket == arrived,
                "same-id description mismatch remains rejected");
            wrong = Packet(seq + 1, source + 50, 92, false);
            ProjectileWire.WriteUInt32(wrong, 16, 12);
            Check(!p.HandlePlayerShots(wrong) && shot.frame.sequence == seq && shot.frame.lastPacket == arrived,
                "owner binding mismatch remains rejected");
            Check(p.Receive(seq + 1, source + 50, x + .5f) && shot.frame.sequence == seq + 1
                && shot.motion.NewestTime > newest, "valid late sample still follows rejected packets");
            newest = shot.motion.NewestTime;
            int coalesced = shot.motion.coalescedArrivals;
            Check(p.Receive(seq + 2, source + 50, x + .6f) && shot.frame.sequence == seq + 2
                && shot.motion.NewestTime == newest && shot.motion.coalescedArrivals == coalesced + 1,
                "equal source time retains existing history coalescing");
        }

        private static void PositiveAnomalyCheck(EtgMultiplayerPlugin p)
        {
            PlayerShot shot = p.Current;
            uint seq = shot.frame.sequence, source = shot.frame.sourceMillis;
            float newest = shot.motion.NewestTime, x = shot.frame.position.x;
            Time.unscaledTime += .05f;
            Check(p.Receive(seq + 1, source + 2000, 90) && p.sourceClockAnomalies == 1
                && shot.clock.anomalyFrames == 1 && shot.frame.sequence == seq && shot.frame.position.x == x
                && shot.motion.NewestTime == newest && shot.frame.lastPacket == Time.unscaledTime,
                "positive drift over 250ms still holds history and retains existing TTL behavior");
            Check(p.Receive(seq + 2, source + 50, x + .5f) && shot.frame.sequence == seq + 2
                && shot.motion.NewestTime > newest, "valid sample resumes after positive anomaly");
        }

        private static void PausedPresentationClockChecks()
        {
            Time.unscaledTime = 10f;
            BraveTime.DeltaTime = 0f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = 2 };
            p.replicaPresentationTime = 9.925f;
            Check(p.Receive(1, 10000, 0f), "first teammate sample is accepted during hit-stop");
            PlayerShot shot = p.Current;
            float pausedDisplayTime = shot.clock.DisplayTime;
            Time.unscaledTime = 10.4f;
            bool accepted = p.Receive(2, 10350, .5f);
            Check(accepted && shot.frame.sequence == 2 && shot.motion.Count == 2
                && p.sourceClockAnomalies == 0,
                "valid teammate samples remain accepted while the local presentation clock is paused");
            Check(shot.clock.DisplayTime == pausedDisplayTime,
                "receiving teammate samples does not advance the paused presentation clock");
            p.TickTeammateShots(0f);
            Vector3 frozenPosition = shot.visual.transform.position;
            bool stayedFrozen = true;
            for (uint sequence = 3; sequence <= 18; sequence++)
            {
                Time.unscaledTime = 10.4f + (sequence - 2) * .05f;
                accepted &= p.Receive(sequence, 10350 + (sequence - 2) * 50, sequence * .5f);
                p.TickTeammateShots(0f);
                Vector3 position = shot.visual.transform.position;
                stayedFrozen &= Near(position.x, frozenPosition.x)
                    && Near(position.y, frozenPosition.y) && Near(position.z, frozenPosition.z);
            }
            Check(accepted && shot.frame.sequence == 18 && shot.motion.Count == 8,
                "paused receive continues through a full history rollover");
            Check(stayedFrozen && shot.clock.DisplayTime == pausedDisplayTime,
                "paused rendering stays at the displayed point after history eviction");
            p.Render(Time.unscaledTime + Dt);
            Check(shot.visual.transform.position.x > frozenPosition.x,
                "teammate motion resumes after local hit-stop");
        }

        private static void StreamEndChecks(EtgMultiplayerPlugin p, EtgMultiplayerPlugin ended)
        {
            PlayerShot shot = p.Current;
            float arrival = shot.frame.lastPacket, bound = shot.frame.position.x + Speed * SourceSampleClock.ExtrapolationLimit;
            float settled = 0;
            for (int i = 1; i <= 42; i++)
            {
                p.Render(arrival + i / 60f);
                if (i == 30) settled = shot.visual.transform.position.x;
            }
            Check(Near(settled, bound) && Near(shot.visual.transform.position.x, settled),
                "stopped stream extrapolates at most 120ms then holds position");
            GameObject visual = shot.visual.gameObject;
            p.Render(arrival + .75f);
            Check(p.teammateShots.Count == 1 && !visual.destroyed, "750ms TTL boundary remains inclusive");
            p.Render(arrival + .751f);
            Check(p.teammateShots.Count == 0 && visual.destroyed && p.teammateShotsEnded == 1,
                "stopped stream expires after 750ms");

            shot = ended.Current;
            visual = shot.visual.gameObject;
            bool handled = ended.HandlePlayerShotEnds(Packet(100, shot.frame.sourceMillis, 0, true));
            handled &= ended.Receive(101, shot.frame.sourceMillis + 50, 32);
            Check(handled && ended.teammateShots.Count == 0 && visual.destroyed && ended.teammateShotsEnded == 1
                && ended.shotEndedLatchDrops == 1, "0x78 destroys immediately and late 0x77 cannot resurrect");
        }

        private static void GunBatchChecks()
        {
            var source = new PeerHandle { id=101 }; Time.unscaledTime=Start;
            foreach(ushort bad in new ushort[]{73,940,65535}) {
                var fresh=new EtgMultiplayerPlugin(); Peer origin=fresh.remotePlayers[1]; fresh.peers.Add(source,origin);
                byte[] one=Packet(1,10000,10,false); ProjectileWire.WriteUInt16(one,PlayerShotHeaderSize+4,bad);
                fresh.RelayPlayerShotPacket(one,source,false);
                Check(fresh.teammateShots.Count==0 && fresh.playerShotProduction.Count==0 && origin.highestPlayerShotId==0,
                    "0x77 invalid gun rejected before receiver and relay queue: "+bad);
            }
            var p=new EtgMultiplayerPlugin(); Peer peer=p.remotePlayers[1]; p.peers.Add(source,peer);
            byte[] first=Packet(1,10000,10,false); ProjectileWire.WriteUInt16(first,PlayerShotHeaderSize+4,0);
            byte[] batch=new byte[PlayerShotHeaderSize+3*PlayerShotRecordSize];Array.Copy(first,batch,first.Length);batch[6]=3;
            for(int i=1;i<3;i++){int at=PlayerShotHeaderSize+i*PlayerShotRecordSize;
                Array.Copy(first,PlayerShotHeaderSize,batch,at,PlayerShotRecordSize);ProjectileWire.WriteUInt32(batch,at,ShotId+(uint)i);
                ProjectileWire.WriteUInt16(batch,at+4,i==1?(ushort)824:(ushort)38);}
            p.RelayPlayerShotPacket(batch,source,false);
            ulong key=PlayerShotKey(1,ShotId);var firstEntry=p.playerShotProduction[key];
            Check(p.teammateShots.Count==3 && p.Current.frame.template==0 && p.playerShotProduction.Count==3 && peer.highestPlayerShotId==ShotId+2
                && BitConverter.ToUInt16(p.playerShotProduction[PlayerShotKey(1,ShotId+1)].record,4)==824,
                "0x77 Lamp and mapped external gun admitted, relay retains wire ID");
            byte[] late=(byte[])batch.Clone(); ProjectileWire.WriteUInt32(late,8,2);ProjectileWire.WriteSingle(late,PlayerShotHeaderSize+12,50f);
            // First record would update a live shot, the second would insert a new one; only the third is invalid.
            ProjectileWire.WriteUInt32(late,PlayerShotHeaderSize+PlayerShotRecordSize,80);
            ProjectileWire.WriteUInt16(late,PlayerShotHeaderSize+2*PlayerShotRecordSize+4,73);
            p.RelayPlayerShotPacket(late,source,false);
            Check(p.Current.frame.sequence==1 && p.Current.frame.position.x==10f && p.teammateShots.Count==3 && p.playerShotSnapshotsReceived==1,
                "0x77 final non-gun rejects updates and new shots atomically");
            Check(p.playerShotProduction.Count==3 && firstEntry.version==1 && peer.highestPlayerShotId==ShotId+2
                && BitConverter.ToSingle(firstEntry.record,12)==10f && !p.playerShotProduction.ContainsKey(PlayerShotKey(1,80)),
                "0x77 bad final record cannot enqueue or replace an earlier relay record");
        }
        public static int Main(string[] args)
        {
            GunBatchChecks();
            if(args.Length==1 && args[0]=="gun-batch") {Console.WriteLine("GUN-BATCH checks="+checks+" failures="+failures);return failures==0?0:1;}
            Check(!SourceClock.Legacy && !PlayerShotModel.Legacy, "default source/model clock branches enabled");
            EtgMultiplayerPlugin low = NetworkRun("steady-40ms", 40, 40, false);
            EtgMultiplayerPlugin step = NetworkRun("step-40-to-400ms", 40, 400, false);
            NetworkRun("first-packet-400ms", 400, 400, false);
            EtgMultiplayerPlugin client = NetworkRun("client-step-40-to-400ms", 40, 400, true);
            RejectionChecks(client);
            PositiveAnomalyCheck(client);
            PausedPresentationClockChecks();
            StreamEndChecks(step, low);
            Console.WriteLine("PLAYER-SHOT-DELAY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
