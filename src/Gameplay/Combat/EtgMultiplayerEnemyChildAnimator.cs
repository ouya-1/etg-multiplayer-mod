using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #369：通用「敌人子动画器」通道的采样与重放（线上格式见 EtgMultiplayerEnemyChildAnimatorWire.cs）。
    //
    // 主机是唯一来源。范围是联网非 Boss 敌人身上根以外、预制体里就有的 tk2dSpriteAnimator：
    //   * 槽位表按 GUID 从预制体算出（两端同一份），根动画器和已有专用通道的 GUID（CoalGuy 0x1D、SnakeGuy/GuideBoss 0xC4、Dynamite 0xC6、
    //     Tarnisher/Toadie 0xC3）不进表；
    //   * 主机逐帧读每个槽位的 clip/帧/播放/可见/翻转与局部变换：clip 或标志变化立即发，
    //     局部变换变化至少隔 2 帧发，其余每 15 帧心跳一次带上当前帧；
    //   * 敌人死后身体还在演死亡时（#368 的死亡表，8 秒），继续从死亡表里的身体采样，记录带 Dying 位；
    //   * 客机换 clip、播放代次改变或本地已播完但主机仍在播时 Play（跳到主机帧），其余让副本自己的
    //     动画器按本帧率走，相位差到 2 帧才 SetFrame 纠偏（限流）；播放位为 0 时停在主机帧上；
    //     可见、FlipX、局部变换照抄。seq 是主机全局单调计数，客机逐槽位只收更新的一条。
    // 记录比副本先到时排队 4 秒（按 id+槽位只留最新一条），实体到了再落。
    public partial class EtgMultiplayerPlugin
    {
        private const int EnemyChildHeartbeatFrames = 15;
        private const int EnemyChildTransformFrames = 2;
        private const float EnemyChildTransformSeconds = 0.033f;
        private const float EnemyChildHeartbeatSeconds = 0.25f;
        private const float EnemyChildPendingSeconds = 4.0f;
        private const float EnemyChildTableRetrySeconds = 1.5f;
        private const int EnemyChildPendingMax = 256;
        private const float EnemyChildSummarySeconds = 10f;
        private static readonly int EnemyChildEmissivePowerId = Shader.PropertyToID("_EmissivePower");
        private static int enemyChildObserveFrames;

        // 已有专用子动画通道的 GUID：保留原通道，不进通用表。
        private static readonly string[] EnemyChildDedicatedGuids =
        {
            EnemyChildAnimationWire.CoalGuid,
            EnemyChildAnimWire.SnakeGuyGuid,
            EnemyChildAnimWire.GuideBossGuid,
            EnemyChildPoseWire.DynamiteGuid,
            EnemyChildPoseWire.DynaM80Guid,
            EnemySubPartsWire.TarnisherGuid,
            EnemySubPartsWire.ToadieGuid,
            EnemySubPartsWire.AngryToadieGuid,
        };

        private sealed class EnemyChildSlotTable
        {
            public string guid;
            public string[] paths;
            public uint[] hashes;
            public string excluded;
            public float retryAt;
        }

        private sealed class EnemyChildSlot
        {
            public Transform transform;
            public tk2dSpriteAnimator animator;
            public tk2dBaseSprite sprite;
            public bool bound;
            public bool primed;
            public uint seq;
            public int sentFrame;
            public float sentAt;
            public uint clipHash;
            public ushort clipIndex;
            public tk2dSpriteAnimationClip lastClip;
            public tk2dSpriteAnimationClip[] lastClips;
            public string lastClipName;
            public uint lastClipHash;
            public ushort lastClipIndex;
            public float clipFps;
            public float height, emissivePower;
            public Material emissiveMaterial, emissiveBaseline;
            public tk2dBaseSprite.SpriteMaterialOverrideMode originalMaterialMode;
            // #161：上一次真正发出去的帧号。同一 clip 内的相位重置（Once 剪辑播完由主体脚本把
            // 帧号压回 0，再走向末尾）**不是**关键变更，于是要等 15 帧心跳才送达；客机在这段时间
            // 停在旧帧上（native-369p：主机 662811796 回到 0，客机 662811890 才跟上，帧差 12）。
            // 记下来才能把「回退」判成关键变更，见下面的 `rewound`。
            public byte sentFrameIndex;
            public byte frame, generation, observedGeneration;
            public uint observedClipHash;
            public int observedFrame;
            public bool observedPlaying;
            public byte flags;
            public short x, y, z, rotation, scaleX, scaleY;
            public float nudgeAt;
        }

        private sealed class EnemyChildEntity
        {
            public AIActor actor;
            public EnemyChildSlotTable table;
            public EnemyChildSlot[] slots;
            public int seenFrame;
            public tk2dBaseSprite shadowSprite;
            public tk2dSpriteAnimator shadowAnimator;
        }

        private sealed class EnemyChildPending
        {
            public EnemyChildAnimatorWire.Record record;
            public float expiresAt;
        }

        private static int enemyChildTraceMode = -1;
        private static bool enemyChildHooksReady;

        private sealed class EnemyChildAnimatorState
        {
            internal readonly HashSet<tk2dSpriteAnimator> enemyChildReplicaAnimators = new HashSet<tk2dSpriteAnimator>();
            internal readonly Dictionary<string, EnemyChildSlotTable> enemyChildTables =
                new Dictionary<string, EnemyChildSlotTable>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<ushort, EnemyChildEntity> enemyChildEntities = new Dictionary<ushort, EnemyChildEntity>();
            internal readonly HashSet<ushort> hostEnemyChildAnimatorCandidates = new HashSet<ushort>();
            internal readonly List<ushort> enemyChildStale = new List<ushort>();
            internal readonly Dictionary<int, EnemyChildPending> enemyChildPending = new Dictionary<int, EnemyChildPending>();
            internal readonly List<int> enemyChildPendingKeys = new List<int>();
            internal readonly EnemyChildAnimatorWire.Record[] enemyChildBatch =
                new EnemyChildAnimatorWire.Record[EnemyChildAnimatorWire.MaxRecords];
            internal readonly EnemyChildSlot[] enemyChildBatchSlots = new EnemyChildSlot[EnemyChildAnimatorWire.MaxRecords];
            internal readonly bool[] enemyChildBatchKey = new bool[EnemyChildAnimatorWire.MaxRecords];
            internal readonly string[] enemyChildBatchClip = new string[EnemyChildAnimatorWire.MaxRecords];
            internal int enemyChildQueued;
            internal uint enemyChildSeq;
            internal int enemyChildObserveAt;
            internal readonly HashSet<string> enemyChildClipInfo = new HashSet<string>();
            internal float enemyChildSummaryAt;
            internal string enemyChildLastSummary;
            internal long enemyChildSent, enemyChildKeySent, enemyChildBatches, enemyChildSendFailed, enemyChildDyingSent;
            internal long enemyChildBindFailed, enemyChildTablesBuilt, enemyChildSlotsTotal;
            internal long enemyChildReceived, enemyChildApplied, enemyChildPlayed, enemyChildNudged, enemyChildStaleSeq;
            internal long enemyChildQueuedPending, enemyChildPendingExpired, enemyChildPendingOverflow, enemyChildRejected;
            internal long enemyChildPathMismatch, enemyChildUnknownClip, enemyChildExcludedRx, enemyChildApplyErrors;
        }

        private readonly EnemyChildAnimatorState childAnimState = new EnemyChildAnimatorState();
        private readonly HashSet<tk2dBaseSprite> enemyChildPresentedSprites = new HashSet<tk2dBaseSprite>();

        // ---- 槽位表（两端同一份，按 GUID 从预制体算） ----------------------------------------------------

        private EnemyChildSlotTable EnemyChildTableFor(string guid)
        {
            if (String.IsNullOrEmpty(guid)) return null;
            EnemyChildSlotTable table;
            if (childAnimState.enemyChildTables.TryGetValue(guid, out table)
                && (!EnemyChildTableRetry(table) || Time.unscaledTime < table.retryAt)) return table;
            table = BuildEnemyChildTable(guid);
            table.retryAt = Time.unscaledTime + EnemyChildTableRetrySeconds;
            childAnimState.enemyChildTables[guid] = table;
            childAnimState.enemyChildTablesBuilt++;
            if (table.excluded == null) childAnimState.enemyChildSlotsTotal += table.paths.Length;
            if (EnemyChildTraceOn())
                EnemyChildTrace("table guid=" + EnemyChildGuidTag(guid) + " slots=" + table.paths.Length
                    + " excluded=" + (table.excluded ?? "-")
                    + " paths=" + (table.paths.Length == 0 ? "-" : EnemyVfxToken(String.Join("|", table.paths))));
            return table;
        }

        private static bool EnemyChildTableRetry(EnemyChildSlotTable table)
        {
            return table.excluded == "noPrefab" || table.excluded == "error";
        }

        private static EnemyChildSlotTable BuildEnemyChildTable(string guid)
        {
            EnemyChildSlotTable table = new EnemyChildSlotTable();
            table.guid = guid;
            table.paths = new string[0];
            table.hashes = new uint[0];
            for (int i = 0; i < EnemyChildDedicatedGuids.Length; i++)
                if (String.Equals(EnemyChildDedicatedGuids[i], guid, StringComparison.OrdinalIgnoreCase))
                {
                    table.excluded = "dedicated";
                    return table;
                }
            AIActor prefab = null;
            try { prefab = ResolveEnemyResourcePrefab(guid); }
            catch (Exception) { prefab = null; }
            if (prefab == null)
            {
                table.excluded = "noPrefab";
                return table;
            }
            try
            {
                if (prefab.healthHaver != null && prefab.healthHaver.HasHealthBar)
                {
                    table.excluded = "boss";
                    return table;
                }
                Transform root = prefab.transform;
                tk2dSpriteAnimator[] animators = prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                List<string> paths = new List<string>();
                for (int i = 0; i < animators.Length && paths.Count < EnemyChildAnimatorWire.MaxSlots; i++)
                {
                    tk2dSpriteAnimator animator = animators[i];
                    if (animator == null || animator.transform == root) continue;
                    string path = EnemyChildPath(root, animator.transform);
                    if (path == null || paths.Contains(path)) continue;
                    paths.Add(path);
                }
                table.paths = paths.ToArray();
                table.hashes = new uint[table.paths.Length];
                for (int i = 0; i < table.paths.Length; i++)
                    table.hashes[i] = EnemyChildAnimatorWire.HashText(table.paths[i]);
            }
            catch (Exception)
            {
                table.paths = new string[0];
                table.hashes = new uint[0];
                table.excluded = "error";
            }
            return table;
        }

        // 相对 AIActor 的层级路径：每段是转义后的名字与同名序号，不能把 Eye#1 或 a/b 误拆。
        private static string EnemyChildPath(Transform root, Transform node)
        {
            List<string> segments = new List<string>();
            Transform current = node;
            while (current != null && current != root)
            {
                Transform parent = current.parent;
                if (parent == null) return null;
                int ordinal = 0;
                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform sibling = parent.GetChild(i);
                    if (sibling == current) break;
                    if (sibling.name == current.name) ordinal++;
                }
                segments.Insert(0, EnemyChildAnimatorWire.PathSegment(current.name, ordinal));
                current = parent;
            }
            if (current != root || segments.Count == 0) return null;
            return String.Join("/", segments.ToArray());
        }

        private static Transform EnemyChildFind(Transform root, string path)
        {
            if (root == null || String.IsNullOrEmpty(path)) return null;
            string[] segments = path.Split('/');
            Transform current = root;
            for (int s = 0; s < segments.Length && current != null; s++)
            {
                string name;
                int ordinal;
                if (!EnemyChildAnimatorWire.TryPathSegment(segments[s], out name, out ordinal)) return null;
                Transform next = null;
                int seen = 0;
                for (int i = 0; i < current.childCount; i++)
                {
                    Transform child = current.GetChild(i);
                    if (child.name != name) continue;
                    if (seen == ordinal) { next = child; break; }
                    seen++;
                }
                current = next;
            }
            return current;
        }

        private EnemyChildEntity EnemyChildEntityFor(ushort id, AIActor actor, string guid)
        {
            EnemyChildEntity entity;
            if (childAnimState.enemyChildEntities.TryGetValue(id, out entity) && ReferenceEquals(entity.actor, actor)
                && String.Equals(entity.table.guid, guid, StringComparison.OrdinalIgnoreCase)
                && (!EnemyChildTableRetry(entity.table) || Time.unscaledTime < entity.table.retryAt)) return entity;
            if (entity != null) ForgetEnemyChildEntity(entity);
            EnemyChildSlotTable table = EnemyChildTableFor(guid);
            if (table == null) return null;
            entity = new EnemyChildEntity();
            entity.actor = actor;
            entity.table = table;
            entity.slots = new EnemyChildSlot[table.paths.Length];
            for (int i = 0; i < entity.slots.Length; i++) entity.slots[i] = new EnemyChildSlot();
            childAnimState.enemyChildEntities[id] = entity;
            if (EnemyChildTraceOn())
                EnemyChildTrace("ent id=" + id + " guid=" + EnemyChildGuidTag(guid) + " slots=" + entity.slots.Length
                    + " excluded=" + (table.excluded ?? "-") + " ms=" + Environment.TickCount);
            return entity;
        }

        private bool BindEnemyChildSlot(EnemyChildEntity entity, int index)
        {
            EnemyChildSlot slot = entity.slots[index];
            if (slot.bound)
            {
                if (entity.actor != null && slot.transform != null && slot.animator != null && slot.sprite != null
                    && slot.transform.IsChildOf(entity.actor.transform)) return true;
                childAnimState.enemyChildReplicaAnimators.Remove(slot.animator);
                enemyChildPresentedSprites.Remove(slot.sprite);
                ReleaseEnemyChildMaterial(slot);
                slot.bound = false;
            }
            if (entity.actor == null) return false;
            Transform node = EnemyChildFind(entity.actor.transform, entity.table.paths[index]);
            tk2dSpriteAnimator animator = node != null ? node.GetComponent<tk2dSpriteAnimator>() : null;
            tk2dBaseSprite sprite = node != null ? node.GetComponent<tk2dBaseSprite>() : null;
            if (sprite == null && animator != null) sprite = animator.Sprite;
            if (node == null || animator == null || sprite == null)
            {
                childAnimState.enemyChildBindFailed++;
                return false;
            }
            slot.transform = node;
            slot.animator = animator;
            slot.sprite = sprite;
            slot.bound = true;
            if (IsClient) childAnimState.enemyChildReplicaAnimators.Add(animator);
            return true;
        }

        // 自由播放只更新贴图，不能复活 prefab 在 Awake 中挂上的 AI 回调、音频和帧事件。
        // 只拦本通道已绑定的客机子动画器，不影响玩家、根动画器、主机或专用通道。
        private static void InstallEnemyChildAnimatorHooks(Harmony harmony)
        {
            MethodInfo events = AccessTools.Method(typeof(tk2dSpriteAnimator), "ProcessEvents",
                new[] { typeof(int), typeof(int), typeof(int) });
            if (events == null) throw new MissingMemberException("Enemy child animator ProcessEvents");
            harmony.Patch(events, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyChildEventsPrefix"));
            enemyChildHooksReady = true;
        }

        public static bool EnemyChildEventsPrefix(tk2dSpriteAnimator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.childAnimState.enemyChildReplicaAnimators.Contains(__instance);
        }

        private void ForgetEnemyChildEntity(EnemyChildEntity entity)
        {
            if (entity == null) return;
            for (int i = 0; i < entity.slots.Length; i++)
            {
                ReleaseEnemyChildMaterial(entity.slots[i]);
                if (!ReferenceEquals(entity.slots[i].animator, null))
                    childAnimState.enemyChildReplicaAnimators.Remove(entity.slots[i].animator);
                if (!ReferenceEquals(entity.slots[i].sprite, null))
                    enemyChildPresentedSprites.Remove(entity.slots[i].sprite);
            }
        }

        private static void ReleaseEnemyChildMaterial(EnemyChildSlot slot)
        {
            if (slot.emissiveMaterial == null) return;
            if (slot.sprite != null)
            {
                slot.sprite.OverrideMaterialMode = slot.originalMaterialMode;
                if (slot.sprite.renderer != null && slot.sprite.renderer.sharedMaterial == slot.emissiveMaterial)
                {
                    slot.sprite.renderer.sharedMaterial = slot.emissiveBaseline;
                    if (!slot.sprite.usesOverrideMaterial) slot.sprite.ForceUpdateMaterial();
                }
            }
            UnityEngine.Object.Destroy(slot.emissiveMaterial);
            slot.emissiveMaterial = null;
            slot.emissiveBaseline = null;
        }

        private void RemoveEnemyChildEntity(ushort id)
        {
            EnemyChildEntity entity;
            if (childAnimState.enemyChildEntities.TryGetValue(id, out entity)) ForgetEnemyChildEntity(entity);
            childAnimState.enemyChildEntities.Remove(id);
        }

        // ---- 主机：采样与发送 ----------------------------------------------------------------------

        private void TrackHostEnemyChildAnimator(ushort id, string guid)
        {
            EnemyChildSlotTable table;
            if (!String.IsNullOrEmpty(guid) && (!childAnimState.enemyChildTables.TryGetValue(guid, out table)
                || table.paths.Length > 0 || EnemyChildTableRetry(table)))
                childAnimState.hostEnemyChildAnimatorCandidates.Add(id);
        }

        private void TickEnemyChildAnimator()
        {
            if (!hosting || !sessionStarted)
            {
                childAnimState.enemyChildQueued = 0;
                return;
            }
            int frame = Time.frameCount;
            childAnimState.enemyChildStale.Clear();
            foreach (ushort id in childAnimState.hostEnemyChildAnimatorCandidates)
            {
                EnemyState state;
                if (enemyStates.TryGetValue(id, out state))
                {
                    if (state == null || state.floor != hostFloorCounter) continue;
                    if (state.actor == null || !SampleEnemyChild(id, state.actor, state.guid, false, frame))
                        childAnimState.enemyChildStale.Add(id);
                }
                else
                {
                    AIActor actor = EnemyVfxDyingBodyFor(id);
                    if (actor == null || !SampleEnemyChild(id, actor, actor.EnemyGuid, true, frame))
                        childAnimState.enemyChildStale.Add(id);
                }
            }
            for (int i = 0; i < childAnimState.enemyChildStale.Count; i++) childAnimState.hostEnemyChildAnimatorCandidates.Remove(childAnimState.enemyChildStale[i]);
            FlushEnemyChildAnimator(frame);
            childAnimState.enemyChildStale.Clear();
            foreach (KeyValuePair<ushort, EnemyChildEntity> pair in childAnimState.enemyChildEntities)
                if (pair.Value.seenFrame != frame) childAnimState.enemyChildStale.Add(pair.Key);
            for (int i = 0; i < childAnimState.enemyChildStale.Count; i++) RemoveEnemyChildEntity(childAnimState.enemyChildStale[i]);
            ObserveEnemyChildren(frame);
            LogEnemyChildSummary();
        }

        private bool SampleEnemyChild(ushort id, AIActor actor, string guid, bool dying, int frame)
        {
            EnemyChildEntity entity = EnemyChildEntityFor(id, actor, guid);
            if (entity == null) return false;
            entity.seenFrame = frame;
            if (entity.slots.Length == 0) return EnemyChildTableRetry(entity.table);
            for (int i = 0; i < entity.slots.Length; i++)
            {
                if (!BindEnemyChildSlot(entity, i)) continue;
                EnemyChildSlot slot = entity.slots[i];
                EnemyChildAnimatorWire.Record record = new EnemyChildAnimatorWire.Record();
                string clipName;
                ReadEnemyChildSlot(slot, dying, ref record, out clipName);
                bool playing = (record.flags & EnemyChildAnimatorWire.Playing) != 0;
                tk2dSpriteAnimationClip clip = slot.animator.CurrentClip;
                // Once 可在完成回调里立刻重播，采样时 Playing 从来没变过；代次必须观察每一帧，
                // 而且跟随心跳保留，不能仅靠一条不可靠的 restart 事件。
                //
                // #369 实机（native-369j）读到的缺陷：1 帧的 Once 剪辑（GunNut_Chain 的 `blank`，
                // 1 帧 / 100 fps）播完后原生立刻 `state &= ~Playing`，完成回调又马上 Play 一次，
                // 于是 Playing 位**每帧**在 0/1 之间翻转。旧判据把 `!observedPlaying` 当成「重播」，
                // 结果每帧 observedGeneration++：主机每 16 ms 发一条同样的记录、代次涨到 255 环绕，
                // 客机收到 512 次 replay，分析器则把它记成几十次「切换」。
                // 单帧剪辑的重播没有任何可见差别，也证明不了任何东西：它播完就停、完成回调又起，
                // Playing 位每帧翻转。对这类剪辑一律不计代次；其余剪辑保持原判据
                // （`!observedPlaying` 或 Once 帧号回退都算重播），不放宽任何已有语义。
                bool singleFrame = clip != null && clip.frames != null && clip.frames.Length <= 1;
                if (playing && record.clipHash == slot.observedClipHash && !singleFrame
                    && (!slot.observedPlaying || (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once
                        && record.frame < slot.observedFrame)))
                    unchecked { slot.observedGeneration++; }
                slot.observedClipHash = record.clipHash;
                slot.observedFrame = record.frame;
                slot.observedPlaying = playing;
                record.generation = slot.observedGeneration;
                // #161：同一 clip 内的帧号**回退**（相位重置）也必须立刻发。回退不能靠内插补上：
                // 客机只有收到下一条记录才知道该回去，心跳那 15 帧里两边差的就是整段剪辑的长度。
                // 只认「同一个 `clipHash`/`clipIndex` 且新帧号小于上一次发出去的帧号」这一种，
                // 不引入任何新的节流放宽或额外的包（其余判据逐字不变）。
                bool rewound = slot.primed && record.clipHash == slot.clipHash
                    && record.clipIndex == slot.clipIndex && record.frame < slot.sentFrameIndex;
                int since = frame - slot.sentFrame;
                float elapsed = Time.unscaledTime - slot.sentAt;
                bool emissiveChanged = record.emissivePower != slot.emissivePower;
                bool emissiveReady = emissiveChanged && (elapsed <= 0f || elapsed >= EnemyChildTransformSeconds);
                bool key = !slot.primed || record.clipHash != slot.clipHash || record.clipIndex != slot.clipIndex
                    || record.flags != slot.flags || record.generation != slot.generation || record.clipFps != slot.clipFps
                    || record.height != slot.height || emissiveReady || rewound;
                bool moved = record.x != slot.x || record.y != slot.y || record.z != slot.z
                    || record.rotation != slot.rotation || record.scaleX != slot.scaleX || record.scaleY != slot.scaleY;
                bool transformReady = moved && since >= EnemyChildTransformFrames
                    && (elapsed <= 0f || elapsed >= EnemyChildTransformSeconds);
                bool heartbeatReady = since >= EnemyChildHeartbeatFrames
                    && (elapsed <= 0f || elapsed >= EnemyChildHeartbeatSeconds);
                if (!key && !transformReady && !heartbeatReady)
                    continue;
                if (childAnimState.enemyChildQueued >= EnemyChildAnimatorWire.MaxRecords) FlushEnemyChildAnimator(frame);
                if (childAnimState.enemyChildQueued >= EnemyChildAnimatorWire.MaxRecords) return true;
                childAnimState.enemyChildSeq++;
                if (childAnimState.enemyChildSeq == 0u) childAnimState.enemyChildSeq = 1u;
                record.id = id;
                record.slot = (byte)i;
                record.pathHash = entity.table.hashes[i];
                record.seq = childAnimState.enemyChildSeq;
                childAnimState.enemyChildBatch[childAnimState.enemyChildQueued] = record;
                childAnimState.enemyChildBatchSlots[childAnimState.enemyChildQueued] = slot;
                childAnimState.enemyChildBatchKey[childAnimState.enemyChildQueued] = key;
                childAnimState.enemyChildBatchClip[childAnimState.enemyChildQueued] = clipName;
                childAnimState.enemyChildQueued++;
            }
            return true;
        }

        private static void ReadEnemyChildSlot(EnemyChildSlot slot, bool dying,
            ref EnemyChildAnimatorWire.Record record, out string clipName)
        {
            clipName = null;
            byte flags = 0;
            tk2dSpriteAnimator animator = slot.animator;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            if (clip != null && clip.frames != null && clip.frames.Length > 0 && !String.IsNullOrEmpty(clip.name))
            {
                flags |= EnemyChildAnimatorWire.HasClip;
                clipName = clip.name;
                var library = animator.Library;
                tk2dSpriteAnimationClip[] clips = library != null ? library.clips : null;
                if (!ReferenceEquals(slot.lastClip, clip) || !ReferenceEquals(slot.lastClips, clips)
                    || slot.lastClipName != clipName)
                {
                    int index = clips != null ? Array.IndexOf(clips, clip) : -1;
                    slot.lastClip = clip;
                    slot.lastClips = clips;
                    slot.lastClipName = clipName;
                    slot.lastClipHash = EnemyChildAnimatorWire.HashText(clipName);
                    slot.lastClipIndex = (ushort)Mathf.Clamp(index, 0, ushort.MaxValue);
                }
                record.clipHash = slot.lastClipHash;
                record.clipIndex = slot.lastClipIndex;
                record.clipFps = animator.ClipFps;
                record.frame = (byte)Mathf.Clamp(EnemyChildPlayback.ReadFrame(animator), 0, Mathf.Min(clip.frames.Length - 1, 255));
                if (animator.enabled && animator.gameObject.activeInHierarchy && animator.Playing && !animator.Paused
                    && !(clip.frames.Length == 1 && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once))
                    flags |= EnemyChildAnimatorWire.Playing;
            }
            tk2dBaseSprite sprite = slot.sprite;
            if (slot.transform.gameObject.activeInHierarchy) flags |= EnemyChildAnimatorWire.Active;
            Renderer renderer = sprite.renderer;
            record.height = sprite.HeightOffGround;
            Material material = renderer != null ? renderer.sharedMaterial : null;
            if (material != null && material.HasProperty(EnemyChildEmissivePowerId))
            {
                record.emissivePower = material.GetFloat(EnemyChildEmissivePowerId);
                if (sprite.usesOverrideMaterial) flags |= EnemyChildAnimatorWire.EmissiveOverride;
            }
            if (renderer != null && renderer.enabled && sprite.gameObject.activeInHierarchy)
                flags |= EnemyChildAnimatorWire.Visible;
            if (sprite.FlipX) flags |= EnemyChildAnimatorWire.FlipX;
            Transform node = slot.transform;
            Vector3 position = node.localPosition;
            Vector3 scale = node.localScale;
            flags |= EnemyChildAnimatorWire.HasTransform;
            record.x = EnemyChildAnimatorWire.QuantizePosition(position.x);
            record.y = EnemyChildAnimatorWire.QuantizePosition(position.y);
            record.z = EnemyChildAnimatorWire.QuantizePosition(position.z);
            record.rotation = EnemyChildAnimatorWire.QuantizeRotation(node.localEulerAngles.z);
            record.scaleX = EnemyChildAnimatorWire.QuantizeScale(scale.x);
            record.scaleY = EnemyChildAnimatorWire.QuantizeScale(scale.y);
            if (dying) flags |= EnemyChildAnimatorWire.Dying;
            record.flags = flags;
        }

        private void FlushEnemyChildAnimator(int frame)
        {
            int count = childAnimState.enemyChildQueued;
            childAnimState.enemyChildQueued = 0;
            if (count <= 0) return;
            byte[] packet = EnemyChildAnimatorWire.Build(childAnimState.enemyChildBatch, 0, count, ProtocolRevision);
            if (packet == null || !BroadcastWorldPacket(packet))
            {
                // 组包或发送失败：不记账，下一帧按「变化」重发当前值。
                childAnimState.enemyChildSendFailed++;
                return;
            }
            childAnimState.enemyChildBatches++;
            childAnimState.enemyChildSent += count;
            bool trace = EnemyChildTraceOn();
            int ms = Environment.TickCount;
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimatorWire.Record record = childAnimState.enemyChildBatch[i];
                EnemyChildSlot slot = childAnimState.enemyChildBatchSlots[i];
                childAnimState.enemyChildBatchSlots[i] = null;
                if (slot == null) continue;
                slot.primed = true;
                slot.seq = record.seq;
                slot.sentFrame = frame;
                slot.sentAt = Time.unscaledTime;
                slot.clipFps = record.clipFps;
                slot.height = record.height;
                slot.emissivePower = record.emissivePower;
                slot.clipHash = record.clipHash;
                slot.clipIndex = record.clipIndex;
                slot.frame = record.frame;
                slot.sentFrameIndex = record.frame;
                slot.generation = record.generation;
                slot.flags = record.flags;
                slot.x = record.x;
                slot.y = record.y;
                slot.z = record.z;
                slot.rotation = record.rotation;
                slot.scaleX = record.scaleX;
                slot.scaleY = record.scaleY;
                if ((record.flags & EnemyChildAnimatorWire.Dying) != 0) childAnimState.enemyChildDyingSent++;
                bool key = childAnimState.enemyChildBatchKey[i];
                if (key) childAnimState.enemyChildKeySent++;
                if (trace)
                    EnemyChildTrace((key ? "tx" : "txframe") + " id=" + record.id + " slot=" + record.slot + " seq=" + record.seq
                        + " clip=" + EnemyVfxToken(childAnimState.enemyChildBatchClip[i]) + " frame=" + record.frame
                        + " flags=" + record.flags + " gen=" + record.generation + " ms=" + ms);
            }
        }

        // ---- 客机：接收与重放 ----------------------------------------------------------------------

        private void HandleEnemyChildAnimator(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyChildAnimatorWire.Valid(data, ProtocolRevision))
            {
                childAnimState.enemyChildRejected++;
                return;
            }
            int count = EnemyChildAnimatorWire.Count(data);
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimatorWire.Record record;
                if (!EnemyChildAnimatorWire.TryRead(data, i, out record)) continue;
                childAnimState.enemyChildReceived++;
                if (EnemyChildTraceOn())
                    EnemyChildTrace("receive id=" + record.id + " slot=" + record.slot + " seq=" + record.seq
                        + " frame=" + record.frame + " flags=" + record.flags + " gen=" + record.generation
                        + " ms=" + Environment.TickCount);
                // 收包期间副本可能刚绑定，槽位还没有应用过待定序号。
                int key = (record.id << 4) | record.slot;
                EnemyChildPending pending = null;
                bool hasPending = childAnimState.enemyChildPending.Count != 0
                    && childAnimState.enemyChildPending.TryGetValue(key, out pending)
                    && pending.record.pathHash == record.pathHash && Time.unscaledTime <= pending.expiresAt;
                if (hasPending && !EnemyChildAnimatorWire.IsNewer(record.seq, pending.record.seq))
                {
                    childAnimState.enemyChildStaleSeq++;
                    continue;
                }
                if (!ApplyEnemyChildRecord(record)) QueueEnemyChildRecord(record);
                else if (hasPending) childAnimState.enemyChildPending.Remove(key);
            }
        }

        private AIActor EnemyChildClientActor(ushort id, out string guid)
        {
            guid = null;
            EnemyState state;
            if (enemyStates.TryGetValue(id, out state) && state != null && state.actor != null)
            {
                guid = state.guid;
                return state.actor;
            }
            AIActor dying = EnemyVfxDyingBodyFor(id);
            if (dying != null) guid = dying.EnemyGuid;
            return dying;
        }

        // 返回 false = 实体还没到（排队）；其余情况（落下、过期、对不上）都算处理完。
        private bool ApplyEnemyChildRecord(EnemyChildAnimatorWire.Record record)
        {
            string guid;
            AIActor actor = EnemyChildClientActor(record.id, out guid);
            // 墓碑仍可能有死亡演出身体。两处都找不到且已退场时，重试也不会再绑定。
            if (actor == null) return IsEnemyTombstoned(record.id);
            EnemyChildEntity entity = EnemyChildEntityFor(record.id, actor, guid);
            if (entity == null) return false;
            entity.seenFrame = Time.frameCount;
            if (entity.table.excluded != null)
            {
                childAnimState.enemyChildExcludedRx++;
                return true;
            }
            if (record.slot >= entity.slots.Length || entity.table.hashes[record.slot] != record.pathHash)
            {
                childAnimState.enemyChildPathMismatch++;
                return true;
            }
            if (!BindEnemyChildSlot(entity, record.slot)) return true;
            EnemyChildSlot slot = entity.slots[record.slot];
            if (slot.primed && !EnemyChildAnimatorWire.IsNewer(record.seq, slot.seq))
            {
                childAnimState.enemyChildStaleSeq++;
                return true;
            }
            bool key = !slot.primed || record.clipHash != slot.clipHash || record.flags != slot.flags
                || record.generation != slot.generation || record.clipFps != slot.clipFps;
            string result = "keep";
            string clipName = null;
            bool trace = EnemyChildTraceOn();
            if (trace)
                EnemyChildTrace("applybefore id=" + record.id + " slot=" + record.slot + " seq=" + record.seq
                    + " priorSeq=" + slot.seq + " frame=" + record.frame + " flags=" + record.flags
                    + " actual=" + EnemyVfxToken(slot.animator.CurrentClip != null ? slot.animator.CurrentClip.name : null)
                    + " aframe=" + EnemyChildPlayback.ReadFrame(slot.animator) + " sid=" + slot.sprite.spriteId
                    + " playing=" + (slot.animator.Playing ? 1 : 0) + " paused=" + (slot.animator.Paused ? 1 : 0)
                    + " enabled=" + (slot.animator.enabled ? 1 : 0) + " active=" + (slot.animator.gameObject.activeInHierarchy ? 1 : 0)
                    + " fc=" + Time.frameCount + " ms=" + Environment.TickCount);
            try
            {
                bool active = (record.flags & EnemyChildAnimatorWire.Active) != 0;
                if (active)
                {
                    // 某些子节点或中间容器在 prefab 中停用。只开节点层级，不重新启用被副本隔离的 AI。
                    for (Transform node = slot.transform; node != null && node != actor.transform; node = node.parent)
                        if (!node.gameObject.activeSelf) node.gameObject.SetActive(true);
                }
                else if (slot.transform.gameObject.activeSelf) slot.transform.gameObject.SetActive(false);
                if ((slot.flags & EnemyChildAnimatorWire.EmissiveOverride) != 0
                    && (record.flags & EnemyChildAnimatorWire.EmissiveOverride) == 0)
                    ReleaseEnemyChildMaterial(slot);
                if ((record.flags & EnemyChildAnimatorWire.HasClip) != 0)
                    result = ApplyEnemyChildClip(slot, record, out clipName);
                else
                {
                    slot.animator.Stop();
                    slot.animator.ForceClearCurrentClip();
                    slot.animator.enabled = false;
                    result = "clear";
                }
                tk2dBaseSprite sprite = slot.sprite;
                sprite.HeightOffGround = record.height;
                if (slot.emissiveMaterial != null
                    && (sprite.renderer == null || sprite.renderer.sharedMaterial != slot.emissiveMaterial))
                    ReleaseEnemyChildMaterial(slot);
                Material material = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                bool emissiveOverride = (record.flags & EnemyChildAnimatorWire.EmissiveOverride) != 0;
                if (material != null && material.HasProperty(EnemyChildEmissivePowerId)
                    && (material.GetFloat(EnemyChildEmissivePowerId) != record.emissivePower
                        || (emissiveOverride && !sprite.usesOverrideMaterial)))
                {
                    if (slot.emissiveMaterial == null)
                    {
                        slot.originalMaterialMode = sprite.OverrideMaterialMode;
                        slot.emissiveBaseline = material;
                        slot.emissiveMaterial = new Material(material);
                        sprite.renderer.sharedMaterial = slot.emissiveMaterial;
                    }
                    if (emissiveOverride) sprite.usesOverrideMaterial = true;
                    slot.emissiveMaterial.SetFloat(EnemyChildEmissivePowerId, record.emissivePower);
                }
                bool visible = (record.flags & EnemyChildAnimatorWire.Visible) != 0;
                ApplyEnemyChildVisibility(record.id, actor, sprite.renderer, visible);
                bool flip = (record.flags & EnemyChildAnimatorWire.FlipX) != 0;
                if (sprite.FlipX != flip) sprite.FlipX = flip;
                if ((record.flags & EnemyChildAnimatorWire.HasTransform) != 0)
                {
                    Transform node = slot.transform;
                    node.localPosition = new Vector3(EnemyChildAnimatorWire.DequantizePosition(record.x),
                        EnemyChildAnimatorWire.DequantizePosition(record.y),
                        EnemyChildAnimatorWire.DequantizePosition(record.z));
                    node.localRotation = Quaternion.Euler(0f, 0f, EnemyChildAnimatorWire.DequantizeRotation(record.rotation));
                    Vector3 scale = node.localScale;
                    node.localScale = new Vector3(EnemyChildAnimatorWire.DequantizeScale(record.scaleX),
                        EnemyChildAnimatorWire.DequantizeScale(record.scaleY), scale.z);
                }
            }
            catch (Exception e)
            {
                childAnimState.enemyChildApplyErrors++;
                if (childAnimState.enemyChildApplyErrors <= 3) LogBoth("[enemy-child] apply failed: " + e);
                return true;
            }
            if (result != "unknownClip" && result != "hooksMissing") enemyChildPresentedSprites.Add(slot.sprite);
            slot.primed = true;
            slot.seq = record.seq;
            slot.clipHash = record.clipHash;
            slot.clipIndex = record.clipIndex;
            slot.frame = record.frame;
            slot.clipFps = record.clipFps;
            slot.generation = record.generation;
            slot.flags = record.flags;
            childAnimState.enemyChildApplied++;
            if (trace)
                EnemyChildTrace((key ? "rx" : "rxframe") + " id=" + record.id + " slot=" + record.slot + " seq=" + record.seq
                    + " clip=" + EnemyVfxToken(clipName) + " frame=" + record.frame + " flags=" + record.flags
                    + " result=" + result + " gen=" + record.generation
                    + " actual=" + EnemyVfxToken(slot.animator.CurrentClip != null ? slot.animator.CurrentClip.name : null)
                    + " aframe=" + EnemyChildPlayback.ReadFrame(slot.animator) + " sid=" + slot.sprite.spriteId
                    + " play=" + (slot.animator.Playing && !slot.animator.Paused ? 1 : 0)
                    + " playing=" + (slot.animator.Playing ? 1 : 0) + " paused=" + (slot.animator.Paused ? 1 : 0)
                    + " enabled=" + (slot.animator.enabled ? 1 : 0) + " active=" + (slot.animator.gameObject.activeInHierarchy ? 1 : 0)
                    + " fc=" + Time.frameCount + " ms=" + Environment.TickCount);
            return true;
        }

        private string ApplyEnemyChildClip(EnemyChildSlot slot, EnemyChildAnimatorWire.Record record, out string clipName)
        {
            clipName = null;
            tk2dSpriteAnimator animator = slot.animator;
            tk2dSpriteAnimationClip clip = EnemyChildClipFor(animator, record.clipHash, record.clipIndex);
            if (clip == null)
            {
                childAnimState.enemyChildUnknownClip++;
                return "unknownClip";
            }
            clipName = clip.name;
            if (!enemyChildHooksReady)
            {
                childAnimState.enemyChildApplyErrors++;
                return "hooksMissing";
            }
            int targetFrame = Math.Min((int)record.frame, clip.frames.Length - 1);
            string result = EnemyChildPlayback.Apply(animator, clip, targetFrame,
                (record.flags & EnemyChildAnimatorWire.Playing) != 0,
                slot.primed && record.generation != slot.generation, ref slot.nudgeAt, Time.unscaledTime);
            if (animator.ClipFps != record.clipFps && record.clipFps > 0f && record.clipFps <= 0.001f
                && EnemyChildPlayback.ReadFrame(animator) != targetFrame)
                EnemyChildPlayback.Seek(animator, targetFrame, true);
            animator.ClipFps = record.clipFps;
            if (result == "play" || result == "replay") childAnimState.enemyChildPlayed++;
            if (result == "nudge") childAnimState.enemyChildNudged++;
            return result;
        }

        private static tk2dSpriteAnimationClip EnemyChildClipFor(tk2dSpriteAnimator animator, uint hash, ushort index)
        {
            if (animator == null || animator.Library == null || animator.Library.clips == null) return null;
            tk2dSpriteAnimationClip[] clips = animator.Library.clips;
            if (index < clips.Length && clips[index] != null && clips[index].name != null
                && EnemyChildAnimatorWire.HashText(clips[index].name) == hash
                && clips[index].frames != null && clips[index].frames.Length > 0) return clips[index];
            for (int i = 0; i < clips.Length; i++)
            {
                tk2dSpriteAnimationClip clip = clips[i];
                if (clip == null || clip.name == null || clip.frames == null || clip.frames.Length == 0) continue;
                if (EnemyChildAnimatorWire.HashText(clip.name) == hash) return clip;
            }
            return null;
        }

        private void QueueEnemyChildRecord(EnemyChildAnimatorWire.Record record)
        {
            int key = (record.id << 4) | record.slot;
            float now = Time.unscaledTime;
            EnemyChildPending pending;
            if (childAnimState.enemyChildPending.TryGetValue(key, out pending))
            {
                if (EnemyChildAnimatorWire.IsNewer(record.seq, pending.record.seq))
                {
                    // 收包可能先于本帧清理。复用已过期的槽位时，旧记录到期，新记录重新入队。
                    if (now > pending.expiresAt)
                    {
                        childAnimState.enemyChildPendingExpired++;
                        childAnimState.enemyChildQueuedPending++;
                    }
                    pending.record = record;
                    pending.expiresAt = now + EnemyChildPendingSeconds;
                }
                return;
            }
            if (childAnimState.enemyChildPending.Count >= EnemyChildPendingMax)
            {
                // 满表时只借用一个过期槽位，其他记录仍由 Tick 重放。
                int expiredKey = -1;
                foreach (KeyValuePair<int, EnemyChildPending> pair in childAnimState.enemyChildPending)
                {
                    if (now <= pair.Value.expiresAt) continue;
                    expiredKey = pair.Key;
                    pending = pair.Value;
                    break;
                }
                if (expiredKey < 0)
                {
                    childAnimState.enemyChildPendingOverflow++;
                    return;
                }
                childAnimState.enemyChildPending.Remove(expiredKey);
                childAnimState.enemyChildPendingExpired++;
            }
            else pending = new EnemyChildPending();
            pending.record = record;
            pending.expiresAt = now + EnemyChildPendingSeconds;
            childAnimState.enemyChildPending[key] = pending;
            childAnimState.enemyChildQueuedPending++;
        }

        private void TickEnemyChildAnimatorClient()
        {
            if (childAnimState.enemyChildPending.Count > 0)
            {
                float now = Time.unscaledTime;
                childAnimState.enemyChildPendingKeys.Clear();
                foreach (KeyValuePair<int, EnemyChildPending> pair in childAnimState.enemyChildPending) childAnimState.enemyChildPendingKeys.Add(pair.Key);
                for (int i = 0; i < childAnimState.enemyChildPendingKeys.Count; i++)
                {
                    int key = childAnimState.enemyChildPendingKeys[i];
                    EnemyChildPending pending = childAnimState.enemyChildPending[key];
                    if (now > pending.expiresAt)
                    {
                        childAnimState.enemyChildPendingExpired++;
                        childAnimState.enemyChildPending.Remove(key);
                        continue;
                    }
                    if (ApplyEnemyChildRecord(pending.record)) childAnimState.enemyChildPending.Remove(key);
                }
            }
            int frame = Time.frameCount;
            childAnimState.enemyChildStale.Clear();
            foreach (KeyValuePair<ushort, EnemyChildEntity> pair in childAnimState.enemyChildEntities)
            {
                string guid;
                AIActor actor = EnemyChildClientActor(pair.Key, out guid);
                if (actor == null || !ReferenceEquals(actor, pair.Value.actor)) childAnimState.enemyChildStale.Add(pair.Key);
            }
            for (int i = 0; i < childAnimState.enemyChildStale.Count; i++) RemoveEnemyChildEntity(childAnimState.enemyChildStale[i]);
            ObserveEnemyChildren(frame);
            LogEnemyChildSummary();
        }

        private void ClearEnemyChildAnimator()
        {
            foreach (EnemyChildEntity entity in childAnimState.enemyChildEntities.Values) ForgetEnemyChildEntity(entity);
            childAnimState.enemyChildEntities.Clear();
            childAnimState.hostEnemyChildAnimatorCandidates.Clear();
            childAnimState.enemyChildReplicaAnimators.Clear();
            enemyChildPresentedSprites.Clear();
            childAnimState.enemyChildTables.Clear();
            childAnimState.enemyChildPending.Clear();
            childAnimState.enemyChildQueued = 0;
            for (int i = 0; i < childAnimState.enemyChildBatchSlots.Length; i++) childAnimState.enemyChildBatchSlots[i] = null;
        }

        // ---- 证据（只读；ETGM_ENEMY_CHILD_TRACE=1 时才输出） ----------------------------------------

        // 两端各自每 6 帧读一次实况：每个联网敌人（含死亡表里的身体）的子动画器当前 clip/帧/播放/可见/贴图，
        // 以及带动画器的影子（槽位记作 S；影子由 0x10 的影子字段贴图，客机只比贴图 id）。与通道发了什么无关。
        private void ObserveEnemyChildren(int frame)
        {
            if (!EnemyChildTraceOn() || frame < childAnimState.enemyChildObserveAt) return;
            if (enemyChildObserveFrames == 0)
            {
                int requested;
                enemyChildObserveFrames = Int32.TryParse(Environment.GetEnvironmentVariable("ETGM_ENEMY_CHILD_OBSERVE_FRAMES"),
                    out requested) && requested >= 1 && requested <= 60 ? requested : 6;
            }
            childAnimState.enemyChildObserveAt = frame + enemyChildObserveFrames;
            int ms = Environment.TickCount;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null || pair.Key < 0 || pair.Key > ushort.MaxValue) continue;
                ObserveEnemyChild((ushort)pair.Key, state.actor, state.guid, ms);
            }
            float now = BraveTime.ScaledTimeSinceStartup;
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
            {
                if (pair.Value == null || pair.Value.actor == null || now > pair.Value.until) continue;
                if (enemyStates.ContainsKey(pair.Key)) continue;
                ObserveEnemyChild(pair.Key, pair.Value.actor, pair.Value.actor.EnemyGuid, ms);
            }
        }

        private void ObserveEnemyChild(ushort id, AIActor actor, string guid, int ms)
        {
            EnemyChildEntity entity = EnemyChildEntityFor(id, actor, guid);
            if (entity == null) return;
            if (entity.table.excluded == null)
                for (int i = 0; i < entity.slots.Length; i++)
                {
                    if (!BindEnemyChildSlot(entity, i)) continue;
                    EnemyChildSlot slot = entity.slots[i];
                    EnemyChildObserveLine(id, entity.table.guid, i.ToString(), slot.animator, slot.sprite, ms,
                        IsClient ? slot.generation : slot.observedGeneration, slot.seq);
                }
            if (entity.shadowSprite == null && actor.ShadowObject != null)
            {
                entity.shadowSprite = actor.ShadowObject.GetComponent<tk2dBaseSprite>();
                entity.shadowAnimator = actor.ShadowObject.GetComponent<tk2dSpriteAnimator>();
            }
            bool shadowIsSlot = false;
            for (int i = 0; i < entity.slots.Length; i++)
                if (entity.slots[i].sprite == entity.shadowSprite) { shadowIsSlot = true; break; }
            if (!shadowIsSlot && entity.shadowSprite != null && entity.shadowAnimator != null)
                EnemyChildObserveLine(id, entity.table.guid, "S", entity.shadowAnimator, entity.shadowSprite, ms);
        }

        private void EnemyChildObserveLine(ushort id, string guid, string slot, tk2dSpriteAnimator animator,
            tk2dBaseSprite sprite, int ms, byte generation = 0, uint seq = 0)
        {
            if (animator == null || sprite == null) return;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            if (clip != null && clip.frames != null && childAnimState.enemyChildClipInfo.Add(guid + "/" + slot + "/" + clip.name))
            {
                string sids = "";
                for (int f = 0; f < clip.frames.Length && f < 64; f++)
                    sids += (f == 0 ? "" : ",") + (clip.frames[f] != null ? clip.frames[f].spriteId : -1);
                EnemyChildTrace("clipinfo guid=" + EnemyChildGuidTag(guid) + " slot=" + slot
                    + " clip=" + EnemyVfxToken(clip.name) + " frames=" + clip.frames.Length
                    + " fps=" + EnemyVfxNumber(clip.fps) + " wrap=" + clip.wrapMode
                    + " loopStart=" + clip.loopStart + " sids=" + sids + " seq=" + seq + " ms=" + ms);
            }
            Renderer renderer = sprite.renderer;
            bool visible = renderer != null && renderer.enabled && sprite.gameObject.activeInHierarchy;
            EnemyChildTrace("obs id=" + id + " slot=" + slot
                + " clip=" + EnemyVfxToken(clip != null ? clip.name : null)
                + " frame=" + EnemyChildPlayback.ReadFrame(animator)
                + " play=" + (animator.Playing && !animator.Paused ? 1 : 0)
                + " playing=" + (animator.Playing ? 1 : 0) + " paused=" + (animator.Paused ? 1 : 0)
                + " enabled=" + (animator.enabled ? 1 : 0) + " active=" + (animator.gameObject.activeInHierarchy ? 1 : 0)
                + " seq=" + seq + " seqRole=" + (slot == "S" ? "none" : IsClient ? "processed" : "sent")
                + " fc=" + Time.frameCount
                + " vis=" + (visible ? 1 : 0) + " flip=" + (sprite.FlipX ? 1 : 0)
                + " sid=" + sprite.spriteId + " gen=" + generation + " ms=" + ms);
        }

        private void LogEnemyChildSummary()
        {
            if (Time.unscaledTime < childAnimState.enemyChildSummaryAt) return;
            childAnimState.enemyChildSummaryAt = Time.unscaledTime + EnemyChildSummarySeconds;
            string summary = IsClient
                ? "client rx=" + childAnimState.enemyChildReceived + " applied=" + childAnimState.enemyChildApplied + " played=" + childAnimState.enemyChildPlayed
                    + " nudged=" + childAnimState.enemyChildNudged + " stale=" + childAnimState.enemyChildStaleSeq + " queued=" + childAnimState.enemyChildQueuedPending
                    + " pending=" + childAnimState.enemyChildPending.Count + " expired=" + childAnimState.enemyChildPendingExpired
                    + " overflow=" + childAnimState.enemyChildPendingOverflow + " rejected=" + childAnimState.enemyChildRejected
                    + " pathMismatch=" + childAnimState.enemyChildPathMismatch + " unknownClip=" + childAnimState.enemyChildUnknownClip
                    + " excluded=" + childAnimState.enemyChildExcludedRx + " bindFailed=" + childAnimState.enemyChildBindFailed
                    + " errors=" + childAnimState.enemyChildApplyErrors + " entities=" + childAnimState.enemyChildEntities.Count
                : "host sent=" + childAnimState.enemyChildSent + " key=" + childAnimState.enemyChildKeySent + " dying=" + childAnimState.enemyChildDyingSent
                    + " batches=" + childAnimState.enemyChildBatches + " sendFailed=" + childAnimState.enemyChildSendFailed
                    + " tables=" + childAnimState.enemyChildTablesBuilt + " slots=" + childAnimState.enemyChildSlotsTotal
                    + " bindFailed=" + childAnimState.enemyChildBindFailed + " entities=" + childAnimState.enemyChildEntities.Count;
            if (summary == childAnimState.enemyChildLastSummary) return;
            childAnimState.enemyChildLastSummary = summary;
            LogBoth("[enemy-child] " + summary);
        }

        private static bool EnemyChildTraceOn()
        {
            if (enemyChildTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_ENEMY_CHILD_TRACE"); }
                catch (Exception) { value = null; }
                enemyChildTraceMode = value == "1" ? 1 : 0;
            }
            return enemyChildTraceMode == 1;
        }

        private void EnemyChildTrace(string line)
        {
            LogBoth("[enemy-child] " + line);
        }

        private static string EnemyChildGuidTag(string guid)
        {
            return String.IsNullOrEmpty(guid) ? "-" : guid.Length > 8 ? guid.Substring(0, 8) : guid;
        }
    }
}
