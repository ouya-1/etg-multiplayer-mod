using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NetworkEnemyReplica : MonoBehaviour
    {
        public bool engaged;
        internal ushort wireId;
        internal ReplicaRootPlayback rootPlayback;

        private void OnDestroy()
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null) plugin.ClearReplicaTargetRooms();
            if (rootPlayback != null) rootPlayback.Restore();
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static bool IsNetworkEnemyReplica(Component component)
        {
            if (component == null) return false;
            for (Transform owner = component.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NetworkEnemyReplica>() != null) return true;
            return false;
        }

        private void InstallEnemyReplicaLifecycleHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "GetDeltaTime"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaRootDeltaTimePrefix"));
            harmony.Patch(AccessTools.Method(typeof(BossStatueDeathController), "OnDestroy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(DraGunController), "BlockPitTiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDragunPitPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HostDragunPitTilesPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MegalichIntroDoer), "BlockPitTiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaMegalichPitPrefix"));
            foreach (string method in new string[] { "ForceDeath", "HandleRewards" })
                harmony.Patch(AccessTools.Method(typeof(AIActor), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDeathAuthorityPrefix"));

            // Frozen replicas move in these passes, possibly between two queries in one Unity frame.
            foreach (string method in new string[] { "TickEnemyGhosts", "ApplyPendingEnemyPoseAfterSpawn", "HandleEnemyRemove" })
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeginReplicaMovement"),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EndReplicaMovement"));
        }

        private int replicaMovementDepth;

        private Dungeonator.RoomHandler replicaAimRoom;
        private readonly List<AIActor> ownedAimTargets = new List<AIActor>();
        private readonly List<AIActor> candidateAimTargets = new List<AIActor>();

        private void RefreshReplicaAimTargets(PlayerController player)
        {
            BraveInput input;
            Dungeonator.RoomHandler room = player != null && TryGetBraveInput(player, out input) && !input.IsKeyboardAndMouse()
                ? player.CurrentRoom : null;
            if (room != replicaAimRoom)
            {
                foreach (AIActor actor in ownedAimTargets) replicaAimRoom.DeregisterAutoAimTarget(actor);
                ownedAimTargets.Clear();
                replicaAimRoom = room;
            }
            if (room == null) return;
            PlayerReplicaRoomTargets(room, candidateAimTargets);
            for (int index = ownedAimTargets.Count - 1; index >= 0; index--)
            {
                AIActor actor = ownedAimTargets[index];
                if (candidateAimTargets.Contains(actor) && enemyStatesByActor[actor].visible) continue;
                room.DeregisterAutoAimTarget(actor);
                ownedAimTargets.RemoveAt(index);
            }
            foreach (AIActor actor in candidateAimTargets)
            {
                if (!enemyStatesByActor[actor].visible || room.GetAutoAimTargets().Contains(actor)) continue;
                room.RegisterAutoAimTarget(actor);
                ownedAimTargets.Add(actor);
            }
            candidateAimTargets.Clear();
        }

        private static void BeginReplicaMovement(EtgMultiplayerPlugin __instance)
        {
            __instance.replicaMovementDepth++;
        }

        private static void EndReplicaMovement(EtgMultiplayerPlugin __instance)
        {
            __instance.replicaMovementDepth--;
            __instance.InvalidateReplicaTargetFrame();
        }

        public static bool ReplicaRootDeltaTimePrefix(tk2dSpriteAnimator __instance, ref float __result)
        {
            return !ReplicaRootPlayback.TryGetDeltaTime(__instance, out __result);
        }

        public static bool ReplicaDeathAuthorityPrefix(AIActor __instance)
        {
            // Native death shows finish through HealthHaver, but display clones must not
            // re-enter enemy rewards, floor clearing or duplicate corpse presentation.
            return !IsNetworkEnemyReplica(__instance);
        }

        public static bool ReplicaDragunPitPrefix(DraGunController __instance)
        {
            // The display clone never owns dungeon pit flags; retain all other OnDestroy cleanup.
            return !IsNetworkEnemyReplica(__instance);
        }

        public static bool ReplicaMegalichPitPrefix(MegalichIntroDoer __instance)
        {
            if (__instance == null || IsNetworkEnemyReplica(__instance)) return false;
            if (__instance.aiActor == null || __instance.aiActor.ParentRoom == null
                || __instance.aiActor.ParentRoom.area == null) return false;
            if (!GameManager.HasInstance || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data == null) return false;
            return true;
        }

        public static void HostDragunPitTilesPostfix(DraGunController __instance, bool value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting || __instance == null) return;
            if (value)
            {
                if (__instance.aiActor != null && __instance.aiActor.ParentRoom != null)
                {
                    plugin.bossRoomViewLease.BlockPitTiles(__instance.aiActor.ParentRoom.area.basePosition);
                }
            }
            else plugin.bossRoomViewLease.UnblockPitTiles();
        }

        public static GameObject ReplicaStatueDestroyTarget(BossStatueDeathController owner)
        {
            Transform parent = owner.transform.parent;
            if (parent == null && IsNetworkEnemyReplica(owner)) return null;
            return parent.gameObject;
        }

        public static IEnumerable<CodeInstruction> ReplicaStatueDestroyTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo transform = AccessTools.PropertyGetter(typeof(BraveBehaviour), "transform");
            MethodInfo parent = AccessTools.PropertyGetter(typeof(Transform), "parent");
            MethodInfo gameObject = AccessTools.PropertyGetter(typeof(Component), "gameObject");
            MethodInfo target = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTarget");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            int matches = 0;
            for (int i = 1; i + 2 < instructions.Count; i++)
            {
                if (instructions[i - 1].opcode != OpCodes.Ldarg_0
                    || !Equals(instructions[i].operand, transform)
                    || !Equals(instructions[i + 1].operand, parent)
                    || !Equals(instructions[i + 2].operand, gameObject)) continue;
                for (int j = i; j <= i + 2; j++)
                    if (instructions[j].labels.Count != 0 || instructions[j].blocks.Count != 0)
                        throw new InvalidOperationException("Unexpected replica statue destroy branch.");
                instructions[i].opcode = OpCodes.Call;
                instructions[i].operand = target;
                instructions[i + 1].opcode = instructions[i + 2].opcode = OpCodes.Nop;
                instructions[i + 1].operand = instructions[i + 2].operand = null;
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException("Unexpected replica statue destroy IL.");
            return instructions;
        }

        private const float EnemyFormSendInterval = 0.1f;
        // 变化即时的不可靠快照每秒重发当前值，兼作丢失/实体尚未到达时的正常恢复。
        private const float EnemyFormRefreshInterval = 1f;

        private const string DisplacerBeastGuid = "45192ff6d6cb43ed8f1a874ab6bef316";
        private const string DisplacerOutlineKeyword = "EXCLUDE_INTERIOR";

        private sealed class EnemyFormState
        {
            public readonly List<EnemyFormWire.Record> Batch = new List<EnemyFormWire.Record>();
            public readonly Dictionary<int, EnemyFormWire.Record> LastSent = new Dictionary<int, EnemyFormWire.Record>();
            public readonly Dictionary<int, byte> SeqSeen = new Dictionary<int, byte>();
            public readonly EnemyFormPendingCore Pending = new EnemyFormPendingCore();
            public readonly List<int> ScratchIds = new List<int>();
            public readonly HashSet<int> Skipped = new HashSet<int>();
            public readonly Dictionary<int, Material> DisplacerOutlineMaterials = new Dictionary<int, Material>();
            public float NextAt;
            public float RefreshAt;
            public long Sent, Received, Applied, Unknown, Invalid;
            public int TraceLines;

            public long LoggedRecv = -1, LoggedApplied = -1;
            public int ClientLogFrame;
        }

        private readonly EnemyFormState enemyFormState = new EnemyFormState();
        private readonly EnemyFormDiagnosticBudgetCore enemyFormDiagnosticBudget = new EnemyFormDiagnosticBudgetCore();
        private sealed class EnemyFormDiagnosticBudgetCore
        {
            private int enemyFormLogLines;

            internal bool TryTakeApplyFailure()
            {
                if (enemyFormLogLines >= 8) return false;
                enemyFormLogLines++;
                return true;
            }

            internal bool TryTakeSummary(EnemyFormState traffic)
            {
                if (enemyFormLogLines >= 16) return false;
                if (traffic.Sent == 0 && traffic.Received == 0) return false;
                enemyFormLogLines++;
                return true;
            }
        }
        // #371 逐项判据的只读证据出口：`ETGM_ENEMY_FORM_TRACE=1` 时按记录打一行
        // 「谁 / 哪个适配器 / 哪个状态 / 哪些标志 / seq / 同机毫秒」。默认关闭，不改变发送与接收行为；
        // 主机的行是「提交给编码器的采样事实」，客机的行是「这一条真正被应用之后的状态」。
        private static int enemyFormTraceMode = -1;

        private static bool EnemyFormTraceAll()
        {
            if (enemyFormTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_ENEMY_FORM_TRACE"); }
                catch (Exception) { value = null; }
                enemyFormTraceMode = value == "1" ? 1 : 0;
            }
            return enemyFormTraceMode == 1;
        }

        private void EnemyFormTrace(string line)
        {
            enemyFormState.TraceLines++;
            LogBoth("[enemy-form] " + line);
        }

        // ---- 主机：低频采样，状态/标志真正变化时才发 ----------------------------------------------

        private void TickEnemyForm()
        {
            if (!hosting || !sessionStarted) return;
            float now = Time.unscaledTime;
            if (now < enemyFormState.NextAt) return;
            enemyFormState.NextAt = now + EnemyFormSendInterval;
            bool refresh = now >= enemyFormState.RefreshAt;
            if (refresh) enemyFormState.RefreshAt = now + EnemyFormRefreshInterval;
            enemyFormState.Batch.Clear();
            enemyFormState.ScratchIds.Clear();
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates) enemyFormState.ScratchIds.Add(kv.Key);
            for (int i = 0; i < enemyFormState.ScratchIds.Count; i++)
            {
                int id = enemyFormState.ScratchIds[i];
                EnemyState state;
                if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null) continue;
                byte adapter, formState, flags, shadowAlpha = 0;
                if (state.guid == DisplacerBeastGuid)
                {
                    adapter = EnemyFormWire.AdapterDisplacer;
                    EnemyFormReplication.ReadDisplacerVisual(state.actor, out formState, out flags, out shadowAlpha);
                    state.displacerImage = (flags & EnemyFormWire.FlagDisplacerImage) != 0;
                }
                else if (!EnemyFormReplication.ReadEnemyForm(state.actor, ref state.formActor, ref state.formAdapter, ref state.formSource, out adapter, out formState, out flags))
                {
                    if (EnemyFormTraceAll() && enemyFormState.Skipped.Add(id))
                        EnemyFormTrace("skip id=" + id + " guid=" + EnemyFormGuid(state.actor)
                            + " reason=" + EnemyFormReplication.EnemyFormSkipReason(state.actor) + " tc=" + EnemyFormClock());
                    continue;
                }
                if (!EnemyFormWire.StateKnown(adapter, formState))
                {
                    if (EnemyFormTraceAll() && enemyFormState.Skipped.Add(id))
                        EnemyFormTrace("skip id=" + id + " guid=" + EnemyFormGuid(state.actor)
                            + " reason=state-unknown adapter=" + adapter + " state=" + formState
                            + " tc=" + EnemyFormClock());
                    continue;
                }
                EnemyFormWire.Record last;
                bool hadLast = enemyFormState.LastSent.TryGetValue(id, out last);
                EnemyFormWire.Record record;
                if (!EnemyFormReplication.TryRecord(id, adapter, formState, flags, shadowAlpha, refresh, hadLast, last, out record)) continue;
                enemyFormState.LastSent[id] = record;
                if (EnemyFormTraceAll() || (verboseLogs && enemyFormState.TraceLines < 512))
                    EnemyFormTrace("tx id=" + id + " guid=" + EnemyFormGuid(state.actor)
                        + " adapter=" + EnemyFormWire.AdapterName(adapter) + "(" + adapter + ")"
                        + " state=" + formState + " flags=" + flags + " seq=" + record.seq + " tc=" + EnemyFormClock());
                enemyFormState.Batch.Add(record);
                if (EnemyFormReplication.BatchReady(enemyFormState.Batch.Count)) FlushEnemyForm();
            }
            FlushEnemyForm();
        }

        private void FlushEnemyForm()
        {
            if (enemyFormState.Batch.Count == 0) return;
            int queued = enemyFormState.Batch.Count;
            IList<EnemyFormWire.Record> snapshot = enemyFormState.Batch;
            if (queued > EnemyFormWire.MaxRecords) snapshot = enemyFormState.Batch.ToArray();
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyFormWire.MaxRecords, queued - start);
                byte[] packet = EnemyFormWire.BuildBatch(ProtocolRevision, snapshot, start, count);
                if (packet == null) { start++; continue; }
                if (!BroadcastWorldPacket(packet)) break;
                enemyFormState.Sent += count;
                start += count;
            }
            enemyFormState.Batch.Clear();
        }

        // ---- 客机 ------------------------------------------------------------------------------

        private void HandleEnemyForm(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyFormWire.Valid(data, ProtocolRevision)) { enemyFormState.Invalid++; return; }
            int count = data[5];
            for (int i = 0; i < count; i++)
            {
                EnemyFormWire.Record record;
                if (!EnemyFormWire.TryRead(data, i, out record)) { enemyFormState.Invalid++; continue; }
                enemyFormState.Received++;
                if (!EnemyFormWire.StateKnown(record.adapter, record.state)) { enemyFormState.Unknown++; continue; }
                EnemyState state;
                if (!enemyStates.TryGetValue(record.id, out state) || state == null || state.actor == null)
                {
                    if (!enemyFormState.Pending.Put(record, Time.unscaledTime)) enemyFormState.Unknown++;
                    continue;
                }
                byte previous;
                if (enemyFormState.SeqSeen.TryGetValue(record.id, out previous))
                {
                    if (!EnemyFormReplication.AcceptSequence(record.seq, previous)) continue;
                }
                ApplyEnemyForm(state, record);
            }
        }

        private void ApplyPendingEnemyForm(int id)
        {
            EnemyFormWire.Record record;
            if (!enemyFormState.Pending.TryTake(id, out record)) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null) return;
            ApplyEnemyForm(state, record);
        }

        private void ApplyEnemyForm(EnemyState enemy, EnemyFormWire.Record record)
        {
            AIActor actor = enemy.actor;
            if (actor == null || actor.gameObject == null) return;
            try
            {
                if (record.adapter == EnemyFormWire.AdapterDisplacer)
                {
                    ApplyDisplacerVisual(actor, record);
                    EnemyState state;
                    if (enemyStates.TryGetValue(record.id, out state) && state != null)
                        state.displacerImage = (record.flags & EnemyFormWire.FlagDisplacerImage) != 0;
                }
                else
                {
                    bool hidden = (record.flags & EnemyFormWire.FlagHidden) != 0;
                    bool collides = (record.flags & EnemyFormWire.FlagNoCollision) == 0;
                    if (actor.IsGone != hidden) actor.IsGone = hidden;
                    if (actor.specRigidbody != null && actor.specRigidbody.CollideWithOthers != collides)
                        actor.specRigidbody.CollideWithOthers = collides;
                    ApplyKeybulletFade(actor, record.adapter, record.state);
                    if (record.adapter == EnemyFormWire.AdapterShelleton && (record.flags & EnemyFormWire.FlagShelletonHitboxes) != 0)
                    {
                        var boxes = actor.specRigidbody.PixelColliders;
                        boxes[1].Enabled = (record.flags & EnemyFormWire.FlagShelletonBody) != 0;
                        boxes[2].Enabled = (record.flags & EnemyFormWire.FlagShelletonSkull) != 0;
                    }
                    else if (record.adapter == EnemyFormWire.AdapterWizardSpin)
                    {
                        enemy.wizardSpinPhase = record.state;
                        enemy.wizardSpinCharmed = (record.flags & EnemyFormWire.FlagWizardCharmed) != 0;
                        TrackClientGunjurerSpin(record.id, enemy);
                    }
                }
                enemyFormState.Applied++;
                enemyFormState.SeqSeen[record.id] = record.seq;
                if (EnemyFormTraceAll() || (verboseLogs && enemyFormState.TraceLines < 512))
                    EnemyFormTrace("rx id=" + record.id + " guid=" + EnemyFormGuid(actor)
                        + " adapter=" + EnemyFormWire.AdapterName(record.adapter) + "(" + record.adapter + ")"
                        + " state=" + record.state + " flags=" + record.flags + " seq=" + record.seq
                        + " gone=" + (actor.IsGone ? 1 : 0)
                        + " collides=" + (actor.specRigidbody != null && actor.specRigidbody.CollideWithOthers ? 1 : 0)
                        + " tc=" + EnemyFormClock());
            }
            catch (Exception error)
            {
                enemyFormState.Invalid++;
                if (enemyFormDiagnosticBudget.TryTakeApplyFailure())
                {
                    LogBoth("enemy form apply failed id=" + record.id + " " + error.Message);
                }
            }
        }

        private const string KeybulletBlendShader = "Brave/LitBlendUber";
        private static readonly int KeybulletVertexColor = Shader.PropertyToID("_VertexColor");

        // 客机侧为每一具正在「消失中」的副本记的原材质，退回到非消失态时换回去。
        internal sealed class KeybulletFade
        {
            public Shader originalShader;
            public Material originalMaterial;
            public bool applied;
            public float originalAlpha = 1f;
            public float lastWrittenAlpha;
            public tk2dSprite shadow;
            public float originalShadowAlpha = 1f;
            public float lastWrittenShadowAlpha = 1f;
            // 本分支动过 `usesOverrideMaterial` 前的值；只在正常退回时恢复。
            public bool originalUsesOverride;
            // 原生抬高 `HeightOffGround = 1f` 在 `!IsBlackPhantom` 守卫之外：黑幻影也要抬。
            // 抬之前那一具自己的高度单独记，`heightRaised` 保证只存一次、只在真抬过时恢复。
            public bool heightRaised;
            public float originalHeight;
            // 副本从产品表里消失后还要再看几拍才把这条记录丢掉（同一帧里 `obj=` 仍可能被采到）。
            public int misses;
            // 建记录时那一具本身。Unity 的 `GetInstanceID()` 会在对象销毁后被新对象复用：
            // 只看 id 的话，旧记录会被「新副本拿到同一 id」判成还活着。按引用比，不复用判断。
            public AIActor actor;
        }

        private readonly KeybulletFadePresentation keybulletFadePresentation =
            new KeybulletFadePresentation(KeybulletBlendShader, KeybulletVertexColor);

        private readonly System.Collections.Generic.Dictionary<int, KeybulletFade> keybulletFades =
            new System.Collections.Generic.Dictionary<int, KeybulletFade>();

        // `record.state == 3` 就是 `KeybulletFleeBehavior.State.Disappearing`（线上契约见
        // `EnemyFormWire.AdapterKeybullet`）。其余状态一律视为「不在消失中」。
        private void ApplyKeybulletFade(AIActor actor, byte adapter, byte state)
        {
            if (actor == null || actor.sprite == null || actor.sprite.renderer == null) return;
            int id = 0;
            try { id = actor.GetInstanceID(); } catch (Exception) { return; }
            bool disappearing = adapter == EnemyFormWire.AdapterKeybullet && state == 3;
            KeybulletFade fade;
            if (!keybulletFades.TryGetValue(id, out fade) || fade == null || !ReferenceEquals(fade.actor, actor))
            {
                if (!disappearing) return;
                // id 已被另一具复用：旧记录（连同它记着的原材质）对新副本没有意义，换一条新的。
                fade = new KeybulletFade();
                fade.actor = actor;
                keybulletFades[id] = fade;
            }
            try
            {
                keybulletFadePresentation.Apply(actor, disappearing, fade);
            }
            catch (Exception error)
            {
                if (enemyFormDiagnosticBudget.TryTakeApplyFailure())
                {
                    LogBoth("keybullet fade apply failed id=" + id + " " + error.GetType().Name + ":" + error.Message);
                }
            }
        }

        // 每帧推进淡出（`ApplyEnemyForm` 只在收到记录时跑一次；alpha 是连续的），顺手回收已经不在
        // 产品表里的条目。
        //
        // 存活判定用**引用**而不是实例 id：Unity 的 `GetInstanceID()` 会在对象销毁后被新对象复用，
        // 只看 id 会把旧记录判成还活着、进而把这套淡出施加到一具无关的新副本上（核验 R-B 提过）。
        private void TickKeybulletFades()
        {
            if (keybulletFades.Count == 0) return;
            // 现存副本先收成一张 id→actor 表：回收是每条记录每帧判一次，逐条遍历 `enemyStates`
            // 会变成 O(记录数 × 敌人数)。
            keybulletFadeActor.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                int liveId = 0;
                try { liveId = state.actor.GetInstanceID(); }
                catch (Exception) { continue; }
                keybulletFadeActor[liveId] = state.actor;
            }
            keybulletFadeScratch.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, KeybulletFade> pair in keybulletFades)
                keybulletFadeScratch.Add(pair.Key);
            for (int i = 0; i < keybulletFadeScratch.Count; i++)
            {
                int id = keybulletFadeScratch[i];
                KeybulletFade fade = keybulletFades[id];
                if (fade == null) continue;
                AIActor live = null;
                keybulletFadeActor.TryGetValue(id, out live);
                if (live == null || !ReferenceEquals(live, fade.actor))
                {
                    // 副本已经不在产品表里（或者这个 id 已经被另一具拿走）：连续两拍如此才丢掉
                    // （同一帧里 `obj=` 仍可能被采到；换层时也可能有一拍的空窗）。
                    if (++fade.misses >= 2) keybulletFades.Remove(id);
                    continue;
                }
                fade.misses = 0;
                if (!fade.applied) continue;
                ApplyKeybulletFade(live, EnemyFormWire.AdapterKeybullet, (byte)3);
            }
        }

        private readonly System.Collections.Generic.Dictionary<int, AIActor> keybulletFadeActor =
            new System.Collections.Generic.Dictionary<int, AIActor>();

        private readonly System.Collections.Generic.List<int> keybulletFadeScratch =
            new System.Collections.Generic.List<int>();

        private void ClearKeybulletFades()
        {
            keybulletFades.Clear();
            keybulletFadeScratch.Clear();
            keybulletFadeActor.Clear();
        }

        private void ApplyDisplacerVisual(AIActor actor, EnemyFormWire.Record record)
        {
            tk2dBaseSprite sprite = actor.sprite;
            Material body = sprite.renderer.material;
            float fade = record.state * (1.5f / 255f);
            if (body.GetFloat(EnemyFormReplication.DisplacerFadeProperty) != fade)
                body.SetFloat(EnemyFormReplication.DisplacerFadeProperty, fade);
            sprite.usesOverrideMaterial = (record.flags & EnemyFormWire.FlagDisplacerOverrideMaterial) != 0;
            tk2dSprite shadow = actor.ShadowObject == null ? null : actor.ShadowObject.GetComponent<tk2dSprite>();
            if (shadow != null)
            {
                Color shadowColor = shadow.color;
                shadowColor.a = record.shadowAlpha / 255f;
                shadow.color = shadowColor;
            }
            bool outlined = (record.flags & EnemyFormWire.FlagDisplacerOutline) != 0;
            Material outline = SpriteOutlineManager.GetOutlineMaterial(sprite);
            if (outlined != (outline != null))
            {
                actor.SetOutlines(outlined);
                if (outlined) outline = SpriteOutlineManager.GetOutlineMaterial(sprite);
            }
            if (!outlined)
            {
                enemyFormState.DisplacerOutlineMaterials.Remove(actor.GetInstanceID());
                return;
            }
            int instanceId = actor.GetInstanceID();
            Material previousOutline;
            if (outline == null || (enemyFormState.DisplacerOutlineMaterials.TryGetValue(instanceId, out previousOutline)
                && object.ReferenceEquals(previousOutline, outline))) return;
            outline.SetColor("_OverrideColor", new Color(0f, 11f, 33f, 1f));
            outline.EnableKeyword(DisplacerOutlineKeyword);
            outline.DisableKeyword("INCLUDE_INTERIOR");
            enemyFormState.DisplacerOutlineMaterials[instanceId] = outline;
        }

        // 与 `EnemyVfxClock` 同一时钟（系统启动毫秒数），夹具与分析器用同一把尺子配对两端。
        private static uint EnemyFormClock() { return unchecked((uint)Environment.TickCount); }

        private static string EnemyFormGuid(AIActor actor)
        {
            try { return actor == null || actor.EnemyGuid == null ? "-" : actor.EnemyGuid; }
            catch (Exception) { return "-"; }
        }

        // 客机侧读数（#370 踩过的坑：只写主机计数，客机端就只能证明「跑完」）：计数器一变就打一行，
        // 时标与夹具同源（Environment.TickCount），分析器才能按主机 ROSTER-KILL 窗口归到每个 GUID。
        private void LogEnemyFormClient()
        {
            if (!IsClient || (!verboseLogs && !EnemyFormTraceAll())) return;
            if (enemyFormState.Received == enemyFormState.LoggedRecv && enemyFormState.Applied == enemyFormState.LoggedApplied) return;
            if (Time.frameCount - enemyFormState.ClientLogFrame < 15 && enemyFormState.LoggedRecv >= 0) return;
            enemyFormState.ClientLogFrame = Time.frameCount;
            enemyFormState.LoggedRecv = enemyFormState.Received;
            enemyFormState.LoggedApplied = enemyFormState.Applied;
            LogBoth("FORM-CLIENT tc=" + unchecked((uint)Environment.TickCount)
                + " recv=" + enemyFormState.Received + " applied=" + enemyFormState.Applied
                + " unknown=" + enemyFormState.Unknown + " invalid=" + enemyFormState.Invalid);
        }

        private void TickEnemyFormClient()
        {
            enemyFormState.Pending.Expire(Time.unscaledTime);
            LogEnemyFormClient();
        }

        private void ClearEnemyForm()
        {
            enemyFormState.Batch.Clear();
            enemyFormState.LastSent.Clear();
            enemyFormState.SeqSeen.Clear();
            enemyFormState.Pending.Clear();
            enemyFormState.ScratchIds.Clear();
            enemyFormState.Skipped.Clear();
            enemyFormState.DisplacerOutlineMaterials.Clear();
            enemyFormState.NextAt = 0f;
            enemyFormState.RefreshAt = 0f;
        }

        // 只读证据出口（原生夹具读；不改变发送/接收行为）。
        public static long EnemyFormSent { get { return Instance == null ? 0 : Instance.enemyFormState.Sent; } }
        public static long EnemyFormReceived { get { return Instance == null ? 0 : Instance.enemyFormState.Received; } }
        public static long EnemyFormApplied { get { return Instance == null ? 0 : Instance.enemyFormState.Applied; } }
        public static long EnemyFormUnknown { get { return Instance == null ? 0 : Instance.enemyFormState.Unknown; } }
        public static long EnemyFormInvalid { get { return Instance == null ? 0 : Instance.enemyFormState.Invalid; } }

        private void LogEnemyForm()
        {
            if (!enemyFormDiagnosticBudget.TryTakeSummary(enemyFormState)) return;
            LogBoth("FORM sent=" + enemyFormState.Sent + " recv=" + enemyFormState.Received
                + " applied=" + enemyFormState.Applied + " unknown=" + enemyFormState.Unknown
                + " invalid=" + enemyFormState.Invalid);
        }
    }
}
