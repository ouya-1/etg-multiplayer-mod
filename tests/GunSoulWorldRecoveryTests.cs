using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Object
    {
        public static void Destroy(GameObject value) { value.DestroyCalls++; }
    }
    public sealed class GameObject
    {
        public bool activeSelf = true;
        public int DestroyCalls;
        public readonly List<object> Components = new List<object>();
        public void SetActive(bool active) { activeSelf = active; }
        public IEnumerable<T> GetInterfacesInChildren<T>() where T : class
        {
            foreach (object component in Components)
                if (component is T) yield return (T)component;
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type owner, string name)
        { return owner.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.Equals(right); }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !left.Equals(right); }
}

public interface IPlayerInteractable { }
public interface IEventTriggerable { }
public sealed class InteractableEndpoint : IPlayerInteractable, IEventTriggerable { }
public sealed class RoomEventTriggerArea
{ public readonly List<IEventTriggerable> events = new List<IEventTriggerable>(); }
public sealed class DungeonPlaceable
{ public readonly List<object> variantTiers = new List<object>(); }
public sealed class PrototypePlacedObjectData
{
    public DungeonPlaceable placeableContents;
    public GameObject nonenemyBehaviour;
}
public sealed class PrototypeObjectLayer
{ public readonly List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>(); }
public sealed class RuntimePrototypeRoomData
{
    public readonly List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>();
    public readonly List<PrototypeObjectLayer> additionalObjectLayers = new List<PrototypeObjectLayer>();
}

namespace Dungeonator
{
    public sealed class RoomArea
    {
        public IntVector2 basePosition;
        public RuntimePrototypeRoomData runtimePrototypeData;
    }
    public sealed class RoomHandler
    {
        public readonly RoomArea area = new RoomArea();
        public readonly List<IPlayerInteractable> Interactables = new List<IPlayerInteractable>();
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public readonly Dictionary<int, RoomEventTriggerArea> eventTriggerMap = new Dictionary<int, RoomEventTriggerArea>();
        public void DeregisterInteractable(IPlayerInteractable item) { Interactables.Remove(item); }
    }
    public sealed class DungeonData
    {
        public readonly Dictionary<IntVector2, RoomHandler> Rooms = new Dictionary<IntVector2, RoomHandler>();
        public readonly HashSet<IntVector2> ValidCells = new HashSet<IntVector2>();
        public bool CheckInBoundsAndValid(int horizontal, int vertical)
        { return ValidCells.Contains(new IntVector2(horizontal, vertical)); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
        {
            RoomHandler room;
            return Rooms.TryGetValue(position, out room) ? room : null;
        }
    }
    public sealed class Dungeon { public readonly DungeonData data = new DungeonData(); }
}

public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private bool IsClient = true, sessionStarted = true, gunSoulWorldRecovering = true;
        private bool clientRecoveryRequired = true, clientHostResumeRequired, gunSoulWorldRecoveryReady;
        private int mySlot = 1;
        private readonly object manualPeer = new object();
        private readonly Dictionary<uint, GunSoulWorldTransfer> gunSoulWorldPending = new Dictionary<uint, GunSoulWorldTransfer>();
        private readonly Dictionary<uint, GunSoulWorldObject> gunSoulWorldObjects = new Dictionary<uint, GunSoulWorldObject>();
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private GunSoulWorldTransfer gunSoulWorldPendingLive;
        private GunSoulResetWire.Frame gunSoulWorldEnd;
        private GunSoulResetPlan gunSoulReset;
        private IEnumerator gunSoulWorldRecoveryRoutine;
        private uint gunSoulWorldHistoryApplied, gunSoulCompletedSequence, drillRoomAppliedSequence;
        private float gunSoulWorldRequestAt;
        private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<ResetObservation> resets = new List<ResetObservation>();
        private readonly RoomHandler room = new RoomHandler();
        private static readonly Guid participant = new Guid("10000000-0000-0000-0000-000000000001");

