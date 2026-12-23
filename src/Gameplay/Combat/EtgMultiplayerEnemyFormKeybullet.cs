using System;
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
    internal sealed class KeybulletFadePresentation
    {
        private readonly string blendShader;
        private readonly int vertexColor;

        internal KeybulletFadePresentation(string blendShader, int vertexColor)
        {
            this.blendShader = blendShader;
            this.vertexColor = vertexColor;
        }

        internal void Apply(AIActor actor, bool disappearing, EtgMultiplayerPlugin.KeybulletFade fade)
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
                Shader blend = ShaderCache.Acquire(blendShader);
                if (blend != null && material != null && material.shader != blend)
                {
                    sprite.usesOverrideMaterial = true;
                    material.shader = blend;
                    material.SetFloat(vertexColor, 1f);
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
    }
}
