using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FireplaceBinding
        {
            public FireplaceController fireplace;
            public Dungeon dungeon;
            public RoomHandler room;
            public SecretRoomManager[] doors;
        }

        private sealed class FireplaceTerminal
        {
            public FireplaceEvent value;
            public float retryAt;
        }

        private const int FireplaceCapacity = 64;
        // Start can finish before the session begins. Native world identity
        // owns bindings; network floor/session resets only discard the ledger.
        private static readonly List<FireplaceBinding> fireplaceBindings = new List<FireplaceBinding>();
        private static readonly FieldInfo fireplaceFlippedField = AccessTools.Field(typeof(FireplaceController), "m_flipped");
        private static readonly FieldInfo fireplaceActionField = AccessTools.Field(typeof(FireplaceController), "OnInteract");
        private static readonly MethodInfo fireplaceExtinguishMethod = AccessTools.Method(typeof(FireplaceController), "OnFireExtinguished");
        private sealed class FireplaceTailState
        {
            public readonly List<FireplaceTerminal> fireplaceTerminals = new List<FireplaceTerminal>();
            public float fireplaceClock, fireplacePublishAt;
            public int fireplaceCursor;
            public uint fireplaceSequence;
        }

        private readonly FireplaceTailState fireplaceTailState = new FireplaceTailState();
        private bool replayingFireplace;

        private void InstallFireplaceHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(FireplaceController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FireplaceStartPostfix"));
            harmony.Patch(fireplaceExtinguishMethod,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FireplaceExtinguishPrefix"));
            harmony.Patch(AccessTools.Method(typeof(FireplaceController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FireplaceInteractPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FireplaceInteractPostfix"));
        }

        public static void FireplaceStartPostfix(FireplaceController __instance, ref IEnumerator __result)
        {
            if (__instance == null || __result == null) return;
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            __result = ObserveFireplaceStart(__instance, dungeon, __result);
        }

        private static IEnumerator ObserveFireplaceStart(FireplaceController fireplace, Dungeon dungeon, IEnumerator original)
        {
            try
            {
                while (original.MoveNext()) yield return original.Current;
                RegisterFireplaceBinding(fireplace, dungeon);
            }
            finally
            {
                IDisposable disposable = original as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static void RegisterFireplaceBinding(FireplaceController fireplace, Dungeon dungeon)
        {
            if (fireplace == null || dungeon == null || GameManager.Instance == null
                || GameManager.Instance.Dungeon != dungeon || dungeon.data == null) return;
            RoomHandler room = fireplace.transform.position.GetAbsoluteRoom();
            if (room == null || !dungeon.data.rooms.Contains(room)) return;
            Action action = fireplaceActionField.GetValue(fireplace) as Action;
            if (action == null) return;
            var doors = new List<SecretRoomManager>();
            foreach (Delegate callback in action.GetInvocationList())
            {
                SecretRoomManager door = callback.Target as SecretRoomManager;
                if (door == null || door.revealStyle != SecretRoomManager.SecretRoomRevealStyle.FireplacePuzzle)
                    return;
                bool inWorld = false;
                foreach (RoomHandler candidate in dungeon.data.rooms)
                    if (candidate.secretRoomManager == door) { inWorld = true; break; }
                if (!inWorld) return;
                doors.Add(door);
            }
            for (int i = fireplaceBindings.Count - 1; i >= 0; i--)
            {
                if (fireplaceBindings[i].fireplace == fireplace) return;
                if (fireplaceBindings[i].fireplace == null || fireplaceBindings[i].dungeon == null)
                    fireplaceBindings.RemoveAt(i);
            }
            if (fireplaceBindings.Count < FireplaceCapacity)
                fireplaceBindings.Add(new FireplaceBinding {
                    fireplace = fireplace, dungeon = dungeon, room = room, doors = doors.ToArray()
                });
        }

        private static bool FireplaceBindingInWorld(FireplaceBinding binding)
        {
            GameManager gm = GameManager.Instance;
            return binding != null && binding.fireplace != null && binding.fireplace.gameObject.activeInHierarchy
                && gm != null && gm.Dungeon == binding.dungeon && binding.dungeon != null
                && binding.dungeon.data != null && binding.dungeon.data.rooms.Contains(binding.room);
        }

        private static FireplaceBinding FindFireplaceBinding(FireplaceController fireplace)
        {
            foreach (FireplaceBinding binding in fireplaceBindings)
                if (binding.fireplace == fireplace && FireplaceBindingInWorld(binding)) return binding;
            return null;
        }

        private static FireplaceBinding FindFireplaceBinding(FireplaceEvent value)
        {
            FireplaceBinding found = null;
            foreach (FireplaceBinding binding in fireplaceBindings)
            {
                if (!FireplaceBindingInWorld(binding)
                    || EnvironmentId(FireplaceWire.EnvironmentKind, binding.fireplace) != value.Id) continue;
                Vector3 position = binding.fireplace.transform.position;
                if (Math.Abs(position.x - value.X) > 1f / 16f || Math.Abs(position.y - value.Y) > 1f / 16f)
                    continue;
                if (found != null) return null;
                found = binding;
            }
            return found;
        }

        private static byte FireplaceNativeFlags(FireplaceBinding binding)
        {
            byte flags = 0;
            FireplaceController fireplace = binding.fireplace;
            if (fireplace.FireObject != null && !fireplace.FireObject.activeSelf
                && fireplace.GrateRigidbody != null && !fireplace.GrateRigidbody.enabled)
                flags |= FireplaceWire.Extinguished;
            if ((bool)fireplaceFlippedField.GetValue(fireplace))
            {
                bool opened = binding.doors.Length > 0;
                foreach (SecretRoomManager door in binding.doors)
                    if (door == null || !door.IsOpen) opened = false;
                if (opened) flags |= FireplaceWire.Flipped;
            }
            return flags;
        }

        public static bool FireplaceExtinguishPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingFireplace;
        }

        public static bool FireplaceInteractPrefix(FireplaceController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (!plugin.EnvironmentSceneReady() || FindFireplaceBinding(__instance) == null) return false;
            if (!plugin.IsClient || plugin.replayingFireplace) return true;
            GameManager gm = GameManager.Instance;
            if (gm != null && __0 == gm.PrimaryPlayer && !plugin.localDowned
                && __0 != null && __0.healthHaver != null && !__0.healthHaver.IsDead
                && !__0.IsGhost && !__0.IsInputOverridden && !__0.IsFalling
                && __instance.GetDistanceToPoint(__0.CenterPosition) < 1f
                && !(bool)fireplaceFlippedField.GetValue(__instance))
                plugin.SendFireplaceRequest(__instance);
            return false;
        }

        public static void FireplaceInteractPostfix(FireplaceController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || !plugin.EnvironmentSceneReady()) return;
            FireplaceBinding binding = FindFireplaceBinding(__instance);
            if (binding != null) plugin.PublishFireplace(binding);
        }

        private void SendFireplaceRequest(FireplaceController fireplace)
        {
            if (!TransportReady || !HasManualPeer) return;
            int id = EnvironmentId(FireplaceWire.EnvironmentKind, fireplace);
            foreach (ClientEnvironmentRequest pending in environmentState.pendingEnvironmentRequests.Values)
                if (pending.id == id) return;
            foreach (byte[] pending in environmentState.pendingEnvironmentSends)
                if (BitConverter.ToInt32(pending, 8) == id) return;
            uint txn = ResolveEnvironmentTransaction();
            Vector3 position = fireplace.transform.position;
            var value = new FireplaceEvent { Id = id, Sequence = txn, Slot = mySlot, X = position.x, Y = position.y };
            DispatchEnvironmentRequest(FireplaceWire.Build(Magic, ProtocolRevision, true, value), id, txn);
        }

        private const float FireplacePositionWaitSeconds = 0.5f;

        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool waitForPosition = false)
        {
            FireplaceEvent value = new FireplaceEvent();
            Vector2 position;
            if (IsClient || !hosting || !EnvironmentSceneReady()
                || !FireplaceWire.TryRead(packet, Magic, ProtocolRevision, true, out value))
                return RejectFireplaceRequest("context-or-wire", value, slot, null, null);
            if (value.Slot != slot)
                return RejectFireplaceRequest("slot", value, slot, null, null);
            if (IsCoopDown(slot))
                return RejectFireplaceRequest("down", value, slot, null, null);
            if (!TryCoopPosition(slot, out position))
                return RejectFireplaceRequest("position-unavailable", value, slot, null, null);
            if (!IsFinite(position.x) || !IsFinite(position.y))
                return RejectFireplaceRequest("position-nonfinite", value, slot, position, null);
            FireplaceBinding binding = FindFireplaceBinding(value);
            if (binding == null)
                return RejectFireplaceRequest("binding", value, slot, position, null);
            if (((Vector3)position).GetAbsoluteRoom() != binding.room)
                return RejectFireplaceRequest("room", value, slot, position, binding);
            if (binding.fireplace.GetDistanceToPoint(position) >= 1f)
            {
                // Pose snapshots and actions travel independently. Keep the original queued
                // action briefly, but never execute it outside the native interaction range.
                if (waitForPosition) return EnvironmentAckBusy;
                return RejectFireplaceRequest("range", value, slot, position, binding);
            }
            try
            {
                binding.fireplace.Interact(GameManager.Instance.PrimaryPlayer);
                if ((FireplaceNativeFlags(binding) & FireplaceWire.Flipped) == 0)
                    return RejectFireplaceRequest("native-incomplete", value, slot, position, binding);
                PublishFireplace(binding);
                return EnvironmentAckApplied;
            }
            catch (Exception e)
            {
                EnvironmentLogThrottled("fireplace-request", "Fireplace native request failed: " + e.Message);
                return EnvironmentAckUnknown;
            }
        }

        private byte RejectFireplaceRequest(string reason, FireplaceEvent value, int slot,
            Vector2? position, FireplaceBinding binding)
        {
            try
            {
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                string point = position.HasValue
                    ? position.Value.x.ToString("R", culture) + "," + position.Value.y.ToString("R", culture) : "none";
                string distance = position.HasValue && binding != null
                    ? binding.fireplace.GetDistanceToPoint(position.Value).ToString("R", culture) : "none";
                string flags = binding == null ? "none" : FireplaceNativeFlags(binding).ToString(culture);
                EnvironmentLogThrottled("fireplace-reject-" + reason,
                    "Fireplace request rejected reason=" + reason + " id=" + value.Id
                    + " txn=" + value.Sequence + " slot=" + slot + " wireSlot=" + value.Slot
                    + " object=" + value.X.ToString("R", culture) + "," + value.Y.ToString("R", culture)
                    + " position=" + point + " distance=" + distance + " flags=" + flags
                    + " registeredBindings=" + fireplaceBindings.Count);
            }
            catch (Exception) { /* Diagnostics cannot change the rejection or native state. */ }
            return EnvironmentAckUnknown;
        }

        private void PublishFireplace(FireplaceBinding binding)
        {
            Vector3 position = binding.fireplace.transform.position;
            uint sequence = ++fireplaceTailState.fireplaceSequence;
            if (sequence == 0) sequence = ++fireplaceTailState.fireplaceSequence;
            var value = new FireplaceEvent {
                Id = EnvironmentId(FireplaceWire.EnvironmentKind, binding.fireplace), Sequence = sequence,
                X = position.x, Y = position.y, Flags = FireplaceNativeFlags(binding)
            };
            BroadcastWorldPacket(FireplaceWire.Build(Magic, ProtocolRevision, false, value));
        }

        private void HandleFireplaceState(byte[] packet)
        {
            FireplaceEvent value;
            if (!IsClient || !sessionStarted
                || !FireplaceWire.TryRead(packet, Magic, ProtocolRevision, false, out value)) return;
            FireplaceTerminal matched = null;
            foreach (FireplaceTerminal terminal in fireplaceTailState.fireplaceTerminals)
            {
                if (terminal.value.Id != value.Id) continue;
                if (FireplaceWire.Supersedes(terminal.value, value)) terminal.value = value;
                matched = terminal;
                break;
            }
            if (matched == null && fireplaceTailState.fireplaceTerminals.Count < FireplaceCapacity)
            {
                matched = new FireplaceTerminal { value = value };
                fireplaceTailState.fireplaceTerminals.Add(matched);
            }
            if (matched != null && EnvironmentSceneReady())
            {
                FireplaceBinding binding = FindFireplaceBinding(matched.value);
                if (binding == null) binding = TryBindClientFireplace(matched.value);
                if (binding != null)
                {
                    try { ReplayFireplace(matched, binding); }
                    catch (Exception e)
                    {
                        EnvironmentLogThrottled("fireplace-replay", "Fireplace native replay failed: " + e.Message);
                    }
                }
            }
        }

        private FireplaceBinding TryBindClientFireplace(FireplaceEvent value)
        {
            GameManager gm = GameManager.Instance;
            Dungeon dungeon = gm == null ? null : gm.Dungeon;
            if (dungeon == null || dungeon.data == null) return null;
            FireplaceController[] candidates = HiddenFloorCandidates<FireplaceController>();
            for (int i = 0; i < candidates.Length; i++)
            {
                FireplaceController candidate = candidates[i];
                if (candidate == null || candidate.transform == null) continue;
                if (EnvironmentId(FireplaceWire.EnvironmentKind, candidate) != value.Id) continue;
                Vector3 position = candidate.transform.position;
                if (Math.Abs(position.x - value.X) > 1f / 16f || Math.Abs(position.y - value.Y) > 1f / 16f)
                    continue;
                RoomHandler room = position.GetAbsoluteRoom();
                if (room != null && dungeon.data.rooms.Contains(room))
                {
                    WakeHiddenFloorRoom(room, candidate.transform);
                    RegisterFireplaceBinding(candidate, dungeon);
                }
                return FindFireplaceBinding(value);
            }
            return null;
        }

        private void ReplayFireplace(FireplaceTerminal terminal, FireplaceBinding binding)
        {
            bool before = replayingFireplace;
            replayingFireplace = true;
            try
            {
                byte missing = (byte)(terminal.value.Flags & ~FireplaceNativeFlags(binding));
                if ((missing & FireplaceWire.Extinguished) != 0)
                    fireplaceExtinguishMethod.Invoke(binding.fireplace, null);
                if ((missing & FireplaceWire.Flipped) != 0)
                    binding.fireplace.Interact(GameManager.Instance.PrimaryPlayer);
            }
            finally { replayingFireplace = before; }
        }

        private void TickFireplaces(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady() || (!IsClient && !hosting)) return;
            fireplaceTailState.fireplaceClock += Math.Max(0f, dt);
            if (!IsClient)
            {
                if (fireplaceTailState.fireplaceClock < fireplaceTailState.fireplacePublishAt) return;
                fireplaceTailState.fireplacePublishAt = fireplaceTailState.fireplaceClock + 0.75f;
                foreach (FireplaceBinding binding in fireplaceBindings)
                    if (FireplaceBindingInWorld(binding)) PublishFireplace(binding);
                return;
            }
            int budget = 8, remaining = fireplaceTailState.fireplaceTerminals.Count;
            while (remaining-- > 0 && budget > 0)
            {
                if (fireplaceTailState.fireplaceCursor >= fireplaceTailState.fireplaceTerminals.Count) fireplaceTailState.fireplaceCursor = 0;
                FireplaceTerminal terminal = fireplaceTailState.fireplaceTerminals[fireplaceTailState.fireplaceCursor++];
                if (terminal.retryAt > fireplaceTailState.fireplaceClock) continue;
                budget--;
                terminal.retryAt = fireplaceTailState.fireplaceClock + 0.75f;
                FireplaceBinding binding = FindFireplaceBinding(terminal.value);
                if (binding == null) binding = TryBindClientFireplace(terminal.value);
                if (binding == null) continue;
                try { ReplayFireplace(terminal, binding); }
                catch (Exception e)
                {
                    EnvironmentLogThrottled("fireplace-replay", "Fireplace native replay failed: " + e.Message);
                }
            }
        }

        private void ClearFireplaces()
        {
            Dungeon currentDungeon = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.Dungeon : null;
            for (int i = fireplaceBindings.Count - 1; i >= 0; i--)
            {
                FireplaceBinding binding = fireplaceBindings[i];
                if (binding.fireplace == null || binding.dungeon != currentDungeon)
                    fireplaceBindings.RemoveAt(i);
            }
            fireplaceTailState.fireplaceTerminals.Clear();
            fireplaceTailState.fireplaceClock = fireplaceTailState.fireplacePublishAt = 0f;
            fireplaceTailState.fireplaceCursor = 0;
            fireplaceTailState.fireplaceSequence = 0;
            replayingFireplace = false;
        }
    }
}
