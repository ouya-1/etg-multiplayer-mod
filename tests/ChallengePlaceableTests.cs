using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            internal RoomHandler Room;
        }

        private sealed class ChallengeBinding
        {
            internal ChallengeRoomGroup Group;
            internal ushort CatalogId;
        }

        private sealed class ChallengeRoomGroup
        {
            internal RoomHandler Room;
            internal ChallengeManager Manager;
            internal uint Generation;
        }

        private sealed class ForgeHammerBinding
        {
            internal ushort Id;
        }

        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private readonly Dictionary<ForgeHammerController, ForgeHammerBinding> forgeHammers =
            new Dictionary<ForgeHammerController, ForgeHammerBinding>();
        private readonly Dictionary<ushort, ForgeHammerBinding> forgeHammerIds =
            new Dictionary<ushort, ForgeHammerBinding>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<ChallengeModifier> challengeCatalog = new List<ChallengeModifier>();
        private readonly List<byte[]> broadcastPackets = new List<byte[]>();
        private ushort nextForgeHammerId;
        private int TickForgeHammersCalls;
        private bool sessionStarted;
        private bool replayingEnvironment;
        private bool IsClient;
        private const byte ProtocolRevision = 255;
        private const int EnvironmentMinor = 1;
        private static readonly MethodInfo NativeForgeHammerForceStop =
            AccessTools.Method(typeof(ForgeHammerController), "ForceStop");

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return origin.x;
        }

        private bool CanCreateEnemyDummies()
        {
            return true;
        }

        private void FreezeEnvironmentId(int environment, MinorBreakable minor)
        {
        }

        private void RegisterForgeHammer(ForgeHammerController hammer, RoomHandler room, bool unknown)
        {
            if (!forgeHammers.ContainsKey(hammer))
                forgeHammers.Add(hammer, new ForgeHammerBinding());
        }

        private void TickForgeHammers()
        {
            TickForgeHammersCalls++;
        }

        private void BroadcastWorldPacket(byte[] packet)
        {
            broadcastPackets.Add(packet);
        }

        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            if (Instance == null) return null;
            ChallengeBinding binding;
            return Instance.challengeModifierBindings.TryGetValue(modifier, out binding) ? binding.Group : null;
        }

        private List<ChallengeModifier> RoomChallengeCatalog(ChallengeManager manager)
        {
            return challengeCatalog;
        }

        private RoomHandler ResolveRemoteRoom(Peer peer)
        {
            return peer.Room;
        }

        private sealed class FlameCatalog
        {
            internal FlameTrapChallengeModifier Modifier;
            internal DungeonPlaceable Prefab;
            internal readonly List<DungeonPlaceableBehaviour> Behaviors =
                new List<DungeonPlaceableBehaviour>();
        }

        private static FlameCatalog CreateFlameCatalog(RoomHandler room, int variantCount)
        {
            FlameCatalog catalog = new FlameCatalog();
            catalog.Modifier = new FlameTrapChallengeModifier();
            catalog.Prefab = new DungeonPlaceable();
            catalog.Modifier.FlameTrap = catalog.Prefab;
            for (int variant = 0; variant < variantCount; variant++)
            {
                DungeonPlaceableBehaviour behavior = new DungeonPlaceableBehaviour();
                behavior.VariantTag = variant;
                GameObject source = new GameObject();
                source.AddComponent(behavior);
                catalog.Prefab.variantTiers.Add(new PlaceableVariant
                {
                    GetOrLoadPlaceableObject = source
                });
                catalog.Behaviors.Add(behavior);
            }
            return catalog;
        }

        private static RoomHandler CreateRoom(int x, int y)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(x, y);
            room.Epicenter = new IntVector2(4, 5);
            return room;
        }

        private static void ResetHarness()
        {
            UnityEngine.Object.Destroyed.Clear();
            UnityEngine.Random.RangeCalls = 0;
            UnityEngine.Time.unscaledTime = 0f;
            UnityEngine.Time.timeScale = 1f;
            GameManager.Instance = new GameManager();
            ChallengeManager.Instance = new ChallengeManager();
            BraveResources.ManagerObject = null;
            Instance = null;
        }

        private static void ConfigureClientCatalog(EtgMultiplayerPlugin client, RoomHandler room,
            FlameCatalog catalog, int catalogIndex)
        {
            client.IsClient = true;
            client.sessionStarted = true;
            for (int index = 0; index < catalogIndex; index++)
                client.challengeCatalog.Add(new ChallengeModifier());
            client.challengeCatalog.Add(catalog.Modifier);
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            BraveResources.ManagerObject = new GameObject();
            BraveResources.ManagerObject.AddComponent(new ChallengeManager
            {
                ChallengeMode = ChallengeModeType.ChallengeMode
            });
            Instance = client;
        }

        private static ChallengePlaceableWire.Record CreateRecord(uint id, int room, uint generation,
            int locationX, int locationY)
        {
            return new ChallengePlaceableWire.Record
            {
                Id = id,
                Room = room,
                Generation = generation,
                CatalogId = 0,
                Variant = 0,
                Type = ChallengePlaceableWire.Flame,
                Mode = (byte)ChallengeModeType.ChallengeMode,
                LocationX = locationX,
                LocationY = locationY,
                X = locationX + 0.25f,
                Y = locationY + 0.5f,
                Z = 1.75f
            };
        }

        private static int checks;

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition)
            {
                Console.Error.WriteLine("FAIL " + message);
                throw new Exception(message);
            }
        }

        private static void TestHostSelectionAndClientReconstruction()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(-13, 8);
            FlameCatalog catalog = CreateFlameCatalog(room, 3);
            DungeonPlaceable prefab = catalog.Prefab;
            prefab.NextVariant = 2;
            prefab.Factory = delegate
            {
                return new GameObject();
            };
            FlameTrapChallengeModifier modifier = catalog.Modifier;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            host.sessionStarted = true;
            ChallengeRoomGroup group = new ChallengeRoomGroup
            {
                Room = room,
                Generation = 41,
                Manager = new ChallengeManager { ChallengeMode = ChallengeModeType.ChallengeMegaMode }
            };
            host.challengeModifierBindings.Add(modifier, new ChallengeBinding
            {
                Group = group,
                CatalogId = 9
            });

            GameObject hostInstance = host.SpawnRoomChallengePlaceable(modifier, prefab,
                new IntVector2(11, -7), ChallengePlaceableWire.Flame);
            Check(host.challengePlaceables.ContainsKey(1), "host registers placeable identity");
            ChallengePlaceable hostItem = host.challengePlaceables[1];
            Check(hostInstance != null, "host instantiates selected variant");
            Check(hostItem.Record.Id == 1, "host allocates placeable identity");
            Check(hostItem.Record.Variant == 2, "host records nonzero game-selected variant");
            Check(hostItem.Record.CatalogId == 9, "host records catalog identity");
            Check(hostItem.Record.Room == -13, "host records explicit room key");
            Check(hostItem.Record.Generation == 41, "host records room generation");
            Check(hostItem.Record.LocationX == 11 && hostItem.Record.LocationY == -7,
                "host records placement cell");
            Check(hostItem.Record.Mode == (byte)ChallengeModeType.ChallengeMegaMode,
                "host records native challenge mode");

            hostInstance.transform.position = new Vector3(1.25f, -2.5f, 3.75f);
            hostItem.PublishAt = 0f;
            UnityEngine.Time.unscaledTime = 10f;
            host.TickRoomChallengePlaceables();
            Check(host.broadcastPackets.Count == 1, "host publishes one bounded packet");
            byte[] packet = host.broadcastPackets[0];
            Check(packet[4] == 0xEC && packet[7] == ProtocolRevision
                && ChallengePlaceableWire.Valid(packet, ProtocolRevision), "host packet is protocol-valid");
            ChallengePlaceableWire.Record shipped = ChallengePlaceableWire.Read(packet, 0);
            Check(shipped.Variant == 2 && shipped.Room == -13 && shipped.Generation == 41,
                "packet carries selected variant and room identity");
            Check(shipped.X == 1.25f && shipped.Y == -2.5f && shipped.Z == 3.75f,
                "packet carries explicit world coordinates");

            RoomHandler clientRoom = CreateRoom(-13, 8);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            ConfigureClientCatalog(client, clientRoom, catalog, 9);
            Vector3 childOffset = new Vector3(1.75f, -2.25f, 0.5f);
            SpeculativeRigidbody childBody = null;
            catalog.Behaviors[2].Factory = delegate
            {
                GameObject root = new GameObject();
                GameObject child = new GameObject();
                root.AddChild(child, childOffset);
                childBody = new SpeculativeRigidbody();
                child.AddComponent(childBody);
                return root;
            };
            int hostInstantiateCalls = prefab.InstantiateCalls;
            int randomCalls = UnityEngine.Random.RangeCalls;
            client.HandleRoomChallengePlaceables(packet);
            Check(client.challengePlaceables.ContainsKey(1), "client registers shipped identity");
            ChallengePlaceable clientItem = client.challengePlaceables[1];
            Check(clientItem.Record.Variant == 2, "client reconstructs host-selected variant");
            Check(clientItem.Record.CatalogId == 9, "client reconstructs catalog identity");
            Check(clientItem.Record.Room == -13 && clientItem.Record.Generation == 41,
                "client reconstructs room and generation");
            Check(clientItem.Record.LocationX == 11 && clientItem.Record.LocationY == -7,
                "client reconstructs placement cell");
            Check(clientItem.Instance.transform.position.x == 1.25f
                && clientItem.Instance.transform.position.y == -2.5f
                && clientItem.Instance.transform.position.z == 3.75f,
                "client applies explicit world coordinates");
            Check(prefab.InstantiateCalls == hostInstantiateCalls,
                "client does not rerun prefab variant selection");
            Check(UnityEngine.Random.RangeCalls == randomCalls,
                "client consumes zero random variant draws");
            Check(catalog.Behaviors[2].InstantiateCalls == 1
                && catalog.Behaviors[0].InstantiateCalls == 0
                && catalog.Behaviors[1].InstantiateCalls == 0,
                "client instantiates exactly the recorded variant");
            Check(catalog.Behaviors[2].LastLocation.x == 11
                && catalog.Behaviors[2].LastLocation.y == -7,
                "client instantiates at recorded cell");
            Check(childBody != null, "client finds rigidbody through children");
            Check(childBody.ReinitializeCalls == 1,
                "client reinitializes child rigidbody exactly once");
            Check(childBody.LastReinitializePosition.x == 3f
                && childBody.LastReinitializePosition.y == -4.75f
                && childBody.LastReinitializePosition.z == 4.25f,
                "client reinitializes after applying world position and child offset");
        }

        private static void TestCrossPacketAndStaleFrames()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(23, -4);
            FlameCatalog catalog = CreateFlameCatalog(room, 1);
            catalog.Behaviors[0].Factory = delegate
            {
                return new GameObject();
            };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            ConfigureClientCatalog(client, room, catalog, 0);
            List<ChallengePlaceableWire.Record> records = new List<ChallengePlaceableWire.Record>();
            for (int index = 0; index < ChallengePlaceableWire.MaxRecords + 1; index++)
                records.Add(CreateRecord((uint)(100 + index), 23, 52, index, -index));
            Check(ChallengePlaceableWire.MaxRecords == 19, "wire record cap is exercised");
            byte[] first = ChallengePlaceableWire.Write(1, ProtocolRevision, records, 0,
                ChallengePlaceableWire.MaxRecords);
            byte[] second = ChallengePlaceableWire.Write(2, ProtocolRevision, records,
                ChallengePlaceableWire.MaxRecords, 1);
            Check(ChallengePlaceableWire.Valid(first, ProtocolRevision)
                && ChallengePlaceableWire.Valid(second, ProtocolRevision),
                "both split packets are valid");

            client.HandleRoomChallengePlaceables(first);
            client.HandleRoomChallengePlaceables(second);
            Check(client.challengePlaceables.Count == 20,
                "separate packets retain all instances");
            Check(catalog.Behaviors[0].InstantiateCalls == 20,
                "each distinct record instantiates once");
            ChallengePlaceable last = client.challengePlaceables[119];
            GameObject lastInstance = last.Instance;
            int instantiateCalls = catalog.Behaviors[0].InstantiateCalls;

            client.HandleRoomChallengePlaceables(second);
            Check(client.challengePlaceables[119].Instance == lastInstance,
                "duplicate sequence preserves instance identity");
            Check(catalog.Behaviors[0].InstantiateCalls == instantiateCalls,
                "duplicate sequence does not recreate");

            ChallengePlaceableWire.Record staleRecord = CreateRecord(119, 23, 52, 999, 999);
            staleRecord.Flags = ChallengePlaceableWire.Stopped;
            List<ChallengePlaceableWire.Record> stale = new List<ChallengePlaceableWire.Record>
            {
                staleRecord
            };
            byte[] older = ChallengePlaceableWire.Write(1, ProtocolRevision, stale, 0, 1);
            client.HandleRoomChallengePlaceables(older);
            Check(client.challengePlaceables[119].Instance == lastInstance,
                "older frame preserves instance identity");
            Check(client.challengePlaceables[119].Record.LocationX == 19,
                "older frame cannot rewrite placement");
            Check(client.challengePlaceables[119].Record.Flags == 0,
                "older frame cannot inject terminal state");
            Check(catalog.Behaviors[0].InstantiateCalls == instantiateCalls,
                "older frame does not recreate");
        }

        private static void TestLateTerminalRecords()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(31, 12);
            FlameCatalog catalog = CreateFlameCatalog(room, 1);
            catalog.Behaviors[0].Factory = delegate
            {
                GameObject instance = new GameObject();
                instance.AddComponent(new BasicTrapController());
                return instance;
            };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            ConfigureClientCatalog(client, room, catalog, 0);
            ChallengePlaceableWire.Record stopped = CreateRecord(201, 31, 61, 3, 4);
            stopped.Flags = ChallengePlaceableWire.Stopped;
            stopped.Phase = 2;
            stopped.StateTimer = 1.25f;
            stopped.TriggerTimer = -2.5f;
            stopped.DisabledTimer = 3.75f;
            List<ChallengePlaceableWire.Record> stoppedBatch =
                new List<ChallengePlaceableWire.Record> { stopped };
            client.HandleRoomChallengePlaceables(
                ChallengePlaceableWire.Write(1, ProtocolRevision, stoppedBatch, 0, 1));
            ChallengePlaceable lateFlame = client.challengePlaceables[201];
            Check(lateFlame.Instance != null && lateFlame.Trap != null,
                "late terminal snapshot creates stopped flame instance");
            Check(!lateFlame.NativeStarted && lateFlame.Trap.triggerMethod ==
                BasicTrapController.TriggerMethod.Native,
                "stub native Start has not run yet");

            RoomChallengeTrapStartPostfix(lateFlame.Trap);
            Check(lateFlame.NativeStarted, "explicit stub Start marks native initialization");
            Check(lateFlame.Trap.state == BasicTrapController.State.Active,
                "late stopped flame restores active phase");
            Check(lateFlame.Trap.triggerMethod == BasicTrapController.TriggerMethod.Script,
                "late stopped flame cannot randomly trigger");
            Check(lateFlame.Trap.StateTimerValue == 1.25f
                && lateFlame.Trap.TriggerTimerValue == -2.5f
                && lateFlame.Trap.DisabledTimerValue == 3.75f,
                "late stopped flame restores original time fields");

            ChallengePlaceableWire.Record gone = CreateRecord(202, 31, 61, 5, 6);
            gone.Flags = ChallengePlaceableWire.Gone;
            ChallengePlaceableWire.Record broken = CreateRecord(203, 31, 61, 7, 8);
            broken.Flags = ChallengePlaceableWire.Broken;
            List<ChallengePlaceableWire.Record> terminal =
                new List<ChallengePlaceableWire.Record> { gone, broken };
            client.HandleRoomChallengePlaceables(
                ChallengePlaceableWire.Write(2, ProtocolRevision, terminal, 0, 2));
            Check(client.challengePlaceables[202].Instance == null,
                "late Gone terminal record does not respawn");
            Check(client.challengePlaceables[203].Instance == null,
                "late Broken terminal record does not respawn");
            Check(catalog.Behaviors[0].InstantiateCalls == 1,
                "terminal Gone and Broken records instantiate nothing");
        }

        private static void TestFlameOwnershipAndActiveDamage()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(47, -9);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.IsClient = true;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            BasicTrapController clientTrap = new BasicTrapController();
            BasicTrapController hostTrap = new BasicTrapController();
            ChallengePlaceable clientItem = new ChallengePlaceable
            {
                Room = room,
                Trap = clientTrap,
                NativeStarted = true,
                Record = CreateRecord(301, 47, 71, 1, 2)
            };
            ChallengePlaceable hostItem = new ChallengePlaceable
            {
                Room = room,
                Trap = hostTrap,
                NativeStarted = true,
                Record = CreateRecord(302, 47, 71, 3, 4)
            };
            client.challengePlaceables.Add(301, clientItem);
            client.challengeFlameTraps.Add(clientTrap, clientItem);
            host.challengePlaceables.Add(302, hostItem);
            host.challengeFlameTraps.Add(hostTrap, hostItem);

            Instance = host;
            Check(RoomChallengeTrapUpdatePrefix(hostTrap),
                "owner endpoint keeps native flame progression");
            Check(RoomChallengeTrapTriggerPrefix(hostTrap),
                "owner endpoint keeps native flame trigger");
            Instance = client;
            Check(!RoomChallengeTrapUpdatePrefix(clientTrap),
                "client suppresses non-active native flame progression");
            Check(!RoomChallengeTrapTriggerPrefix(clientTrap),
                "client suppresses local flame trigger");

            clientItem.Record.Phase = 2;
            clientItem.Record.StateTimer = 4.125f;
            clientItem.Record.TriggerTimer = -1.5f;
            clientItem.Record.DisabledTimer = 6.25f;
            clientTrap.damageMethod = BasicTrapController.DamageMethod.PlaceableFootprint;
            client.ApplyRoomChallengePlaceable(clientItem);
            Check(clientTrap.state == BasicTrapController.State.Active,
                "active replication preserves native phase");
            Check(clientTrap.StateTimerValue == 4.125f
                && clientTrap.TriggerTimerValue == -1.5f
                && clientTrap.DisabledTimerValue == 6.25f,
                "active replication preserves original time fields");

            GameActor owner = new GameActor { OwnerTag = "remote-owner", IsFlying = false };
            SpeculativeRigidbody grounded = new SpeculativeRigidbody
            {
                gameActor = owner
            };
            grounded.spriteAnimator.Grounded = true;
            clientTrap.FootprintBody = grounded;
            clientTrap.damagesFlyingPlayers = false;
            Check(!RoomChallengeTrapUpdatePrefix(clientTrap),
                "active client flame consumes its update");
            Check(clientTrap.DamageCalls == 1 && clientTrap.LastDamageBody == grounded,
                "active client flame damages the original owner body");
            Check(clientTrap.LastDamageBody.gameActor == owner
                && clientTrap.LastDamageBody.gameActor.OwnerTag == "remote-owner",
                "active client flame preserves original body owner");

            SpeculativeRigidbody flying = new SpeculativeRigidbody
            {
                gameActor = new GameActor { OwnerTag = "flying-owner", IsFlying = true }
            };
            flying.spriteAnimator.Grounded = true;
            clientTrap.FootprintBody = flying;
            RoomChallengeTrapUpdatePrefix(clientTrap);
            Check(clientTrap.DamageCalls == 1,
                "flying owner is excluded when trap disallows flying damage");

            flying.spriteAnimator.Grounded = false;
            clientTrap.damagesFlyingPlayers = true;
            RoomChallengeTrapUpdatePrefix(clientTrap);
            Check(clientTrap.DamageCalls == 2 && clientTrap.LastDamageBody == flying,
                "flying owner uses the native allowance when enabled");
        }

        private static ChallengePlaceable AddHammer(EtgMultiplayerPlugin plugin, uint id,
            RoomHandler room, uint generation)
        {
            ForgeHammerController hammer = new ForgeHammerController();
            GameObject instance = new GameObject();
            instance.AddComponent(hammer);
            ChallengePlaceable item = new ChallengePlaceable
            {
                Room = room,
                Instance = instance,
                Hammer = hammer,
                Record = new ChallengePlaceableWire.Record
                {
                    Id = id,
                    Room = NetworkRoomKey(room.area.basePosition),
                    Generation = generation
                }
            };
            plugin.challengePlaceables.Add(id, item);
            return item;
        }

        private static void TestStopIsolation()
        {
            ResetHarness();
            RoomHandler targetRoom = CreateRoom(63, 0);
            RoomHandler otherRoom = CreateRoom(64, 0);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            ChallengePlaceable target = AddHammer(host, 401, targetRoom, 81);
            ChallengePlaceable otherRoomHammer = AddHammer(host, 402, otherRoom, 82);
            ChallengePlaceable otherGeneration = AddHammer(host, 403, targetRoom, 83);
            ChallengeRoomGroup ending = new ChallengeRoomGroup
            {
                Room = targetRoom,
                Generation = 81
            };

            host.StopRoomChallengePlaceables(ending);
            Check(target.Hammer.DeactivateCalls == 1 && target.Hammer.ForceStopCalls == 1,
                "ending group stops its own dynamic hammer");
            Check((target.Record.Flags & ChallengePlaceableWire.Gone) != 0,
                "ending group marks its own hammer Gone");
            Check(UnityEngine.Object.Destroyed.Contains(target.Instance),
                "ending group destroys its own hammer object");
            Check(otherRoomHammer.Hammer.DeactivateCalls == 0
                && otherRoomHammer.Hammer.ForceStopCalls == 0,
                "different room hammer stays active");
            Check((otherRoomHammer.Record.Flags & ChallengePlaceableWire.Gone) == 0,
                "different room hammer is not marked Gone");
            Check(otherGeneration.Hammer.DeactivateCalls == 0
                && otherGeneration.Hammer.ForceStopCalls == 0,
                "same room older generation stays active");
            Check((otherGeneration.Record.Flags & ChallengePlaceableWire.Gone) == 0,
                "same room older generation is not marked Gone");
            Check(!UnityEngine.Object.Destroyed.Contains(otherRoomHammer.Instance)
                && !UnityEngine.Object.Destroyed.Contains(otherGeneration.Instance),
                "other hammer instances stay alive");
        }

        private static void TestClientClear()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(75, 9);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.IsClient = true;
            BasicTrapController trap = new BasicTrapController();
            ChallengePlaceable first = new ChallengePlaceable
            {
                Room = room,
                Instance = new GameObject(),
                Trap = trap,
                Record = CreateRecord(501, 75, 91, 1, 2)
            };
            ChallengePlaceable second = new ChallengePlaceable
            {
                Room = room,
                Instance = new GameObject(),
                Record = CreateRecord(502, 75, 91, 3, 4)
            };
            client.challengePlaceables.Add(501, first);
            client.challengePlaceables.Add(502, second);
            client.challengeFlameTraps.Add(trap, first);
            client.nextChallengePlaceable = 8;
            client.challengePlaceableSequence = 9;
            GameObject foreign = new GameObject();

            client.ClearRoomChallengePlaceables();
            Check(UnityEngine.Object.Destroyed.Contains(first.Instance)
                && UnityEngine.Object.Destroyed.Contains(second.Instance),
                "client clear destroys its owned placeable instances");
            Check(!UnityEngine.Object.Destroyed.Contains(foreign),
                "client clear does not destroy unrelated objects");
            Check(client.challengePlaceables.Count == 0,
                "client clear releases placeable records");
            Check(client.challengeFlameTraps.Count == 0,
                "client clear releases flame lookup");
            Check(client.nextChallengePlaceable == 0 && client.challengePlaceableSequence == 0,
                "client clear resets local identity counters");
        }

        private static void TestHammerActivationBoundary()
        {
            ResetHarness();
            RoomHandler hostRoom = CreateRoom(87, 3);
            HammerTimeChallengeModifier hostModifier = new HammerTimeChallengeModifier
            {
                MinTimeBetweenAttacks = 1.25f,
                MaxTimeBetweenAttacks = 3.5f,
                HammerPlaceable = new DungeonPlaceable()
            };
            hostModifier.HammerPlaceable.NextVariant = 0;
            hostModifier.HammerPlaceable.Factory = delegate
            {
                GameObject instance = new GameObject();
                instance.AddComponent(new ForgeHammerController());
                return instance;
            };
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            ChallengeRoomGroup hostGroup = new ChallengeRoomGroup
            {
                Room = hostRoom,
                Generation = 101,
                Manager = new ChallengeManager { ChallengeMode = ChallengeModeType.ChallengeMode }
            };
            host.challengeModifierBindings.Add(hostModifier, new ChallengeBinding
            {
                Group = hostGroup,
                CatalogId = 0
            });
            host.SpawnRoomChallengePlaceable(hostModifier, hostModifier.HammerPlaceable,
                new IntVector2(2, 6), ChallengePlaceableWire.Hammer);
            ChallengePlaceable hostHammer = host.challengePlaceables[1];
            Check(hostHammer.Hammer.ActivateCalls == 1,
                "host dynamic hammer keeps original native Activate");
            Check(host.TickForgeHammersCalls == 0,
                "host spawn does not enter client priming path");
            Check(hostHammer.Record.HammerId == 1,
                "host allocates explicit hammer identity");

            RoomHandler clientRoom = CreateRoom(88, 3);
            HammerTimeChallengeModifier clientModifier = new HammerTimeChallengeModifier
            {
                HammerPlaceable = new DungeonPlaceable()
            };
            DungeonPlaceableBehaviour behavior = new DungeonPlaceableBehaviour();
            behavior.Factory = delegate
            {
                GameObject instance = new GameObject();
                instance.AddComponent(new ForgeHammerController());
                return instance;
            };
            GameObject source = new GameObject();
            source.AddComponent(behavior);
            clientModifier.HammerPlaceable.variantTiers.Add(new PlaceableVariant
            {
                GetOrLoadPlaceableObject = source
            });
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.IsClient = true;
            client.sessionStarted = true;
            client.challengeCatalog.Add(clientModifier);
            GameManager.Instance.Dungeon.data.rooms.Add(clientRoom);
            BraveResources.ManagerObject = new GameObject();
            BraveResources.ManagerObject.AddComponent(new ChallengeManager
            {
                ChallengeMode = ChallengeModeType.ChallengeMode
            });
            Instance = client;
            ChallengePlaceableWire.Record hammerRecord = new ChallengePlaceableWire.Record
            {
                Id = 601,
                Room = 88,
                Generation = 102,
                CatalogId = 0,
                Variant = 0,
                Type = ChallengePlaceableWire.Hammer,
                Mode = (byte)ChallengeModeType.ChallengeMode,
                LocationX = 5,
                LocationY = -6,
                X = 5.25f,
                Y = -6.5f,
                Z = 2f,
                HammerId = 7
            };
            List<ChallengePlaceableWire.Record> hammerBatch =
                new List<ChallengePlaceableWire.Record> { hammerRecord };
            client.HandleRoomChallengePlaceables(
                ChallengePlaceableWire.Write(1, ProtocolRevision, hammerBatch, 0, 1));
            ChallengePlaceable clientHammer = client.challengePlaceables[601];
            Check(clientHammer.Hammer.ActivateCalls == 0,
                "client replicated hammer does not run native Activate");
            Check(client.TickForgeHammersCalls == 1,
                "client bind enters TickForgeHammers exactly once");
            Check(clientHammer.Hammer.PlacedPosition.x == 93
                && clientHammer.Hammer.PlacedPosition.y == -3,
                "client hammer preserves absolute placement");
            Check(client.forgeHammerIds.ContainsKey(7)
                && client.forgeHammerIds[7].Id == 7,
                "client binds shipped hammer identity for first-beat stop");
        }

        private static void TestGoopPrefixOwnership()
        {
            ResetHarness();
            RoomHandler room = CreateRoom(96, 4);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.IsClient = true;
            GameObject replicated = new GameObject();
            ChallengePlaceable item = new ChallengePlaceable
            {
                Room = room,
                Instance = replicated,
                Record = CreateRecord(701, 96, 111, 1, 1)
            };
            client.challengePlaceables.Add(701, item);
            GoopPlaceable ownGoop = new GoopPlaceable { gameObject = replicated };
            GoopPlaceable worldGoop = new GoopPlaceable { gameObject = new GameObject() };
            Instance = client;
            Check(!RoomChallengeGoopEnteredPrefix(ownGoop),
                "client suppresses second world goop from its replicated object");
            Check(RoomChallengeGoopEnteredPrefix(worldGoop),
                "client keeps native world goop for unrelated objects");

            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            Instance = host;
            Check(RoomChallengeGoopEnteredPrefix(ownGoop),
                "host keeps native goop behavior");
            Instance = null;
            Check(RoomChallengeGoopEnteredPrefix(ownGoop),
                "missing plugin falls back to native goop behavior");
        }

        public static int Main()
        {
            int scenarioStart;
            scenarioStart = checks;
            TestHostSelectionAndClientReconstruction();
            Console.WriteLine("PASS scenario=host_variant_client_reinit checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestCrossPacketAndStaleFrames();
            Console.WriteLine("PASS scenario=cross_packet_and_stale checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestLateTerminalRecords();
            Console.WriteLine("PASS scenario=late_terminal checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestFlameOwnershipAndActiveDamage();
            Console.WriteLine("PASS scenario=flame_owner_and_damage checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestStopIsolation();
            Console.WriteLine("PASS scenario=stop_isolation checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestClientClear();
            Console.WriteLine("PASS scenario=client_clear checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestHammerActivationBoundary();
            Console.WriteLine("PASS scenario=hammer_activation_boundary checks=" + (checks - scenarioStart));
            scenarioStart = checks;
            TestGoopPrefixOwnership();
            Console.WriteLine("PASS scenario=goop_prefix_ownership checks=" + (checks - scenarioStart));
            Console.WriteLine("CHALLENGE_PLACEABLE_OFFLINE checks=" + checks
                + " scenarios=8 failures=0 native=false unity_runtime=stub");
            return 0;
        }
    }
}
