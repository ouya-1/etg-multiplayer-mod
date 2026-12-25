using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct KickableBits
        {
            [FieldOffset(0)] public int Id;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private sealed class KickableBinding
        {
            public KickableObject item;
            public MinorBreakable minor;
            public Dungeon dungeon;
            public RoomHandler placementRoom;
            public int id;
            public string breakAnimName;
            public bool destroyOnBreak, makeParallelOnBreak, explodesOnBreak;
            public Vector3 initialPosition;
            public bool detachedFromHierarchy;
        }

        private sealed class KickableSnapshot
        {
            public KickableEvent value;
            public float publishAt, retryAt;
            public float resendAt;
            public int repeats;
            public uint applied;
        }

        private const int KickableCapacity = 256;
        private static readonly FieldInfo kickableRoomField = AccessTools.Field(typeof(KickableObject), "m_room");
        private static readonly Dictionary<int, KickableBinding> kickableBindings = new Dictionary<int, KickableBinding>();
        private static readonly List<int> kickablePrune = new List<int>();
        private readonly Dictionary<int, KickableSnapshot> kickableSnapshots = new Dictionary<int, KickableSnapshot>();

        private sealed class KickableState
        {
            public readonly List<KickableSnapshot> kickableSnapshotList = new List<KickableSnapshot>();
            public float kickableClock;
            public int kickableCursor;
            public float kickableResendAt;
            public int kickableResendCursor;
            public uint kickableSequence;
            public KickableObject requestedKickable;
            public Vector2 requestedKickerPosition;
        }

        private readonly KickableState kickableState = new KickableState();

        static partial void DetachKickableFromRoomHierarchy(KickableBinding binding);

        // #642：这次请求来自哪个槽位（0 = 主机自己踢）。与 requestedKickable 同生共死，
        // 只在 `ApplyKickableRequest` 调用原生 Interact 的那一小段里有效。
        private int requestedKickSlot;

        private void InstallKickableHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "Kick"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableKickPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableMotionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "StopRolling"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableMotionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "GetFlipDirection"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickableDirectionPrefix"));
            harmony.Patch(AccessTools.Method(typeof(KickableObject), "OnPlayerCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KickablePlayerCollisionPrefix"));
            harmony.Patch(AccessTools.Method(typeof(MinorBreakable), "OnPreCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RemoteKickableMinorCollisionPrefix"));
        }

        public static bool RemoteKickableMinorCollisionPrefix(MinorBreakable __instance,
            SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || !plugin.IsRemoteTargetBody(otherRigidbody)) return true;
            KickableBinding binding = FindKickable(__instance);
            if (binding != null && !binding.minor.IsBroken) return true;
            PhysicsEngine.SkipCollision = true;
            return false;
        }

        private void RemoteKickablePreCollision(SpeculativeRigidbody body, PixelCollider own,
            SpeculativeRigidbody other, PixelCollider otherCollider)
        {
            KickableBinding binding = FindKickable(other);
            if (binding == null || binding.minor.IsBroken)
                PhysicsEngine.SkipCollision = true;
        }

        public static bool KickablePlayerCollisionPrefix(KickableObject __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient)
            {
                // #3 sibling: Do NOT let Client run KickableObject.OnPlayerCollision during a dodge-roll.
                // Native code mutates local explodesOnBreak=false and calls minor.Break(), which MinorBreakPrefix
                // turns into an unflagged EnvironmentMinor break request -> Host explodes Red Barrels!
                PlayerController player = __0.OtherRigidbody != null
                    ? __0.OtherRigidbody.GetComponent<PlayerController>() : null;
                if (player != null && player.IsDodgeRolling) return false;
                return true;
            }
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in plugin.remoteTargetBodies)
            {
                if (pair.Value != __0.OtherRigidbody) continue;
                Peer peer = plugin.remotePlayers[pair.Key];
                if (__instance.RollingDestroysSafely && (peer.remoteGunState & 8) != 0)
                {
                    MinorBreakable minor = __instance.GetComponent<MinorBreakable>();
                    minor.destroyOnBreak = true;
                    minor.makeParallelOnBreak = false;
                    minor.breakAnimName = __instance.RollingBreakAnim;
                    minor.explodesOnBreak = false;
                    minor.Break(-__0.Normal);
                }
                return false;
            }
            return true;
        }

        public static void KickableStartPostfix(KickableObject __instance)
        {
            GameManager gm = GameManager.Instance;
            if (__instance == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            MinorBreakable minor = __instance.GetComponent<MinorBreakable>();
            if (minor == null || __instance.specRigidbody == null || __instance.sprite == null) return;
            kickablePrune.Clear();
            foreach (KeyValuePair<int, KickableBinding> pair in kickableBindings)
                if (pair.Value.item == null || pair.Value.dungeon != gm.Dungeon) kickablePrune.Add(pair.Key);
            foreach (int key in kickablePrune) kickableBindings.Remove(key);
            int instance = minor.GetInstanceID();
            if (kickableBindings.ContainsKey(instance) || kickableBindings.Count >= KickableCapacity) return;
            // Capture the authored identity and room before native Kick detaches/moves the object.
            Vector3 initialPosition = __instance.transform.position;
            kickableBindings.Add(instance, new KickableBinding {
                item = __instance, minor = minor, dungeon = gm.Dungeon,
                placementRoom = (kickableRoomField == null ? null : kickableRoomField.GetValue(__instance) as RoomHandler)
                    ?? initialPosition.GetAbsoluteRoom(),
                id = ComputeEnvironmentId(EnvironmentMinor, minor),
                initialPosition = initialPosition,
                breakAnimName = minor.breakAnimName, destroyOnBreak = minor.destroyOnBreak,
                makeParallelOnBreak = minor.makeParallelOnBreak, explodesOnBreak = minor.explodesOnBreak
            });
        }

        private static bool KickableInWorld(KickableBinding binding)
        {
            GameManager gm = GameManager.Instance;
            return binding != null && binding.item != null && binding.minor != null && gm != null
                && binding.dungeon != null && gm.Dungeon == binding.dungeon && binding.dungeon.data != null;
        }

        private static KickableBinding FindKickable(Component component)
        {
            if (component == null) return null;
            MinorBreakable minor = component as MinorBreakable ?? component.GetComponent<MinorBreakable>();
            if (minor == null) return null;
            KickableBinding binding;
            return kickableBindings.TryGetValue(minor.GetInstanceID(), out binding)
                && binding.minor == minor && KickableInWorld(binding) ? binding : null;
        }

        private static KickableBinding FindKickable(int id)
        {
            KickableBinding found = null;
            foreach (KickableBinding binding in kickableBindings.Values)
            {
                if (binding.id != id || !KickableInWorld(binding)) continue;
                if (found != null) return null;
                found = binding;
            }
            return found;
        }

        private static int KickableEnvironmentId(Component component)
        {
            KickableBinding binding = FindKickable(component);
            return binding == null ? 0 : binding.id;
        }

        public static bool KickableKickPrefix(KickableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || __instance == null || __instance.GetComponent<MinorBreakable>() == null;
        }

        public static void KickableMotionPostfix(KickableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.EnvironmentSceneReady()) return;
            KickableBinding binding = FindKickable(__instance);
            if (binding != null) plugin.CaptureKickable(binding, true);
        }

        public static bool KickableInteractPrefix(KickableObject __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            KickableBinding binding = FindKickable(__instance);
            if (plugin == null || !plugin.sessionStarted || __instance == null
                || __instance.GetComponent<MinorBreakable>() == null) return true;
            if (binding == null) return false;
            if (!plugin.EnvironmentSceneReady()) return false;
            if (!plugin.IsClient)
            {
                // #642：主机上只有这里会走到真正的 `KickableObject.Interact`，两种真实来源都捕获 ——
                // 主机自己踢（`requestedKickable` 未置位）与代远端踢（`ApplyKickableRequest` 在调用
                // `binding.item.Interact(...)` 前把 `requestedKickable` 置成这一具、退出时恢复）。
                // 主机本地这一声由下面 `return true` 后原生的 `PostEvent` 照常播一次；网络只补观测端
                // 漏掉的那一声。主机不会因此重复播：0xDA 的收端处理只对 `IsClient` 生效
                // （`EtgMultiplayerMod.cs` 的 dispatch），主机不消费自己发出的这条包。
                // `requesterSlot` 只在代远端踢时是请求者的 slot；主机自己踢记 0（两种来源的原生
                // emitter 都是 host primary，即 slot 0）。
                plugin.CaptureKickableKickAudio(binding,
                    plugin.kickableState.requestedKickable == __instance ? plugin.requestedKickSlot : 0);
                return true;
            }
            GameManager gm = GameManager.Instance;
            if (gm != null && __0 == gm.PrimaryPlayer && __0 != null && !plugin.localDowned
                && __0.healthHaver != null && !__0.healthHaver.IsDead && !__0.IsGhost
                && !__0.IsInputOverridden && !__0.IsFalling && !binding.minor.IsBroken
                && __instance.GetDistanceToPoint(__0.CenterPosition) < 1f)
                plugin.SendKickableRequest(binding);
            return false;
        }

        public static bool KickableDirectionPrefix(KickableObject __instance, ref int __1, ref IntVector2 __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || plugin.kickableState.requestedKickable != __instance) return true;
            __1 = BraveMathCollege.VectorToQuadrant(__instance.specRigidbody.UnitCenter - plugin.kickableState.requestedKickerPosition);
            __result = IntVector2.Cardinals[__1];
            return false;
        }

        private void SendKickableRequest(KickableBinding binding)
        {
            if (!TransportReady || !HasManualPeer) return;
            foreach (ClientEnvironmentRequest pending in environmentState.pendingEnvironmentRequests.Values)
                if (pending.id == binding.id) return;
            foreach (byte[] pending in environmentState.pendingEnvironmentSends)
                if (BitConverter.ToInt32(pending, 8) == binding.id) return;
            uint txn = ResolveEnvironmentTransaction();
            Vector3 position = binding.item.transform.position;
            var value = new KickableEvent {
                Id = binding.id, Sequence = txn, Slot = mySlot, X = position.x, Y = position.y
            };
            DispatchEnvironmentRequest(KickableWire.Build(Magic, ProtocolRevision, true, value), binding.id, txn);
        }

        private byte ApplyKickableRequest(byte[] packet, int slot)
        {
            KickableEvent value;
            Vector2 position;
            if (IsClient || !hosting || !EnvironmentSceneReady()
                || !KickableWire.TryRead(packet, Magic, ProtocolRevision, true, out value) || value.Slot != slot
                || IsCoopDown(slot) || !TryCoopPosition(slot, out position)
                || !IsFinite(position.x) || !IsFinite(position.y)) return EnvironmentAckUnknown;
            KickableBinding binding = FindKickable(value.Id);
            GameManager gm = GameManager.Instance;
            if (binding == null || !binding.item.enabled || !binding.item.gameObject.activeInHierarchy
                || binding.minor.IsBroken || gm.PrimaryPlayer == null || gm.PrimaryPlayer.specRigidbody == null
                || binding.item.GetDistanceToPoint(position) >= 1f
                || binding.item.specRigidbody.Velocity.sqrMagnitude > 0.01f) return EnvironmentAckUnknown;
            KickableObject previous = kickableState.requestedKickable;
            Vector2 previousPosition = kickableState.requestedKickerPosition;
            int previousSlot = requestedKickSlot;
            kickableState.requestedKickable = binding.item;
            kickableState.requestedKickerPosition = position;
            requestedKickSlot = slot;
            try
            {
                // Native Interact/Kick keeps occupancy, collisions, timer and goop on the host.
                // Only its direction query uses the validated remote hitbox center.
                binding.item.Interact(gm.PrimaryPlayer);
                if (binding.item.specRigidbody.Velocity.sqrMagnitude <= 0.01f) return EnvironmentAckUnknown;
                CaptureKickable(binding, true);
                return EnvironmentAckApplied;
            }
            catch (Exception e)
            {
                EnvironmentLogThrottled("kickable-request", "Kickable native request failed: " + e.Message);
                return EnvironmentAckUnknown;
            }
            finally
            {
                kickableState.requestedKickable = previous;
                kickableState.requestedKickerPosition = previousPosition;
                requestedKickSlot = previousSlot;
            }
        }

        private void CaptureKickable(KickableBinding binding, bool force)
        {
            Vector3 position = binding.item.transform.position;
            byte flags = binding.minor.IsBroken ? KickableWire.Broken
                : binding.item.specRigidbody.Velocity.sqrMagnitude > 0.01f ? KickableWire.Rolling : (byte)0;
            if (binding.item.timerVFX != null && binding.item.timerVFX.activeSelf) flags |= KickableWire.Fusing;
            int sprite = binding.minor.IsBroken && binding.item.sprite.hasOffScreenCachedUpdate
                ? binding.item.sprite.offScreenCachedID : binding.item.sprite.spriteId;
            bool rolling = (flags & KickableWire.Rolling) != 0;
            KickableSnapshot snapshot;
            if (!kickableSnapshots.TryGetValue(binding.id, out snapshot))
            {
                Vector3 initial = binding.initialPosition;
                if (flags == 0 && position.x == initial.x && position.y == initial.y && position.z == initial.z) return;
                if (kickableSnapshots.Count >= KickableCapacity) return;
                snapshot = new KickableSnapshot();
                kickableSnapshots.Add(binding.id, snapshot);
                kickableState.kickableSnapshotList.Add(snapshot);
            }
            else if (snapshot.value.Flags == flags)
            {
                bool unchanged = snapshot.value.X == position.x && snapshot.value.Y == position.y
                    && snapshot.value.Z == position.z && snapshot.value.Sprite == sprite;
                if ((!rolling && unchanged) || (kickableState.kickableClock < snapshot.publishAt && (unchanged || !force))) return;
            }
            uint sequence = ++kickableState.kickableSequence;
            if (sequence == 0) sequence = ++kickableState.kickableSequence;
            snapshot.value = new KickableEvent {
                Id = binding.id, Sequence = sequence, X = position.x, Y = position.y, Z = position.z,
                Flags = flags, Sprite = sprite
            };
            snapshot.publishAt = kickableState.kickableClock + (rolling ? 0.05f : 0.75f);
            snapshot.repeats = rolling ? 0 : 2;
            snapshot.resendAt = kickableState.kickableClock + 0.25f;
            BroadcastWorldPacket(KickableWire.Build(Magic, ProtocolRevision, false, snapshot.value));
        }

        private bool HasCapturedKickableBreak(int id)
        {
            KickableSnapshot snapshot;
            return kickableSnapshots.TryGetValue(id, out snapshot) && (snapshot.value.Flags & KickableWire.Broken) != 0;
        }

        private void CaptureKickableBreak(Component component)
        {
            if (IsClient || !sessionStarted) return;
            KickableBinding binding = FindKickable(component);
            if (binding != null && binding.minor.IsBroken) CaptureKickable(binding, true);
        }

        private void HandleKickableState(byte[] packet)
        {
            KickableEvent value;
            if (!IsClient || !sessionStarted
                || !KickableWire.TryRead(packet, Magic, ProtocolRevision, false, out value)) return;
            KickableSnapshot snapshot;
            if (kickableSnapshots.TryGetValue(value.Id, out snapshot))
            {
                if (KickableWire.Supersedes(snapshot.value, value)) snapshot.value = value;
                return;
            }
            if (kickableSnapshots.Count >= KickableCapacity) return;
            snapshot = new KickableSnapshot { value = value };
            kickableSnapshots.Add(value.Id, snapshot);
            kickableState.kickableSnapshotList.Add(snapshot);
        }

        private static void PositionKickable(KickableBinding binding, Vector3 position)
        {
            binding.item.specRigidbody.Velocity = Vector2.zero;
            binding.item.transform.position = position;
            binding.item.specRigidbody.Reinitialize();
            OnTeleportedObstacleReinitialized(binding.item.specRigidbody);
        }

        static partial void OnTeleportedObstacleReinitialized(SpeculativeRigidbody obstacle);

        private bool PrepareKickableBreak(Component component, Vector2 position)
        {
            KickableBinding binding = FindKickable(component);
            if (binding == null || binding.minor.IsBroken) return true;
            KickableSnapshot snapshot;
            if (!kickableSnapshots.TryGetValue(binding.id, out snapshot)
                || (snapshot.value.Flags & KickableWire.Broken) == 0) return false;
            foreach (tk2dSpriteAnimationClip clip in binding.item.spriteAnimator.Library.clips)
            {
                bool safe = binding.item.RollingDestroysSafely && clip.name == binding.item.RollingBreakAnim;
                if (!safe && clip.name != binding.breakAnimName
                    && Array.IndexOf(binding.item.impactAnimations, clip.name) < 0) continue;
                foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                {
                    if (frame.spriteCollection != binding.item.sprite.Collection
                        || frame.spriteId != snapshot.value.Sprite) continue;
                    PositionKickable(binding, new Vector3(position.x, position.y, snapshot.value.Z));
                    binding.minor.breakAnimName = clip.name;
                    binding.minor.destroyOnBreak = safe || binding.destroyOnBreak;
                    binding.minor.makeParallelOnBreak = !safe && binding.makeParallelOnBreak;
                    binding.minor.explodesOnBreak = !safe && binding.explodesOnBreak;
                    binding.minor.goopsOnBreak = false;
                    return true;
                }
            }
            return false;
        }

        private static void DeregisterRollingKickable(KickableBinding binding)
        {
            // Rolling snapshots recur, and a stopped barrel can be added back to the unassigned list.
            // Check actual room membership, not the replayed position or the last rolling flag.
            RoomHandler room = binding.placementRoom;
            if (room != null && room.IsRegistered(binding.item)) room.DeregisterInteractable(binding.item);
            RoomHandler.unassignedInteractableObjects.Remove(binding.item);
        }

        private void ReplayKickable(KickableSnapshot snapshot, KickableBinding binding)
        {
            KickableEvent value = snapshot.value;
            if (binding.item.sprite.Collection == null
                || value.Sprite >= binding.item.sprite.Collection.spriteDefinitions.Length) return;
            if (binding.item.timerVFX != null && (!binding.minor.IsBroken || (value.Flags & KickableWire.Broken) != 0))
                binding.item.timerVFX.SetActive((value.Flags & KickableWire.Fusing) != 0);
            if (binding.minor.IsBroken) { snapshot.applied = snapshot.value.Sequence; return; }
            bool rolling = (value.Flags & KickableWire.Rolling) != 0;
            bool moved = rolling || value.X != binding.initialPosition.x
                || value.Y != binding.initialPosition.y || value.Z != binding.initialPosition.z;
            if (moved && !binding.detachedFromHierarchy)
            {
                DetachKickableFromRoomHierarchy(binding);
                binding.detachedFromHierarchy = true;
            }
            PositionKickable(binding, new Vector3(value.X, value.Y, value.Z));
            if ((value.Flags & KickableWire.Broken) != 0)
            {
                byte[] broken = new byte[EnvironmentPacketSize];
                new KickableBits { Id = value.Id }.Write(broken, 8);
                new KickableBits { Single = value.X }.Write(broken, 16);
                new KickableBits { Single = value.Y }.Write(broken, 20);
                broken[25] = EnvironmentMinor;
                if (!TryReplayEnvironmentState(broken)) return;
                ClearPendingEnvironmentReplay(value.Id);
            }
            else
            {
                if (binding.item.spriteAnimator != null) binding.item.spriteAnimator.Stop();
                binding.item.sprite.SetSprite(value.Sprite);
                if (rolling) DeregisterRollingKickable(binding);
                else
                {
                    if (moved && binding.placementRoom != null && binding.placementRoom.IsRegistered(binding.item))
                        DeregisterRollingKickable(binding);
                    RoomHandler room = binding.item.transform.position.GetAbsoluteRoom();
                    if (room != null && !room.IsRegistered(binding.item)
                        && !RoomHandler.unassignedInteractableObjects.Contains(binding.item))
                        RoomHandler.unassignedInteractableObjects.Add(binding.item);
                }
            }
            snapshot.applied = value.Sequence;
        }

        private void TickKickables(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady() || (!IsClient && !hosting)) return;
            kickableState.kickableClock += Math.Max(0f, dt);
            if (!IsClient)
            {
                foreach (KickableBinding binding in kickableBindings.Values)
                    if (KickableInWorld(binding)) CaptureKickable(binding, false);
                ResendKickableStates();
                return;
            }
            int remaining = kickableState.kickableSnapshotList.Count, budget = 16;
            while (remaining-- > 0 && budget > 0)
            {
                if (kickableState.kickableCursor >= kickableState.kickableSnapshotList.Count) kickableState.kickableCursor = 0;
                KickableSnapshot snapshot = kickableState.kickableSnapshotList[kickableState.kickableCursor++];
                if (snapshot.value.Sequence == snapshot.applied || snapshot.retryAt > kickableState.kickableClock) continue;
                budget--;
                snapshot.retryAt = kickableState.kickableClock + 0.05f;
                KickableBinding binding = FindKickable(snapshot.value.Id);
                if (binding == null) continue;
                try { ReplayKickable(snapshot, binding); }
                catch (Exception e)
                {
                    EnvironmentLogThrottled("kickable-replay", "Kickable replay failed: " + e.Message);
                }
            }
        }

        private void ResendKickableStates()
        {
            if (kickableState.kickableSnapshotList.Count == 0 || kickableState.kickableClock < kickableState.kickableResendAt) return;
            kickableState.kickableResendAt = kickableState.kickableClock + 0.25f;
            int remaining = kickableState.kickableSnapshotList.Count, budget = 8;
            while (remaining-- > 0 && budget > 0)
            {
                if (kickableState.kickableResendCursor >= kickableState.kickableSnapshotList.Count) kickableState.kickableResendCursor = 0;
                KickableSnapshot snapshot = kickableState.kickableSnapshotList[kickableState.kickableResendCursor++];
                if ((snapshot.value.Flags & KickableWire.Rolling) != 0 || kickableState.kickableClock < snapshot.resendAt) continue;
                if (snapshot.repeats > 0) snapshot.repeats--;
                snapshot.resendAt = kickableState.kickableClock + (snapshot.repeats > 0 ? 0.25f : 12f);
                BroadcastWorldPacket(KickableWire.Build(Magic, ProtocolRevision, false, snapshot.value));
                budget--;
            }
        }

        private void ClearKickables()
        {
            kickableSnapshots.Clear();
            kickableState.kickableSnapshotList.Clear();
            kickableState.kickableCursor = 0;
            kickableState.kickableClock = 0f;
            kickableState.kickableResendAt = 0f;
            kickableState.kickableResendCursor = 0;
            kickableState.kickableSequence = 0;
            kickableState.requestedKickable = null;
            kickableState.requestedKickerPosition = Vector2.zero;
            requestedKickSlot = 0;
        }
    }
}