        private sealed class ResetObservation
        {
            public GunSoulResetWire.Frame frame;
            public bool running;
            public List<GunSoulResetWire.Step> steps;
        }

        public static void GunSoulResetRooms(RoomHandler ignored)
        {
            GunSoulResetPlan plan = Instance.gunSoulReset;
            Instance.resets.Add(new ResetObservation {
                frame = plan.frame, running = plan.running,
                steps = new List<GunSoulResetWire.Step>(plan.steps) });
        }

        private void SendWorldPacket(byte[] packet, object target) { sent.Add((byte[])packet.Clone()); }
        private void StartCoroutine(IEnumerator routine)
        {
            scheduled.Add(routine);
            if (!routine.MoveNext()) scheduled.Remove(routine);
        }
        private void Advance()
        {
            foreach (IEnumerator routine in new List<IEnumerator>(scheduled))
                if (!routine.MoveNext()) scheduled.Remove(routine);
        }
        private void Tick(bool personalReady = true, bool topologyReady = true)
        {
            Time.unscaledTime += 1f;
            TickGunSoulWorldRecovery(personalReady, topologyReady);
        }

        private static GunSoulResetWire.Step RoomStep()
        { return new GunSoulResetWire.Step { kind = 1, x = 10, y = 20, reset = true }; }

        private static GunSoulResetWire.Frame History(uint history, uint sequence, ushort part = 0, ushort parts = 1)
        {
            return new GunSoulResetWire.Frame { mode = GunSoulResetWire.History, phase = 3,
                history = history, sequence = sequence, part = part, parts = parts, selected = 1, members = 3,
                participant = participant, deaths = 2, targetX = 10, targetY = 20, cellX = 11, cellY = 21 };
        }

        private static GunSoulResetWire.Frame End(uint history, uint sequence, byte phase = 3, uint cut = 0)
        {
            return new GunSoulResetWire.Frame { mode = GunSoulResetWire.HistoryEnd, phase = phase,
                history = history, sequence = sequence, topologyCut = cut, selected = 1, members = 3,
                participant = participant, deaths = 2, targetX = 10, targetY = 20, cellX = 11, cellY = 21 };
        }

        private GunSoulResetWire.Frame Receive(GunSoulResetWire.Frame input)
        {
            GunSoulResetWire.Frame decoded;
            bool valid = GunSoulResetWire.TryRead(GunSoulResetWire.Encode(input, ProtocolRevision), ProtocolRevision, out decoded);
            Check(valid && decoded != null, "real wire codec accepts the scenario frame");
            ReceiveGunSoulWorldFrame(decoded);
            return decoded;
        }

        private void CheckRequest(uint next, int part)
        {
            byte[] request = sent.FindLast(packet => packet[5] == 1);
            Check(request != null && request.Length == 12 && request[4] == GunSoulResetWire.AckMessage
                && request[6] == (128 | part) && BitConverter.ToUInt32(request, 8) == next,
                "request identifies the next history and missing part");
        }

        private void HistoryEndRequired()
        {
            GunSoulResetWire.Frame frame = History(1, 7);
            frame.steps.Add(RoomStep());
            Receive(frame);
            Tick();
            Check(resets.Count == 0 && scheduled.Count == 0 && gunSoulWorldHistoryApplied == 0
                && gunSoulRecoveryResults.Count == 0 && !gunSoulWorldRecoveryReady,
                "history waits for the authoritative end frame");
            CheckRequest(1, 0);
            Receive(End(1, 7));
            Tick();
            Check(resets.Count == 1 && scheduled.Count == 1, "end frame releases a complete history for replay");
            Advance();
            Tick();
            Check(gunSoulWorldHistoryApplied == 1 && gunSoulRecoveryResults.Count == 1 && gunSoulWorldRecoveryReady,
                "decoded history reaches readiness after replay completion");
        }

