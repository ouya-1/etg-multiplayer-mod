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
    internal static class EnemyFormReplication
    {
        internal const string DisplacerFadeProperty = "_DisplacerFade";

        internal static bool BatchReady(int count) { return count >= 64; }

        internal static bool AcceptSequence(byte next, byte previous)
        {
            int delta = next - previous;
            if (delta < 0) delta += 255;
            return delta <= 127;
        }

        internal static bool TryRecord(int id, byte adapter, byte formState, byte flags, byte shadowAlpha,
            bool refresh, bool hadLast, EnemyFormWire.Record last, out EnemyFormWire.Record record)
        {
            bool changed = !hadLast || last.adapter != adapter
                || last.state != formState || last.flags != flags || last.shadowAlpha != shadowAlpha;
            if (!changed && !refresh) { record = new EnemyFormWire.Record(); return false; }
            byte seq = last.seq;
            if (changed) seq = seq == 255 ? (byte)1 : (byte)(seq + 1);
            record = new EnemyFormWire.Record();
            record.id = (ushort)id;
            record.adapter = adapter;
            record.state = formState;
            record.flags = flags;
            record.seq = seq;
            record.shadowAlpha = shadowAlpha;
            return true;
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
        internal static string EnemyFormSkipReason(AIActor actor)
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

        internal static bool ReadEnemyForm(AIActor actor, ref AIActor formActor, ref byte formAdapter, ref object formSource, out byte adapter, out byte state, out byte flags)
        {
            adapter = EnemyFormWire.AdapterNone;
            state = 0;
            flags = 0;

            if (actor == null) return false;
            if (!ReferenceEquals(formActor, actor))
            {
                if (actor.gameObject == null) return false;
                formSource = ResolveEnemyForm(actor, out formAdapter);
                formActor = actor;
            }
            adapter = formAdapter;
            if (adapter == EnemyFormWire.AdapterNone) return false;
            if (go_IsGone(actor)) flags |= EnemyFormWire.FlagHidden;
            if (!go_Collides(actor)) flags |= EnemyFormWire.FlagNoCollision;
            object source = formSource;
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
        internal static T FindBehavior<T>(BehaviorSpeculator speculator) where T : class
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

        internal static void ReadDisplacerVisual(AIActor actor, out byte fade, out byte flags, out byte shadowAlpha)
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

    }
}
