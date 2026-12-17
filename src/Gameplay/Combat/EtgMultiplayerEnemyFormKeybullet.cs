using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #371 / #202「钥匙/Chance 子弹：离场形态材质」的客机一侧。
    //
    // 原生 `KeybulletFleeBehavior.Update`（`decompiled/KeybulletFleeBehavior.cs:139-185`）在
    // `WaitingToDisappear` 转 `Disappearing` 的那一刻做三件事，全都只影响**画面**：
    //   1. `m_cachedShader = renderer.material.shader; sprite.usesOverrideMaterial = true;`
    //      `renderer.material.shader = ShaderCache.Acquire("Brave/LitBlendUber");`
    //      `renderer.material.SetFloat("_VertexColor", 1f);`
    //   2. `sprite.HeightOffGround = 1f; sprite.UpdateZDepth();`
    //   3. 之后每帧 `sprite.color.a = Clamp01(Lerp(1.5, 0, aiAnimator.CurrentClipProgress))`，
    //      影子精灵同 alpha；剪辑播完 `EraseFromExistence`。
    // 客机上的副本不跑原生 AI（所有 MonoBehaviour 在 `Start` 之前就被关掉），所以这一整段从来没发生过：
    // `native-371f` 实测客机那一具从头到尾是 `LitCutoutUber`、alpha 恒 1，主机则在 `state=3` 换成
    // `LitBlendUber` 并淡出。这是**形态材质**缺陷，票面 #202 问的正是它。
    //
    // 这一份实现只重放上面 1、2、3 三条**表现**，不写控制器私有状态、不跑 `EraseFromExistence`
    // （消失由权威端的移除/死亡链自己驱动，客机不抢先抹掉副本）。
    public partial class EtgMultiplayerPlugin
    {
        // Keep the failure gate with the standalone keybullet projection. The summary gate
        // lives beside EnemyFormState; both consume the same lifetime budget.
        private sealed partial class EnemyFormDiagnosticBudgetCore
        {
            private int enemyFormLogLines;

            internal bool TryTakeApplyFailure()
            {
                if (enemyFormLogLines >= 8) return false;
                enemyFormLogLines++;
                return true;
            }
        }

        private readonly EnemyFormDiagnosticBudgetCore enemyFormDiagnosticBudget = new EnemyFormDiagnosticBudgetCore();

        private const string KeybulletBlendShader = "Brave/LitBlendUber";
        private static readonly int KeybulletVertexColor = Shader.PropertyToID("_VertexColor");

        // 客机侧为每一具正在「消失中」的副本记的原材质，退回到非消失态时换回去。
        private sealed class KeybulletFade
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
                tk2dBaseSprite sprite = actor.sprite;
                // 黑化守卫先于任何普通材质读取/恢复：即使下一条记录已退出 state3，也不回灌旧普通材质。
                if (actor.IsBlackPhantom)
                {
                    if (fade.applied)
                    {
                        fade.applied = false;
                        Color restored = sprite.color;
                        if (Mathf.Abs(restored.a - fade.lastWrittenAlpha) <= 0.0001f)
                        {
                            restored.a = fade.originalAlpha;
                            sprite.color = restored;
                        }
                        if (fade.shadow != null)
                        {
                            Color shadowColor = fade.shadow.color;
                            if (Mathf.Abs(shadowColor.a - fade.lastWrittenShadowAlpha) <= 0.0001f)
                            {
                                shadowColor.a = fade.originalShadowAlpha;
                                fade.shadow.color = shadowColor;
                            }
                        }
                        fade.originalShader = null;
                        fade.originalMaterial = null;
                    }
                    if (disappearing)
                    {
                        if (!fade.heightRaised)
                        {
                            fade.originalHeight = sprite.HeightOffGround;
                            fade.heightRaised = true;
                        }
                        sprite.HeightOffGround = 1f;
                        sprite.UpdateZDepth();
                    }
                    else if (fade.heightRaised)
                    {
                        fade.heightRaised = false;
                        sprite.HeightOffGround = fade.originalHeight;
                        sprite.UpdateZDepth();
                    }
                    return;
                }
                Material material = sprite.renderer.material;
                if (disappearing)
                {
                    if (!fade.applied)
                    {
                        fade.originalShader = material != null ? material.shader : null;
                        fade.originalMaterial = sprite.renderer.sharedMaterial;
                        fade.originalAlpha = sprite.color.a;
                        fade.lastWrittenAlpha = fade.originalAlpha;
                        tk2dSprite shadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
                        fade.shadow = shadow;
                        if (shadow != null)
                        {
                            fade.originalShadowAlpha = shadow.color.a;
                            fade.lastWrittenShadowAlpha = fade.originalShadowAlpha;
                        }
                        fade.originalUsesOverride = sprite.usesOverrideMaterial;
                        fade.applied = true;
                    }
                    if (!fade.heightRaised)
                    {
                        fade.originalHeight = sprite.HeightOffGround;
                        fade.heightRaised = true;
                    }
                    fade.misses = 0;
                    Shader blend = ShaderCache.Acquire(KeybulletBlendShader);
                    if (blend != null && material != null && material.shader != blend)
                    {
                        sprite.usesOverrideMaterial = true;
                        material.shader = blend;
                        material.SetFloat(KeybulletVertexColor, 1f);
                    }
                    // 原生把这一具抬到 `HeightOffGround = 1f` 再重排深度；客机照做，否则淡出中的
                    // 那具会被压在别的敌人后面（与主机的前后关系不一致）。
                    sprite.HeightOffGround = 1f;
                    sprite.UpdateZDepth();
                    // AIAnimator 本体虽禁用，但 getter 仍读已启用的根 spriteAnimator 播放头。
                    tk2dSprite currentShadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
                    if (!ReferenceEquals(currentShadow, fade.shadow))
                    {
                        if (fade.shadow != null)
                        {
                            Color oldShadowColor = fade.shadow.color;
                            if (Mathf.Abs(oldShadowColor.a - fade.lastWrittenShadowAlpha) <= 0.0001f)
                            {
                                oldShadowColor.a = fade.originalShadowAlpha;
                                fade.shadow.color = oldShadowColor;
                            }
                        }
                        fade.shadow = currentShadow;
                        if (currentShadow != null) fade.originalShadowAlpha = currentShadow.color.a;
                        fade.lastWrittenShadowAlpha = currentShadow != null ? currentShadow.color.a : 0f;
                    }
                    float alpha = Mathf.Clamp01(Mathf.Lerp(1.5f, 0f, actor.aiAnimator.CurrentClipProgress));
                    Color color = sprite.color;
                    if (Mathf.Abs(color.a - alpha) > 0.01f)
                    {
                        color.a = alpha;
                        sprite.color = color;
                        fade.lastWrittenAlpha = alpha;
                    }
                    if (fade.shadow != null)
                    {
                        Color shadowColor = fade.shadow.color;
                        if (Mathf.Abs(shadowColor.a - alpha) > 0.01f)
                        {
                            shadowColor.a = alpha;
                            fade.shadow.color = shadowColor;
                            fade.lastWrittenShadowAlpha = alpha;
                        }
                    }
                }
                else
                {
                    if (fade.applied)
                    {
                        fade.applied = false;
                        if (fade.originalShader != null && material != null && material.shader != fade.originalShader)
                            material.shader = fade.originalShader;
                        if (fade.originalMaterial != null) sprite.renderer.sharedMaterial = fade.originalMaterial;
                        sprite.usesOverrideMaterial = fade.originalUsesOverride;
                        Color color = sprite.color;
                        if (Mathf.Abs(color.a - fade.lastWrittenAlpha) <= 0.0001f)
                        {
                            color.a = fade.originalAlpha;
                            sprite.color = color;
                        }
                        if (fade.shadow != null)
                        {
                            Color shadowColor = fade.shadow.color;
                            if (Mathf.Abs(shadowColor.a - fade.lastWrittenShadowAlpha) <= 0.0001f)
                            {
                                shadowColor.a = fade.originalShadowAlpha;
                                fade.shadow.color = shadowColor;
                            }
                        }
                        fade.originalShader = null;
                        fade.originalMaterial = null;
                    }
                    // 高度与 shader/alpha 是两条独立的本分支改动：黑幻影路径没设 applied，
                    // 但它抬过高度，退回非消失态时仍要恢复。
                    if (fade.heightRaised)
                    {
                        fade.heightRaised = false;
                        sprite.HeightOffGround = fade.originalHeight;
                        sprite.UpdateZDepth();
                    }
                }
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
    }
}