        private void OrderedMultipart()
        {
            Receive(End(2, 8));
            GunSoulResetWire.Frame second = History(2, 8);
            second.steps.Add(RoomStep());
            Receive(second);
            Tick();
            Check(resets.Count == 0 && gunSoulWorldHistoryApplied == 0, "later history cannot skip the missing first entry");
            CheckRequest(1, 0);

            GunSoulResetWire.Frame tail = History(1, 7, 1, 2);
            tail.steps.Add(new GunSoulResetWire.Step { kind = 2, x = 10, y = 20 });
            Receive(tail);
            Receive(tail);
            GunSoulResetWire.Frame wrongOwner = History(1, 7, 0, 2);
            wrongOwner.participant = new Guid("20000000-0000-0000-0000-000000000002");
            wrongOwner.steps.Add(RoomStep());
            Receive(wrongOwner);
            GunSoulResetWire.Frame wrongParts = History(1, 7, 0, 3);
            wrongParts.steps.Add(RoomStep());
            Receive(wrongParts);
            Tick();
            Check(gunSoulWorldPending[1].received == 1 && gunSoulWorldPending[1].parts[0] == null
                && resets.Count == 0 && gunSoulRecoveryResults.Count == 0,
                "duplicate and mismatched fragments cannot fill the missing part");
            CheckRequest(1, 0);

            GunSoulResetWire.Frame head = History(1, 7, 0, 2);
            head.steps.Add(RoomStep());
            Receive(head);
            Tick();
            Check(resets.Count == 1 && resets[0].frame.sequence == 7 && resets[0].steps.Count == 2
                && resets[0].steps[0].kind == 1 && resets[0].steps[0].reset && resets[0].steps[1].kind == 2,
                "complete fragments replay in part order rather than arrival order");
            Advance();
            Tick();
            Check(resets.Count == 2 && resets[1].frame.sequence == 8 && gunSoulWorldHistoryApplied == 1,
                "second history starts only after the first replay completes");
            Advance();
            Tick();
            Check(gunSoulWorldHistoryApplied == 2 && gunSoulCompletedSequence == 8 && gunSoulWorldRecoveryReady
                && gunSoulRecoveryResults.Count == 2 && gunSoulRecoveryResults[0].sequence == 7
                && gunSoulRecoveryResults[1].sequence == 8, "ordered histories publish ordered results once");
            Receive(head);
            Tick();
            Check(resets.Count == 2 && gunSoulRecoveryResults.Count == 2 && gunSoulWorldPending.Count == 0,
                "late fragments for applied history do not replay");
        }

        private void ReadinessBarriers()
        {
            Receive(End(1, 7, 3, 4));
            GunSoulResetWire.Frame frame = History(1, 7);
            frame.steps.Add(RoomStep());
            Receive(frame);
            drillRoomAppliedSequence = 4;
            Tick(false, true);
            Check(resets.Count == 0 && !gunSoulWorldRecoveryReady, "personal readiness blocks room replay");
            Tick(true, false);
            Check(resets.Count == 0 && !gunSoulWorldRecoveryReady, "topology readiness blocks room replay");
            drillRoomAppliedSequence = 3;
            Tick();
            Check(resets.Count == 0 && scheduled.Count == 0 && gunSoulWorldHistoryApplied == 0,
                "topology cut blocks replay even when readiness flags are true");
            drillRoomAppliedSequence = 4;
            GameManager.Instance.IsLoadingLevel = true;
            Tick();
            Check(resets.Count == 0, "loading dungeon blocks replay");
            GameManager.Instance.IsLoadingLevel = false;
            Tick();
            Check(resets.Count == 1 && scheduled.Count == 1, "satisfied barriers release the actual replay iterator");
            Advance();
            Tick();
            Check(gunSoulWorldRecoveryReady && gunSoulWorldHistoryApplied == 1, "topology cut permits completion once applied");
        }

