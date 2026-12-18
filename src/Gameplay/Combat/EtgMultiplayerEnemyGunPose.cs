using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeEnemyGun
        {
            public bool flipped, resolved;
            public Vector3 normal, alternate;
            public List<PlayerHandController> hands;
        }

        private static readonly Dictionary<Gun, NativeEnemyGun> NativeEnemyGuns = new Dictionary<Gun, NativeEnemyGun>();
        private static readonly System.Reflection.FieldInfo EnemyGunNormalPosition = AccessTools.Field(typeof(AIShooter), "attachPointCachedPosition");
        private static readonly System.Reflection.FieldInfo EnemyGunFlippedPosition = AccessTools.Field(typeof(AIShooter), "attachPointCachedFlippedPosition");

        private static NativeEnemyGun EnemyGunCache(Gun gun)
        {
            NativeEnemyGun cache;
            if (!NativeEnemyGuns.TryGetValue(gun, out cache)) NativeEnemyGuns.Add(gun, cache = new NativeEnemyGun());
            return cache;
        }

        public static void EnemyGunDestroyed(Gun __instance) { NativeEnemyGuns.Remove(__instance); }

        public static void EnemyGunFlipPrefix(Gun __instance, bool flipped)
        {
            AIActor actor = __instance.CurrentOwner as AIActor;
            if (actor == null) return;
            if ((actor.aiShooter == null || actor.aiShooter.CurrentGun != __instance)
                && __instance.GetComponentInParent<GunHandController>() == null) return;
            EnemyGunCache(__instance).flipped = flipped;
        }

        private static NativeEnemyGun ResolveEnemyGun(Gun gun, AIShooter shooter)
        {
            NativeEnemyGun cache = EnemyGunCache(gun);
            if (!cache.resolved)
            {
                cache.normal = (Vector3)EnemyGunNormalPosition.GetValue(shooter);
                cache.alternate = (Vector3)EnemyGunFlippedPosition.GetValue(shooter);
                cache.hands = AttachedReplicaHands(shooter);
                cache.resolved = true;
            }
            return cache;
        }

        private static EnemyGunPose SampleEnemyGunPose(AIActor actor)
        {
            AIShooter shooter = actor.aiShooter;
            Gun gun = shooter != null ? shooter.CurrentGun : null;
            if (gun == null) return new EnemyGunPose();
            tk2dBaseSprite sprite = gun.GetSprite();
            NativeEnemyGun cache = ResolveEnemyGun(gun, shooter);
            EnemyGunPose pose = new EnemyGunPose();
            pose.flags = (byte)(EnemyGunPose.Present | (cache.flipped ? EnemyGunPose.FlipInput : 0)
                | (shooter.gunAttachPoint.localPosition == cache.alternate && cache.alternate != cache.normal ? EnemyGunPose.Alternate : 0)
                | (sprite.FlipY ? EnemyGunPose.FlipY : 0)
                | (cache.hands != null && cache.hands.Count > 0 && cache.hands[0].sprite.HeightOffGround == 0.15f ? EnemyGunPose.HandsHigh : 0));
            pose.rotation = (short)Mathf.RoundToInt(Mathf.DeltaAngle(0f, gun.transform.parent.localEulerAngles.z) * 16f);
            float height = sprite.HeightOffGround;
            pose.heightTier = height == -0.075f ? EnemyGunPose.GunLow : height == 0.875f ? EnemyGunPose.GunHigh
                : height == 0.25f ? EnemyGunPose.GunFlat : (byte)0;
            return pose;
        }

        private void ApplyReplicaEnemyGunPose(ReplicaStackView view, EnemyState state, bool handVisible)
        {
            AIShooter shooter = view.shooter;
            Gun gun = shooter != null ? shooter.CurrentGun : null;
            EnemyGunPose pose = state.gunPose;
            if (gun == null || (pose.flags & EnemyGunPose.Present) == 0) return;
            NativeEnemyGun cache = ResolveEnemyGun(gun, shooter);
            tk2dBaseSprite sprite = gun.GetSprite();
            bool first = view.posedGun != gun;
            if (first || view.lastGunPose.rotation != pose.rotation)
            {
                gun.transform.parent.localRotation = Quaternion.Euler(0f, 0f, pose.rotation / 16f);
                sprite.ForceRotationRebuild();
            }
            if (first || view.lastGunPose.flags != pose.flags)
            {
                shooter.gunAttachPoint.localPosition = (pose.flags & EnemyGunPose.Alternate) != 0 ? cache.alternate : cache.normal;
                gun.HandleSpriteFlip((pose.flags & EnemyGunPose.FlipInput) != 0);
                sprite.FlipY = (pose.flags & EnemyGunPose.FlipY) != 0;
            }
            if (pose.heightTier != 0)
                sprite.HeightOffGround = pose.heightTier == EnemyGunPose.GunHigh ? 0.875f : pose.heightTier == EnemyGunPose.GunFlat ? 0.25f : -0.075f;
            view.posedGun = gun;
            view.lastGunPose = pose;
            sprite.UpdateZDepth();
            List<PlayerHandController> attachedHands = cache.hands;
            if (attachedHands != null && attachedHands.Count != view.handCount)
            {
                view.hands = BuildReplicaHands(attachedHands, view);
                view.handCount = attachedHands.Count;
            }
            for (int index = 0; index < view.hands.Length; index++)
            {
                ReplicaHand hand = view.hands[index];
                PlayerHandController controller = hand.controller;
                controller.handHeightFromGun = (pose.flags & EnemyGunPose.HandsHigh) != 0 ? 0.15f : 0.05f;
                controller.sprite.HeightOffGround = controller.handHeightFromGun;
                bool attached = controller.attachPoint != null && controller.attachPoint.gameObject.activeSelf;
                if (attached) controller.transform.position = BraveUtility.QuantizeVector(controller.attachPoint.position, 16f);
                else controller.transform.localPosition = hand.restPosition;
                if (hand.renderer != null) hand.renderer.enabled = handVisible && attached;
                for (int outline = 0; outline < hand.outlines.Length; outline++)
                    if (hand.outlines[outline] != null && hand.outlines[outline].renderer != null)
                        hand.outlines[outline].renderer.enabled = handVisible && attached;
                controller.sprite.UpdateZDepth();
            }
        }

        // The census and native diagnostics resolve these nested types and per-plugin fields by name.
        private const float EnemyChildAnimationLogSeconds = 10f;
        private const int EnemyChildAnimationLogCap = 24;

        // 客机最后应用值：driver 通过反射读 `enemyChildAnimationApplied` 作为新通道应用证据。
        public sealed class AppliedChildAnimation
        {
            public ushort id;
            public byte slot;
            public byte flags;
            public string clipName;
            public ushort frame;
            public float x;
            public float y;
            public float rotZ;
            public float scaleX;
            public float scaleY;
            public uint seq;
            public float wall;
            public bool clipResolved;
        }

        internal sealed class EnemyChildAnimationState
        {
            internal readonly EnemyChildAnimation Engine;

            internal EnemyChildAnimationState()
            {
                Engine = new EnemyChildAnimation(this);
            }

            internal readonly Dictionary<int, EnemyChildAnimation.ChildAnimationView> enemyChildAnimationViews = new Dictionary<int, EnemyChildAnimation.ChildAnimationView>();
            internal readonly Dictionary<long, AppliedChildAnimation> enemyChildAnimationApplied = new Dictionary<long, AppliedChildAnimation>();
            internal readonly Dictionary<long, uint> enemyChildAnimationAppliedSeq = new Dictionary<long, uint>();
            internal readonly Dictionary<long, float> enemyChildAnimationNudgeAt = new Dictionary<long, float>();
            internal readonly Dictionary<int, EnemyChildAnimation.PendingChildAnimation> enemyChildAnimationPending = new Dictionary<int, EnemyChildAnimation.PendingChildAnimation>();
            internal readonly List<EnemyChildAnimationWire.Record> enemyChildAnimationBatch = new List<EnemyChildAnimationWire.Record>();
            internal readonly EnemyChildAnimationWire.Record enemyChildAnimationScratch = new EnemyChildAnimationWire.Record();
            internal readonly List<int> enemyChildAnimationScratchIds = new List<int>();
            internal readonly List<long> enemyChildAnimationScratchKeys = new List<long>();
            internal float enemyChildAnimationLastSample;
            internal float enemyChildAnimationLogTimer;
            internal int enemyChildAnimationQueued;
            internal long childAnimationPendingOverflow;
            internal long childAnimationLogLines;
        }

        private readonly EnemyChildAnimationState childAnimationState = new EnemyChildAnimationState();
        private long childAnimationSent;
        internal long childAnimationReceived, childAnimationDrops, childAnimationStale;
        internal long childAnimationInvalid, childAnimationMissing, childAnimationApplied;
        internal long childAnimationClipResolved, childAnimationClipUnresolved, childAnimationAnimatorEnabled;

        private const int EnemyChildPoseMaxViews = 512;
        private const float EnemyChildPoseLogSeconds = 10f;
        private const int EnemyChildPoseLogCap = 24;

        internal sealed class ChildPoseView
        {
            public AIActor actor;
            public Transform vfx;
            public Transform spark;
            public tk2dSpriteAnimator vfxAnimator;
            public tk2dBaseSprite vfxSprite;
            public MonoBehaviour sparkDoer;
            public uint vfxSeq;
            public uint sparkSeq;
        }

        // 客机最后应用值：driver 通过反射读 `enemyChildPoseApplied` 作为 C2 的"新通道应用"证据。
        public sealed class AppliedChildPose
        {
            public ushort id;
            public uint childHash;
            public uint clipHash;
            public ushort frame;
            public short x;
            public short y;
            public byte flags;
            public uint seq;
            public float wall;
            public bool clipResolved;
        }

        internal sealed class EnemyChildPoseState
        {
            internal readonly Dictionary<int, ChildPoseView> enemyChildPoseViews = new Dictionary<int, ChildPoseView>();
            internal readonly Dictionary<long, AppliedChildPose> enemyChildPoseApplied = new Dictionary<long, AppliedChildPose>();
            internal readonly Dictionary<long, uint> enemyChildPoseAppliedSeq = new Dictionary<long, uint>();
            internal readonly Dictionary<long, float> enemyChildPoseNudgeAt = new Dictionary<long, float>();
            internal readonly List<EnemyChildPoseWire.Record> enemyChildPoseBatch = new List<EnemyChildPoseWire.Record>();
            internal readonly EnemyChildPoseWire.Record enemyChildPoseScratch = new EnemyChildPoseWire.Record();
            internal readonly List<int> enemyChildPoseScratchIds = new List<int>();
            internal readonly List<long> enemyChildPoseScratchKeys = new List<long>();
            internal float enemyChildPoseLastSample;
            internal float enemyChildPoseLogAt;
            internal int enemyChildPoseQueued;
            internal long childPoseLogLines;
        }

        private readonly EnemyChildPoseState childPoseState = new EnemyChildPoseState();
        private long childPoseSent;
        internal long childPoseReceived, childPoseDrops, childPoseStale;
        internal long childPoseInvalid, childPoseMissing, childPoseApplied;
        internal long childClipResolved, childClipUnresolved, childAnimatorEnabled, childSparkToggles;

        // Sending is independent of discovering actors or binding native child views.
        internal struct EnemyChildWirePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemyChildWirePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool Send(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void AnimationSent(int count) { owner.childAnimationSent += count; }
            internal void PoseSent(int count) { owner.childPoseSent += count; }
        }

        // Keep the private EnemyState table on the plugin side of the playback boundary.
        internal int ChildPoseEnemyCount { get { return enemyStates.Count; } }
        internal bool HasChildPoseEnemy(int id) { return enemyStates.ContainsKey(id); }
        internal AIActor ChildPoseEnemyActor(int id)
        {
            EnemyState state;
            return enemyStates.TryGetValue(id, out state) && state != null ? state.actor : null;
        }

        internal bool ChildPoseParentVisible(int id, AIActor actor)
        {
            EnemyState state;
            return !(enemyStates.TryGetValue(id, out state) && state.actor == actor) || state.visible;
        }

        internal void SetChildPoseVisibility(int id, AIActor actor, Renderer renderer, bool visible)
        {
            ApplyEnemyChildVisibility(id, actor, renderer, visible);
        }

        // 主机：与 0x10 同节拍，对 alive 里每个注册实体发一条 eyes 记录。
        private void BroadcastEnemyChildAnimation(Dictionary<int, EnemyState> alive)
        {
            childAnimationState.enemyChildAnimationLogTimer += Time.unscaledDeltaTime;
            if (childAnimationState.enemyChildAnimationLogTimer >= EnemyChildAnimationLogSeconds)
            {
                childAnimationState.enemyChildAnimationLogTimer = 0f;
                LogEnemyChildAnimation();
            }
            if (!sessionStarted || alive == null || alive.Count == 0) return;
            if (!EnemyChildPosePlayback.BeginSample(ref childAnimationState.enemyChildAnimationLastSample,
                ref childAnimationState.enemyChildAnimationQueued)) return;
            EnemyChildWirePort wire = new EnemyChildWirePort(this);
            foreach (KeyValuePair<int, EnemyState> entry in alive)
            {
                EnemyState state = entry.Value;
                if (state == null || state.actor == null) continue;
                if (!EnemyChildAnimationWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                EnemyChildAnimation.ChildAnimationView view;
                if (!childAnimationState.Engine.BindEnemyChildAnimationView(entry.Key, state.actor, out view, ref childAnimationMissing)) continue;
                EnemyChildPosePlayback.SampleAnimation(wire, childAnimationState, (ushort)entry.Key, view);
            }
            EnemyChildPosePlayback.FlushEnemyChildAnimationBatch(wire, childAnimationState);
        }

        private void HandleEnemyChildAnimation(byte[] data)
        {
            if (IsClient) EnemyChildPosePlayback.HandleEnemyChildAnimation(this, childAnimationState, data);
        }

        private void ApplyPendingEnemyChildAnimation(int id, AIActor actor)
        {
            if (hosting || actor == null) return;
            EnemyChildPosePlayback.ApplyPendingEnemyChildAnimation(this, childAnimationState, id, actor);
        }

        // TickEnemySync(hosting) 的同一节点：按 10 Hz 节拍采样并分片广播。
        private void TickEnemyChildAnimation()
        {
            if (!hosting || !sessionStarted || enemyStates.Count == 0)
            {
                EnemyChildPosePlayback.PruneEnemyChildAnimationViews(this, childAnimationState);
                return;
            }
            if (Time.unscaledTime - childAnimationState.enemyChildAnimationLastSample
                < EnemyChildPosePlayback.SampleInterval)
            {
                EnemyChildPosePlayback.PruneEnemyChildAnimationViews(this, childAnimationState);
                return;
            }
            BroadcastEnemyChildAnimation(enemyStates);
            EnemyChildPosePlayback.PruneEnemyChildAnimationViews(this, childAnimationState);
        }

        // TickEnemySync(client) 的同一节点：让 pending 读数按寿命过期。
        private void TickPendingEnemyChildAnimation(float dt)
        {
            if (!IsClient) return;
            EnemyChildPosePlayback.PruneEnemyChildAnimationViews(this, childAnimationState);
        }

        private void LogEnemyChildAnimation()
        {
            if (childAnimationState.childAnimationLogLines >= EnemyChildAnimationLogCap) return;
            childAnimationState.childAnimationLogLines++;
            LogBoth("ENEMY-CHILD-ANIM sent=" + childAnimationSent
                + " rx=" + childAnimationReceived
                + " applied=" + childAnimationApplied
                + " invalid=" + childAnimationInvalid
                + " stale=" + childAnimationStale
                + " drops=" + childAnimationDrops
                + " pendingOverflow=" + childAnimationState.childAnimationPendingOverflow
                + " missing=" + childAnimationMissing
                + " clipResolved=" + childAnimationClipResolved
                + " clipUnresolved=" + childAnimationClipUnresolved
                + " animatorEnabled=" + childAnimationAnimatorEnabled);
        }

        private void ResetEnemyChildAnimationState()
        {
            childAnimationState.Engine.ResetEnemyChildAnimationState();
        }

        internal static bool ChildAnimationSampleNewer(uint incoming, uint previous)
        {
            return IsEnemySampleNewer(incoming, previous);
        }

        internal static bool ChildAnimationLoopValid(tk2dSpriteAnimationClip clip)
        {
            return IsReplicaLoopSectionStartValid(clip);
        }

        private static Transform FindEnemyChildPoseChild(Transform root, string path)
        {
            if (root == null || System.String.IsNullOrEmpty(path)) return null;
            Transform direct = null;
            try { direct = root.Find(path); } catch (System.Exception) { direct = null; }
            if (direct != null) return direct;
            try
            {
                Transform[] all = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    if (!System.String.Equals(all[i].name, path, System.StringComparison.Ordinal)) continue;
                    return all[i];
                }
            }
            catch (System.Exception) { }
            return null;
        }

        private MonoBehaviour FindSimpleSparksDoer(Transform child)
        {
            if (child == null) return null;
            try { return child.GetComponent("SimpleSparksDoer") as MonoBehaviour; }
            catch (System.Exception) { return null; }
        }

        // 解析/缓存 vfx（tk2dSpriteAnimator + tk2dBaseSprite）与 spark（SimpleSparksDoer）。
        // vfx 必需；spark 缺失时只少一路采样，不臆造挂点、不退化成根动画器。
        internal bool BindEnemyChildPoseView(int id, AIActor actor, out ChildPoseView view)
        {
            view = null;
            if (actor == null) return false;
            ChildPoseView cached;
            if (childPoseState.enemyChildPoseViews.TryGetValue(id, out cached) && cached != null
                && ReferenceEquals(cached.actor, actor) && cached.vfx != null && cached.vfxAnimator != null)
            {
                view = cached;
                return true;
            }
            ChildPoseView fresh = new ChildPoseView();
            fresh.actor = actor;
            fresh.vfx = FindEnemyChildPoseChild(actor.transform, EnemyChildPoseWire.VfxPath);
            fresh.spark = FindEnemyChildPoseChild(actor.transform, EnemyChildPoseWire.SparkPath);
            if (fresh.vfx != null)
            {
                try { fresh.vfxAnimator = fresh.vfx.GetComponent<tk2dSpriteAnimator>(); }
                catch (System.Exception) { fresh.vfxAnimator = null; }
                if (fresh.vfxAnimator == null)
                {
                    try
                    {
                        AIAnimator ai = fresh.vfx.GetComponent<AIAnimator>();
                        if (ai != null) fresh.vfxAnimator = ai.spriteAnimator;
                    }
                    catch (System.Exception) { fresh.vfxAnimator = null; }
                }
                try { fresh.vfxSprite = fresh.vfx.GetComponent<tk2dBaseSprite>(); }
                catch (System.Exception) { fresh.vfxSprite = null; }
                if (fresh.vfxSprite == null && fresh.vfxAnimator != null) fresh.vfxSprite = fresh.vfxAnimator.sprite;
            }
            fresh.sparkDoer = FindSimpleSparksDoer(fresh.spark);
            if (fresh.vfx == null || fresh.vfxAnimator == null)
            {
                childPoseMissing++;
                return false;
            }
            if (childPoseState.enemyChildPoseViews.Count < EnemyChildPoseMaxViews) childPoseState.enemyChildPoseViews[id] = fresh;
            view = fresh;
            return true;
        }

        // 主机：与 0x10 同节拍，对 alive 里每个注册实体发 vfx + spark 两条记录。
        private void BroadcastEnemyChildPose(List<KeyValuePair<int, EnemyState>> alive)
        {
            // 计时用墙钟差而不是累加每帧 delta：本方法每 0.1 s 才被调一次（下面是采样节流），
            // 累加 delta 只按调用次数累计 ≈0.016 s/次 ⇒ 10 s 的门要 600 次调用（真正 60 s），
            // 短窗口里这行汇总从来没打出来过（#194 之前所有 0x1xx 窗口都没有该行）。
            if (Time.unscaledTime >= childPoseState.enemyChildPoseLogAt)
            {
                childPoseState.enemyChildPoseLogAt = Time.unscaledTime + EnemyChildPoseLogSeconds;
                LogEnemyChildPose();
            }
            if (!sessionStarted || alive == null || alive.Count == 0) return;
            if (!EnemyChildPosePlayback.BeginSample(ref childPoseState.enemyChildPoseLastSample,
                ref childPoseState.enemyChildPoseQueued)) return;
            EnemyChildWirePort wire = new EnemyChildWirePort(this);
            for (int i = 0; i < alive.Count; i++)
            {
                EnemyState state = alive[i].Value;
                if (state == null || state.actor == null) continue;
                if (!EnemyChildPoseWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                ChildPoseView view;
                if (!BindEnemyChildPoseView(alive[i].Key, state.actor, out view)) continue;
                EnemyChildPosePlayback.SamplePose(wire, childPoseState, (ushort)alive[i].Key, view);
            }
            EnemyChildPosePlayback.FlushEnemyChildPoseBatch(wire, childPoseState);
        }

        private void HandleEnemyChildPose(byte[] data)
        {
            if (IsClient) EnemyChildPosePlayback.HandleEnemyChildPose(this, childPoseState, data);
        }

        private void ClearEnemyChildPoseState()
        {
            EnemyChildPosePlayback.ClearEnemyChildPoseState(childPoseState);
        }

        // 客机：每帧推进一次（汇总行挂在这里而不是收包处 —— 记录是"变化即发"，一具敌人
        // 安静下来就没有新包，收包处的门会一直不打）。
        private void TickEnemyChildPoseClient()
        {
            if (!IsClient) return;
            if (Time.unscaledTime >= childPoseState.enemyChildPoseLogAt)
            {
                childPoseState.enemyChildPoseLogAt = Time.unscaledTime + EnemyChildPoseLogSeconds;
                LogEnemyChildPose();
            }
            EnemyChildPosePlayback.PruneEnemyChildPoseViews(this, childPoseState);
        }

        private void LogEnemyChildPose()
        {
            if (childPoseState.childPoseLogLines >= EnemyChildPoseLogCap) return;
            childPoseState.childPoseLogLines++;
            LogBoth("ENEMY-CHILD-POSE sent=" + childPoseSent
                + " rx=" + childPoseReceived
                + " applied=" + childPoseApplied
                + " invalid=" + childPoseInvalid
                + " stale=" + childPoseStale
                + " drops=" + childPoseDrops
                + " missing=" + childPoseMissing
                + " clipResolved=" + childClipResolved
                + " clipUnresolved=" + childClipUnresolved
                + " animatorEnabled=" + childAnimatorEnabled
                + " sparkToggles=" + childSparkToggles);
        }
    }
}
