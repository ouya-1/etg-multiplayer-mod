using System;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures, errors, cases;
        private static string currentCase;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + label);
        }
        private static void RunCase(string name, Action action)
        {
            cases++;
            currentCase = name;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
        }
        private RoomHandler Room(int key)
        { return world.game.Dungeon.data.rooms.Find(room => NetworkRoomKey(room.area.basePosition) == key); }
        private static EtgMultiplayerPlugin World(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, mySlot = client ? (byte)1 : (byte)0 };
            plugin.Use();
            foreach (int key in new[] { 10, 20, 30, 40, 50 })
                plugin.world.game.Dungeon.data.rooms.Add(new RoomHandler {
                    area = new RoomArea { basePosition = new IntVector2(key, 0) }, distanceFromEntrance = key / 10 });
            plugin.Room(10).Enemies = false;
            plugin.Room(10).injectionTarget = plugin.Room(20);
            plugin.Room(30).Enemies = false;
            PlayerController primary = new PlayerController { CurrentRoom = plugin.Room(30) };
            plugin.world.game.PrimaryPlayer = primary;
            plugin.world.game.AllPlayers = new[] { primary };
            GameObject king = new GameObject("NPC_GunslingKing(Clone)");
            king.AddComponent<TalkDoerLite>().room = plugin.Room(10);
            return plugin;
        }
        private TalkDoerLite King()
        {
            Use();
            return Array.Find(UnityEngine.Object.FindObjectsOfType<TalkDoerLite>(), npc => npc.name.StartsWith("NPC_GunslingKing"));
        }
        private CheckGunslingChallengeComplete Enter(GunslingChallengeType challenge)
        {
            Use();
            CheckGunslingChallengeComplete checker = new CheckGunslingChallengeComplete { Owner = King().gameObject,
                ChallengeType = GunslingChallengeType.NO_DAMAGE };
            checker.Fsm.Variables.GetFsmInt("ChallengeType").Value = (int)challenge;
            checker.Awake();
            checker.OnEnter();
            Check(checker.ChallengeType == challenge && checker.ChallengeRoom == Room(10).injectionTarget,
                "native OnEnter reads FSM type and actual injection target");
            return checker;
        }
        private byte[] Profile(float delta = 0.1f)
        {
            int before = sentProfiles.Count;
            Tick(delta);
            Check(sentProfiles.Count == before + 1, "real driver emits one owner profile at interval");
            return sentProfiles[sentProfiles.Count - 1];
        }
        private Peer ReceiveProfile(byte[] packet, byte slot = 1)
        {
            Use();
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer))
            {
                peer = new Peer { assignedSlot = slot };
                remotePlayers.Add(slot, peer);
                remoteTargetBodies.Add(slot, new SpeculativeRigidbody());
            }
            peer.Room = Room(BitConverter.ToInt32(packet, 8));
            Check(ChallengeRoomWire.IsValid(packet), "real wire boundary admits generated profile");
            if (ChallengeRoomWire.IsValid(packet)) HandleClientRoomChallengePacket(packet, peer);
            world.FlushDestroy();
            return peer;
        }
        private void ReceiveSnapshot(byte[] packet)
        {
            Use();
            Check(ChallengeRoomWire.IsValid(packet), "real wire boundary admits host snapshot");
            if (ChallengeRoomWire.IsValid(packet)) HandleRoomChallengePacket(packet);
            world.FlushDestroy();
        }
        private static int Target(byte[] packet) { return BitConverter.ToInt32(packet, 28); }

        private static void EntryProfileAndSnapshot()
        {
            EtgMultiplayerPlugin client = World(true), host = World(false);
            client.Use();
            client.world.game.PrimaryPlayer.CurrentRoom = client.Room(20);
            CheckGunslingChallengeComplete checker = client.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            Check(client.localNpcGunslingTarget == checker.ChallengeRoom && ChallengeManager.Instance.GunslingTargetRoom == checker.ChallengeRoom,
                "real postfix records target after native temporary setup");
            checker.OnExit();
            Check(client.localNpcGunslingTarget == client.Room(20), "ordinary native OnExit preserves local target");
            host.Tick(0.01f);
            byte[] none = host.sentSnapshots[host.sentSnapshots.Count - 1];
            Check(none[7] == (byte)ChallengeModeType.None, "host starts with a real None snapshot");
            client.ReceiveSnapshot(none);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None && client.localNpcGunslingTarget == client.Room(20),
                "None snapshot destroys native root but preserves reporting target");
            byte[] profile = client.Profile();
            Check(profile.Length == 32 && profile[5] == ChallengeRoomWire.OwnerProfile && Target(profile) == 20
                && BitConverter.ToUInt16(profile, 6) == 2 && BitConverter.ToInt32(profile, 8) == 20,
                "real profile writer preserves original fields and appends target");
            int sent = client.sentProfiles.Count;
            client.Tick(0.05f);
            Check(client.sentProfiles.Count == sent, "profile does not emit before 0.1 seconds");
            client.Tick(0.05f);
            Check(client.sentProfiles.Count == sent + 1 && Target(client.sentProfiles[sent]) == 20,
                "profile reports target again at 0.1 seconds");
            host.ReceiveProfile(profile);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.GunslingKingTemporary
                && ChallengeManager.Instance.GunslingTargetRoom == host.Room(20), "host receiver accepts native King injection target");
            host.Tick(0.01f);
            ChallengeRoomGroup group;
            bool created = host.challengeRoomGroups.TryGetValue(20, out group);
            Check(created && group.Manager.Draws == 1 && group.Bindings.Count == 1, "real host driver creates target group and selects once");
            if (!created) return;
            uint generation = group.Generation;
            ChallengeManager root = ChallengeManager.Instance;
            int selections = host.world.selections;
            host.ReceiveProfile(profile);
            host.Tick(0.01f);
            Check(ChallengeManager.Instance == root && host.challengeRoomGroups[20].Generation == generation
                && host.world.selections == selections, "duplicate profile never rerolls existing target group");
            byte[] temporary = host.sentSnapshots[host.sentSnapshots.Count - 1];
            Check(temporary[7] == (byte)ChallengeModeType.GunslingKingTemporary && temporary[6] == 1,
                "host snapshot publishes temporary mode and selected group");
            client.ReceiveSnapshot(temporary);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.GunslingKingTemporary
                && client.challengeRoomGroups.Count == 0, "first Temporary snapshot sets native mode before group replay");
            host.Tick(0.3f);
            client.ReceiveSnapshot(host.sentSnapshots[host.sentSnapshots.Count - 1]);
            client.Tick(0.01f);
            Check(client.challengeRoomGroups.ContainsKey(20) && client.challengeRoomGroups[20].Generation == generation
                && client.challengeRoomGroups[20].Bindings.Count == 1 && client.challengeRoomGroups[20].LocalActive,
                "repeated Temporary snapshot instantiates host selection and activates local group");
            Check(client.world.selections == 0, "client group driver never draws a local selection");
        }

        private static void DepartureAndClear()
        {
            EtgMultiplayerPlugin client = World(true), host = World(false);
            client.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            client.world.game.PrimaryPlayer.CurrentRoom = client.Room(20);
            Peer peer = host.ReceiveProfile(client.Profile());
            host.Tick(0.02f);
            ChallengeRoomGroup group;
            bool created = host.challengeRoomGroups.TryGetValue(20, out group);
            Check(created, "departure fixture creates actual target group");
            if (!created) return;
            uint firstGeneration = group.Generation;
            ChallengeManager root = ChallengeManager.Instance;
            peer.Room = host.Room(30);
            host.Tick(0.02f);
            Check(host.challengeRoomGroups.Count == 0 && ChallengeManager.Instance == root && !root.gameObject.destroyed,
                "last occupant departure stops group but retains temporary root");
            Check(host.Room(20).Enemies, "departure does not pretend target cleared");
            peer.Room = host.Room(20);
            host.Tick(0.02f);
            Check(host.challengeRoomGroups.ContainsKey(20) && host.challengeRoomGroups[20].Generation != firstGeneration,
                "reentry uses retained root and existing driver generation policy");
            peer.Room = host.Room(30);
            host.Tick(0.02f);
            host.Room(20).Enemies = false;
            host.Tick(0.02f);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None && root.gameObject.destroyed,
                "cleared target retires temporary root even with no group");
            host.Tick(0.3f);
            Check(host.sentSnapshots[host.sentSnapshots.Count - 1][7] == 0, "root retirement broadcasts None");
            client.Room(20).Enemies = false;
            Check(Target(client.Profile()) == 0 && client.localNpcGunslingTarget == null,
                "client stops advertising a cleared target");
        }

        private static void ClearWithoutAnyGroup()
        {
            EtgMultiplayerPlugin client = World(true), host = World(false);
            client.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            host.ReceiveProfile(client.Profile());
            host.Tick(0.02f);
            ChallengeManager root = ChallengeManager.Instance;
            Check(root != null && host.challengeRoomGroups.Count == 0 && host.world.selections == 0,
                "accepted unoccupied target does not fabricate a group");
            host.Room(20).Enemies = false;
            host.Tick(0.02f);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None && root != null && root.gameObject.destroyed,
                "cleared unvisited target retires root without requiring a prior group");
        }

        private static void HostStartsAndFloorReset()
        {
            EtgMultiplayerPlugin host = World(false);
            CheckGunslingChallengeComplete checker = host.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            Check(ChallengeManager.Instance.GunslingTargetRoom == host.Room(20), "host native checker sets root directly");
            host.world.game.PrimaryPlayer.CurrentRoom = host.Room(20);
            host.Tick(0.02f);
            Check(host.challengeRoomGroups.ContainsKey(20) && host.world.selections == 1 && host.sentProfiles.Count == 0,
                "host native initiation works without client profile");
            checker.OnExit();
            Check(host.localNpcGunslingTarget == host.Room(20), "host ordinary OnExit also preserves target");
            host.Room(20).Enemies = false;
            host.Tick(0.02f);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None && host.challengeRoomGroups.Count == 0,
                "clear with active group retires root and group");

            EtgMultiplayerPlugin client = World(true);
            client.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            client.ClearNetworkChallengeRooms();
            Check(client.localNpcGunslingTarget == client.Room(20), "challenge-only cleanup preserves local target");
            client.ClearNetworkRooms();
            Check(client.localNpcGunslingTarget == null, "full floor ClearNetworkRooms clears local target");
            Check(Target(client.Profile()) == 0, "post-floor profile cannot re-advertise old target");
        }

        private static void OtherChallengeTypes()
        {
            foreach (GunslingChallengeType type in new[] { GunslingChallengeType.NO_DAMAGE,
                GunslingChallengeType.NO_DODGE_ROLL, GunslingChallengeType.SPECIFIC_GUN })
            {
                EtgMultiplayerPlugin client = World(true);
                CheckGunslingChallengeComplete checker = client.Enter(type);
                Check(client.localNpcGunslingTarget == null && ChallengeManager.ChallengeModeType == ChallengeModeType.None,
                    "non-temporary type bypasses target registration " + type);
                PlayerController player = client.world.game.PrimaryPlayer;
                Check((player.healthHaver.OnDamaged != null) == (type == GunslingChallengeType.NO_DAMAGE)
                    && (player.PostProcessProjectile != null) == (type == GunslingChallengeType.SPECIFIC_GUN)
                    && (player.PostProcessBeam != null) == (type == GunslingChallengeType.SPECIFIC_GUN),
                    "native entry retains personal subscription branches " + type);
                Check(Target(client.Profile()) == 0, "non-temporary profile reports zero " + type);
                checker.OnExit();
                Check(player.healthHaver.OnDamaged == null && player.PostProcessProjectile == null && player.PostProcessBeam == null,
                    "native exit releases original personal subscriptions " + type);
            }
            EtgMultiplayerPlugin inactive = World(true);
            inactive.sessionStarted = false;
            inactive.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            Check(inactive.localNpcGunslingTarget == null && ChallengeManager.Instance.GunslingTargetRoom == inactive.Room(20),
                "outside session leaves native behavior without registering network target");
            inactive.Tick(0.1f);
            Check(inactive.sentProfiles.Count == 0, "outside session driver emits no profile");
        }

        private static void FallbackFromNative()
        {
            EtgMultiplayerPlugin client = World(true), host = World(false);
            foreach (EtgMultiplayerPlugin plugin in new[] { client, host })
            {
                RoomHandler source = plugin.Room(10), original = plugin.Room(20);
                source.distanceFromEntrance = 5;
                original.distanceFromEntrance = 4;
                original.visibility = RoomHandler.VisibilityStatus.VISITED;
                original.Enemies = false;
                plugin.Room(40).distanceFromEntrance = 6;
                plugin.Room(50).distanceFromEntrance = 7;
                source.connectedRooms.Add(plugin.Room(30));
                source.connectedRooms.Add(plugin.Room(40));
                source.connectedRooms.Add(plugin.Room(50));
            }
            client.Use();
            CheckTargetRoomComplete selection = new CheckTargetRoomComplete { Owner = client.King().gameObject };
            selection.Awake();
            selection.OnEnter();
            Check(client.Room(10).injectionTarget == client.Room(40), "native CheckRoom fallback chooses first eligible connected room");
            CheckGunslingChallengeComplete checker = new CheckGunslingChallengeComplete {
                Owner = client.King().gameObject, Fsm = selection.Fsm };
            checker.Awake();
            checker.OnEnter();
            Check(client.localNpcGunslingTarget == client.Room(40), "native checker records actual fallback target");
            client.world.game.PrimaryPlayer.CurrentRoom = client.Room(40);
            byte[] profile = client.Profile();
            host.ReceiveProfile(profile);
            Check(host.Room(10).injectionTarget == host.Room(20) && ChallengeManager.Instance != null
                && ChallengeManager.Instance.GunslingTargetRoom == host.Room(40),
                "host accepts equivalent fallback without client injection mutation");
            host.Tick(0.02f);
            Check(host.challengeRoomGroups.ContainsKey(40) && !host.challengeRoomGroups.ContainsKey(50),
                "fallback target drives exact shared room");
            foreach (RoomHandler.VisibilityStatus visibility in new[] { RoomHandler.VisibilityStatus.VISITED,
                RoomHandler.VisibilityStatus.OBSCURED, RoomHandler.VisibilityStatus.REOBSCURED })
            {
                EtgMultiplayerPlugin invalid = World(false);
                invalid.Room(10).distanceFromEntrance = 5;
                invalid.Room(20).distanceFromEntrance = 4;
                invalid.Room(20).Enemies = false;
                invalid.Room(20).visibility = visibility;
                invalid.Room(40).distanceFromEntrance = 6;
                invalid.Room(50).distanceFromEntrance = 7;
                invalid.Room(10).connectedRooms.Add(invalid.Room(50));
                invalid.Room(10).connectedRooms.Add(invalid.Room(40));
                invalid.ReceiveProfile(profile);
                Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None,
                    "fallback does not accept obscured or non-first candidate visibility=" + visibility);
            }
        }

        private static void AdmissionAndWire()
        {
            EtgMultiplayerPlugin client = World(true);
            client.Enter(GunslingChallengeType.DAISUKE_CHALLENGES);
            byte[] profile = client.Profile();
            foreach (ChallengeModeType mode in new[] { ChallengeModeType.ChallengeMode, ChallengeModeType.ChallengeMegaMode })
            {
                EtgMultiplayerPlugin host = World(false);
                host.Use();
                ChallengeManager.ChallengeModeType = mode;
                ChallengeManager root = ChallengeManager.Instance;
                host.ReceiveProfile(profile);
                Check(ChallengeManager.Instance == root && ChallengeManager.ChallengeModeType == mode,
                    "existing regular mode is not replaced by temporary profile " + mode);
            }
            EtgMultiplayerPlugin wrongKing = World(false);
            wrongKing.King().gameObject.name = "NPC_Daisuke";
            wrongKing.ReceiveProfile(profile);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None, "target requires actual King source");
            EtgMultiplayerPlugin mismatched = World(false);
            mismatched.Room(10).injectionTarget = mismatched.Room(40);
            mismatched.ReceiveProfile(profile);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None, "unrelated room target is not accepted");
            EtgMultiplayerPlugin alreadyClear = World(false);
            alreadyClear.Room(20).Enemies = false;
            alreadyClear.ReceiveProfile(profile);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None, "cleared target cannot restart temporary mode");
            EtgMultiplayerPlugin wrongRoom = World(false);
            wrongRoom.Use();
            Peer misplaced = new Peer { assignedSlot = 1, Room = wrongRoom.Room(40) };
            wrongRoom.HandleClientRoomChallengePacket(profile, misplaced);
            Check(ChallengeManager.ChallengeModeType == ChallengeModeType.None && wrongRoom.challengeOwnerProfiles.Count == 0,
                "existing current-room receiver check remains before target admission");
            Check(ChallengeRoomWire.IsValid(profile) && Target(profile) == 20, "profile tail admits nonzero target");
            byte[] empty = ChallengeRoomWire.WriteEvent(ChallengeRoomWire.OwnerProfile, 30, 0, 1, 2, 0f, 0f);
            Check(ChallengeRoomWire.IsValid(empty) && Target(empty) == 0, "old zero-tail profile remains valid");
            foreach (byte kind in new[] { ChallengeRoomWire.Overheat, ChallengeRoomWire.BlobImpact, ChallengeRoomWire.StoneWave })
            {
                byte[] packet = ChallengeRoomWire.WriteEvent(kind, 30, 1, 1, 0, 0f, 0f);
                Check(ChallengeRoomWire.IsValid(packet), "other event unchanged " + kind);
                Array.Copy(BitConverter.GetBytes(20), 0, packet, 28, 4);
                Check(!ChallengeRoomWire.IsValid(packet), "non-profile tail remains reserved " + kind);
            }
        }

        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.npc.gunsling.challenge.offline");
            try
            {
                new EtgMultiplayerPlugin().InstallNpcModeServiceHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "OnDestroy"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RoomChallengeManagerDestroyPrefix"));
                RunCase("entry-profile-snapshot", EntryProfileAndSnapshot);
                RunCase("departure-and-target-clear", DepartureAndClear);
                RunCase("clear-without-any-group", ClearWithoutAnyGroup);
                RunCase("host-start-and-floor-reset", HostStartsAndFloorReset);
                RunCase("other-challenge-types", OtherChallengeTypes);
                RunCase("native-fallback", FallbackFromNative);
                RunCase("admission-and-wire", AdmissionAndWire);
            }
            catch (Exception error) { errors++; Console.WriteLine("ERROR install: " + error); }
            Console.WriteLine("NPC-GUNSLING-CHALLENGE cases=" + cases + " checks=" + checks
                + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
