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
        private const string KeybulletBlendShader = "Brave/LitBlendUber";
        private static readonly int KeybulletVertexColor = Shader.PropertyToID("_VertexColor");

        // 客机侧为每一具正在「消失中」的副本记的原材质，退回到非消失态时换回去。
        private sealed class KeybulletFade
        {
            public Shader originalShader;
            public Material originalMaterial;
            public bool applied;
            public float elapsed;
            public float originalAlpha = 1f;
            // 副本从产品表里消失后还要再看几拍才把这条记录丢掉（同一帧里 `obj=` 仍可能被采到）。
            public int misses;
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
            KeybulletFade fade;
            if (!keybulletFades.TryGetValue(id, out fade) || fade == null)
            {
                fade = new KeybulletFade();
                keybulletFades[id] = fade;
            }
            bool disappearing = adapter == EnemyFormWire.AdapterKeybullet && state == 3;
            try
            {
                tk2dBaseSprite sprite = actor.sprite;
                Material material = sprite.renderer.material;
                if (disappearing)
                {
                    if (!fade.applied)
                    {
                        fade.originalShader = material != null ? material.shader : null;
                        fade.originalMaterial = sprite.renderer.sharedMaterial;
                        fade.originalAlpha = sprite.color.a;
                        fade.applied = true;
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
                    // 淡出：原生用 `aiAnimator.CurrentClipProgress`；客机副本的 AIAnimator 被冻结，
                    // 进度恒 0，照抄会永远停在 alpha=1。这里按**这条 0xD4 记录进入消失态的时长**跑同一条
                    // 曲线（`Lerp(1.5, 0, t)`，夹到 0..1），时间基准是本地 `Time.unscaledTime`。
                    fade.elapsed += Time.unscaledDeltaTime;
                    float alpha = Mathf.Clamp01(Mathf.Lerp(1.5f, 0f, fade.elapsed));
                    Color color = sprite.color;
                    if (Mathf.Abs(color.a - alpha) > 0.01f)
                    {
                        color.a = alpha;
                        sprite.color = color;
                    }
                }
                else if (fade.applied)
                {
                    fade.applied = false;
                    fade.elapsed = 0f;
                    if (fade.originalShader != null && material != null && material.shader != fade.originalShader)
                        material.shader = fade.originalShader;
                    if (fade.originalMaterial != null) sprite.renderer.sharedMaterial = fade.originalMaterial;
                    Color color = sprite.color;
                    color.a = fade.originalAlpha;
                    sprite.color = color;
                    sprite.HeightOffGround = 0.05f;
                    sprite.UpdateZDepth();
                    fade.originalShader = null;
                    fade.originalMaterial = null;
                }
            }
            catch (Exception error)
            {
                if (enemyFormLogLines < 8)
                {
                    enemyFormLogLines++;
                    LogBoth("keybullet fade apply failed id=" + id + " " + error.GetType().Name + ":" + error.Message);
                }
            }
        }

        // 每帧推进淡出（`ApplyEnemyForm` 只在收到记录时跑一次；alpha 是连续的），顺手回收已经不在
        // 产品表里的条目。
        //
        // 回收必须对**每一条**记录每帧做，包括 `applied == false` 的那些（每条 0xD4 记录都会建一条：
        // 非 keybullet 的怪、从没进过消失态的 keybullet 都在这里）。否则它们永远走不到回收，
        // 同一层里按「收到过 0xD4 的敌人实例数」单调增长，只有换层才回落。
        private void TickKeybulletFades()
        {
            if (keybulletFades.Count == 0) return;
            // 现存实例先收成一张集合：回收是每条记录每帧判一次，逐条遍历 `enemyStates` 会变成
            // O(记录数 × 敌人数)。
            keybulletFadeLive.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                try { keybulletFadeLive.Add(state.actor.GetInstanceID()); }
                catch (Exception) { }
            }
            keybulletFadeScratch.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, KeybulletFade> pair in keybulletFades)
                keybulletFadeScratch.Add(pair.Key);
            for (int i = 0; i < keybulletFadeScratch.Count; i++)
            {
                int id = keybulletFadeScratch[i];
                KeybulletFade fade = keybulletFades[id];
                if (fade == null) continue;
                if (!keybulletFadeLive.Contains(id))
                {
                    // 副本已经不在产品表里：连续两拍找不到才丢掉（同一帧里 `obj=` 仍可能被采到）。
                    if (++fade.misses >= 2) keybulletFades.Remove(id);
                    continue;
                }
                fade.misses = 0;
                if (!fade.applied) continue;
                ApplyKeybulletFade(FindEnemyActorByInstance(id), EnemyFormWire.AdapterKeybullet, (byte)3);
            }
        }

        private readonly System.Collections.Generic.HashSet<int> keybulletFadeLive =
            new System.Collections.Generic.HashSet<int>();

        private readonly System.Collections.Generic.List<int> keybulletFadeScratch =
            new System.Collections.Generic.List<int>();

        private AIActor FindEnemyActorByInstance(int instanceId)
        {
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                try
                {
                    if (state.actor.GetInstanceID() == instanceId) return state.actor;
                }
                catch (Exception) { }
            }
            return null;
        }

        private void ClearKeybulletFades()
        {
            keybulletFades.Clear();
            keybulletFadeScratch.Clear();
            keybulletFadeLive.Clear();
        }
    }
}
