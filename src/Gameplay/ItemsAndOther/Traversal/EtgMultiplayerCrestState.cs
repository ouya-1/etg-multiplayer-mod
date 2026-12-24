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
            public bool requestPending;
            public Guid requestOperation;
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
        private sealed class CrestStateTailState
        {
            public readonly List<CrestDoorTerminal> crestDoorTerminals = new List<CrestDoorTerminal>();
            public uint crestDoorSequence, crestDoorResetSerial;
            public float crestDoorClock, crestDoorPublishAt;
            public int crestDoorCursor;
        }

        private readonly CrestStateTailState crestStateTailState = new CrestStateTailState();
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
            return binding != null && binding.door != null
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

        private static CrestDoorBinding FindCrestDoor(CrestDoorEvent value, bool includeInactive = false)
        {
            CrestDoorBinding found = null;
            foreach (CrestDoorBinding binding in crestDoorBindings)
            {
                if (!CrestDoorInWorld(binding) || (!includeInactive && !binding.door.isActiveAndEnabled)
                    || EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door) != value.Id)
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
            return RequestCrestOffering(binding, player, item);
        }

        private sealed class CrestDoorOpenObserver : IEnumerator, IDisposable
        {
            private readonly CrestDoorBinding binding;
            private readonly IEnumerator native;
            private readonly EtgMultiplayerPlugin owner;
            private readonly uint epoch, resetSerial;
            private readonly int floor;
            private List<CrestDoorOffering> offering;
            private bool admitted, ended, disposed;
            private Vector3 openPosition;
            public CrestDoorOpenObserver(EtgMultiplayerPlugin owner, CrestDoorBinding binding, IEnumerator native)
            {
                this.owner = owner; this.binding = binding; this.native = native;
                epoch = owner.sessionEpoch; resetSerial = owner.crestStateTailState.crestDoorResetSerial;
                floor = owner.IsClient ? owner.myFloor : owner.hostFloorCounter;
                offering = binding.queued ? binding.offering : null;
            }
            public object Current
            {
                get { try { return native.Current; } catch { binding.failed = true; throw; } }
            }
            public void Reset() { native.Reset(); }
            private bool CurrentSession()
            {
                return Instance == owner && owner.sessionStarted && owner.sessionEpoch == epoch
                    && owner.crestStateTailState.crestDoorResetSerial == resetSerial
                    && (owner.IsClient ? owner.myFloor : owner.hostFloorCounter) == floor;
            }
            private void FinishSlide()
            {
                ended = true;
                CrestDoorController door = binding.door;
                if (door == null || door.SarcoRigidbody == null) return;
                SpeculativeRigidbody body = door.SarcoRigidbody;
                body.Velocity = Vector2.zero;
                if (!CrestDoorInWorld(binding)) return;
                GameManager.Instance.MainCameraController.StopContinuousScreenShake(door);
                if (!CurrentSession() || (!binding.queued && !(bool)CrestIsOpen.GetValue(door))) return;
                body.transform.position = openPosition;
                body.Reinitialize();
                CrestIsOpen.SetValue(door, true);
                door.CrestSprite.renderer.enabled = true;
                binding.completed = CrestDoorNativeFinished(binding);
                binding.failed = !binding.completed;
            }
            public bool MoveNext()
            {
                if (ended) return false;
                if (!CrestDoorInWorld(binding) || !CurrentSession())
                {
                    if (admitted) FinishSlide();
                    ended = true;
                    return false;
                }
                if (!admitted)
                {
                    if (binding.started || binding.failed) { ended = true; return false; }
                    openPosition = binding.door.SarcoRigidbody.transform.position + Vector3.down * 2f;
                    binding.started = true;
                    admitted = true;
                }
                if (!binding.door.isActiveAndEnabled) { FinishSlide(); return false; }
                List<CrestDoorOffering> previous = crestDoorOfferingScope;
                crestDoorOfferingScope = offering;
                try
                {
                    if (native.MoveNext()) return true;
                    FinishSlide();
                    return false;
                }
                catch { if (!ended) FinishSlide(); throw; }
                finally { crestDoorOfferingScope = previous; }
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (admitted && !ended) FinishSlide();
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
            foreach (CrestDoorTerminal terminal in crestStateTailState.crestDoorTerminals)
                if (terminal.value.Id == value.Id)
                {
                    if (CrestDoorWire.Supersedes(terminal.value, value)) terminal.value = value;
                    return;
                }
            if (crestStateTailState.crestDoorTerminals.Count < CrestDoorCapacity)
            {
                crestStateTailState.crestDoorTerminals.Add(new CrestDoorTerminal {
                    value = value,
                    offering = new List<CrestDoorOffering>()
                });
            }
        }

        private void TickCrestDoorStates(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady()) return;
            crestStateTailState.crestDoorClock += dt;
            if (!IsClient)
            {
                if (!hosting || crestStateTailState.crestDoorClock < crestStateTailState.crestDoorPublishAt) return;
                crestStateTailState.crestDoorPublishAt = crestStateTailState.crestDoorClock + 0.75f;
                foreach (CrestDoorBinding binding in crestDoorBindings)
                {
                    if (!binding.completed || binding.failed || !CrestDoorNativeFinished(binding)) continue;
                    uint sequence = ++crestStateTailState.crestDoorSequence;
                    if (sequence == 0) sequence = ++crestStateTailState.crestDoorSequence;
                    Vector3 position = binding.door.transform.position;
                    BroadcastWorldPacket(CrestDoorWire.Build(Magic, ProtocolRevision, new CrestDoorEvent {
                        Id = EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door),
                        Sequence = sequence, X = position.x, Y = position.y
                    }));
                }
                return;
            }
            int count = Math.Min(8, crestStateTailState.crestDoorTerminals.Count);
            for (int i = 0; i < count; i++)
            {
                if (crestStateTailState.crestDoorCursor >= crestStateTailState.crestDoorTerminals.Count) crestStateTailState.crestDoorCursor = 0;
                CrestDoorTerminal terminal = crestStateTailState.crestDoorTerminals[crestStateTailState.crestDoorCursor++];
                if (crestStateTailState.crestDoorClock < terminal.retryAt) continue;
                terminal.retryAt = crestStateTailState.crestDoorClock + 0.75f;
                CrestDoorBinding binding = FindCrestDoor(terminal.value, true);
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
            Dungeon currentDungeon = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.Dungeon : null;
            for (int i = crestDoorBindings.Count - 1; i >= 0; i--)
            {
                CrestDoorBinding binding = crestDoorBindings[i];
                if (binding.door == null || binding.dungeon != currentDungeon)
                {
                    crestDoorBindings.RemoveAt(i);
                    continue;
                }
                if (!binding.completed)
                {
                    binding.requestPending = false;
                    binding.requestOperation = Guid.Empty;
                    binding.queued = false;
                    binding.failed = false;
                }
            }
            crestStateTailState.crestDoorResetSerial++;
            crestStateTailState.crestDoorTerminals.Clear();
            crestStateTailState.crestDoorClock = crestStateTailState.crestDoorPublishAt = 0f;
            crestStateTailState.crestDoorCursor = 0;
            crestStateTailState.crestDoorSequence = 0;
        }
    }
}
