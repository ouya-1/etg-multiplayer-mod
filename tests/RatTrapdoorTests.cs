using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }

    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, IsClient;
        private byte mySlot;
        private uint environmentRequestCounter;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private int myFloor = 1;
        private const byte ProtocolRevision = 255, EnvironmentAckApplied = 1, EnvironmentAckBusy = 3;
        private readonly List<byte[]> outgoing = new List<byte[]>();
        private bool EnvironmentSceneReady() { return true; }
        private static int EnvironmentId(byte kind, ResourcefulRatMinesHiddenTrapdoor door) { return 101; }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint transaction) { outgoing.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { outgoing.Add(packet); return true; }
        private static int checks;

        private sealed class Side
        {
            internal EtgMultiplayerPlugin Plugin;
            internal GameManager Manager;
            internal ResourcefulRatMinesHiddenTrapdoor Door;
            internal Minimap Map = new Minimap();
            internal void Select()
            { Instance = Plugin; GameManager.Instance = Manager; Minimap.Instance = Map; }
        }

        private static Side NewSide(string role, int width = 100)
        {
            Side side = new Side { Plugin = new EtgMultiplayerPlugin {
                sessionStarted = role != "offline", IsClient = role == "client", mySlot = (byte)(role == "client" ? 1 : 0) },
                Manager = new GameManager(), Door = new ResourcefulRatMinesHiddenTrapdoor() };
            side.Select();
            DungeonData data = side.Manager.Dungeon.data;
            data.cellData = new CellData[width][];
            for (int horizontal = 0; horizontal < width; horizontal++)
            {
                data.cellData[horizontal] = new CellData[100];
                for (int vertical = 0; vertical < 100; vertical++)
                    data.cellData[horizontal][vertical] = new CellData(new IntVector2(horizontal, vertical));
            }
            data.rooms.Add(new RoomHandler(new CellArea(new IntVector2(1, 1), new IntVector2(20, 20))));
            side.Manager.PrimaryPlayer.CurrentRoom = data.rooms[0];
            side.Manager.PrimaryPlayer.Velocity = new Vector2();
            side.Door.FixtureInitialize();
            DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
            side.Door.FixtureLate();
            return side;
        }

        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }

        private static void Tick(Side side)
        {
            side.Select(); Time.unscaledTime += 0.11f;
            side.Plugin.TickRatTrapdoors(0.11f);
        }

        private static List<byte[]> Take(Side side)
        {
            List<byte[]> packets = new List<byte[]>(side.Plugin.outgoing);
            side.Plugin.outgoing.Clear();
            return packets;
        }

        private static void DeliverRequests(Side host, List<byte[]> packets)
        {
            host.Select();
            foreach (byte[] packet in packets)
            {
                Check(RatTrapdoorWire.Valid(packet, ProtocolRevision) && packet[5] == 1,
                    "client native operation produces a valid environment request");
                Check(host.Plugin.ApplyRatTrapdoorRequest(RatTrapdoorWire.Read(packet)) == EnvironmentAckApplied,
                    "host applies the decoded native operation");
            }
        }

        private static void DeliverStates(Side client, List<byte[]> packets)
        {
            client.Select();
            foreach (byte[] packet in packets)
            {
                Check(RatTrapdoorWire.Valid(packet, ProtocolRevision), "authority snapshot fits the bounded environment wire");
                client.Plugin.HandleRatTrapdoorState(RatTrapdoorWire.Read(packet));
            }
            Tick(client);
        }

        private static void DirtyAndNativeLocal()
        {
            Side offline = NewSide("offline");
            offline.Manager.PrimaryPlayer.Velocity = new Vector2(1, 0);
            offline.Door.FixtureLate();
            Check(offline.Door.FixtureTexture.uploads == 1 && offline.Door.FixtureColors[32 * 64 + 32].r > 0f,
                "offline native player movement changes and uploads its mask");
            offline.Manager.PrimaryPlayer.Velocity = new Vector2();
            offline.Door.FixtureLate(); offline.Door.FixtureLate();
            Check(offline.Door.FixtureTexture.uploads == 1 && !offline.Door.FixtureDirty,
                "native upload clears dirty so idle digging never reuploads");
            offline.Door.OnNearbyExplosion(new Vector3(12, 12, 0));
            Check(offline.Door.RevealPercentage == 0.125f, "offline nearby explosion retains the native increment");
            offline.Door.OnNearbyExplosion(new Vector3(100, 100, 0));
            Check(offline.Door.RevealPercentage == 0.125f, "native far explosion does not reveal the trapdoor");
            offline.Door.OnBlank();
            Check(offline.Door.RevealPercentage == 0.3f, "offline blank retains the native partial reveal ceiling");
            offline.Door.Lock.Interact(offline.Manager.PrimaryPlayer);
            Check(offline.Door.Lock.IsLocked, "a player without a normal key cannot unlock the entrance");
            Side host = NewSide("host"); host.Manager.PrimaryPlayer.Velocity = new Vector2(1, 0);
            host.Door.FixtureLate(); Tick(host);
            Check(host.Door.FixtureColors[32 * 64 + 32].r > 0f && Take(host).Count > 0,
                "host native movement also publishes authoritative digging");
        }

        private static void RemoteDigAndEffects()
        {
            Side host = NewSide("host"), client = NewSide("client");
            client.Manager.PrimaryPlayer.Velocity = new Vector2(1, 0);
            client.Door.FixtureLate(); Tick(client);
            List<byte[]> requests = Take(client);
            Check(requests.Count == 1 && RatTrapdoorWire.Read(requests[0]).Operation == RatTrapdoorWire.Dig,
                "client native movement submits digging rather than only host state");
            Check(client.Door.FixtureColors[32 * 64 + 32].r == 0f && client.Manager.PrimaryPlayer.OverrideDustUp != null,
                "client retains native dust while awaiting the authoritative mask");
            DeliverRequests(host, requests); host.Door.FixtureLate(); Tick(host);
            Check(host.Door.FixtureColors[32 * 64 + 32].r > 0f && host.Manager.PrimaryPlayer.Velocity.magnitude == 0,
                "remote digging changes the host mask while the host is stationary");
            client.Manager.PrimaryPlayer.Velocity = new Vector2();
            DeliverStates(client, Take(host));
            Check(Math.Abs(client.Door.FixtureColors[32 * 64 + 32].r - host.Door.FixtureColors[32 * 64 + 32].r) <= 1f / 255f,
                "client receives the host digging mask within its byte encoding precision");
            int uploads = client.Door.FixtureTexture.uploads;
            Tick(client); Tick(client);
            Check(client.Door.FixtureTexture.uploads == uploads && Take(client).Count == 0,
                "stationary client neither uploads texture nor sends digging requests");
            host.Select(); host.Door.OnNearbyExplosion(new Vector3(12, 12, 0));
            client.Select(); client.Door.OnNearbyExplosion(new Vector3(12, 12, 0));
            Check(Take(client).Count == 0 && client.Door.RevealPercentage == 0f && host.Door.RevealPercentage == 0.125f,
                "replayed host explosion never emits a new trapdoor request");
            pendingPlayerExplosionSource = CapturePlayerExplosionSource(new Projectile { Owner = client.Manager.PrimaryPlayer });
            IEnumerator explosion = ExplosionCallbackEndpoint(client.Door);
            PlayerExplosionIteratorPostfix(ref explosion);
            Check(explosion.MoveNext() && activePlayerExplosionSource == null,
                "existing player explosion scope is released at the yield endpoint");
            Check(!explosion.MoveNext() && activePlayerExplosionSource == null,
                "existing player explosion scope resumes and restores around the trapdoor callback");
            DeliverRequests(host, Take(client));
            Check(host.Door.RevealPercentage == 0.25f, "a separate local player explosion adds one native increment after the host explosion");
            client.Select(); client.Door.OnBlank();
            host.Manager.PrimaryPlayer.CurrentRoom = new RoomHandler(new CellArea(new IntVector2(50, 50), new IntVector2(5, 5)));
            DeliverRequests(host, Take(client));
            Check(host.Door.RevealPercentage == 0.3f, "client blank retains its own room despite the host being elsewhere");
        }

        private static IEnumerator ExplosionCallbackEndpoint(ResourcefulRatMinesHiddenTrapdoor door)
        {
            yield return null;
            door.OnNearbyExplosion(new Vector3(12, 12, 0));
        }

        private static void RemoteDigCompletesReveal()
        {
            Side host = NewSide("host"), client = NewSide("client");
            client.Manager.PrimaryPlayer.Velocity = new Vector2(1, 0);
            for (int horizontal = 0; horizontal < 4; horizontal++)
                for (int vertical = 0; vertical < 4; vertical++)
                {
                    client.Select();
                    client.Manager.PrimaryPlayer.SpriteBottomCenter = new Vector2(10.5f + horizontal, 10.5f + vertical);
                    for (int step = 0; step < 20; step++) client.Door.FixtureLate();
                    Tick(client); DeliverRequests(host, Take(client));
                    host.Door.FixtureLate();
                }
            Check(host.Door.routines.Count == 1 && host.Door.RevealPercentage > 0f,
                "client-only native digging starts gradual reveal without goop blank or explosion");
            for (int step = 0; step < 25; step++) { host.Door.FixtureStep(); host.Door.FixtureLate(); }
            Tick(host); DeliverStates(client, Take(host));
            Check(host.Door.RevealPercentage == 1f && client.Door.RevealPercentage == 1f
                && !host.Door.Lock.Suppress && !client.Door.Lock.Suppress
                && host.Door.Lock.IsLocked && client.Door.Lock.IsLocked,
                "client-only excavation reveals the shared entrance but preserves its normal lock");
        }

        private static void RemoteGoopOpenAndRecovery()
        {
            Side host = NewSide("host"), client = NewSide("client", 300);
            for (int horizontal = 0; horizontal < 16; horizontal++)
                for (int vertical = 0; vertical < 16; vertical++)
                    DeadlyDeadlyGoopManager.allGoopPositionMap[new IntVector2(40 + horizontal, 40 + vertical)] = new object();
            client.Door.FixtureLate(); Tick(client);
            List<byte[]> requests = Take(client);
            Check(requests.Count == 1 && RatTrapdoorWire.Read(requests[0]).Operation == RatTrapdoorWire.Goop,
                "native client gooped cells are reported as one compact cell set");
            DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
            DeliverRequests(host, requests); host.Door.FixtureLate();
            Check(host.Door.FixtureColors[0].r == 1f && host.Door.routines.Count == 1,
                "remote goop reaches the native reveal threshold without host goop");
            for (int step = 0; step < 25; step++) { host.Door.FixtureStep(); host.Door.FixtureLate(); }
            Check(host.Door.RevealPercentage == 1f && !host.Door.Lock.Suppress && host.Map.icons == 1,
                "native gradual reveal exposes one lock and minimap icon");
            Check(host.Manager.Dungeon.data.rooms.Count == 1 && host.Door.FixtureRoom == null,
                "revealing the door never bypasses its normal lock");
            host.Manager.PrimaryPlayer.carriedConsumables.KeyBullets = 1;
            host.Door.Lock.Interact(host.Manager.PrimaryPlayer);
            Check(!host.Door.Lock.IsLocked && host.Manager.PrimaryPlayer.carriedConsumables.KeyBullets == 0,
                "native NORMAL lock consumes exactly the opener's key");
            host.Door.FixtureLate();
            Check(host.Manager.Dungeon.data.rooms.Count == 4 && host.Door.FixtureRoom.area.basePosition.x == 106,
                "native Open creates the authored three-room cluster");
            Check(host.Door.FixtureRoom.connectedRooms.Count == 1
                && host.Manager.Dungeon.data.rooms[2].connectedRooms.Count == 2,
                "native runtime cluster links the minecart and two secret rooms");
            Tick(host); List<byte[]> opened = Take(host);
            client.Select(); client.Door.Lock.IsLocked = false; client.Door.Open();
            Check(client.Door.FixtureRoom == null, "client cannot create rooms before the authoritative open state");
            DeliverStates(client, opened);
            Check(client.Door.FixtureRoom != null && client.Manager.Dungeon.data.rooms.Count == 4,
                "authoritative open replays the complete native three-room creation");
            Check(client.Door.FixtureColors[0].r == 1f && client.Door.FixtureColors[0].g == 1f
                && client.Door.FixtureColors[0].b == 1f && client.Door.FixtureColors[0].a == 1f,
                "authoritative mask preserves native goop white RGBA");
            Check(client.Door.FixtureRoom.area.basePosition.x == 106 && client.Manager.Dungeon.data.Width == 300,
                "runtime cluster uses the host origin even with wider client dungeon data");
            Check(client.Manager.Dungeon.data[new IntVector2(11, 11)].targetPitfallRoom == client.Door.FixtureRoom
                && !client.Manager.Dungeon.data[new IntVector2(11, 11)].forceAllowGoop
                && client.Door.spriteAnimator.plays == 1,
                "native Open assigns the real pitfall target and entrance animation");
            client.Door.FixtureStep();
            Check(!client.Manager.Dungeon.data[new IntVector2(11, 11)].fallingPrevented,
                "native flagging continuation enables falling after its authored wait endpoint");
            DeliverStates(client, opened);
            Check(client.Manager.Dungeon.data.rooms.Count == 4 && client.Door.spriteAnimator.plays == 1,
                "duplicate open state creates no duplicate cluster or animation");
            Side late = NewSide("client", 60);
            DeliverStates(late, opened);
            Check(late.Door.FixtureRoom != null && late.Door.FixtureRoom.area.basePosition.x == 106
                && late.Manager.Dungeon.data.Width == host.Manager.Dungeon.data.Width,
                "late client restores the existing open trapdoor and runtime origin");
            late.Door.Lock.IsLocked = false;
            late.Manager.PrimaryPlayer.IsFlying = true;
            for (int tick = 0; tick < 25; tick++) late.Door.FixtureFlight(late.Manager.PrimaryPlayer);
            Check(late.Manager.PrimaryPlayer.falls == 1, "native flight collider retains the hover-to-fall behavior");
            InteractableLock lair = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT };
            late.Manager.PrimaryPlayer.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727 });
            lair.Interact(late.Manager.PrimaryPlayer);
            Check(!lair.IsLocked && late.Manager.PrimaryPlayer.passiveItems.Count == 0,
                "native personal bitten key still opens and consumes its own lair key");
            Check(host.Manager.PrimaryPlayer.carriedConsumables.KeyBullets == 0
                && client.Manager.PrimaryPlayer.carriedConsumables.KeyBullets == 0,
                "state replay does not charge other players for the entrance key");
        }

        private static void SnapshotResends()
        {
            Side host = NewSide("host");
            Tick(host); Take(host);
            HashSet<byte> resent = new HashSet<byte>();
            bool paced = true;
            for (int tick = 0; tick < 50; tick++)
            {
                Tick(host);
                List<byte[]> packets = Take(host);
                paced &= packets.Count <= 2;
                foreach (byte[] packet in packets) resent.Add(packet[26]);
            }
            Check(paced && resent.Count == RatTrapdoorWire.Chunks,
                "idle authority repeats every snapshot chunk with a two-packet tick budget");
            Check(host.Door.FixtureTexture.uploads == 0,
                "snapshot retransmission does not upload an unchanged native texture");
        }

        private static void ChunkOrderAndWire()
        {
            Side client = NewSide("client");
            byte[] pixels = new byte[RatTrapdoorWire.MaskBytes]; pixels[0] = 200; pixels[512] = 120;
            RatTrapdoorMessage state = new RatTrapdoorMessage { Id = 101, Operation = RatTrapdoorWire.State,
                Sequence = 2, X = 10, Y = 10, Reveal = 0.25f, Pixels = pixels };
            byte[] newest = RatTrapdoorWire.Build(state, ProtocolRevision);
            state.Chunk = 1; state.Sequence = 1; state.Reveal = 0.125f;
            byte[] olderOtherChunk = RatTrapdoorWire.Build(state, ProtocolRevision);
            DeliverStates(client, new List<byte[]> { newest, olderOtherChunk });
            Check(client.Door.RevealPercentage == 0.25f && client.Door.FixtureColors[0].r == 200f / 255f
                && client.Door.FixtureColors[256].r == 120f / 255f,
                "reordered chunks preserve independent pixels without regressing reveal metadata");
            int uploads = client.Door.FixtureTexture.uploads;
            DeliverStates(client, new List<byte[]> { olderOtherChunk, newest });
            Check(client.Door.FixtureTexture.uploads == uploads, "duplicate snapshot chunks cause no texture uploads");
            newest[26] = 16;
            Check(!RatTrapdoorWire.Valid(newest, ProtocolRevision), "wire rejects a chunk outside the native mask");
            byte[] invalid = RatTrapdoorWire.Build(new RatTrapdoorMessage { Id = 101, Sequence = 1,
                Slot = 1, Operation = RatTrapdoorWire.Dig, Digs = new[] { new RatTrapdoorDig { Pixel = 10, Radius = 10, Amount = float.NaN } } }, ProtocolRevision);
            Check(!RatTrapdoorWire.Valid(invalid, ProtocolRevision), "wire rejects a nonfinite digging amount at ingress");
            Check(40 + RatTrapdoorWire.MaxDigs * 8 <= 1164, "largest native-operation batch fits the existing world envelope");
            client.Plugin.ClearRatTrapdoors();
            Check(client.Plugin.ratTrapdoors.Count == 0 && client.Plugin.ratTrapdoorMirrors.Count == 0,
                "floor reset clears trapdoor binding and pending mirror state");
        }

        public static int Main()
        {
            try
            {
                Time.deltaTime = 0.05f;
                Instance = new EtgMultiplayerPlugin();
                Instance.InstallRatTrapdoorHooks(new Harmony("etgm.1268.rat-trapdoor"));
                DirtyAndNativeLocal(); RemoteDigAndEffects(); RemoteDigCompletesReveal(); RemoteGoopOpenAndRecovery();
                SnapshotResends(); ChunkOrderAndWire();
                Console.WriteLine("RAT_TRAPDOOR checks=" + checks + " failures=0 boundary=NATIVE_METHODS_ENGINE_ENDPOINTS window=NOT_USED");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error);
                return error.Message.StartsWith("FAIL ") ? 1 : 2;
            }
        }
    }
}