        private void RoomPrototypeBarriers()
        {
            Receive(End(1, 7));
            GunSoulResetWire.Frame frame = History(1, 7);
            frame.steps.Add(RoomStep());
            frame.steps.Add(new GunSoulResetWire.Step { kind = 3, spawnKind = 1, x = 10, y = 20,
                layer = 0, objectIndex = 0, variant = 1, objectId = 31 });
            Receive(frame);
            DungeonData data = GameManager.Instance.Dungeon.data;
            data.Rooms.Clear();
            Tick();
            Check(resets.Count == 0, "missing topology room blocks replay");
            data.Rooms.Add(room.area.basePosition, room);
            Tick();
            Check(resets.Count == 0, "missing runtime prototype blocks replay");
            room.area.runtimePrototypeData = new RuntimePrototypeRoomData();
            Tick();
            Check(resets.Count == 0, "missing object layer blocks replay");
            PrototypeObjectLayer layer = new PrototypeObjectLayer();
            room.area.runtimePrototypeData.additionalObjectLayers.Add(layer);
            Tick();
            Check(resets.Count == 0, "missing placed object blocks replay");
            PrototypePlacedObjectData placed = new PrototypePlacedObjectData();
            layer.placedObjects.Add(placed);
            Tick();
            Check(resets.Count == 0, "missing placeable contents blocks replay");
            placed.placeableContents = new DungeonPlaceable();
            placed.placeableContents.variantTiers.Add(new object());
            Tick();
            Check(resets.Count == 0, "missing requested variant blocks replay");
            placed.placeableContents.variantTiers.Add(new object());
            Tick();
            Check(resets.Count == 1 && resets[0].steps[1].variant == 1 && scheduled.Count == 1,
                "resolved prototype releases the decoded placement to the native endpoint");
            Advance();
            Check(gunSoulWorldHistoryApplied == 1 && gunSoulRecoveryResults.Count == 1,
                "prototype-ready replay commits after its yield");
        }

        private void ReplayYield()
        {
            Receive(End(1, 7));
            GunSoulResetWire.Frame frame = History(1, 7);
            frame.steps.Add(RoomStep());
            Receive(frame);
            GunSoulResetPlan previous = new GunSoulResetPlan { frame = History(9, 99) };
            gunSoulReset = previous;
            Check(gunSoulWorldHistoryApplied == 0 && gunSoulRecoveryResults.Count == 0 && resets.Count == 0,
                "receiving history alone does not execute it");
            Tick();
            Check(resets.Count == 1 && resets[0].running && resets[0].frame.sequence == 7
                && ReferenceEquals(gunSoulReset, previous) && gunSoulWorldAppliedPlans.Contains(7),
                "replay scopes the reset plan and restores the previous plan");
            Check(gunSoulWorldHistoryApplied == 0 && gunSoulCompletedSequence == 0 && gunSoulRecoveryResults.Count == 0
                && gunSoulWorldPending.ContainsKey(1) && gunSoulWorldRecoveryRoutine != null && scheduled.Count == 1,
                "replay yield cannot advance history or publish results");
            Tick();
            Check(resets.Count == 1 && gunSoulWorldHistoryApplied == 0 && gunSoulRecoveryResults.Count == 0
                && !sent.Exists(packet => packet[5] == 2), "pending replay blocks another reset and completion receipt");
            CheckRequest(1, 0);
            Advance();
            Check(gunSoulWorldHistoryApplied == 1 && gunSoulCompletedSequence == 7 && gunSoulRecoveryResults.Count == 1
                && gunSoulWorldPending.Count == 0 && gunSoulWorldRecoveryRoutine == null && scheduled.Count == 0,
                "resuming the iterator publishes the result and releases the pending history");
            Tick();
            byte[] receipt = sent.FindLast(packet => packet[5] == 2);
            Check(gunSoulWorldRecoveryReady && receipt != null && BitConverter.ToUInt32(receipt, 8) == 1,
                "completion receipt acknowledges only the completed history");
        }

