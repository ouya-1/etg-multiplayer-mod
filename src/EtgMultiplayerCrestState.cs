using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CrestDoorBinding
        {
            public CrestDoorController door;
            public Dungeon dungeon;
            public RoomHandler room;
            public bool started, completed, failed, queued;
            public List<CrestDoorOffering> offering;
            public uint requestTxn;
            public bool requestPending;
            public CrestDoorOffering requestedOffering;
        }

        private sealed class CrestDoorOffering
        {
            public PlayerController player;
            public PassiveItem item;
            public int pickupId;
            public bool consumed;
        }

        private sealed class CrestDoorTerminal
        {
            public CrestDoorEvent value;
            public float retryAt;
            public List<CrestDoorOffering> offering;
        }

        private const int CrestDoorCapacity = 64;
        // Native one-shot ownership survives a network reset within the same dungeon.
        private static readonly List<CrestDoorBinding> crestDoorBindings = new List<CrestDoorBinding>();
        private readonly List<CrestDoorTerminal> crestDoorTerminals = new List<CrestDoorTerminal>();
        private uint crestDoorSequence, crestDoorResetSerial;
        private float crestDoorClock, crestDoorPublishAt;
        private int crestDoorCursor;
        private long crestDoorRequests, crestDoorRejects;
        // Active only during one native MoveNext, never across a coroutine yield.
        private static List<CrestDoorOffering> crestDoorOfferingScope;

        private void InstallCrestStateHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CrestDoorController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestDoorStartPostfix"));
            harmony.Patch(CrestOpen,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestDoorOpenPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "RemovePassiveItem", new[] { typeof(int) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestDoorRemovePassivePrefix"));
        }

        private static List<CrestDoorOffering> CaptureCrestDoorOffering()
        {
            var result = new List<CrestDoorOffering>();
            if (!GameManager.HasInstance || GameManager.Instance.AllPlayers == null) return result;
            foreach (PlayerController player in GameManager.Instance.AllPlayers)
            {
                if (player == null || player.passiveItems == null) continue;
                foreach (PassiveItem item in player.passiveItems)
                    if (item is CathedralCrestItem)
                    {
                        result.Add(new CrestDoorOffering { player = player, item = item, pickupId = item.PickupObjectId });
                        break;
                    }
            }
            return result;
        }

        public static bool CrestDoorRemovePassivePrefix(PlayerController __instance, int __0)
        {
            List<CrestDoorOffering> scope = crestDoorOfferingScope;
            if (scope == null || __instance == null || __instance.passiveItems == null) return true;
            PassiveItem target = __instance.passiveItems.Find(item => item != null && item.PickupObjectId == __0);
            bool crest = target is CathedralCrestItem;
            foreach (CrestDoorOffering offering in scope)
                if (offering.pickupId == __0) crest = true;
            if (!crest) return true;
            foreach (CrestDoorOffering offering in scope)
                if (!offering.consumed && offering.pickupId == __0
                    && ReferenceEquals(offering.player, __instance) && ReferenceEquals(offering.item, target))
                {
                    offering.consumed = true;
                    return true;
                }
            return false;
        }

        public static void CrestDoorStartPostfix(CrestDoorController __instance, ref IEnumerator __result)
        {
            if (__instance == null || __result == null || !GameManager.HasInstance) return;
            __result = ObserveCrestDoorStart(__instance, GameManager.Instance.Dungeon, __result);
        }

        private static IEnumerator ObserveCrestDoorStart(CrestDoorController door, Dungeon dungeon, IEnumerator native)
        {
            try
            {
                while (native.MoveNext()) yield return native.Current;
                RegisterCrestDoor(door, dungeon);
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static void RegisterCrestDoor(CrestDoorController door, Dungeon dungeon)
        {
            if (door == null || dungeon == null || dungeon.data == null || !GameManager.HasInstance
                || GameManager.Instance.Dungeon != dungeon) return;
            RoomHandler room = door.transform.position.GetAbsoluteRoom();
            if (room == null || !dungeon.data.rooms.Contains(room)) return;
            for (int i = crestDoorBindings.Count - 1; i >= 0; i--)
            {
                CrestDoorBinding old = crestDoorBindings[i];
                if (old.door == door && old.dungeon == dungeon) return;
                if (old.door == null || old.dungeon != dungeon) crestDoorBindings.RemoveAt(i);
            }
            if (crestDoorBindings.Count < CrestDoorCapacity)
                crestDoorBindings.Add(new CrestDoorBinding { door = door, dungeon = dungeon, room = room });
        }

        private static bool CrestDoorInWorld(CrestDoorBinding binding)
        {
            return binding != null && binding.door != null && binding.door.isActiveAndEnabled
                && GameManager.HasInstance && binding.dungeon != null
                && GameManager.Instance.Dungeon == binding.dungeon && binding.dungeon.data != null
                && binding.dungeon.data.rooms.Contains(binding.room);
        }

        private static CrestDoorBinding FindCrestDoor(CrestDoorController door)
        {
            foreach (CrestDoorBinding binding in crestDoorBindings)
                if (binding.door == door && CrestDoorInWorld(binding)) return binding;
            return null;
        }

        private static CrestDoorBinding FindCrestDoor(CrestDoorEvent value)
        {
            CrestDoorBinding found = null;
            foreach (CrestDoorBinding binding in crestDoorBindings)
            {
                if (!CrestDoorInWorld(binding) || EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door) != value.Id)
                    continue;
                Vector3 position = binding.door.transform.position;
                if (Math.Abs(position.x - value.X) > 1f / 16f || Math.Abs(position.y - value.Y) > 1f / 16f) continue;
                if (found != null) return null;
                found = binding;
            }
            return found;
        }

        private static bool CrestDoorNativeFinished(CrestDoorBinding binding)
        {
            return CrestDoorInWorld(binding) && (bool)CrestIsOpen.GetValue(binding.door)
                && binding.door.SarcoRigidbody != null && binding.door.SarcoRigidbody.Velocity == Vector2.zero
                && binding.door.CrestSprite != null && binding.door.CrestSprite.renderer != null
                && binding.door.CrestSprite.renderer.enabled;
        }

        public static void CrestDoorOpenPostfix(CrestDoorController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result == null) return;
            CrestDoorBinding binding = FindCrestDoor(__instance);
            if (binding != null) __result = new CrestDoorOpenObserver(plugin, binding, __result);
        }

        private bool ScheduleCrestDoorOffering(CrestDoorController door, PlayerController player, CathedralCrestItem item)
        {
            CrestDoorBinding binding = FindCrestDoor(door);
            if (binding == null || binding.started || binding.failed || binding.queued || binding.requestPending
                || !CrestConversationOfferingCurrent(player, item)) return false;
            // Only the host may start the native open.  A client submits the same
            // transaction through the environment queue and waits for the host's
            // completion broadcast; opening locally would consume only this
            // process's crest.
            if (IsClient)
            {
                Vector3 position = door.transform.position;
                int id = EnvironmentId(CrestDoorWire.EnvironmentKind, door);
                if (id <= 0 || !IsFinite(position.x) || !IsFinite(position.y)
                    || !TransportReady || !HasManualPeer) return false;
                uint txn = ++environmentRequestCounter;
                if (txn == 0) txn = ++environmentRequestCounter;
                byte[] packet = CrestDoorWire.BuildRequest(Magic, ProtocolRevision, (byte)mySlot,
                    id, txn, position.x, position.y);
                crestDoorRequests++;
                binding.requestPending = true;
                binding.requestTxn = txn;
                binding.requestedOffering = new CrestDoorOffering {
                    player = player, item = item, pickupId = item.PickupObjectId };
                DispatchEnvironmentRequest(packet, id, txn);
                return true;
            }
            List<CrestDoorOffering> offering = CaptureCrestDoorOffering();
            CrestDoorOffering required = offering.Find(value =>
                ReferenceEquals(value.player, player) && ReferenceEquals(value.item, item));
            if (required == null) return false;
            IEnumerator routine = (IEnumerator)CrestOpen.Invoke(door, null);
            CrestDoorOpenObserver observer = routine as CrestDoorOpenObserver;
            if (observer == null)
            {
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
                return false;
            }
            observer.RequireOffering(offering, required);
            try { binding.dungeon.StartCoroutine(observer); }
            catch { observer.Dispose(); throw; }
            return true;
        }

        private sealed class CrestDoorOpenObserver : IEnumerator, IDisposable
        {
            private readonly CrestDoorBinding binding;
            private readonly IEnumerator native;
            private readonly EtgMultiplayerPlugin owner;
            private readonly uint epoch, resetSerial;
            private readonly int floor;
            private List<CrestDoorOffering> offering;
            private CrestDoorOffering requiredOffering;
            private bool admitted, ended, disposed;
            public CrestDoorOpenObserver(EtgMultiplayerPlugin owner, CrestDoorBinding binding, IEnumerator native)
            {
                this.owner = owner; this.binding = binding; this.native = native;
                epoch = owner.sessionEpoch; resetSerial = owner.crestDoorResetSerial;
                floor = owner.IsClient ? owner.myFloor : owner.hostFloorCounter;
                offering = binding.queued ? binding.offering : null;
            }
            public void RequireOffering(List<CrestDoorOffering> selected, CrestDoorOffering required)
            {
                if (admitted || ended || disposed || offering != null || required == null || selected == null
                    || !selected.Contains(required)) throw new InvalidOperationException("Invalid crest offering scope.");
                offering = selected;
                requiredOffering = required;
            }
            public object Current
            {
                get { try { return native.Current; } catch { binding.failed = true; throw; } }
            }
            public void Reset() { native.Reset(); }
            public bool MoveNext()
            {
                if (ended) return false;
                if (!CrestDoorInWorld(binding))
                {
                    if (admitted) binding.failed = true;
                    ended = true;
                    return false;
                }
                bool current = Instance == owner && owner.sessionStarted && owner.sessionEpoch == epoch
                    && owner.crestDoorResetSerial == resetSerial
                    && (owner.IsClient ? owner.myFloor : owner.hostFloorCounter) == floor;
                if (!current)
                {
                    // Finish movement already in progress, but never commit it into a new session.
                    if (admitted) binding.failed = true;
                    else { binding.queued = false; ended = true; return false; }
                }
                if (!admitted)
                {
                    if (binding.started || binding.failed) { ended = true; return false; }
                    if (requiredOffering != null && !CrestConversationOfferingCurrent(
                        requiredOffering.player, requiredOffering.item as CathedralCrestItem))
                    { ended = true; return false; }
                    binding.started = true;
                    admitted = true;
                }
                List<CrestDoorOffering> previous = crestDoorOfferingScope;
                crestDoorOfferingScope = offering;
                try
                {
                    if (native.MoveNext()) return true;
                    ended = true;
                    binding.completed = !binding.failed && CrestDoorNativeFinished(binding);
                    if (!binding.completed) binding.failed = true;
                    return false;
                }
                catch { binding.failed = true; ended = true; throw; }
                finally { crestDoorOfferingScope = previous; }
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (admitted && !ended) binding.failed = true;
                ended = true;
                IDisposable disposable = native as IDisposable;
                try { if (disposable != null) disposable.Dispose(); }
                catch { if (admitted) { binding.failed = true; binding.completed = false; } throw; }
            }
        }

        private void HandleCrestDoorState(byte[] packet)
        {
            CrestDoorEvent value;
            if (!IsClient || !CrestDoorWire.TryRead(packet, Magic, ProtocolRevision, out value)) return;
            foreach (CrestDoorTerminal terminal in crestDoorTerminals)
                if (terminal.value.Id == value.Id)
                {
                    if (CrestDoorWire.Supersedes(terminal.value, value)) terminal.value = value;
                    return;
                }
            if (crestDoorTerminals.Count < CrestDoorCapacity)
            {
                CrestDoorBinding binding = FindCrestDoor(value);
                List<CrestDoorOffering> offering = null;
                if (binding != null && binding.requestPending)
                {
                    offering = new List<CrestDoorOffering> { binding.requestedOffering };
                    binding.requestPending = false;
                    binding.requestedOffering = null;
                }
                crestDoorTerminals.Add(new CrestDoorTerminal {
                    value = value,
                    offering = offering ?? CaptureCrestDoorOffering()
                });
            }
        }

        // Host side: a client confirmed its exact crest.  Validate the claimed
        // door, slot, floor and reported holder before the native Open(); the
        // caller answers this transaction after this method returns.
        private byte ApplyCrestDoorRequest(byte[] packet, int slot, uint txn, PeerHandle source)
        {
            CrestDoorEvent value;
            if (!CrestDoorWire.TryReadRequest(packet, Magic, ProtocolRevision, (byte)slot, out value))
                return EnvironmentAckUnknown;
            crestDoorRequests++;
            CrestDoorBinding binding = FindCrestDoor(value);
            if (binding == null || binding.started || binding.failed)
            {
                crestDoorRejects++;
                return EnvironmentAckUnknown;
            }
            if (binding.queued)
                return EnvironmentAckUnknown;
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasIdentity
                || !remote.hasPos || remote.floor != hostFloorCounter
                || !ReportedCrestHolder(slot))
            {
                crestDoorRejects++;
                return EnvironmentAckUnknown;
            }
            Vector2 position = new Vector2(value.X, value.Y);
            if (((Vector2)remote.netPos - position).sqrMagnitude > 16f)
            {
                crestDoorRejects++;
                return EnvironmentAckUnknown;
            }
            IEnumerator routine = (IEnumerator)CrestOpen.Invoke(binding.door, null);
            CrestDoorOpenObserver observer = routine as CrestDoorOpenObserver;
            if (observer == null)
            {
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
                return EnvironmentAckUnknown;
            }
            binding.queued = true;
            binding.requestTxn = txn;
            binding.offering = null;
            try
            {
                binding.dungeon.StartCoroutine(routine);
            }
            catch (Exception error)
            {
                ((IDisposable)observer).Dispose();
                binding.queued = false;
                EnvironmentLogThrottled("crest-request", "Crest request open failed: " + error.Message);
                return EnvironmentAckUnknown;
            }
            return EnvironmentAckApplied;
        }

        // Remote inventories are absent from the host scene; their equipment
        // ids arrive with the vitals report and are kept per slot.
        private bool ReportedCrestHolder(int slot)
        {
            PlayerVitals vitals;
            if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null) return false;
            string[] items = vitals.equipText.Split(',');
            for (int i = 0; i < items.Length; i++)
            {
                int id;
                if (int.TryParse(items[i], out id) && id == GlobalItemIds.CathedralCrest) return true;
            }
            return false;
        }

        private void CrestDoorRequestFailed(int id, uint txn)
        {
            if (!IsClient) return;
            foreach (CrestDoorBinding binding in crestDoorBindings)
            {
                if (!binding.requestPending || binding.requestTxn != txn
                    || EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door) != id) continue;
                binding.requestPending = false;
                binding.requestedOffering = null;
                return;
            }
        }

        private void TickCrestDoorStates(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady()) return;
            crestDoorClock += dt;
            if (!IsClient)
            {
                if (!hosting || crestDoorClock < crestDoorPublishAt) return;
                crestDoorPublishAt = crestDoorClock + 0.75f;
                foreach (CrestDoorBinding binding in crestDoorBindings)
                {
                    if (!binding.completed || binding.failed || !CrestDoorNativeFinished(binding)) continue;
                    uint sequence = ++crestDoorSequence;
                    if (sequence == 0) sequence = ++crestDoorSequence;
                    Vector3 position = binding.door.transform.position;
                    BroadcastWorldPacket(CrestDoorWire.Build(Magic, ProtocolRevision, new CrestDoorEvent {
                        Id = EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door),
                        Sequence = sequence, X = position.x, Y = position.y
                    }));
                }
                return;
            }
            int count = Math.Min(8, crestDoorTerminals.Count);
            for (int i = 0; i < count; i++)
            {
                if (crestDoorCursor >= crestDoorTerminals.Count) crestDoorCursor = 0;
                CrestDoorTerminal terminal = crestDoorTerminals[crestDoorCursor++];
                if (crestDoorClock < terminal.retryAt) continue;
                terminal.retryAt = crestDoorClock + 0.75f;
                CrestDoorBinding binding = FindCrestDoor(terminal.value);
                if (binding == null || binding.started || binding.failed || binding.queued || binding.requestPending
                    || (bool)CrestIsOpen.GetValue(binding.door)) continue;
                binding.queued = true;
                binding.offering = terminal.offering;
                try { binding.dungeon.StartCoroutine((IEnumerator)CrestOpen.Invoke(binding.door, null)); }
                catch (Exception e)
                {
                    binding.failed = true;
                    EnvironmentLogThrottled("crest-open", "Crest native replay failed: " + e.Message);
                }
            }
        }

        private void ClearCrestDoorStates()
        {
            crestDoorResetSerial++;
            crestDoorTerminals.Clear();
            crestDoorClock = crestDoorPublishAt = 0f;
            crestDoorCursor = 0;
            crestDoorSequence = 0;
            crestDoorRequests = 0;
            crestDoorRejects = 0;
        }
    }
}
