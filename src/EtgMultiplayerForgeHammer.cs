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
        private const byte ForgeHammerProjectileKind = 3;
        private static readonly FieldInfo NativeForgeHammerRoom = AccessTools.Field(typeof(ForgeHammerController), "m_room");
        private static readonly FieldInfo NativeForgeHammerState = AccessTools.Field(typeof(ForgeHammerController), "m_state");
        private static readonly FieldInfo NativeForgeHammerActive = AccessTools.Field(typeof(ForgeHammerController), "m_isActive");
        private static readonly FieldInfo NativeForgeHammerTimer = AccessTools.Field(typeof(ForgeHammerController), "m_timer");
        private static readonly FieldInfo NativeForgeHammerTrackTimer = AccessTools.Field(typeof(ForgeHammerController), "m_additionalTrackTimer");
        private static readonly FieldInfo NativeForgeHammerLeft = AccessTools.Field(typeof(ForgeHammerController), "m_attackIsLeft");
        private static readonly FieldInfo NativeForgeHammerOffset = AccessTools.Field(typeof(ForgeHammerController), "m_targetOffset");
        private static readonly FieldInfo NativeForgeHammerIn = AccessTools.Field(typeof(ForgeHammerController), "m_inAnim");
        private static readonly FieldInfo NativeForgeHammerOut = AccessTools.Field(typeof(ForgeHammerController), "m_outAnim");
        private static readonly MethodInfo NativeForgeHammerUpdateState = AccessTools.Method(typeof(ForgeHammerController), "UpdateState");
        private static readonly MethodInfo NativeForgeHammerForceStop = AccessTools.Method(typeof(ForgeHammerController), "ForceStop");
        private static readonly Array NativeForgeHammerStates = Enum.GetValues(NativeForgeHammerState.FieldType);

        private sealed class ForgeHammerBinding
        {
            internal ForgeHammerController Hammer;
            internal RoomHandler Room;
            internal IntVector2 PlacedPosition;
            internal ushort Id;
            internal uint Sequence, Impact, AppliedImpact;
            internal byte TargetSlot = byte.MaxValue;
            internal Vector2 TargetPosition;
            internal tk2dSpriteAnimator[] Animators;
            internal bool[] AnimatorEnabled;
            internal ForgeHammerFrame Latest;
            internal float PublishAt;
            internal bool Replica;
            internal readonly List<uint> ImpactProjectiles = new List<uint>(12);
        }

        private readonly Dictionary<ForgeHammerController, ForgeHammerBinding> forgeHammers =
            new Dictionary<ForgeHammerController, ForgeHammerBinding>();
        private readonly Dictionary<ushort, ForgeHammerBinding> forgeHammerIds =
            new Dictionary<ushort, ForgeHammerBinding>();
        private readonly List<byte> forgeHammerTargets = new List<byte>(4);
        private ushort nextForgeHammerId;

        private void InstallForgeHammerHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerStartPostfix")));
            harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), "OnDestroy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerDestroyPostfix")));
            harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerUpdatePrefix")));
            harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), "BeginState"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerStatePrefix")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerStatePostfix")));
            harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), "OnPostRigidbodyMovement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerMovementPrefix")));
            foreach (string name in new[] { "Activate", "Deactivate", "HandleAnimationEvent" })
                harmony.Patch(AccessTools.Method(typeof(ForgeHammerController), name),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerLocalCyclePrefix")));
        }

        public static void ForgeHammerStartPostfix(ForgeHammerController __instance)
        {
            if (Instance != null) Instance.RegisterForgeHammer(__instance, (RoomHandler)NativeForgeHammerRoom.GetValue(__instance));
        }

        public static void ForgeHammerDestroyPostfix(ForgeHammerController __instance)
        {
            ForgeHammerBinding binding;
            if (Instance != null && Instance.forgeHammers.TryGetValue(__instance, out binding))
            {
                if (PhysicsEngine.Instance != null)
                    PhysicsEngine.Instance.OnPostRigidbodyMovement -= (Action)Delegate.CreateDelegate(typeof(Action),
                        __instance, AccessTools.Method(typeof(ForgeHammerController), "OnPostRigidbodyMovement"));
                binding.Room.OnEnemiesCleared -= __instance.Deactivate;
                RoomHandler.OnEnteredEventHandler entered = (RoomHandler.OnEnteredEventHandler)
                    AccessTools.Field(typeof(RoomHandler), "Entered").GetValue(binding.Room);
                if (entered != null)
                    foreach (RoomHandler.OnEnteredEventHandler callback in entered.GetInvocationList())
                        if (callback.Target == __instance) binding.Room.Entered -= callback;
                Instance.forgeHammerIds.Remove(binding.Id);
                Instance.forgeHammers.Remove(__instance);
            }
        }

        private void RegisterForgeHammer(ForgeHammerController hammer, RoomHandler room, bool challenge = false)
        {
            if (forgeHammers.ContainsKey(hammer) || !challenge && GameManager.Instance.Dungeon.tileIndices.tilesetId
                != GlobalDungeonData.ValidTilesets.FORGEGEON) return;
            tk2dSpriteAnimator[] animators = { hammer.spriteAnimator, hammer.TargetAnimator,
                hammer.ShadowAnimator, hammer.HitEffectAnimator };
            bool[] enabled = new bool[animators.Length];
            for (int index = 0; index < animators.Length; index++) enabled[index] = animators[index].enabled;
            forgeHammers.Add(hammer, new ForgeHammerBinding {
                Hammer = hammer, Room = room, PlacedPosition = hammer.PlacedPosition,
                Animators = animators, AnimatorEnabled = enabled
            });
        }

        public static bool ForgeHammerLocalCyclePrefix(ForgeHammerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !plugin.forgeHammers.ContainsKey(__instance);
        }

        private void CollectForgeHammerTargets(RoomHandler room)
        {
            forgeHammerTargets.Clear();
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(local) && local.CurrentRoom == room
                && !IsPointNearDownedTeammate(local.CenterPosition))
                forgeHammerTargets.Add(mySlot);
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                if (ResolveRemoteRoom(pair.Value) != room) continue;
                Vector2 pos;
                if (TryCoopPosition(pair.Key, out pos) && IsPointNearDownedTeammate(pos)) continue;
                forgeHammerTargets.Add((byte)pair.Key);
            }
        }

        private bool HasAnyLivingRoomOccupant(RoomHandler room)
        {
            if (room == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (IsLivingLocalRoomOccupant(local) && local.CurrentRoom == room)
                return true;
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                if (ResolveRemoteRoom(pair.Value) == room) return true;
            }
            return false;
        }

        public static bool ForgeHammerUpdatePrefix(ForgeHammerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ForgeHammerBinding binding;
            if (plugin == null || !plugin.sessionStarted || !plugin.forgeHammers.TryGetValue(__instance, out binding))
                return true;
            if (plugin.IsClient) return false;
            object state = NativeForgeHammerState.GetValue(__instance);
            bool active = (bool)NativeForgeHammerActive.GetValue(__instance);
            if (Convert.ToInt32(state) == (int)ForgeHammerPhase.Gone)
            {
                if (!active) return false;
                plugin.CollectForgeHammerTargets(binding.Room);
                if (plugin.forgeHammerTargets.Count == 0)
                {
                    if (!plugin.HasAnyLivingRoomOccupant(binding.Room))
                        __instance.Deactivate();
                    else
                        return false;
                }
            }
            float timer = (float)NativeForgeHammerTimer.GetValue(__instance);
            NativeForgeHammerTimer.SetValue(__instance, Mathf.Max(0f,
                timer - BraveTime.DeltaTime * __instance.LocalTimeScale));
            NativeForgeHammerUpdateState.Invoke(__instance, new[] { state });
            return false;
        }

        public static bool ForgeHammerStatePrefix(ForgeHammerController __instance, object state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ForgeHammerBinding binding;
            if (plugin == null || !plugin.sessionStarted || !plugin.forgeHammers.TryGetValue(__instance, out binding))
                return true;
            if (plugin.IsClient) return false;
            ForgeHammerPhase phase = (ForgeHammerPhase)Convert.ToInt32(state);
            if (phase == ForgeHammerPhase.Grounded)
            {
                binding.Impact++;
                binding.ImpactProjectiles.Clear();
            }
            if (phase != ForgeHammerPhase.PreSwing) return true;
            plugin.CollectForgeHammerTargets(binding.Room);
            if (plugin.forgeHammerTargets.Count == 0)
            {
                __instance.Deactivate();
                NativeForgeHammerState.SetValue(__instance, NativeForgeHammerStates.GetValue((int)ForgeHammerPhase.Gone));
                binding.TargetSlot = byte.MaxValue;
                return false;
            }
            binding.TargetSlot = plugin.forgeHammerTargets[UnityEngine.Random.Range(0, plugin.forgeHammerTargets.Count)];
            if (binding.TargetSlot == plugin.mySlot)
                binding.TargetPosition = GameManager.Instance.PrimaryPlayer.CenterPosition;
            else
                binding.TargetPosition = (Vector2)plugin.remotePlayers[binding.TargetSlot].netPos
                    + plugin.playerVitals[binding.TargetSlot].hitboxOffset;
            IntVector2 cell = binding.TargetPosition.ToIntVector2(VectorConversions.Floor);
            bool left = __instance.ForceLeft;
            if (!__instance.ForceLeft && !__instance.ForceRight)
            {
                int leftDistance = 0, rightDistance = 0;
                while (GameManager.Instance.Dungeon.data[cell + IntVector2.Left * leftDistance].type != CellType.WALL)
                    leftDistance++;
                while (GameManager.Instance.Dungeon.data[cell + IntVector2.Right * rightDistance].type != CellType.WALL)
                    rightDistance++;
                left = leftDistance < rightDistance;
            }
            NativeForgeHammerLeft.SetValue(__instance, left);
            NativeForgeHammerIn.SetValue(__instance, left ? __instance.Hammer_Anim_In_Left : __instance.Hammer_Anim_In_Right);
            NativeForgeHammerOut.SetValue(__instance, left ? __instance.Hammer_Anim_Out_Left : __instance.Hammer_Anim_Out_Right);
            NativeForgeHammerOffset.SetValue(__instance, left ? new Vector2(1.9375f, 1.9375f) : new Vector2(4.625f, 1.9375f));
            __instance.TargetAnimator.StopAndResetFrame();
            __instance.TargetAnimator.renderer.enabled = __instance.TracksPlayer;
            __instance.TargetAnimator.PlayAndDisableRenderer(left ? "hammer_left_target" : "hammer_right_target");
            NativeForgeHammerTimer.SetValue(__instance, __instance.FlashDurationBeforeAttack);
            if (__instance.TracksPlayer) plugin.TrackForgeHammer(binding);
            return false;
        }

        public static void ForgeHammerStatePostfix(ForgeHammerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ForgeHammerBinding binding;
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !plugin.IsClient
                && plugin.forgeHammers.TryGetValue(__instance, out binding)) plugin.PublishForgeHammer(binding);
        }

        private void TrackForgeHammer(ForgeHammerBinding binding)
        {
            if (binding.TargetSlot == mySlot) binding.TargetPosition = GameManager.Instance.PrimaryPlayer.CenterPosition;
            else
            {
                Peer peer;
                if (remotePlayers.TryGetValue(binding.TargetSlot, out peer))
                    binding.TargetPosition = (Vector2)peer.netPos + playerVitals[binding.TargetSlot].hitboxOffset;
            }
            binding.TargetPosition = BraveMathCollege.ClampToBounds(binding.TargetPosition,
                binding.Room.area.UnitBottomLeft + Vector2.one, binding.Room.area.UnitTopRight - Vector2.one);
            Vector2 offset = (Vector2)NativeForgeHammerOffset.GetValue(binding.Hammer);
            binding.Hammer.transform.position = (binding.TargetPosition - offset).Quantize(0.0625f);
            binding.Hammer.TargetAnimator.sprite.UpdateZDepth();
            binding.Hammer.sprite.UpdateZDepth();
        }

        public static bool ForgeHammerMovementPrefix(ForgeHammerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ForgeHammerBinding binding;
            if (plugin == null || !plugin.sessionStarted || !plugin.forgeHammers.TryGetValue(__instance, out binding))
                return true;
            if (plugin.IsClient) return false;
            ForgeHammerPhase phase = (ForgeHammerPhase)Convert.ToInt32(NativeForgeHammerState.GetValue(__instance));
            if (__instance.TracksPlayer && (phase == ForgeHammerPhase.PreSwing
                || (phase == ForgeHammerPhase.Swing && (float)NativeForgeHammerTrackTimer.GetValue(__instance) > 0f)))
                plugin.TrackForgeHammer(binding);
            if (plugin.hosting && Time.unscaledTime >= binding.PublishAt
                && (phase != ForgeHammerPhase.Gone || (bool)NativeForgeHammerActive.GetValue(__instance)))
                plugin.PublishForgeHammer(binding);
            return false;
        }

        private void PublishForgeHammer(ForgeHammerBinding binding)
        {
            if (binding.Id == 0)
            {
                binding.Id = ++nextForgeHammerId;
                forgeHammerIds.Add(binding.Id, binding);
            }
            ForgeHammerController hammer = binding.Hammer;
            Vector3 position = hammer.transform.position;
            int projCount = Math.Min(binding.ImpactProjectiles.Count, ForgeHammerWire.MaxImpactProjectiles);
            uint[] projArray = projCount == 0 ? new uint[0] : new uint[projCount];
            for (int p = 0; p < projCount; p++) projArray[p] = binding.ImpactProjectiles[p];
            ForgeHammerFrame frame = new ForgeHammerFrame {
                HammerId = binding.Id, Sequence = ++binding.Sequence, SourceMillis = SourceMillisNow(),
                RoomX = binding.Room.area.basePosition.x, RoomY = binding.Room.area.basePosition.y,
                PlacedX = binding.PlacedPosition.x, PlacedY = binding.PlacedPosition.y, Impact = binding.Impact,
                Phase = (ForgeHammerPhase)Convert.ToInt32(NativeForgeHammerState.GetValue(hammer)), TargetSlot = binding.TargetSlot,
                Flags = (byte)(((bool)NativeForgeHammerActive.GetValue(hammer) ? ForgeHammerWire.Active : 0)
                    | ((bool)NativeForgeHammerLeft.GetValue(hammer) ? ForgeHammerWire.Left : 0)
                    | (hammer.specRigidbody.enabled ? ForgeHammerWire.BodyEnabled : 0)),
                PositionX = position.x, PositionY = position.y, PositionZ = position.z,
                TargetX = binding.TargetPosition.x, TargetY = binding.TargetPosition.y,
                Projectiles = projArray
            };
            for (int index = 0; index < binding.Animators.Length; index++)
            {
                tk2dSpriteAnimator animator = binding.Animators[index];
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                frame.Animations[index] = new ForgeHammerAnimation {
                    Clip = clip == null ? ForgeHammerWire.NoClip : (ushort)Array.IndexOf(animator.Library.clips, clip),
                    Frame = clip == null ? (ushort)0 : (ushort)animator.CurrentFrame,
                    Sprite = (ushort)animator.Sprite.spriteId, Height = animator.Sprite.HeightOffGround,
                    Flags = (byte)((animator.renderer.enabled ? ForgeHammerWire.Visible : 0)
                        | (animator.gameObject.activeSelf ? ForgeHammerWire.ObjectActive : 0)
                        | (animator.Playing ? ForgeHammerWire.Playing : 0))
                };
            }
            BroadcastWorldPacket(ForgeHammerWire.Encode(frame, ProtocolRevision));
            binding.PublishAt = Time.unscaledTime + (frame.Phase == ForgeHammerPhase.Gone
                && (frame.Flags & ForgeHammerWire.Active) == 0 ? 12f : 0.05f);
        }

        private void TickForgeHammerPublication(ForgeHammerBinding binding)
        {
            if (Time.unscaledTime < binding.PublishAt) return;
            if (binding.Id == 0 && !(bool)NativeForgeHammerActive.GetValue(binding.Hammer)
                && Convert.ToInt32(NativeForgeHammerState.GetValue(binding.Hammer)) == (int)ForgeHammerPhase.Gone)
            {
                binding.PublishAt = Time.unscaledTime + 0.25f;
                return;
            }
            PublishForgeHammer(binding);
        }

        private void TickForgeHammers()
        {
            GameManager manager = GameManager.Instance;
            if (!sessionStarted || manager == null || manager.IsLoadingLevel || manager.Dungeon == null) return;
            foreach (ForgeHammerController hammer in StaticReferenceManager.AllForgeHammers)
                if (hammer != null && !forgeHammers.ContainsKey(hammer))
                    RegisterForgeHammer(hammer, (RoomHandler)NativeForgeHammerRoom.GetValue(hammer));
            foreach (ForgeHammerBinding binding in forgeHammers.Values)
            {
                if (binding.Hammer == null) continue;
                if (IsClient)
                {
                    if (!binding.Replica)
                    {
                        binding.Replica = true;
                        NativeForgeHammerState.SetValue(binding.Hammer, NativeForgeHammerStates.GetValue((int)ForgeHammerPhase.Gone));
                        NativeForgeHammerActive.SetValue(binding.Hammer, false);
                        binding.Hammer.specRigidbody.enabled = false;
                        for (int index = 0; index < binding.Animators.Length; index++)
                        {
                            binding.Animators[index].Stop();
                            binding.Animators[index].renderer.enabled = false;
                            binding.Animators[index].enabled = false;
                        }
                    }
                    if (binding.Latest != null) ApplyForgeHammer(binding, binding.Latest);
                }
                else if (hosting) TickForgeHammerPublication(binding);
            }
        }

        private void HandleForgeHammer(byte[] packet)
        {
            ForgeHammerFrame frame;
            if (!ForgeHammerWire.TryRead(packet, ProtocolRevision, out frame)) return;
            ForgeHammerBinding binding;
            if (!forgeHammerIds.TryGetValue(frame.HammerId, out binding))
            {
                foreach (ForgeHammerBinding candidate in forgeHammers.Values)
                    if (candidate.Id == 0 && candidate.Hammer != null && candidate.Room.area.basePosition.x == frame.RoomX
                        && candidate.Room.area.basePosition.y == frame.RoomY
                        && candidate.PlacedPosition.x == frame.PlacedX && candidate.PlacedPosition.y == frame.PlacedY)
                    { binding = candidate; break; }
                if (binding == null) return;
            }
            if (binding.Latest != null && frame.Sequence <= binding.Latest.Sequence) return;
            for (int index = 0; index < frame.Animations.Length; index++)
            {
                ForgeHammerAnimation animation = frame.Animations[index];
                tk2dSpriteAnimator animator = binding.Animators[index];
                tk2dSpriteCollectionData collection = animator.Sprite.Collection;
                if (animation.Clip != ForgeHammerWire.NoClip)
                {
                    if (animation.Clip >= animator.Library.clips.Length) return;
                    tk2dSpriteAnimationClip clip = animator.Library.clips[animation.Clip];
                    if (animation.Frame > clip.frames.Length || clip.frames.Length == 0) return;
                    collection = clip.frames[Math.Min(animation.Frame, clip.frames.Length - 1)].spriteCollection;
                }
                if (animation.Sprite >= collection.spriteDefinitions.Length) return;
            }
            binding.Id = frame.HammerId;
            forgeHammerIds[frame.HammerId] = binding;
            binding.Latest = frame;
            binding.Replica = true;
            ApplyForgeHammer(binding, frame);
        }

        private void ApplyForgeHammer(ForgeHammerBinding binding, ForgeHammerFrame frame)
        {
            ForgeHammerController hammer = binding.Hammer;
            hammer.transform.position = new Vector3(frame.PositionX, frame.PositionY, frame.PositionZ);
            NativeForgeHammerState.SetValue(hammer, NativeForgeHammerStates.GetValue((int)frame.Phase));
            NativeForgeHammerActive.SetValue(hammer, (frame.Flags & ForgeHammerWire.Active) != 0);
            bool left = (frame.Flags & ForgeHammerWire.Left) != 0;
            NativeForgeHammerLeft.SetValue(hammer, left);
            for (int index = 0; index < binding.Animators.Length; index++)
            {
                tk2dSpriteAnimator animator = binding.Animators[index];
                ForgeHammerAnimation animation = frame.Animations[index];
                animator.enabled = false;
                animator.gameObject.SetActive((animation.Flags & ForgeHammerWire.ObjectActive) != 0);
                if (animation.Clip == ForgeHammerWire.NoClip) animator.ForceClearCurrentClip();
                else
                {
                    tk2dSpriteAnimationClip clip = animator.Library.clips[animation.Clip];
                    int displayFrame = Math.Min(animation.Frame, clip.frames.Length - 1);
                    animator.Play(clip, (displayFrame + 0.001f) / clip.fps, clip.fps, true);
                    if ((animation.Flags & ForgeHammerWire.Playing) == 0) animator.Stop();
                    animator.clipTime = animation.Frame;
                }
                animator.Sprite.SetSprite(animation.Sprite);
                animator.Sprite.HeightOffGround = animation.Height;
                animator.Sprite.UpdateZDepth();
                animator.renderer.enabled = (animation.Flags & ForgeHammerWire.Visible) != 0;
            }
            SpeculativeRigidbody body = hammer.specRigidbody;
            int colliderOffset = left ? 16 : 59;
            if (body.PixelColliders[0].ManualOffsetX != colliderOffset)
            {
                body.PixelColliders[0].ManualOffsetX = colliderOffset;
                body.PixelColliders[1].ManualOffsetX = colliderOffset;
                body.ForceRegenerate();
            }
            body.enabled = (frame.Flags & ForgeHammerWire.BodyEnabled) != 0;
            body.Reinitialize();
            if (frame.Phase == ForgeHammerPhase.Grounded && frame.Impact > binding.AppliedImpact)
            {
                binding.AppliedImpact = frame.Impact;
                foreach (SpeculativeRigidbody overlap in PhysicsEngine.Instance.GetOverlappingRigidbodies(body))
                {
                    PlayerController player = overlap.gameActor as PlayerController;
                    if (player == null || !overlap.CollideWithOthers || (player.DodgeRollIsBlink && player.IsDodgeRolling))
                        continue;
                    if (IsPointNearDownedTeammate(player.CenterPosition)) continue;
                    Vector2 direction = overlap.UnitCenter - body.UnitCenter;
                    if (overlap.healthHaver != null)
                        overlap.healthHaver.ApplyDamage(0.5f, direction, StringTableManager.GetEnemiesString("#FORGE_HAMMER"));
                    if (overlap.knockbackDoer != null) overlap.knockbackDoer.ApplyKnockback(direction, hammer.KnockbackForcePlayers);
                }
                PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(body);
            }
            if (body.enabled) OnForgeHammerObstacleReinitialized(body);
        }

        private bool TryCaptureForgeHammerProjectile(AIBulletBank bank, string bulletName, GameObject created)
        {
            ForgeHammerController hammer = bank.GetComponent<ForgeHammerController>();
            ForgeHammerBinding binding;
            if (hammer == null || hammer.bulletBank != bank || !forgeHammers.TryGetValue(hammer, out binding)) return false;
            if (!sessionStarted || IsClient || !hosting) return true;
            if (binding.Id == 0) PublishForgeHammer(binding);
            int entry = bank.Bullets.IndexOf(bank.GetBullet(bulletName));
            Projectile projectile = created.GetComponent<Projectile>();
            RegisterHostProjectile(projectile, TrapOwnerFamily, ForgeHammerProjectileKind,
                (ushort)entry, (byte)binding.Id, (byte)(binding.Id >> 8));
            uint id;
            if (hostProjectileIds.TryGetValue(projectile, out id)) binding.ImpactProjectiles.Add(id);
            return true;
        }

        private Projectile ResolveForgeHammerProjectilePrefab(NetworkProjectile state)
        {
            ForgeHammerBinding binding;
            ushort id = (ushort)(state.module | state.variant << 8);
            if (!forgeHammerIds.TryGetValue(id, out binding) || binding.Hammer == null) return null;
            List<AIBulletBank.Entry> entries = binding.Hammer.bulletBank.Bullets;
            return state.template < entries.Count ? entries[state.template].BulletObject.GetComponent<Projectile>() : null;
        }

        private void ClearForgeHammers()
        {
            foreach (ForgeHammerBinding binding in forgeHammers.Values)
            {
                if (binding.Hammer == null) continue;
                if (binding.Replica)
                {
                    NativeForgeHammerState.SetValue(binding.Hammer, NativeForgeHammerStates.GetValue((int)ForgeHammerPhase.Gone));
                    NativeForgeHammerActive.SetValue(binding.Hammer, false);
                    binding.Hammer.specRigidbody.enabled = false;
                    for (int index = 0; index < binding.Animators.Length; index++)
                    {
                        binding.Animators[index].Stop();
                        binding.Animators[index].renderer.enabled = false;
                        binding.Animators[index].enabled = binding.AnimatorEnabled[index];
                    }
                }
                else NativeForgeHammerForceStop.Invoke(binding.Hammer, null);
            }
            forgeHammers.Clear();
            forgeHammerIds.Clear();
            forgeHammerTargets.Clear();
            nextForgeHammerId = 0;
        }

        static partial void OnForgeHammerObstacleReinitialized(SpeculativeRigidbody obstacle);
    }
}