        private void LiveThenHistory()
        {
            Receive(End(0, 11, 2));
            GunSoulResetWire.Frame tail = History(0, 11, 1, 2);
            tail.mode = GunSoulResetWire.Live;
            tail.phase = 2;
            tail.steps.Add(new GunSoulResetWire.Step { kind = 2, x = 10, y = 20 });
            Receive(tail);
            Tick();
            Check(resets.Count == 0 && !gunSoulWorldRecoveryReady, "incomplete live plan cannot reset rooms");
            CheckRequest(1, 0);
            GunSoulResetWire.Frame head = History(0, 11, 0, 2);
            head.mode = GunSoulResetWire.Live;
            head.phase = 2;
            head.steps.Add(RoomStep());
            Receive(head);
            Tick();
            Check(resets.Count == 1 && gunSoulWorldAppliedPlans.Contains(11) && scheduled.Count == 1,
                "complete live plan executes through the actual replay iterator");
            Advance();
            Tick();
            Check(resets.Count == 1 && gunSoulWorldHistoryApplied == 0 && gunSoulRecoveryResults.Count == 0
                && gunSoulCompletedSequence == 0 && !gunSoulWorldRecoveryReady,
                "applied live plan waits for history without publishing a personal result");
            GunSoulResetWire.Frame history = History(1, 11);
            history.steps.Add(RoomStep());
            history.steps.Add(new GunSoulResetWire.Step { kind = 2, x = 10, y = 20 });
            Receive(history);
            Receive(End(1, 11));
            Tick();
            Check(resets.Count == 1, "history must not reset an already applied live plan");
            Check(gunSoulWorldHistoryApplied == 0 && gunSoulRecoveryResults.Count == 0 && scheduled.Count == 1,
                "deduplicated history still waits for its replay yield");
            Advance();
            Receive(history);
            Tick();
            Check(resets.Count == 1 && gunSoulWorldHistoryApplied == 1 && gunSoulCompletedSequence == 11
                && gunSoulRecoveryResults.Count == 1 && gunSoulRecoveryResults[0].sequence == 11
                && gunSoulWorldRecoveryReady, "live plan publishes one result when its history completes");
        }

        private static GunSoulResetWire.Frame Retirement(uint history, params GunSoulResetWire.Step[] steps)
        {
            GunSoulResetWire.Frame frame = new GunSoulResetWire.Frame {
                mode = GunSoulResetWire.Retirements, phase = 3, history = history, selected = 0, members = 1 };
            frame.steps.AddRange(steps);
            return frame;
        }

        private void RetirementHistory()
        {
            gunSoulCompletedSequence = 17;
            GameObject retained = new GameObject(), removed = new GameObject();
            InteractableEndpoint interactable = new InteractableEndpoint();
            removed.Components.Add(interactable);
            room.Interactables.Add(interactable);
            RoomHandler.unassignedInteractableObjects.Add(interactable);
            RoomEventTriggerArea triggerArea = new RoomEventTriggerArea();
            triggerArea.events.Add(interactable);
            room.eventTriggerMap.Add(1, triggerArea);
            gunSoulWorldObjects.Add(31, new GunSoulWorldObject { value = retained, room = room, active = true });
            gunSoulWorldObjects.Add(32, new GunSoulWorldObject { value = removed, room = room, active = true });
            Receive(End(3, 17));
            Receive(Retirement(1,
                new GunSoulResetWire.Step { kind = 4, objectId = 31, spawnKind = 1 },
                new GunSoulResetWire.Step { kind = 4, objectId = 32, spawnKind = 0 }));
            Tick();
            Check(!retained.activeSelf && retained.DestroyCalls == 0 && gunSoulWorldObjects.ContainsKey(31),
                "retirement deactivates a retained world object");
            Check(!removed.activeSelf && removed.DestroyCalls == 1 && !gunSoulWorldObjects.ContainsKey(32)
                && !room.Interactables.Contains(interactable) && !RoomHandler.unassignedInteractableObjects.Contains(interactable)
                && !triggerArea.events.Contains(interactable), "retirement deregisters and destroys the removed world object");
            Check(gunSoulWorldHistoryApplied == 0 && gunSoulRecoveryResults.Count == 0 && resets.Count == 0,
                "retirement side effects precede the history yield without a room reset");
            Advance();
            Check(gunSoulWorldHistoryApplied == 1 && gunSoulRecoveryResults.Count == 0 && gunSoulCompletedSequence == 17,
                "retirement advances history without a personal result");
            Receive(Retirement(2, new GunSoulResetWire.Step { kind = 4, objectId = 31, spawnKind = 2 }));
            Tick();
            Check(retained.activeSelf && retained.DestroyCalls == 0, "retirement activation preserves the tracked object");
            Advance();
            Receive(Retirement(3, new GunSoulResetWire.Step { kind = 4, objectId = 31, spawnKind = 0 },
                new GunSoulResetWire.Step { kind = 4, objectId = 32, spawnKind = 0 }));
            Tick();
            Check(retained.DestroyCalls == 1 && removed.DestroyCalls == 1 && gunSoulWorldObjects.Count == 0,
                "already removed objects are not destroyed again");
            Advance();
            Tick();
            Check(gunSoulWorldHistoryApplied == 3 && gunSoulRecoveryResults.Count == 0 && gunSoulCompletedSequence == 17
                && resets.Count == 0 && gunSoulWorldRecoveryReady, "retirement-only history can finish without reviving a player");
        }

