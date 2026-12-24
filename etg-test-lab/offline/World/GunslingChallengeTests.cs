using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Dungeonator;
using EtgMultiplayer;

namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public enum VisibilityStatus { OBSCURED, REOBSCURED, VISITED }
        public VisibilityStatus visibility;
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public int distanceFromEntrance, numberOfTimedWavesOnDeck;
        public RoomHandler injectionTarget;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public bool EverHadEnemies, m_hasGivenReward, IsSealed, nativeEnemies;
        public bool HasActiveEnemies(ActiveEnemyType kind)
        {
            bool result = false;
            return EtgMultiplayerPlugin.ClientHasNoActiveEnemies(this, kind, ref result) ? nativeEnemies : result;
        }
    }
}

namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(ChallengeManager manager) { manager.destroyed = true; }
    }
}

namespace EtgMultiplayer
{
    public enum GunslingChallengeType { NO_DAMAGE, NO_ROLL, SPECIFIC_GUN, DAISUKE_CHALLENGES }
    public enum ChallengeModeType { None, Normal, GunslingKingTemporary }
    public class ChallengeManager
    {
        public ChallengeModeType ChallengeMode;
        public RoomHandler GunslingTargetRoom;
        public bool destroyed;
        public ChallengeManager gameObject { get { return this; } }
    }
    public class TalkDoerLite
    {
        public RoomHandler parent;
        public string name = "NPC_GunslingKing";
        public RoomHandler GetAbsoluteParentRoom() { return parent; }
        public TComponent GetComponent<TComponent>() where TComponent : class { return this as TComponent; }
    }
    public class CheckTargetRoomComplete { public TalkDoerLite m_talkDoer; }
    static class AccessTools
    {
        public static FieldInfo Field(Type owner, string name) { return owner.GetField(name); }
    }
    public class FsmStateAction
    {
        public TalkDoerLite Owner;
        public string Name = "Dungeon FSM", Value;
        public bool Active = true;
        public FsmStateAction Fsm { get { return this; } }
        public FsmStateAction Variables { get { return this; } }
        public FsmStateAction GetFsmString(string name) { return this; }
        public void SetState(string name) { throw new Exception("Unexpected recovered task: " + name); }
    }
    public class CheckGunslingChallengeComplete : FsmStateAction
    {
        public GunslingChallengeType ChallengeType;
        public RoomHandler ChallengeRoom;
        public void Succeed() { EtgMultiplayerPlugin.NpcGunslingTaskResolved(this, MethodBase.GetCurrentMethod()); }
        public void Fail() { EtgMultiplayerPlugin.NpcGunslingTaskResolved(this, MethodBase.GetCurrentMethod()); }
    }
    public class PlayerController
    {
        public RoomHandler CurrentRoom;
        public PlayerController inventory { get { return this; } }
        public List<int> AllGuns = new List<int> { 1 };
        public float RealtimeEnteredCurrentRoom;
    }
    public class Dungeon
    {
        public static bool IsGenerating;
        public Dungeon data { get { return this; } }
        public List<RoomHandler> rooms = new List<RoomHandler>();
    }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
        public Dungeon Dungeon = new Dungeon();
        public bool IsLoadingLevel, IsFoyer;
    }
    public class Minimap { public static Minimap Instance; }
    public class Time { public static float realtimeSinceStartup, unscaledTime; }
    public class AIActor { public bool IgnoreForRoomClear, IsHarmlessEnemy; }
    public class PlayMakerFSM : FsmStateAction { }
    public class Gun { }
    public class PickupObject { }
    public class PickupState { }
    public struct Vector2 { }
    public enum DeferredRewardDeliveryState { Pending }
    public class Vector3
    {
        public RoomHandler room;
        public RoomHandler GetAbsoluteRoom() { return room; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte mySlot = 1;
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null; }
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted = true, pendingStartSeen = false;
        private float followLoadTimer = -1f;
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private readonly ChallengeSnapshotClockCore challengeClock = new ChallengeSnapshotClockCore();
        private EtgMultiplayerPlugin challengeRoomCache { get { return this; } }
        private float challengeProfileTimer;
        private object manualPeer = new object();
        private byte[] profilePacket;
        private void SendWorldPacket(byte[] packet, object endpoint) { profilePacket = packet; }
        private void ReconcileRoomMapTeleport(RoomHandler room, byte flags) { throw new Exception("Unexpected map update"); }
        private void PersistClientRecovery() { saves++; }

        private readonly RoomHandler source = new RoomHandler { basePosition = new IntVector2(9, 1), distanceFromEntrance = 3 };
        private readonly RoomHandler target = new RoomHandler { basePosition = new IntVector2(7, 1), EverHadEnemies = true };
        private readonly CheckGunslingChallengeComplete action = new CheckGunslingChallengeComplete();
        private readonly NpcGunslingTask task = new NpcGunslingTask();
        private int saves;
        private uint sequence;
        private int Key { get { return NetworkRoomKey(target.area.basePosition); } }
        private static readonly List<string> failures = new List<string>();
        private static int checks;

        private EtgMultiplayerPlugin(bool client = true)
        {
            Instance = this;
            IsClient = client;
            GameManager.Instance.PrimaryPlayer.CurrentRoom = source;
            source.injectionTarget = target;
            action.Owner = new TalkDoerLite { parent = source };
            action.ChallengeRoom = target;
            task.source = NetworkRoomKey(source.area.basePosition);
            task.target = Key;
            task.suppliedGun = new Gun();
            npcGunslingTasks.Add(task);
        }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures.Add(label);
        }

        private bool Admitted(bool fallback = false)
        {
            bool accepted = false;
            var request = new CheckTargetRoomComplete { m_talkDoer = action.Owner };
            Check(!NpcGunslingCheckRoomPrefix(request, fallback, ref accepted), "online admission hook");
            return accepted;
        }

        private void Enter(GunslingChallengeType type = GunslingChallengeType.DAISUKE_CHALLENGES)
        {
            action.ChallengeType = type;
            task.challenge = type;
            NpcGunslingChallengeEntered(action);
            NpcGunslingTaskEntered(action);
            Check(task.phase == NpcGunslingPhase.Active && task.kingMode == "modeQuest", "active quest");
        }

        private void LateUpdate(bool success = true)
        {
            if (!NpcGunslingLateUpdatePrefix(action, success)) return;
            if (action.ChallengeRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            if (success) action.Succeed(); else action.Fail();
        }

        private void Snapshot(byte flags, ushort enemies, byte door = 0, RoomHandler room = null, byte stamp = 17)
        {
            IntVector2 position = (room ?? target).area.basePosition;
            byte[] page = new byte[12 + RoomRecordSize];
            page[6] = 1;
            BitConverter.GetBytes(++sequence).CopyTo(page, 8);
            BitConverter.GetBytes((short)position.x).CopyTo(page, 12);
            BitConverter.GetBytes((short)position.y).CopyTo(page, 14);
            page[16] = flags;
            page[17] = door;
            BitConverter.GetBytes(enemies).CopyTo(page, 18);
            if (enemies == 0) page[20] = stamp;
            HandleRoomState(page);
        }

        private void Admission()
        {
            Check(Admitted(), "unknown unexplored target may be offered");
            Snapshot(16, 0);
            Check(!Admitted(), "teammate cleared target rejected");
            Snapshot(2, 0);
            Check(!Admitted(), "host visited empty target rejected");
            Snapshot(0, 0);
            target.visibility = RoomHandler.VisibilityStatus.VISITED;
            Check(!Admitted(), "locally explored empty target rejected");
            target.visibility = RoomHandler.VisibilityStatus.OBSCURED;
            ghostExploredRooms.Add(target);
            Check(!Admitted(), "party exploration retained");
            Snapshot(16, 3);
            Check(Admitted(), "explored live target allowed");
            Snapshot(16, 0);
            var alternate = new RoomHandler { basePosition = new IntVector2(11, 1), distanceFromEntrance = 4, EverHadEnemies = true };
            source.connectedRooms.Add(alternate);
            Snapshot(0, 1, 0, alternate);
            Check(Admitted(true) && source.injectionTarget == alternate, "fallback to eligible neighbor");
        }

        private void ClientWaves()
        {
            Enter();
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Active && SendProfile() == Key, "unknown room keeps temporary target");
            Snapshot(0, 0);
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "unexplored empty");
            Snapshot(16, 0);
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "visit alone is not combat");
            Snapshot(16, 3);
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Active && SendProfile() == Key, "live enemies keep target away from owner");
            Snapshot(17, 0);
            Check(!ConsumeClientRoomClear(Key, networkRooms[Key]) && !NpcGunslingLateUpdatePrefix(action, true), "sealed wave gap");
            Snapshot(16, 0, 1);
            Check(!ConsumeClientRoomClear(Key, networkRooms[Key]), "logical seal blocks occupant clear");
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "logical seal blocks challenge completion");
            Snapshot(16, 2, 1);
            Check(!NpcGunslingLateUpdatePrefix(action, true), "reinforcements after empty gap");
            Snapshot(16 | 64, 0, 2);
            Check(!ConsumeClientRoomClear(Key, networkRooms[Key]) && !NpcGunslingLateUpdatePrefix(action, true)
                && SendProfile() == Key, "host timed wave survives logical release");
            Snapshot(16, 0, 2);
            target.IsSealed = true;
            Check(!NpcGunslingLateUpdatePrefix(action, true), "local door not open yet");
            target.IsSealed = false;
            Check(ConsumeClientRoomClear(Key, networkRooms[Key]), "final occupant clear");
            target.numberOfTimedWavesOnDeck = 1;
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "client timed wave pending");
            target.numberOfTimedWavesOnDeck = 0;
            Snapshot(16, 0, 2);
            Check(SendProfile() == 0 && localNpcGunslingTarget == null, "retire after clear despite repeated snapshot");
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Succeeded && task.kingMode == "modeSucceed" && saves == 2, "consumed clear resolves quest");
        }

        private void OldClear()
        {
            Snapshot(17, 1);
            Snapshot(16, 0);
            Check(ConsumeClientRoomClear(Key, networkRooms[Key]), "previous clear");
            Snapshot(0, 0);
            Check(Admitted(), "reset room offered");
            Enter();
            Snapshot(16, 0);
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "previous clear must not authorize new quest");
            Snapshot(16, 1);
            Snapshot(16, 0, stamp:33);
            Check(ConsumeClientRoomClear(Key, networkRooms[Key]), "new wave consumed");
            NoteClientRoomClearBirth(73, new AIActor(), new Vector3 { room = target });
            Check(!NpcGunslingLateUpdatePrefix(action, true), "new live birth supersedes older clear");
            NoteClientRoomClearTerminal(73, false);
            Check(!NpcGunslingLateUpdatePrefix(action, true), "terminal needs snapshot newer than birth");
            Snapshot(16, 0, stamp:49);
            Check(NpcGunslingLateUpdatePrefix(action, true), "terminal and newer open snapshot confirm combat");
        }

        private void SilentRemoval()
        {
            Enter();
            Snapshot(16, 0);
            NoteClientRoomClearBirth(81, new AIActor(), new Vector3 { room = target });
            NoteClientRoomClearTerminal(81, true);
            Snapshot(16, 0);
            Check(!NpcGunslingLateUpdatePrefix(action, true) && SendProfile() == Key, "silent removal alone is not combat resolution");
            Snapshot(17, 2);
            LateUpdate();
            Snapshot(16, 0);
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Succeeded && SendProfile() == 0, "subsequent real combat and remote clear");
        }

        private void OrdinaryQuest(GunslingChallengeType type)
        {
            Enter(type);
            Check(localNpcGunslingTarget == null, "ordinary quest is not temporary mode");
            Snapshot(0, 3);
            Snapshot(0, 0);
            Check(!NpcGunslingLateUpdatePrefix(action, true), "counts without party entry");
            Snapshot(17, 3);
            LateUpdate();
            Snapshot(16, 0, stamp:0);
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Active, "unseal without a clear is not completion");
            Snapshot(16, 0, stamp:33);
            Check(ConsumeClientRoomClear(Key, networkRooms[Key]) && !networkRooms[Key].clearEntry.HasValue, "remote room fact only");
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Succeeded, "teammate clear after room settlement: " + type);
        }

        private void Failure()
        {
            Enter(GunslingChallengeType.NO_DAMAGE);
            LateUpdate(false);
            Check(task.phase == NpcGunslingPhase.Failed && task.kingMode == "modeFail" && task.suppliedGun == null && saves == 2,
                "failure and supplied gun cleanup not gated by clear");
            sessionStarted = false;
            Check(NpcGunslingLateUpdatePrefix(action, true), "offline bypass");
        }

        private void DirectFailure()
        {
            Enter(GunslingChallengeType.SPECIFIC_GUN);
            Snapshot(17, 3);
            action.Fail();
            Check(task.phase == NpcGunslingPhase.Failed && task.suppliedGun == null, "wrong gun fails while fight continues");
        }

        private void HostWaves()
        {
            Enter();
            var root = new ChallengeManager { ChallengeMode = ChallengeModeType.GunslingKingTemporary, GunslingTargetRoom = target };
            TickHost(root);
            Check(!root.destroyed && !NpcGunslingLateUpdatePrefix(action, true), "host unknown target retained");
            target.m_hasGivenReward = true;
            Check(!NpcGunslingLateUpdatePrefix(action, true), "no party entry");
            ghostExploredRooms.Add(target);
            target.m_hasGivenReward = false;
            Check(!NpcGunslingLateUpdatePrefix(action, true) && !Admitted(), "visited empty but not cleared or reoffered");
            target.m_hasGivenReward = true;
            target.nativeEnemies = true;
            LateUpdate();
            Check(task.phase == NpcGunslingPhase.Active && Admitted(), "host native enemies");
            target.nativeEnemies = false;
            target.numberOfTimedWavesOnDeck = 1;
            Check(!NpcGunslingLateUpdatePrefix(action, true), "host timed wave pending");
            target.numberOfTimedWavesOnDeck = 0;
            target.IsSealed = true;
            Check(!NpcGunslingLateUpdatePrefix(action, true), "host sealed");
            target.IsSealed = false;
            SetRemoteEntryDoorSealed(target, true);
            TickHost(root);
            Check(!root.destroyed && !NpcGunslingLateUpdatePrefix(action, true), "remote entrant still sealed");
            SetRemoteEntryDoorSealed(target, false);
            root.ChallengeMode = ChallengeModeType.Normal;
            TickHost(root);
            Check(!root.destroyed, "normal challenge not retired");
            root.ChallengeMode = ChallengeModeType.GunslingKingTemporary;
            TickHost(root);
            LateUpdate();
            Check(root.destroyed && task.phase == NpcGunslingPhase.Succeeded, "host clear retires temporary root and resolves");
        }

        public static string Run()
        {
            new EtgMultiplayerPlugin().Admission();
            new EtgMultiplayerPlugin().ClientWaves();
            new EtgMultiplayerPlugin().OldClear();
            new EtgMultiplayerPlugin().SilentRemoval();
            foreach (GunslingChallengeType type in new[] { GunslingChallengeType.NO_DAMAGE, GunslingChallengeType.NO_ROLL, GunslingChallengeType.SPECIFIC_GUN })
                new EtgMultiplayerPlugin().OrdinaryQuest(type);
            new EtgMultiplayerPlugin().Failure();
            new EtgMultiplayerPlugin().DirectFailure();
            new EtgMultiplayerPlugin(false).HostWaves();
            if (failures.Count != 0) throw new Exception(string.Join("; ", failures.ToArray()));
            return "PASS Gunsling admission, settlement, owner profiles and room transitions: " + checks;
        }
    }
}
