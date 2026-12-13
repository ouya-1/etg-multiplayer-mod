using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object { public bool destroyed; public static void Destroy(Object value) { if (value != null) value.destroyed = true; } }
    public class GameObject : Object { public Transform transform = new Transform(); public bool active = true; public void SetActive(bool value) { active = value; } }
    public class Material : Object { }
    public class Transform { public Vector3 position; }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; } }
    public partial struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x=x; this.y=y; } public static Vector2 zero { get { return new Vector2(); } } }
}
public class SpeculativeRigidbody { public UnityEngine.Vector2 Velocity; public bool enabled = true; }
public class tk2dBaseSprite { public void UpdateZDepth() { } }
public partial class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel, IsPaused; }
public static class Time { public static float timeScale = 1; }

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private sealed class CoopLife { public bool downed = true; public Guid identity; public int deaths = 1, anchorFloor = 3; }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<uint, GhostShot> ghostShots = new Dictionary<uint, GhostShot>();
        private readonly Dictionary<SpeculativeRigidbody, GhostShot> ghostShotBodies = new Dictionary<SpeculativeRigidbody, GhostShot>();
        private readonly Dictionary<int, GhostShotEmitter> ghostShotEmitters = new Dictionary<int, GhostShotEmitter>();
        private readonly Dictionary<uint, uint> clientEndedGhostShotSeq = new Dictionary<uint, uint>();
        private readonly Dictionary<int, uint> clientSlotClearedSeq = new Dictionary<int, uint>();
        private readonly List<GhostShot> scratchGhostShots = new List<GhostShot>();
        private readonly List<GhostShotFrame> scratchGhostShotFrames = new List<GhostShotFrame>();
        private readonly List<GhostShot> scratchGhostShotClear = new List<GhostShot>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private int mySlot;
        private uint nextGhostShotId, ghostShotSampleSequence, receivedGhostShotSequence;
        private bool receivedGhostShotSequenceKnown;
        private float nextLocalGhostShotAt, ghostShotSendTimer;
        private long ghostShotHits, ghostShotBlocked;
        private int hostFloorCounter = 3, myFloor = 3, visualCreates, physicalCreates;
        private bool hosting = true, IsClient, sessionStarted = true, settlementPending, settlementFinalized, gameOverRequested;
        private Guid ParticipantForSlot(int slot) { return coopLives[slot].identity; }
        private bool TryCoopPosition(int slot, out UnityEngine.Vector2 position) { position = new UnityEngine.Vector2(12, 24); return true; }
        private void CreateGhostShotView(GhostShot shot, bool physical)
        {
            shot.view = new UnityEngine.GameObject();
            shot.sprite = new tk2dBaseSprite();
            shot.material = new UnityEngine.Material();
            if (physical) { shot.body = new SpeculativeRigidbody(); physicalCreates++; }
            else visualCreates++;
        }
        private bool BroadcastWorldPacket(byte[] packet) { sentPackets.Add(packet); return true; }
        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static EtgMultiplayerPlugin Peer(bool client, Guid identity, int slot)
        {
            var peer = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, mySlot = client ? slot : 0 };
            peer.coopLives[slot] = new CoopLife { identity = identity };
            return peer;
        }
        public static int Main()
        {
            Guid identity = Guid.NewGuid();
            for (int slot = 0; slot < 4; slot++)
            {
                var host = Peer(false, identity, slot);
                var client = Peer(true, identity, slot);
                var intent = new GhostShotIntent { Episode = 1, RequestSequence = 1, Angle = 35 };
                byte[] upstream = GhostShotWire.BuildIntent(ProtocolRevision, intent);
                Check(GhostShotWire.ValidateShape(upstream, ProtocolRevision), "intent wire validates slot " + slot);
                host.AcceptGhostShotIntent(slot, GhostShotWire.ReadIntent(upstream));
                Check(host.physicalCreates == 1 && host.sentPackets.Count == 1, "host emits one physical shot slot " + slot);
                byte[] state = host.sentPackets[0];
                Check(GhostShotWire.ValidateShape(state, ProtocolRevision), "host state wire validates slot " + slot);
                client.HandleGhostShotState(state);
                Check(client.visualCreates == 1 && client.ghostShots[1].body == null, "client enters visual creation slot " + slot);
                Check(client.ghostShots[1].frame.X == 12 && client.ghostShots[1].frame.Y == 24
                    && client.ghostShots[1].frame.Angle == 35, "authority spawn geometry arrives slot " + slot);
                client.HandleGhostShotState(state);
                host.AcceptGhostShotIntent(slot, intent);
                Check(client.visualCreates == 1 && host.physicalCreates == 1, "duplicate state and intent do not create twice slot " + slot);
                host.ghostShots[1].frame.X = 18;
                host.ghostShots[1].frame.Age = .4f;
                host.BroadcastGhostShotState();
                client.HandleGhostShotState(host.sentPackets[1]);
                Check(client.ghostShots[1].frame.X == 18 && client.ghostShots[1].frame.Age == .4f,
                    "subsequent state updates existing view slot " + slot);
                UnityEngine.GameObject view = client.ghostShots[1].view;
                host.EndGhostShot(host.ghostShots[1], GhostShotWire.Hit);
                byte[] end = host.sentPackets[2];
                Check(GhostShotWire.ValidateShape(end, ProtocolRevision), "terminal wire validates slot " + slot);
                client.HandleGhostShotEnd(end);
                Check(client.ghostShots.Count == 0 && view.destroyed && !view.active && client.ghostShotHits == 1,
                    "terminal retires view once slot " + slot);
                client.HandleGhostShotEnd(end);
                client.HandleGhostShotState(state);
                Check(client.visualCreates == 1 && client.ghostShotHits == 1, "older state after terminal does not resurrect slot " + slot);
            }

            var batchHost = Peer(false, identity, 1);
            var batchClient = Peer(true, identity, 1);
            for (int shot = 0; shot < 33; shot++)
                batchHost.AcceptGhostShotIntent(1, new GhostShotIntent { Episode = 1, RequestSequence = (uint)(shot + 1), Angle = 0 });
            batchHost.sentPackets.Clear();
            batchHost.BroadcastGhostShotState();
            Check(batchHost.sentPackets.Count == 2, "state spanning maximum records produces two packets");
            batchClient.HandleGhostShotState(batchHost.sentPackets[1]);
            batchClient.HandleGhostShotState(batchHost.sentPackets[0]);
            Check(batchClient.ghostShots.Count == 33, "same sequence reverse-order chunks create all views");
            batchClient.ClearGhostShots(0);
            Check(batchClient.ghostShots.Count == 33, "clearing another slot keeps its ghost shots");
            batchClient.ClearGhostShots(1);
            Check(batchClient.ghostShots.Count == 0, "clearing emitter slot removes its ghost shots");

            var lateLifeClient = Peer(true, identity, 1);
            lateLifeClient.coopLives.Clear();
            lateLifeClient.HandleGhostShotState(batchHost.sentPackets[0]);
            Check(lateLifeClient.visualCreates == 0, "state waits for known downed episode");
            lateLifeClient.coopLives[1] = new CoopLife { identity = identity };
            batchHost.sentPackets.Clear();
            batchHost.BroadcastGhostShotState();
            lateLifeClient.HandleGhostShotState(batchHost.sentPackets[0]);
            Check(lateLifeClient.visualCreates == 32, "next periodic snapshot recovers after life record arrival");
            var wrongEpisode = Peer(true, identity, 1);
            wrongEpisode.coopLives[1].deaths = 2;
            wrongEpisode.HandleGhostShotState(batchHost.sentPackets[0]);
            Check(wrongEpisode.visualCreates == 0, "previous death episode is not replayed");
            byte[] malformed = (byte[])batchHost.sentPackets[0].Clone();
            malformed[5]--;
            Check(!GhostShotWire.ValidateShape(malformed, ProtocolRevision), "invalid revision rejected at packet boundary");
            Console.WriteLine("RESULT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