        private void HistoryEndMonotonic()
        {
            Receive(End(1, 10, 3, 5));
            Receive(End(1, 10, 2, 5));
            Receive(End(1, 10, 3, 4));
            Check(gunSoulWorldEnd.phase == 3 && gunSoulWorldEnd.topologyCut == 5,
                "delayed end frames cannot lower the phase or topology cut");
            Receive(End(1, 10, 3, 6));
            Receive(End(0, 9));
            Check(gunSoulWorldEnd.history == 1 && gunSoulWorldEnd.sequence == 10 && gunSoulWorldEnd.topologyCut == 6,
                "new topology cut survives an older end frame");
            GunSoulResetWire.Frame history = History(1, 10);
            history.steps.Add(RoomStep());
            Receive(history);
            drillRoomAppliedSequence = 5;
            Tick();
            Check(resets.Count == 0, "latest end cut controls replay admission");
            drillRoomAppliedSequence = 6;
            Tick();
            Advance();
            Tick();
            Check(gunSoulWorldRecoveryReady, "current end cut reaches readiness");
            Receive(End(1, 10, 3, 7));
            Tick();
            Check(!gunSoulWorldRecoveryReady && resets.Count == 1,
                "a newer topology cut revokes readiness without repeating world history");
            drillRoomAppliedSequence = 7;
            Tick();
            Check(gunSoulWorldRecoveryReady && resets.Count == 1 && gunSoulRecoveryResults.Count == 1,
                "new topology readiness preserves the applied history");
        }

