using System;
using System.Collections.Generic;
using UnityEngine;

public class BossFinalRobotDeathController : Component { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, ready = true;
        private int myFloor = 7, hostFloorCounter = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor = 7;
            public bool visible = true, gunHidden, hasCapturedBeam;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string text) { }
        private struct StatusLogSample { }
        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat) { LogBoth(message); }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates)
                if (pair.Value.actor == actor && pair.Value.floor == hostFloorCounter)
                { id = pair.Key; return true; }
            id = -1;
            return false;
        }

        private static int multiChecks, multiFailures;
        private static void MultiCheck(bool passed, string name)
        {
            multiChecks++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
            if (!passed) multiFailures++;
        }

        private AIActor MultiEnemy(int id, string guid)
        {
            AIActor actor = new GameObject("enemy-" + id).AddComponent<AIActor>();
            actor.EnemyGuid = guid;
            enemyStates[id] = new EnemyState { actor = actor };
            if (hosting) RegisterMimicBeamOwner(id, enemyStates[id]);
            return actor;
        }

        private static tk2dSpriteCollectionData MultiCollection(string name, string material)
        {
            return new tk2dSpriteCollectionData { name = name, spriteDefinitions = new[] {
                new tk2dSpriteDefinition { material = new Material { name = material } } } };
        }

        private static MimicBeamWire.Frame MultiFrame(ushort enemyId, byte slot, uint sequence)
        {
            var frame = new MimicBeamWire.Frame { EnemyId = enemyId, EmitterSlot = slot,
                Sequence = sequence, Flags = MimicBeamWire.Visible | MimicBeamWire.Damaging,
                Collection = BossChildrenWire.Key("SharedBeamAtlas"), SpriteId = 0,
                X = 10 + slot * 3, Y = 20 + slot, Z = 1,
                Radius = 12, Layer = 9, SortingLayerName = "Foreground",
                SortingOrder = slot, Vertices = new MimicBeamVertex[48], Indices = new ushort[72] };
            for (int quad = 0; quad < 12; quad++)
            {
                int vertex = quad * 4;
                for (int corner = 0; corner < 4; corner++)
                    frame.Vertices[vertex + corner] = new MimicBeamVertex {
                        X = quad + (corner == 1 || corner == 2 ? 1 : 0),
                        Y = corner >= 2 ? 1 : 0, Z = 0,
                        U = corner == 1 || corner == 2 ? .75f : .25f,
                        V = corner >= 2 ? .75f : .5f, NZ = -1,
                        R = (byte)(20 + slot), G = 100, B = 200, A = 255 };
                int index = quad * 6;
                frame.Indices[index] = (ushort)vertex;
                frame.Indices[index + 1] = (ushort)(vertex + 1);
                frame.Indices[index + 2] = (ushort)(vertex + 2);
                frame.Indices[index + 3] = (ushort)(vertex + 2);
                frame.Indices[index + 4] = (ushort)(vertex + 3);
                frame.Indices[index + 5] = (ushort)vertex;
            }
            return frame;
        }

        private static AIBeamShooter MultiShooter(AIActor actor, byte slot, string material)
        {
            AIBeamShooter shooter = actor.gameObject.AddComponent<AIBeamShooter>();
            var collection = MultiCollection("SharedBeamAtlas", material);
            Projectile prefab = new GameObject("beam-prefab-" + slot).AddComponent<Projectile>();
            prefab.gameObject.AddComponent<tk2dTiledSprite>().Collection = collection;
            shooter.beamProjectile = prefab;
            BasicBeamController beam = new GameObject("native-beam-" + slot).AddComponent<BasicBeamController>();
            tk2dBaseSprite sprite = beam.gameObject.AddComponent<tk2dTiledSprite>();
            sprite.Collection = collection;
            var frame = MultiFrame(0, slot, 1);
            var vertices = new Vector3[frame.Vertices.Length];
            var normals = new Vector3[vertices.Length];
            var colors = new Color32[vertices.Length];
            var uv = new Vector2[vertices.Length];
            for (int index = 0; index < vertices.Length; index++)
            {
                MimicBeamVertex vertex = frame.Vertices[index];
                vertices[index] = new Vector3(vertex.X, vertex.Y, vertex.Z);
                normals[index] = new Vector3(vertex.NX, vertex.NY, vertex.NZ);
                colors[index] = new Color32(vertex.R, vertex.G, vertex.B, vertex.A);
                uv[index] = new Vector2(vertex.U, vertex.V);
            }
            int[] indices = new int[frame.Indices.Length];
            for (int index = 0; index < indices.Length; index++) indices[index] = frame.Indices[index];
            Mesh mesh = new Mesh { vertices = vertices, normals = normals, colors32 = colors,
                uv = uv, triangles = indices };
            beam.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            beam.gameObject.AddComponent<MeshRenderer>().sortingLayerName = "Foreground";
            beam.gameObject.layer = frame.Layer;
            beam.transform.position = new Vector3(frame.X, frame.Y, frame.Z);
            beam.State = BasicBeamController.BeamState.Firing;
            beam.HitsPlayers = true;
            shooter.SetBeam(beam);
            return shooter;
        }

        private static void MultiDeliver(EtgMultiplayerPlugin client, MimicBeamWire.Frame frame)
        {
            for (int chunk = MimicBeamWire.FragmentCount(frame) - 1; chunk >= 0; chunk--)
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, chunk));
        }

        private static MimicBeamWire.Replay.Entry MultiEntry(EtgMultiplayerPlugin client, int beamId)
        {
            foreach (var pair in client.mimicBeamReplay.Entries)
                if (pair.Key == beamId) return pair.Value;
            return null;
        }

        private static void MultiVolley(int count, string guid)
        {
            Time.unscaledTime = 10;
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin { IsClient = true };
            AIActor owner = host.MultiEnemy(0, guid);
            AIActor replica = client.MultiEnemy(0, guid);
            var shooters = new AIBeamShooter[count];
            for (byte slot = 0; slot < count; slot++)
            {
                shooters[slot] = MultiShooter(owner, slot, "host-" + slot);
                MultiShooter(replica, slot, "client-" + slot);
            }
            if (guid == MimicBeamGuid)
            {
                GameObject template = new GameObject("mimic-template");
                template.AddComponent<MeshRenderer>();
                template.AddComponent<tk2dTiledSprite>().Collection =
                    replica.GetComponent<AIBeamShooter>().beamProjectile.GetComponent<tk2dBaseSprite>().Collection;
                BraveResources.Prefabs[MimicBeamTemplatePath] = template;
            }
            Instance = host;
            MimicBeamShooterPostfix(shooters[count - 1]);
            host.TickMimicBeams(.05f);
            MultiCheck(host.hostMimicBeams.Count == count && host.hostMimicBeamShooters.Count == count,
                guid + " samples every authored slot including reverse first observation");
            var initial = new List<byte[]>(host.sent);
            for (int packet = initial.Count - 1; packet >= 0; packet--) client.HandleMimicBeam(initial[packet]);
            client.TickMimicBeams(.05f);
            MultiCheck(client.mimicBeamViews.Count == count && client.mimicBeamReplay.Count == count,
                guid + " reversed multipart volleys retain all views");
            for (byte slot = 0; slot < count; slot++)
            {
                int beamId = slot << 16;
                MimicBeamView view;
                bool present = client.mimicBeamViews.TryGetValue(beamId, out view);
                MultiCheck(present && view.enemyId == 0 && view.renderer.enabled && view.damaging
                    && view.authoredMaterial.name == "client-" + slot
                    && view.transform.position.x == 10 + slot * 3 && view.mesh.vertexCount == 48
                    && view.mesh.vertices[47].x == 11 && view.mesh.colors32[0].r == 20 + slot,
                    guid + " slot " + slot + " keeps material geometry pose and damage owner");
            }
            byte stoppedSlot = (byte)(count - 1);
            BeamController stoppedBeam = shooters[stoppedSlot].LaserBeam;
            shooters[stoppedSlot].SetBeam(null);
            int sentBefore = host.sent.Count;
            MimicBeamShooterPostfix(shooters[stoppedSlot]);
            MultiCheck(host.sent.Count == sentBefore + 1 && host.sent[sentBefore][81] == stoppedSlot
                && host.sent[sentBefore][5] == 0, guid + " stop packet keeps emitter slot");
            client.HandleMimicBeam(host.sent[sentBefore]);
            foreach (byte[] packet in initial) client.HandleMimicBeam(packet);
            client.TickMimicBeams(.05f);
            for (byte slot = 0; slot < count; slot++)
                MultiCheck(client.mimicBeamViews[slot << 16].renderer.enabled == (slot != stoppedSlot),
                    guid + " stop and late packets affect only slot " + stoppedSlot + "/" + slot);
            Time.unscaledTime += .06f;
            shooters[stoppedSlot].SetBeam(stoppedBeam);
            host.sent.Clear();
            MimicBeamShooterPostfix(shooters[stoppedSlot]);
            foreach (byte[] packet in host.sent) client.HandleMimicBeam(packet);
            client.TickMimicBeams(.05f);
            MultiCheck(client.mimicBeamViews[stoppedSlot << 16].renderer.enabled,
                guid + " emitter resumes after independent cease");
            Time.unscaledTime += .06f;
            owner.healthHaver.IsDead = true;
            host.sent.Clear();
            host.TickMimicBeams(.05f);
            foreach (byte[] packet in host.sent) client.HandleMimicBeam(packet);
            client.TickMimicBeams(.05f);
            bool deathCeased = host.sent.Count == count;
            for (byte slot = 0; slot < count; slot++)
                deathCeased &= !host.hostMimicBeams[slot << 16].visible
                    && !client.mimicBeamViews[slot << 16].renderer.enabled
                    && !client.mimicBeamViews[slot << 16].damaging;
            MultiCheck(deathCeased, guid + " native owner death explicitly ceases all emitters before lease expiry");

            AIActor other = client.MultiEnemy(77, "other");
            MultiShooter(other, 0, "other");
            MultiDeliver(client, MultiFrame(77, 0, 1));
            client.TickMimicBeams(.05f);
            for (byte slot = 0; slot < count; slot++)
                client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(0, slot, 1000), ProtocolRevision, 0));
            var removed = new List<MimicBeamView>();
            for (byte slot = 0; slot < count; slot++) removed.Add(client.mimicBeamViews[slot << 16]);
            client.DropMimicBeam(0);
            host.DropMimicBeam(0);
            bool released = true;
            foreach (var view in removed)
                released &= view.gameObject.destroyed && view.mesh.destroyed && view.material.destroyed;
            MultiCheck(released && client.mimicBeamViews.Count == 1 && client.mimicBeamViews.ContainsKey(77)
                && client.mimicBeamReplay.Count == 1 && client.mimicBeamPending.Count == 0
                && client.mimicBeamPendingBytes == 0 && host.hostMimicBeams.Count == 0
                && host.hostMimicBeamShooters.Count == 0, guid + " enemy removal clears every slot and leaves other owner");
            client.tombstones.Add(0);
            foreach (byte[] packet in initial) client.HandleMimicBeam(packet);
            MultiCheck(client.mimicBeamPending.Count == 0 && client.mimicBeamReplay.Count == 1,
                guid + " tombstone rejects every emitter before allocating");
            client.ClearMimicBeams();
            MultiCheck(client.mimicBeamViews.Count == 0 && client.mimicBeamReplay.Count == 0
                && client.genericBeamTemplates.Count == 0 && client.mimicBeamPendingBytes == 0,
                guid + " floor reset clears all emitter resources and ordering");
            host.ClearMimicBeams();
        }

        private static void MultiOrderingAndReassembly()
        {
            Time.unscaledTime = 30;
            var endpoint = MultiFrame(ushort.MaxValue, byte.MaxValue, 1);
            byte[] endpointPacket = MimicBeamWire.Encode(endpoint, ProtocolRevision, 0);
            MimicBeamWire.Frame decoded;
            MultiCheck(MimicBeamWire.TryRead(endpointPacket, ProtocolRevision, out decoded)
                && decoded.EnemyId == ushort.MaxValue && decoded.EmitterSlot == byte.MaxValue
                && decoded.BeamId == 0xFFFFFF && endpointPacket.Length <= WireProtocol.MaxInnerPayload,
                "wire roundtrips both identity endpoints without growing the packet");
            var client = new EtgMultiplayerPlugin { IsClient = true };
            AIActor actor = client.MultiEnemy(13, "four-slot");
            for (byte slot = 0; slot < 4; slot++) MultiShooter(actor, slot, "slot-" + slot);
            var frames = new MimicBeamWire.Frame[4];
            for (byte slot = 0; slot < 4; slot++)
            {
                frames[slot] = MultiFrame(13, slot, 1);
                client.HandleMimicBeam(MimicBeamWire.Encode(frames[slot], ProtocolRevision, 0));
            }
            MultiCheck(client.mimicBeamPending.Count == 4,
                "same enemy same sequence has four independent pending frames");
            byte[] conflict = MimicBeamWire.Encode(frames[0], ProtocolRevision, 0);
            conflict[MimicBeamWire.HeaderSize + 10]++;
            client.HandleMimicBeam(conflict);
            MultiCheck(client.mimicBeamPending.Count == 3
                && !client.mimicBeamReplay.CanAcceptSequence(13, 1)
                && client.mimicBeamReplay.CanAcceptSequence(frames[1].BeamId, 1),
                "conflicting duplicate poisons only its emitter");
            for (int slot = 3; slot >= 1; slot--)
                client.HandleMimicBeam(MimicBeamWire.Encode(frames[slot], ProtocolRevision, 1));
            client.TickMimicBeams(.05f);
            MultiCheck(client.mimicBeamViews.Count == 3 && client.mimicBeamPendingBytes == 0,
                "sibling assemblies complete after another emitter conflict");
            MultiCheck(MultiEntry(client, frames[0].BeamId).Frame == null,
                "rejected emitter retains only its ordering watermark");
            var missing = MultiFrame(13, 2, 2);
            missing.Collection = BossChildrenWire.Key("missing-atlas");
            MultiDeliver(client, missing);
            client.TickMimicBeams(.05f);
            MultiCheck(!client.mimicBeamViews[missing.BeamId].renderer.enabled
                && client.mimicBeamViews[frames[1].BeamId].renderer.enabled
                && client.mimicBeamViews[frames[3].BeamId].renderer.enabled,
                "one emitter resource miss hides only that emitter");
            var leader = MimicBeamWire.HeaderOnly(MimicBeamWire.Encode(frames[1], ProtocolRevision, 0));
            leader.Vertices = new MimicBeamVertex[48]; leader.Indices = new ushort[72];
            int startVertex, vertexCount, startIndex, indexCount;
            MultiCheck(!MimicBeamWire.ReadInto(MimicBeamWire.Encode(frames[2], ProtocolRevision, 0),
                ProtocolRevision, leader, out startVertex, out vertexCount, out startIndex, out indexCount)
                && !MimicBeamWire.MatchesSlice(MimicBeamWire.Encode(frames[2], ProtocolRevision, 0),
                    ProtocolRevision, leader), "slice identity rejects a different emitter with same sequence");
            var replay = new MimicBeamWire.Replay();
            MultiCheck(replay.Accept(MultiFrame(13, 0, 100), 30, false)
                && replay.Accept(MultiFrame(13, 1, 1), 30, false)
                && replay.Accept(MultiFrame(13, 2, uint.MaxValue), 30, false)
                && replay.Accept(MultiFrame(13, 2, 1), 30, false),
                "sequence ordering and wrap are independent per emitter");
            Time.unscaledTime = 30.3f;
            MultiDeliver(client, MultiFrame(13, 3, 2));
            Time.unscaledTime = 30.36f;
            client.TickMimicBeams(.05f);
            MultiCheck(!client.mimicBeamViews[frames[1].BeamId].renderer.enabled
                && client.mimicBeamViews[frames[3].BeamId].renderer.enabled,
                "refreshing one emitter does not extend a sibling visible lease");
            client.ClearMimicBeams();

            Time.unscaledTime = 40;
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 0, 1), ProtocolRevision, 0));
            Time.unscaledTime = 40.2f;
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 1, 1), ProtocolRevision, 0));
            Time.unscaledTime = 40.26f;
            client.TickMimicBeams(.05f);
            MultiCheck(client.mimicBeamPending.Count == 1
                && client.mimicBeamReplay.CanAcceptSequence(13 | (1 << 16), 1)
                && !client.mimicBeamReplay.CanAcceptSequence(13, 1),
                "reassembly timeout expires only its emitter");
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 1, 1), ProtocolRevision, 1));
            client.TickMimicBeams(.05f);
            MultiCheck(client.mimicBeamViews.ContainsKey(13 | (1 << 16)),
                "fresh sibling still completes after timeout");
            client.ClearMimicBeams();

            Time.unscaledTime = 50;
            for (uint sequence = 1; sequence <= MimicBeamWire.MaxPendingFramesPerEmitter; sequence++)
                client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 0, sequence), ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 0, 100), ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 1, 1), ProtocolRevision, 0));
            MultiCheck(client.mimicBeamPending.Count == MimicBeamWire.MaxPendingFramesPerEmitter + 1,
                "one emitter pending quota does not consume sibling quota");
            client.HandleMimicBeam(MimicBeamWire.Encode(MultiFrame(13, 1, 1), ProtocolRevision, 1));
            MultiCheck(client.mimicBeamPending.Count == MimicBeamWire.MaxPendingFramesPerEmitter,
                "accepting a sibling does not prune older emitter sequences");
            client.DropMimicBeam(13);
            MultiCheck(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0
                && client.mimicBeamReplay.Count == 0, "terminal cleanup includes pending-only emitters");
        }

        private static void MultiNativeOwnerCases()
        {
            Time.unscaledTime = 60;
            var rat = new EtgMultiplayerPlugin { hosting = true };
            AIActor owner = rat.MultiEnemy(5, MetalGearRatBeamGuid);
            for (byte slot = 0; slot < 5; slot++) MultiShooter(owner, slot, "rat-" + slot);
            Instance = rat;
            foreach (AIBeamShooter shooter in owner.GetComponents<AIBeamShooter>()) MimicBeamShooterPostfix(shooter);
            rat.TickMimicBeams(.05f);
            bool firstOnly = rat.hostMimicBeams.Count == 1;
            foreach (byte[] packet in rat.sent) firstOnly &= packet[81] == 0;
            MultiCheck(firstOnly, "rat holds keep slots one through four out of MimicBeam");
            rat.enemyStates.Remove(5);
            Time.unscaledTime += .06f;
            rat.TickMimicBeams(.05f);
            MultiCheck(rat.hostMimicBeams.Count == 0 && rat.hostMimicBeamShooters.Count == 0,
                "host periodic removal releases all shooter mappings");

            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin { IsClient = true };
            AIActor source = host.MultiEnemy(7, BeholsterBeamGuid);
            AIActor target = client.MultiEnemy(7, BeholsterBeamGuid);
            AIBeamShooter authored = MultiShooter(source, 0, "beholster");
            var controller = source.gameObject.AddComponent<BeholsterController>();
            controller.LaserBeam = (BasicBeamController)authored.LaserBeam;
            controller.beamModule = new ProjectileModule();
            controller.beamModule.projectiles.Add(authored.beamProjectile);
            EnemyDatabase.Prefabs[BeholsterBeamGuid] = source;
            Instance = host;
            BeholsterBeamPostfix(controller);
            host.TickMimicBeams(.05f);
            foreach (byte[] packet in host.sent) client.HandleMimicBeam(packet);
            client.TickMimicBeams(.05f);
            MultiCheck(target != null && host.hostMimicBeams.Count == 1
                && client.mimicBeamViews.Count == 1 && client.mimicBeamViews[7].renderer.enabled,
                "Beholster controller-only capture remains slot zero");
            source.healthHaver.IsDead = true;
            Time.unscaledTime += .06f;
            host.sent.Clear();
            BeholsterBeamPostfix(controller);
            foreach (byte[] packet in host.sent) client.HandleMimicBeam(packet);
            client.TickMimicBeams(.05f);
            MultiCheck(!client.mimicBeamViews[7].renderer.enabled,
                "single controller death emits its original slot-zero cease");
            host.ClearMimicBeams(); client.ClearMimicBeams(); rat.ClearMimicBeams();
        }

        private static void MultiLateAttachDuringLoad()
        {
            Time.unscaledTime = 65;
            var host = new EtgMultiplayerPlugin { hosting = true, ready = false };
            AIActor owner = host.MultiEnemy(9, "late-attach-fixture");
            AIBeamShooter shooter = MultiShooter(owner, 0, "late-attach");
            Instance = host;
            MimicBeamShooterPostfix(shooter);
            MultiCheck(host.sent.Count == 0, "beam attached during load emits nothing while the gate is closed");
            host.ready = true;
            host.TickMimicBeams(.05f);
            HostMimicBeam beam;
            MultiCheck(host.hostMimicBeams.TryGetValue(9, out beam) && beam.visible && host.sent.Count > 0,
                "first ready tick samples a beam attached while the gate was closed");
            host.ClearMimicBeams();
        }

        public static int RunMultiEmitterTests()
        {
            MultiLateAttachDuringLoad();
            MultiVolley(1, MimicBeamGuid);
            MultiVolley(2, "shelleton-fixture");
            MultiVolley(4, "detonator-fixture");
            MultiOrderingAndReassembly();
            MultiNativeOwnerCases();
            Console.WriteLine("Mimic beam multi emitter: " + multiChecks + " checks, " + multiFailures + " failures.");
            return multiFailures == 0 ? 0 : 1;
        }
    }
}

public static class MimicBeamMultiEmitterTests
{
    public static int Main()
    {
        int wireResult = MimicBeamWireTests.Main();
        int runtimeResult = EtgMultiplayer.EtgMultiplayerPlugin.RunMultiEmitterTests();
        return wireResult == 0 && runtimeResult == 0 ? 0 : 1;
    }
}
