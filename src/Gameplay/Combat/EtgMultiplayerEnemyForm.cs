using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #371「形态切换、重生时序与形态材质」的通用一半：每个控制器一个小适配器，只读它的状态，
    // 由 `EnemyFormWire` 写出 (adapter, state) 对；客机按同一张表把**它能安全重现的那部分**贴回去。
    //
    // 边界（写死在代码里，不做隐式承诺）：
    //   * 主机的采样**只读**：不改任何原生字段、不调原生进入/退出方法。
    //   * 客机**不写原生控制器的私有状态**。这些控制器的进入/退出都是私有协程，没有公开入口；
    //     用反射硬写 m_state 只会造出一个「状态对、动画和碰撞都没跟」的残影。
    //     客机贴的是这些形态在原生链里**唯一可安全重现的表现后果**：
    //       - `FlagHidden`     → `AIActor.IsGone`（原生动画事件 `collider_off` 做的事）
    //       - `FlagNoCollision`→ `specRigidbody.CollideWithOthers`（同一事件对）
    //       - Shelleton → 整身与头骨 EnemyHitBox 各自的 Enabled，不由再生状态推算。
    //     其余（goop 半径、材质、形态专属影子动画）由根 0x10 的 clip 与 0xD2 的子动画器各自负责，
    //     本通道只保证「两端读到的是同一个状态值」，不声称客机跑了原生形态机。
    //   * 未知 adapter / 越界 state 一律忽略并计数，绝不猜一种形态来贴。
    public partial class EtgMultiplayerPlugin
    {
        private const float EnemyFormSendInterval = 0.1f;
        // 变化即时的不可靠快照每秒重发当前值，兼作丢失/实体尚未到达时的正常恢复。
        private const float EnemyFormRefreshInterval = 1f;
        private const int EnemyFormMaxRecords = 64;
        private const string DisplacerBeastGuid = "45192ff6d6cb43ed8f1a874ab6bef316";
        private const string DisplacerFadeProperty = "_DisplacerFade";
        private const string DisplacerOutlineKeyword = "EXCLUDE_INTERIOR";

        private sealed class EnemyFormState
        {
            public readonly List<EnemyFormWire.Record> Batch = new List<EnemyFormWire.Record>();
            public readonly Dictionary<int, EnemyFormWire.Record> LastSent = new Dictionary<int, EnemyFormWire.Record>();
            public readonly Dictionary<int, byte> SeqSeen = new Dictionary<int, byte>();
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

        private static readonly FieldInfo BloodbulonState = FieldOf(typeof(BloodbulonController), "m_state");
        private static readonly FieldInfo BloodbulonTransitioning = FieldOf(typeof(BloodbulonController), "m_isTransitioning");
        private static readonly FieldInfo TBulonState = FieldOf(typeof(TBulonController), "m_state");
        private static readonly FieldInfo ShelletonState = FieldOf(typeof(ShelletonRespawnController), "m_state");
        private static readonly FieldInfo GripMasterIsEnemy = FieldOf(typeof(GripMasterController), "m_isEnemy");
        private static readonly FieldInfo TransformStateField = FieldOf(typeof(TransformBehavior), "m_state");
        private static readonly FieldInfo KeybulletState = FieldOf(typeof(KeybulletFleeBehavior), "m_state");
        private static readonly FieldInfo WizardSpinState = FieldOf(typeof(WizardSpinShootBehavior), "m_state");
        private static readonly FieldInfo WizardSpinCharmed = FieldOf(typeof(WizardSpinShootBehavior), "m_isCharmed");

        private static FieldInfo FieldOf(Type owner, string name)
        {
            try { return owner == null ? null : AccessTools.Field(owner, name); }
            catch (Exception) { return null; }
        }

        // 宿主没有的组件一律返回 false（不是「状态 0」——没装适配器与读到第一个状态要分开）。
        // 只读诊断：这一具没有匹配到适配器时，说明它到底缺什么（同 trace 开关，每具只报一次）。
        private static string EnemyFormSkipReason(AIActor actor)
        {
            if (actor == null || actor.gameObject == null) return "no-gameobject";
            GameObject go = actor.gameObject;
            if (go.GetComponent<BloodbulonController>() != null || go.GetComponent<TBulonController>() != null
                || go.GetComponent<ShelletonRespawnController>() != null
                || go.GetComponent<GripMasterController>() != null) return "controller-without-state-field";
            BehaviorSpeculator speculator = null;
            try { speculator = actor.behaviorSpeculator; } catch (Exception) { speculator = null; }
            if (speculator == null) return "no-behavior-speculator";
            int overrideCount = -1, targetCount = -1, movementCount = -1, attackCount = -1, otherCount = -1;
            try { overrideCount = speculator.OverrideBehaviors == null ? -1 : speculator.OverrideBehaviors.Count; }
            catch (Exception) { }
            try { targetCount = speculator.TargetBehaviors == null ? -1 : speculator.TargetBehaviors.Count; }
            catch (Exception) { }
            try { movementCount = speculator.MovementBehaviors == null ? -1 : speculator.MovementBehaviors.Count; }
            catch (Exception) { }
            try { attackCount = speculator.AttackBehaviors == null ? -1 : speculator.AttackBehaviors.Count; }
            catch (Exception) { }
            try { otherCount = speculator.OtherBehaviors == null ? -1 : speculator.OtherBehaviors.Count; }
            catch (Exception) { }
            return "no-adapter override=" + overrideCount + " target=" + targetCount + " movement=" + movementCount
                + " attack=" + attackCount + " other=" + otherCount;
        }

        private static object ResolveEnemyForm(AIActor actor, out byte adapter)
        {
            adapter = EnemyFormWire.AdapterNone;
            BehaviorSpeculator speculator = null;
            try { speculator = actor.behaviorSpeculator; } catch (Exception) { speculator = null; }
            WizardSpinShootBehavior wizard = FindBehavior<WizardSpinShootBehavior>(speculator);
            if (wizard != null && WizardSpinState != null)
            {
                adapter = EnemyFormWire.AdapterWizardSpin;
                return wizard;
            }
            GameObject go = actor.gameObject;
            BloodbulonController blood = go.GetComponent<BloodbulonController>();
            if (blood != null && BloodbulonState != null)
            {
                adapter = EnemyFormWire.AdapterBloodbulon;
                return blood;
            }
            TBulonController tbulon = go.GetComponent<TBulonController>();
            if (tbulon != null && TBulonState != null)
            {
                adapter = EnemyFormWire.AdapterTBulon;
                return tbulon;
            }
            ShelletonRespawnController shelleton = go.GetComponent<ShelletonRespawnController>();
            if (shelleton != null && ShelletonState != null)
            {
                adapter = EnemyFormWire.AdapterShelleton;
                return shelleton;
            }
            GripMasterController grip = go.GetComponent<GripMasterController>();
            if (grip != null && GripMasterIsEnemy != null)
            {
                adapter = EnemyFormWire.AdapterGripMaster;
                return grip;
            }
            // 这两个是**行为**而不是组件：`TransformBehavior : BasicAttackBehavior`、
            // `KeybulletFleeBehavior : MovementBehaviorBase`，都挂在 `behaviorSpeculator` 的列表里，
            // 不在 GameObject 上。按组件找会永远找不到（第一版就是这么写错的），必须走列表。
            TransformBehavior transform = FindBehavior<TransformBehavior>(speculator);
            if (transform != null && TransformStateField != null)
            {
                adapter = EnemyFormWire.AdapterTransform;
                return transform;
            }
            KeybulletFleeBehavior flee = FindBehavior<KeybulletFleeBehavior>(speculator);
            if (flee != null && KeybulletState != null)
            {
                adapter = EnemyFormWire.AdapterKeybullet;
                return flee;
            }
            return null;
        }

        private static bool ReadEnemyForm(EnemyState enemy, out byte adapter, out byte state, out byte flags)
        {
            adapter = EnemyFormWire.AdapterNone;
            state = 0;
            flags = 0;
            AIActor actor = enemy.actor;
            if (actor == null) return false;
            if (!ReferenceEquals(enemy.formActor, actor))
            {
                if (actor.gameObject == null) return false;
                enemy.formSource = ResolveEnemyForm(actor, out enemy.formAdapter);
                enemy.formActor = actor;
            }
            adapter = enemy.formAdapter;
            if (adapter == EnemyFormWire.AdapterNone) return false;
            if (go_IsGone(actor)) flags |= EnemyFormWire.FlagHidden;
            if (!go_Collides(actor)) flags |= EnemyFormWire.FlagNoCollision;
            object source = enemy.formSource;
            switch (adapter)
            {
                case EnemyFormWire.AdapterWizardSpin:
                    state = (byte)IntOf(WizardSpinState, source, 0);
                    if (BoolOf(WizardSpinCharmed, source)) flags |= EnemyFormWire.FlagWizardCharmed;
                    break;
                case EnemyFormWire.AdapterBloodbulon:
                    state = (byte)IntOf(BloodbulonState, source, 0);
                    if (BoolOf(BloodbulonTransitioning, source)) flags |= EnemyFormWire.FlagTransitioning;
                    break;
                case EnemyFormWire.AdapterTBulon:
                    state = (byte)IntOf(TBulonState, source, 0);
                    // Transforming / Enraged 两个阶段都在播形态动画。
                    if (state == 1 || state == 2) flags |= EnemyFormWire.FlagTransitioning;
                    break;
                case EnemyFormWire.AdapterShelleton:
                    state = (byte)IntOf(ShelletonState, source, 0);
                    // Both regen paths use SkullRegeneration, but the pit path also disables the skull.
                    var boxes = actor.specRigidbody.PixelColliders;
                    flags |= EnemyFormWire.FlagShelletonHitboxes;
                    if (boxes[1].Enabled) flags |= EnemyFormWire.FlagShelletonBody;
                    if (boxes[2].Enabled) flags |= EnemyFormWire.FlagShelletonSkull;
                    break;
                case EnemyFormWire.AdapterGripMaster:
                    state = BoolOf(GripMasterIsEnemy, source) ? (byte)1 : (byte)0;
                    break;
                case EnemyFormWire.AdapterTransform:
                    state = (byte)IntOf(TransformStateField, source, 0);
                    if (state == 1 || state == 3) flags |= EnemyFormWire.FlagTransitioning;
                    break;
                case EnemyFormWire.AdapterKeybullet:
                    state = (byte)IntOf(KeybulletState, source, 0);
                    if (state == 3) flags |= EnemyFormWire.FlagTransitioning;
                    break;
            }
            return true;
        }

        // 五个公开列表都扫一遍；同一类型出现多次时按列表顺序取第一个（预制体里只装一份）。
        // `AttackBehaviorGroup.AttackBehaviors` 只放 `AttackGroupItem`，真正的行为在
        // `item.Behavior` 上：Miner 与 Met 的 `TransformBehavior` 正是这样嵌在分组里的，
        // 只扫第一层永远读不到（本轮实机 0 条记录就是这条）。
        private static T FindBehavior<T>(BehaviorSpeculator speculator) where T : class
        {
            if (speculator == null) return null;
            T found = Scan<T>(speculator.OverrideBehaviors);
            if (found != null) return found;
            found = Scan<T>(speculator.TargetBehaviors);
            if (found != null) return found;
            found = Scan<T>(speculator.MovementBehaviors);
            if (found != null) return found;
            found = Scan<T>(speculator.AttackBehaviors);
            if (found != null) return found;
            return Scan<T>(speculator.OtherBehaviors);
        }

        private static T Scan<T>(System.Collections.IList list) where T : class
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                T candidate = list[i] as T;
                if (candidate != null) return candidate;
                AttackBehaviorGroup group = list[i] as AttackBehaviorGroup;
                if (group == null) continue;
                T nested = ScanGroup<T>(group);
                if (nested != null) return nested;
            }
            return null;
        }

        // 分组可以再嵌分组；限深避免畸形预制体把采样拖进无限递归。
        private static T ScanGroup<T>(AttackBehaviorGroup group) where T : class
        {
            return ScanGroup<T>(group, 0);
        }

        private static T ScanGroup<T>(AttackBehaviorGroup group, int depth) where T : class
        {
            if (group == null || depth > 4) return null;
            System.Collections.IList items = null;
            try { items = group.AttackBehaviors; }
            catch (Exception) { items = null; }
            if (items == null) return null;
            for (int i = 0; i < items.Count; i++)
            {
                AttackBehaviorGroup.AttackGroupItem item = items[i] as AttackBehaviorGroup.AttackGroupItem;
                if (item == null) continue;
                T candidate = item.Behavior as T;
                if (candidate != null) return candidate;
                AttackBehaviorGroup inner = item.Behavior as AttackBehaviorGroup;
                if (inner != null)
                {
                    T nested = ScanGroup<T>(inner, depth + 1);
                    if (nested != null) return nested;
                }
            }
            return null;
        }

        private static int IntOf(FieldInfo field, object owner, int fallback)
        {
            if (field == null || owner == null) return fallback;
            try
            {
                object raw = field.GetValue(owner);
                return raw is Enum ? Convert.ToInt32(raw) : raw is int ? (int)raw : fallback;
            }
            catch (Exception) { return fallback; }
        }

        private static bool BoolOf(FieldInfo field, object owner)
        {
            if (field == null || owner == null) return false;
            try { object raw = field.GetValue(owner); return raw is bool && (bool)raw; }
            catch (Exception) { return false; }
        }

        private static bool go_IsGone(AIActor actor)
        {
            try { return actor != null && actor.IsGone; } catch (Exception) { return false; }
        }

        private static bool go_Collides(AIActor actor)
        {
            try { return actor != null && actor.specRigidbody != null && actor.specRigidbody.CollideWithOthers; }
            catch (Exception) { return false; }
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
                    ReadDisplacerVisual(state.actor, out formState, out flags, out shadowAlpha);
                    state.displacerImage = (flags & EnemyFormWire.FlagDisplacerImage) != 0;
                }
                else if (!ReadEnemyForm(state, out adapter, out formState, out flags))
                {
                    if (EnemyFormTraceAll() && enemyFormState.Skipped.Add(id))
                        EnemyFormTrace("skip id=" + id + " guid=" + EnemyFormGuid(state.actor)
                            + " reason=" + EnemyFormSkipReason(state.actor) + " tc=" + EnemyFormClock());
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
                bool changed = !enemyFormState.LastSent.TryGetValue(id, out last) || last.adapter != adapter
                    || last.state != formState || last.flags != flags || last.shadowAlpha != shadowAlpha;
                if (!changed && !refresh) continue;
                byte seq = last.seq;
                if (changed) seq = seq == 255 ? (byte)1 : (byte)(seq + 1);
                EnemyFormWire.Record record = new EnemyFormWire.Record();
                record.id = (ushort)id;
                record.adapter = adapter;
                record.state = formState;
                record.flags = flags;
                record.seq = seq;
                record.shadowAlpha = shadowAlpha;
                enemyFormState.LastSent[id] = record;
                if (EnemyFormTraceAll() || (verboseLogs && enemyFormState.TraceLines < 512))
                    EnemyFormTrace("tx id=" + id + " guid=" + EnemyFormGuid(state.actor)
                        + " adapter=" + EnemyFormWire.AdapterName(adapter) + "(" + adapter + ")"
                        + " state=" + formState + " flags=" + flags + " seq=" + seq + " tc=" + EnemyFormClock());
                enemyFormState.Batch.Add(record);
                if (enemyFormState.Batch.Count >= EnemyFormMaxRecords) FlushEnemyForm();
            }
            FlushEnemyForm();
        }

        private static void ReadDisplacerVisual(AIActor actor, out byte fade, out byte flags, out byte shadowAlpha)
        {
            tk2dBaseSprite sprite = actor.sprite;
            Material body = sprite.renderer.material;
            float value = body.GetFloat(DisplacerFadeProperty) / 1.5f;
            fade = (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
            flags = 0;
            if (actor.GetComponent<DisplacedImageController>() != null)
                flags |= EnemyFormWire.FlagDisplacerImage;
            tk2dSprite shadow = actor.ShadowObject == null ? null : actor.ShadowObject.GetComponent<tk2dSprite>();
            shadowAlpha = shadow == null ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(shadow.color.a) * 255f);
            if (sprite.usesOverrideMaterial) flags |= EnemyFormWire.FlagDisplacerOverrideMaterial;
            Material outline = SpriteOutlineManager.GetOutlineMaterial(sprite);
            if (outline == null) return;
            flags |= EnemyFormWire.FlagDisplacerOutline;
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
                    enemyFormState.Unknown++;
                    continue;
                }
                byte previous;
                if (enemyFormState.SeqSeen.TryGetValue(record.id, out previous))
                {
                    int delta = record.seq - previous;
                    if (delta < 0) delta += 255;
                    if (delta > 127) continue;
                }
                ApplyEnemyForm(state, record);
            }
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
            if (body.GetFloat(DisplacerFadeProperty) != fade)
                body.SetFloat(DisplacerFadeProperty, fade);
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
            LogEnemyFormClient();
        }

        private void ClearEnemyForm()
        {
            enemyFormState.Batch.Clear();
            enemyFormState.LastSent.Clear();
            enemyFormState.SeqSeen.Clear();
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