        private void WireShapeGate()
        {
            GunSoulResetWire.Frame frame = History(1, 7);
            frame.steps.Add(RoomStep());
            byte[] validPacket = GunSoulResetWire.Encode(frame, ProtocolRevision);
            byte[] shortHeaderPacket = new byte[GunSoulResetWire.HeaderSize - 1];
            Array.Copy(validPacket, shortHeaderPacket, shortHeaderPacket.Length);
            byte[] extraHeaderPacket = new byte[GunSoulResetWire.HeaderSize + 1];
            Array.Copy(validPacket, extraHeaderPacket, extraHeaderPacket.Length);
            Array.Copy(BitConverter.GetBytes((ushort)0), 0, extraHeaderPacket, 24, 2);
            byte[] countMismatchPacket = (byte[])validPacket.Clone();
            Array.Copy(BitConverter.GetBytes((ushort)(frame.steps.Count + 1)), 0, countMismatchPacket, 24, 2);
            byte[] wrongRevisionPacket = (byte[])validPacket.Clone();
            wrongRevisionPacket[7]--;
            bool shortHeaderOk = IsCompletePacket(shortHeaderPacket);
            bool extraHeaderOk = IsCompletePacket(extraHeaderPacket);
            bool countMismatchOk = IsCompletePacket(countMismatchPacket);
            bool wrongRevisionOk = IsCompletePacket(wrongRevisionPacket);
            bool validPacketOk = IsCompletePacket(validPacket);
            Console.WriteLine("WIRE_SHAPE_GATE"
                + " shortHeader=" + shortHeaderOk
                + " extraHeader=" + extraHeaderOk
                + " countMismatch=" + countMismatchOk
                + " wrongRevision=" + wrongRevisionOk
                + " validPacket=" + validPacketOk);
            Check(!shortHeaderOk && !GunSoulResetWire.IsCompletePacket(shortHeaderPacket, ProtocolRevision),
                "IsCompletePacket rejects length HeaderSize - 1");
            Check(!extraHeaderOk && !GunSoulResetWire.IsCompletePacket(extraHeaderPacket, ProtocolRevision),
                "IsCompletePacket rejects length HeaderSize + 1");
            Check(!countMismatchOk && !GunSoulResetWire.IsCompletePacket(countMismatchPacket, ProtocolRevision),
                "IsCompletePacket rejects count/length mismatch");
            Check(!wrongRevisionOk && !GunSoulResetWire.IsCompletePacket(wrongRevisionPacket, ProtocolRevision),
                "IsCompletePacket rejects wrong revision");
            Check(validPacketOk && GunSoulResetWire.IsCompletePacket(validPacket, ProtocolRevision),
                "IsCompletePacket accepts valid packet");
        }

        private static int cases, checks, failures, errors;
        private static string activeCase;
        private sealed class AssertionFailure : Exception { }
        private static void Check(bool condition, string message)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + activeCase + " :: " + message);
            throw new AssertionFailure();
        }

        private static void Run(string name, Action<EtgMultiplayerPlugin> body)
        {
            cases++;
            activeCase = name;
            Console.WriteLine("CASE " + name);
            int initialChecks = checks, initialFailures = failures, initialErrors = errors;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameManager.Instance = new GameManager();
            Time.unscaledTime = 0f;
            RoomHandler.unassignedInteractableObjects.Clear();
            plugin.room.area.basePosition = new IntVector2(10, 20);
            GameManager.Instance.Dungeon.data.Rooms.Add(plugin.room.area.basePosition, plugin.room);
            GameManager.Instance.Dungeon.data.ValidCells.Add(new IntVector2(11, 21));
            try
            {
                body(plugin);
                if (checks == initialChecks) throw new InvalidOperationException("Scenario reached no assertion.");
            }
            catch (AssertionFailure) { }
            catch (Exception error)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " :: " + error);
            }
            finally
            {
                foreach (IEnumerator routine in plugin.scheduled) ((IDisposable)routine).Dispose();
                plugin.scheduled.Clear();
            }
            Console.WriteLine("CASE_RESULT " + name + " checks=" + (checks - initialChecks)
                + " failures=" + (failures - initialFailures) + " errors=" + (errors - initialErrors));
            if (failures == initialFailures && errors == initialErrors) Console.WriteLine("PASS " + name);
        }

        public static int Main()
        {
            Run("history-end-required", plugin => plugin.HistoryEndRequired());
            Run("ordered-multipart", plugin => plugin.OrderedMultipart());
            Run("readiness-barriers", plugin => plugin.ReadinessBarriers());
            Run("room-prototype-barriers", plugin => plugin.RoomPrototypeBarriers());
            Run("replay-yield", plugin => plugin.ReplayYield());
            Run("live-then-history", plugin => plugin.LiveThenHistory());
            Run("retirement-history", plugin => plugin.RetirementHistory());
            Run("history-end-monotonic", plugin => plugin.HistoryEndMonotonic());
            Run("wire-shape-gate", plugin => plugin.WireShapeGate());
            Console.WriteLine("GUNSOUL-WORLD cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + errors);
            return errors != 0 || checks == 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
