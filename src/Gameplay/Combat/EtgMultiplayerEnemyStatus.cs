using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class OwnedPresentationMaterial : MonoBehaviour
    {
        private Renderer owner;
        private Material baseline;
        private Material owned;
        private bool pooled;

        internal static Material Get(Renderer renderer, bool pooled = false)
        {
            return renderer == null ? null : Copy(renderer, renderer.sharedMaterial, pooled);
        }

        internal static Material Copy(Renderer renderer, Material source, bool pooled = false)
        {
            if (renderer == null || source == null) return null;
            OwnedPresentationMaterial lease = renderer.GetComponent<OwnedPresentationMaterial>();
            if (lease == null) lease = renderer.gameObject.AddComponent<OwnedPresentationMaterial>();
            if (lease.owned == source && renderer.sharedMaterial == source) return source;
            Material copy = new Material(source);
            lease.Release();
            lease.owner = renderer;
            lease.baseline = renderer.sharedMaterial;
            lease.owned = copy;
            lease.pooled = pooled;
            renderer.sharedMaterial = copy;
            return copy;
        }

        internal static void PreserveBorrowedMaterial(Renderer source, Renderer destination)
        {
            if (source == null || destination == null) return;
            OwnedPresentationMaterial lease = source.GetComponent<OwnedPresentationMaterial>();
            if (lease != null && lease.owned != null && destination.sharedMaterial == lease.owned)
            {
                Copy(destination, lease.owned, true);
                destination.GetComponent<OwnedPresentationMaterial>().baseline = lease.baseline;
            }
        }

        private void Release()
        {
            if (owned != null)
            {
                if (owner != null && owner.sharedMaterial == owned) owner.sharedMaterial = baseline;
                UnityEngine.Object.Destroy(owned);
            }
            owner = null;
            baseline = null;
            owned = null;
        }

        private void OnDisable() { if (pooled) Release(); }
        private void OnDestroy() { Release(); }
    }

    internal sealed class ScopedPresentationTint : MonoBehaviour
    {
        private static readonly MaterialPropertyBlock colors = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock previousColors = new MaterialPropertyBlock();
        private Renderer owner;
        private object scope;
        private Material baseline, unclamped, originalFrameMaterial;
        private tk2dBaseSprite sprite;
        private bool restoreMode;

        // A late view must never borrow a flash copy: Release destroys it. A renderer
        // already switched by tk2d or the phantom pass owns its new material instead.
        internal static Material BaselineForCopy(Renderer renderer, out bool temporaryOverride)
        {
            temporaryOverride = false;
            Material current = renderer.sharedMaterial;
            ScopedPresentationTint tint = renderer.GetComponent<ScopedPresentationTint>();
            if (tint == null || tint.owner != renderer || tint.unclamped == null || current != tint.unclamped)
                return current;
            temporaryOverride = tint.restoreMode;
            if (temporaryOverride && tint.originalFrameMaterial == tint.baseline && tint.sprite != null)
            {
                tk2dSpriteDefinition frame = tint.sprite.CurrentSprite;
                if (frame != null && frame.materialInst != null) return frame.materialInst;
            }
            return tint.baseline;
        }

        internal static Material BaselineForCopy(Renderer renderer)
        {
            bool temporaryOverride;
            return BaselineForCopy(renderer, out temporaryOverride);
        }

        internal bool IsCurrent(object key)
        {
            return ReferenceEquals(scope, key) && owner != null && OwnsMaterial();
        }

        private static class SpriteMaterialRefresh
        {
            internal static readonly Action<tk2dBaseSprite> Update = (Action<tk2dBaseSprite>)Delegate.CreateDelegate(
                typeof(Action<tk2dBaseSprite>), typeof(tk2dBaseSprite).GetMethod("UpdateMaterial",
                    BindingFlags.Instance | BindingFlags.NonPublic));
        }

        internal static ScopedPresentationTint Begin(Renderer renderer, object scope, tk2dBaseSprite flashSprite)
        {
            Material material = renderer.sharedMaterial;
            if (material == null || !material.HasProperty("_OverrideColor")) return null;
            ScopedPresentationTint tint = renderer.GetComponent<ScopedPresentationTint>();
            if (tint == null) tint = renderer.gameObject.AddComponent<ScopedPresentationTint>();
            tint.Release();
            tint.owner = renderer;
            tint.scope = scope;
            tint.sprite = flashSprite;
            tint.baseline = renderer.sharedMaterial;
            renderer.GetPropertyBlock(tint.previousColors);
            if (flashSprite != null && tint.baseline.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"))
            {
                tint.restoreMode = !flashSprite.usesOverrideMaterial;
                tk2dSpriteDefinition definition = flashSprite.CurrentSprite;
                tint.originalFrameMaterial = definition != null ? definition.materialInst : null;
                if (tint.restoreMode) flashSprite.usesOverrideMaterial = true;
                tint.unclamped = new Material(tint.baseline);
                tint.unclamped.DisableKeyword("BRIGHTNESS_CLAMP_ON");
                tint.unclamped.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
                renderer.sharedMaterial = tint.unclamped;
            }
            return tint;
        }

        internal void Paint(object key, Color color)
        {
            if (!ReferenceEquals(scope, key) || owner == null) return;
            // A child can be repainted before its next registration pass. Rebind
            // through Begin so a new clamped material gets its own temporary copy.
            if (!OwnsMaterial() && Begin(owner, key, sprite) == null) { Release(); return; }
            owner.GetPropertyBlock(colors);
            colors.SetColor("_OverrideColor", color);
            owner.SetPropertyBlock(colors);
            colors.Clear();
        }

        internal Material End(object key) { return ReferenceEquals(scope, key) ? Release() : null; }

        private bool OwnsMaterial() { return owner.sharedMaterial == (unclamped != null ? unclamped : baseline); }

        private Material Release()
        {
            Material result = null;
            tk2dBaseSprite refreshSprite = null;
            if (owner != null)
            {
                owner.SetPropertyBlock(previousColors.isEmpty ? null : previousColors);
                if (OwnsMaterial())
                {
                    result = baseline;
                    if (unclamped != null)
                    {
                        if (sprite != null && sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE)
                        {
                            tk2dSpriteDefinition definition = sprite.CurrentSprite;
                            Material frameMaterial = definition != null ? definition.materialInst : null;
                            if (restoreMode)
                            {
                                sprite.usesOverrideMaterial = false;
                                if (originalFrameMaterial == baseline && frameMaterial != null) result = frameMaterial;
                            }
                            else if (frameMaterial != null && frameMaterial != originalFrameMaterial) refreshSprite = sprite;
                        }
                        owner.sharedMaterial = result;
                    }
                }
            }
            if (unclamped != null) UnityEngine.Object.Destroy(unclamped);
            owner = null;
            scope = null;
            baseline = unclamped = originalFrameMaterial = null;
            sprite = null;
            restoreMode = false;
            previousColors.Clear();
            if (refreshSprite != null) SpriteMaterialRefresh.Update(refreshSprite);
            return result;
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }

    // R10（计划 13.5 / 用户报告）：**非主机侧的敌人没有中毒表现**。
    //
    // 反例（`r1-20260917-220642-199`，T06-01 四端，同一具被毒水 DOT 打着的敌人）：
    //   A（主机） override=1/1 rgba=0.88,1.00,0.93,1.00 poisonSrc=1
    //   B/C/D     override=0/1 rgba=1.00,1.00,1.00,0.00 poisonSrc=0
    // 原生机制（反编译核对）：毒水的 DOT 通过 `GameActor.ApplyEffect` → `effect.ApplyTint(this)`
    // → `RegisterOverrideColor(TintColor, effectIdentifier)` 把 `_OverrideColor` 写到身体精灵上
    // （`decompiled/GameActor.cs:596`、`decompiled/GameActor.cs:1018`），而这一切只在**中毒发生的那一端**
    // 跑；客户端只有一具镜像，谁也没给它注册过覆盖色。
    //
    // 本模块把"这一端看到的敌人状态"广播出去：权威端每 0.1 秒检查自己那些敌人的状态位与当前覆盖色，
    // 有变化就发 `MsgEnemyStatus`；接收端按**同一个原生入口**（`RegisterOverrideColor` /
    // `DeregisterOverrideColor`）在自己那份镜像上登记/注销——不跑 effect，因此不产生任何伤害或抗性结算。
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgEnemyStatus = EnemyStatusWire.Message;
        private const int EnemyStatusRecordSize = EnemyStatusWire.RecordSize; // [0..15] 原状态；[16] EliteKind
        private const float EnemyStatusSendInterval = 0.1f;
        // 有状态在身时的采样间隔：受击闪光只有 0.04 秒宽（见 `TickEnemyStatus` 的说明）。
        private const float EnemyStatusFastInterval = 0.033f;
        private const float EnemyStatusRefreshInterval = 1f;
        // 原生 HealthHaver.FlashOnHit 在0.04秒内从白渐退至CurrentOverrideColor，
        // 用 BraveTime.DeltaTime 推进；稳态颜色与受击序号分开传，不采材质中的瞬态白色。
        private const float EnemyFlashSeconds = 0.04f;

        // 与死亡描述里的状态位共用同一套编号（`EnemyDeathProfiles.Status*`），线上不另起一套。
        private const byte StatusCharmBit = 8;
        // Revision 65 批次⑦：位集从 0x0F 扩到 0x1F —— bit4 = "四个原生标识符之外的染色源"。
        // cheese（`GameActorCheeseEffect.effectIdentifier`）、`BroController` 的 "BroEnrage"、
        // `ShaderProjModifier` 的 shader 属性名……这是一个**开放字符串集合**，按名逐位不可行；
        // 判据（采集端）："四个 `HasSourcedOverrideColor` 都不在，而材质里的覆盖色有效（alpha>0，
        // base 的初始注册是 (1,1,1,0) 即无效）" ⇒ 颜色一定来自其它源，置 bit4。
        // 重放端用合成 key 登记同一份**终值色**：接收端不跑 effect、不需要原始 key 名，覆盖色栈
        // 按 key 覆盖 ⇒ 视觉与权威端一致；读侧循环按 `StatusIdentifiers.Length` 遍历，未知位天然
        // 被忽略（旧端收到 bit4 不会错读，安全方向）。
        private const byte StatusOtherTintBit = 0x10;
        private const byte StatusStunVfxBit = 0x20;
        private const byte StatusGreenFireBit = 0x40;
        private const byte StatusWolfDebuffBit = 0x80;
        private static AIActorDebuffEffect wolfDebuffVisualEffect;

        // 原生注册覆盖色用的来源名：就是 effectIdentifier（`GameActor.ApplyEffect`
        // 里按 "poison"/"fire"/"freeze"/"charm" 判抗性类型，见 `decompiled/GameActor.cs:546`）。
        // 第 5 项是 Revision 65 的合成 key（原生不存在这个名字，只在接收端镜像上注册/注销）。
        private static readonly string[] StatusIdentifiers =
            { "poison", "fire", "freeze", "charm", "etgm-other-tint" };
        private static readonly byte[] StatusBits =
            { EnemyDeathProfiles.StatusPoisoned, EnemyDeathProfiles.StatusBurning,
                EnemyDeathProfiles.StatusFrozen, StatusCharmBit, StatusOtherTintBit };

        private static readonly FieldInfo IndependentDamageFlashersField =
            AccessTools.Field(typeof(HealthHaver), "m_independentDamageFlashers");
        private static readonly FieldInfo MovementIsFleeingField =
            AccessTools.Field(typeof(MovementBehaviorBase), "m_isFleeing");
        private static readonly FieldInfo MovementExtantFearVfxField =
            AccessTools.Field(typeof(MovementBehaviorBase), "m_extantFearVFX");

        private static bool HasAuthoritativeEnemyFearVfx(AIActor actor)
        {
            if (actor == null || actor.behaviorSpeculator == null) return false;
            List<MovementBehaviorBase> behaviors = actor.behaviorSpeculator.MovementBehaviors;
            if (behaviors != null)
            {
                for (int i = 0; i < behaviors.Count; i++)
                {
                    MovementBehaviorBase mb = behaviors[i];
                    if (mb == null) continue;
                    try
                    {
                        if (MovementIsFleeingField != null && (bool)MovementIsFleeingField.GetValue(mb))
                            return true;
                        if (MovementExtantFearVfxField != null && MovementExtantFearVfxField.GetValue(mb) != null)
                            return true;
                    }
                    catch (Exception) { }
                }
            }
            return false;
        }

        private sealed class EnemyStatusSample
        {
            public byte eliteKind;
            public byte flags;
            public Color tint;
            public byte flashSeq;
            public int flashCollider = -1;
        }

        // 实体定义还没到就收到的记录（新生成实体的定义比状态晚一个往返）。
        private sealed class PendingEnemyStatus
        {
            public byte eliteKind;
            public byte flags;
            public Color tint;
            public byte flashSeq;
            public int flashCollider = -1;
            public float until;
        }

        private const int EnemyStatusPendingMax = 64;
        private const float EnemyStatusPendingSeconds = 6f;

        // 受击闪光：权威端按**原生调用**计数（`HealthHaver.FlashOnHit` 的 prefix），
        // 接收端按计数变化在本地跑那段 0.04 秒的时间线。
        private sealed class EnemyFlashState
        {
            public byte seq;          // 权威端：这一具已经闪了几次（回绕）
            public float elapsed = -1f; // 接收端游戏时间进度；负值为未播放/已结束。
            public bool firstFrame;
            public int hitCollider = -1;
            public bool independent;
            public tk2dBaseSprite targetSprite;
            public Color statusBefore;
            public readonly List<EnemyFlashSurface> surfaces = new List<EnemyFlashSurface>();
        }

        private struct EnemyFlashSurface
        {
            internal tk2dBaseSprite sprite;
            internal Renderer renderer;
            internal ScopedPresentationTint tint;
            internal bool outline;
            internal Color outlineColor;
        }

        private readonly Dictionary<int, EnemyFlashState> enemyFlashByEntity =
            new Dictionary<int, EnemyFlashState>();
        private readonly Dictionary<int, byte> enemyFlashSeqSeen = new Dictionary<int, byte>();
        private readonly Dictionary<int, uint> enemyStatusSequenceSeen = new Dictionary<int, uint>();

        private struct ClientDawnCharge
        {
            public EnemyState Target;
            public GameActorBleedEffect Effect;
        }

        private sealed class EnemyStatusState
        {
            public uint Sequence;

            public readonly Dictionary<int, EnemyStatusSample> LastSent =
                new Dictionary<int, EnemyStatusSample>();
            public readonly List<int> PendingScratch = new List<int>();
            public readonly List<ClientDawnCharge> DawnCharges = new List<ClientDawnCharge>();
            public readonly byte[][] PacketScratch = new byte[EnemyStatusSendLimit + 1][];
            public readonly byte[] RecordScratch = new byte[EnemyStatusWire.HeaderSize + EnemyStatusSendLimit * EnemyStatusRecordSize];
            public float PendingTimer;
            public float RefreshTimer;
            public readonly uint[] BaselineBindings = new uint[MaxPeers + 1];
            public float Timer;
            public float ErrorLogAt;
            // 上一拍是否还有敌人带着状态在身：决定这一拍用 10 Hz 还是 30 Hz（见 `TickEnemyStatus`）。
            public bool Active;
            public long Sent;
            public long Changes, Syncs;
            // 受击闪光：权威端记下多少次原生闪光、接收端跑了多少段本地时间线。
            public long FlashNative;

            // 两张独立像素精灵按楼层共享，不加入身体的染色、闪白或黑化材质栈。
            public readonly Sprite[] EliteSprites = new Sprite[3];
            public readonly Dictionary<int, SpriteRenderer> EliteMarkers = new Dictionary<int, SpriteRenderer>();
            public readonly List<int> VfxScratch = new List<int>();
            public readonly Dictionary<string, GameActorEffect> EffectCache =
                new Dictionary<string, GameActorEffect>();
            public long VfxSpawned, VfxRemoved, VfxMissing;
            public long BurningBursts;
            public long enemyStatusReceived, enemyStatusApplied, enemyStatusCleared;
            public long enemyStatusMissing, enemyStatusFailed;
            public long enemyStatusDeferred, enemyStatusDeferredApplied, enemyStatusDeferredExpired;
            public long enemyStatusFlashStarted, enemyStatusFlashFinished;
            public long enemyStatusDeferLogged;
            public long enemyStatusLogged;
        }

        private readonly EnemyStatusState enemyStatusState = new EnemyStatusState();

        private readonly Dictionary<int, PendingEnemyStatus> enemyStatusPending =
            new Dictionary<int, PendingEnemyStatus>();
        private static readonly int EnemyStatusSendLimit = Math.Min(EnemyStatusWire.MaxReceiveRecords, Math.Max(1, (WireProtocol.MaxInnerPayload - EnemyStatusWire.HeaderSize) / EnemyStatusRecordSize));
        private readonly List<int> enemyStatusFlashScratch = new List<int>();

        // 权威端只采原生颜色源终值；材质 _OverrideColor 还会被 FlashOnHit 临时改白。
        private static void ReadEnemyStatus(AIActor actor, out byte flags, out Color tint)
        {
            flags = 0;
            tint = new Color(1f, 1f, 1f, 0f);
            if (actor == null) return;
            // 先读覆盖色终值，再判位：bit4（Revision 65 批次⑦）的判据要同时用到"四位都不在"
            // 与"颜色有效"两个条件，所以颜色必须先到手。
            tint = actor.CurrentOverrideColor;
            try
            {
                if (actor.HasSourcedOverrideColor(StatusIdentifiers[0])) flags |= EnemyDeathProfiles.StatusPoisoned;
                if (actor.HasSourcedOverrideColor(StatusIdentifiers[1])) flags |= EnemyDeathProfiles.StatusBurning;
                if (actor.HasSourcedOverrideColor(StatusIdentifiers[2])) flags |= EnemyDeathProfiles.StatusFrozen;
                if (actor.HasSourcedOverrideColor(StatusIdentifiers[3])) flags |= StatusCharmBit;
            }
            catch (Exception) { }
            try
            {
                // Revision 65 批次⑦：四个标识符位都不在、覆盖色却有效 ⇒ 染色来自"其它源"
                // （cheese / BroEnrage / shader 属性名……开放集合）。判"其它源真的在注册表里"
                // 而不是只看 alpha：受击闪光（`HealthHaver.FlashOnHit`）会把材质临时拉到白
                // （alpha=1）但**不注册源**，只看 alpha 会把每次受击闪光明误报成染色。
                if (flags == 0 && tint.a > 0f)
                {
                    List<string> sources = actor.m_overrideColorSources;
                    if (sources != null)
                    {
                        for (int i = 0; i < sources.Count; i++)
                        {
                            string source = sources[i];
                            if (string.IsNullOrEmpty(source) || source == "base") continue;
                            // 走到这里还没有任何标识符位 ⇒ 这个源必然不是 poison/fire/freeze/charm
                            // （那四个若在，上面已置位且 flags != 0 短路）。
                            flags |= StatusOtherTintBit;
                            break;
                        }
                    }
                }
            }
            catch (Exception) { }
            if (actor.behaviorSpeculator != null
                && actor.behaviorSpeculator.m_extantStunVFX != null)
                flags |= StatusStunVfxBit;
            if (actor.GetEffect("green_fire") is GameActorFireEffect) flags |= StatusGreenFireBit;
            List<GameActorEffect> effects = actor.m_activeEffects;
            List<RuntimeGameActorEffectData> effectData = actor.m_activeEffectData;
            if (effects != null && effectData != null)
            {
                for (int index = 0; index < effects.Count; index++)
                {
                    if (index >= effectData.Count) break;
                    AIActorDebuffEffect debuff = effects[index] as AIActorDebuffEffect;
                    if (debuff != null && effectData[index] != null
                        && effectData[index].instanceOverheadVFX != null)
                    {
                        AIActorDebuffEffect wolfDebuff = WolfDebuffVisualEffect();
                        if (wolfDebuff != null && wolfDebuff.OverheadVFX != null
                            && debuff.OverheadVFX == wolfDebuff.OverheadVFX)
                        {
                            flags |= StatusWolfDebuffBit;
                            break;
                        }
                    }
                }
            }
        }

        private Sprite EnemyEliteSprite(byte kind)
        {
            if (enemyStatusState.EliteSprites[kind] != null) return enemyStatusState.EliteSprites[kind];
            bool swift = kind == (byte)DifficultyEliteKind.Swift;
            string[] rows = swift
                ? new[] { "....ooo....", "...o###o...", "..o#####o..", ".o###o###o.", "o###o.o###o",
                          ".ooo###ooo.", "..o#####o..", ".o###o###o.", "o###ooo###o", ".ooo...ooo." }
                : new[] { "....ooo....", ".ooo###ooo.", "o#########o", "o##ooooo##o", "o##ooooo##o",
                          "o##ooooo##o", ".o##ooo##o.", "..o#####o..", "...o###o...", "....ooo...." };
            Color color = swift ? Color.cyan : new Color(1f, 0.78f, 0.12f);
            Texture2D texture = new Texture2D(11, 10, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    texture.SetPixel(x, 9 - y, rows[y][x] == '#' ? color : rows[y][x] == 'o' ? Color.black : Color.clear);
            texture.Apply();
            return enemyStatusState.EliteSprites[kind] = Sprite.Create(texture, new Rect(0, 0, 11, 10), new Vector2(0.5f, 0.5f), 16f);
        }

        private static void PositionEnemyEliteMarker(AIActor actor, SpriteRenderer marker)
        {
            tk2dBaseSprite body = actor.sprite;
            marker.enabled = body != null && body.renderer != null && body.renderer.enabled
                && !actor.IsGone && !actor.IsBlackPhantom;
            if (!marker.enabled) return;
            Vector2 top = body.WorldTopCenter;
            marker.transform.position = new Vector3(top.x, top.y + 0.75f, body.transform.position.z - 0.5f);
        }

        private void SyncEnemyEliteMarker(int id, AIActor actor, byte eliteKind)
        {
            if (eliteKind == 0 || !actor.gameObject.activeInHierarchy || actor.healthHaver == null || actor.healthHaver.IsDead)
            {
                DropEnemyEliteMarker(id);
                return;
            }
            SpriteRenderer marker;
            if (!enemyStatusState.EliteMarkers.TryGetValue(id, out marker) || marker == null)
            {
                GameObject icon = new GameObject("ETGM_Elite");
                icon.layer = actor.gameObject.layer;
                marker = icon.AddComponent<SpriteRenderer>();
                enemyStatusState.EliteMarkers[id] = marker;
            }
            if (marker.transform.parent != actor.transform) marker.transform.parent = actor.transform;
            Sprite sprite = EnemyEliteSprite(eliteKind);
            if (marker.sprite != sprite) marker.sprite = sprite;
            PositionEnemyEliteMarker(actor, marker);
        }

        private void TickEnemyEliteMarkers()
        {
            if (enemyStatusState.EliteMarkers.Count == 0) return;
            enemyStatusState.VfxScratch.Clear();
            foreach (KeyValuePair<int, SpriteRenderer> pair in enemyStatusState.EliteMarkers)
            {
                EnemyState state;
                if (pair.Value == null || !enemyStates.TryGetValue(pair.Key, out state) || state.actor == null
                    || pair.Value.transform.parent != state.actor.transform || !state.actor.gameObject.activeInHierarchy
                    || state.actor.healthHaver == null || state.actor.healthHaver.IsDead)
                    enemyStatusState.VfxScratch.Add(pair.Key);
                else PositionEnemyEliteMarker(state.actor, pair.Value);
            }
            foreach (int id in enemyStatusState.VfxScratch) DropEnemyEliteMarker(id);
        }

        private void DropEnemyEliteMarker(int id)
        {
            SpriteRenderer marker;
            if (!enemyStatusState.EliteMarkers.TryGetValue(id, out marker)) return;
            if (marker != null)
            {
                marker.enabled = false;
                UnityEngine.Object.Destroy(marker.gameObject);
            }
            enemyStatusState.EliteMarkers.Remove(id);
        }

        private void ResetEnemyEliteMarkers()
        {
            enemyStatusState.VfxScratch.Clear();
            enemyStatusState.VfxScratch.AddRange(enemyStatusState.EliteMarkers.Keys);
            foreach (int id in enemyStatusState.VfxScratch) DropEnemyEliteMarker(id);
            for (int i = 1; i < enemyStatusState.EliteSprites.Length; i++)
            {
                Sprite sprite = enemyStatusState.EliteSprites[i];
                if (sprite == null) continue;
                UnityEngine.Object.Destroy(sprite.texture);
                UnityEngine.Object.Destroy(sprite);
                enemyStatusState.EliteSprites[i] = null;
            }
        }

        private void TickClientDawnCharges()
        {
            List<ClientDawnCharge> charges = enemyStatusState.DawnCharges;
            for (int index = charges.Count - 1; index >= 0; index--)
            {
                ClientDawnCharge charge = charges[index];
                AIActor actor = charge.Target.actor;
                int effectIndex = actor == null ? -1 : actor.m_activeEffects.IndexOf(charge.Effect);
                if (effectIndex >= 0)
                {
                    RuntimeGameActorEffectData data = actor.m_activeEffectData[effectIndex];
                    if (!charge.Target.clientTerminal && actor.healthHaver.IsAlive)
                    {
                        if (actor.enabled) continue;
                        charge.Effect.EffectTick(actor, data);
                        if (!charge.Effect.IsFinished(actor, data, data.elapsed)) continue;
                    }
                    actor.RemoveEffect(charge.Effect);
                }
                charges.RemoveAt(index);
            }
        }

        private void TickEnemyStatus(float dt)
        {
            if (!sessionStarted)
            {
                // 楼层/会话结束：待定记录和上次发过的样本都不该跟着进下一层。
                if (enemyStatusPending.Count > 0 || enemyStatusState.DawnCharges.Count > 0
                    || enemyStatusState.LastSent.Count > 0 || enemyStatusState.EliteMarkers.Count > 0
                    || enemyStatusState.EliteSprites[1] != null || enemyStatusState.EliteSprites[2] != null)
                    ResetEnemyStatusState();
                return;
            }
            TickEnemyEliteMarkers();
            if (!hosting)
            {
                // 客户端也要在这里走一拍：待定记录会过期（实体一直没来），闪光时间线按本端帧跑。
                TickPendingEnemyStatus(dt);
                TickClientDawnCharges();
                // 燃烧中持续冒的火星/火苗（原生 `EffectTick` 的可见那一半，见 `TickBurningSparks`）。
                TickBurningSparks(BraveTime.DeltaTime);
                TickEnemyFlash(dt);
                foreach (KeyValuePair<int, EnemyStatusVfx> pair in enemyStatusVfxByEntity)
                {
                    EnemyState state;
                    if (!enemyStates.TryGetValue(pair.Key, out state) || state.actor == null) continue;
                    AIActor actor = state.actor;
                    GameObject stunVfx = pair.Value.stunVfx;
                    if (stunVfx != null && actor.sprite != null)
                        stunVfx.transform.position = actor.sprite.WorldTopCenter
                            .ToVector3ZUp(stunVfx.transform.position.z);
                    tk2dSpriteAnimator fearVfx = pair.Value.fearVfx;
                    if (fearVfx != null)
                    {
                        if (actor.sprite != null)
                            fearVfx.transform.position = actor.sprite.WorldTopCenter
                                .ToVector3ZUp(fearVfx.transform.position.z);
                        if (!fearVfx.Playing && !fearVfx.IsPlaying("fear_face_vfx"))
                        {
                            fearVfx.transform.parent = null;
                            SpawnManager.Despawn(fearVfx.gameObject);
                            pair.Value.fearVfx = null;
                            enemyStatusState.VfxRemoved++;
                        }
                    }
                    bool positionedOverheadVfx = false;
                    tk2dBaseSprite debuffVfx = pair.Value.debuffVfx;
                    if (debuffVfx != null)
                    {
                        Vector2 position = actor.transform.position.XY();
                        if (actor.specRigidbody != null && actor.specRigidbody.HitboxPixelCollider != null)
                            position = actor.specRigidbody.HitboxPixelCollider.UnitTopCenter.Quantize(0.0625f);
                        debuffVfx.transform.position = position;
                        debuffVfx.renderer.enabled = !actor.IsGone;
                        positionedOverheadVfx = true;
                    }
                    for (int index = 0; index < pair.Value.objects.Count; index++)
                    {
                        GameObject overheadVfx = pair.Value.objects[index];
                        if (overheadVfx == null) continue;
                        GameActorEffect effect = StatusEffectFor(pair.Value.identifiers[index]);
                        Vector2 position = actor.transform.position.XY();
                        if (actor.specRigidbody != null && actor.specRigidbody.HitboxPixelCollider != null)
                            position = (effect.PlaysVFXOnActor
                                ? actor.specRigidbody.HitboxPixelCollider.UnitBottomCenter
                                : actor.specRigidbody.HitboxPixelCollider.UnitTopCenter).Quantize(0.0625f);
                        overheadVfx.transform.position = position;
                        overheadVfx.GetComponent<tk2dBaseSprite>().renderer.enabled = !actor.IsGone;
                        positionedOverheadVfx = true;
                    }
                    if (positionedOverheadVfx && actor.sprite != null) actor.sprite.UpdateZDepth();
                }
                return;
            }
            TickEnemyFlash(dt);
            enemyStatusState.RefreshTimer += dt;
            enemyStatusState.Timer += dt;
            // 采样间隔：没有状态在身时按 10 Hz，有状态时按 30 Hz。
            // 理由（用户报告"主机中毒会闪、其他端不闪" + 实测 `r1-20260917-235511-072`）：
            // 受击闪光不是别的机制，就是 `HealthHaver.FlashOnHit` 把 `_OverrideColor` 在 0.04 秒里
            // 拉到白再放回（`decompiled/HealthHaver.cs:1145-1180`），中毒 DOT 每次结算都会触发，
            // 权威端因此每秒闪 7 次左右（逐帧数出 28 次变化/2 秒）。10 Hz 采样只有约 40% 的窗口能
            // 落在那 0.04 秒里，客户端数到 8 次/2 秒——闪是漏采，不是没同步。30 Hz 下每个 0.04 秒
            // 的窗口里采到两三帧（实测 33 ms 仍只数到 17 次对权威端 29 次，17 ms 才基本追上），
            // 客户端就能照原样把那一下白色重放出来。
            float interval = enemyStatusState.Active ? EnemyStatusFastInterval : EnemyStatusSendInterval;
            if (enemyStatusState.Timer < interval) return;
            enemyStatusState.Timer = 0f;
            bool refresh = enemyStatusState.RefreshTimer >= EnemyStatusRefreshInterval;
            // 新接入/重连席位完成楼层回放后，下一拍直接发全量基线；丢包仍由每秒刷新修复。
            foreach (Peer peer in peers.Values)
            {
                int slot = peer.assignedSlot;
                if (slot < 1 || slot > MaxPeers) continue;
                uint binding = peer.floorReplayedFloor == hostFloorCounter ? peer.originBinding : 0u;
                if (binding != 0 && enemyStatusState.BaselineBindings[slot] != binding) refresh = true;
                enemyStatusState.BaselineBindings[slot] = binding;
            }
            if (refresh) enemyStatusState.RefreshTimer = 0f;
            if (enemyStates.Count == 0 && enemyStatusState.LastSent.Count == 0) return;

            // 既有 MsgEnemyStatus 接收入口最多60条；预算更大也不能发接收端拒绝的批次。
            byte[] packet = enemyStatusState.RecordScratch;
            int count = 0;
            bool sawStatus = false;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                try
                {
                    AIActor actor = kv.Value.actor;
                    if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    byte flags;
                    Color tint;
                    ReadEnemyStatus(actor, out flags, out tint);
                    byte eliteKind = GetAuthoritativeEnemyEliteKind(actor);
                    SyncEnemyEliteMarker(kv.Key, actor, eliteKind);
                    byte eliteAndFear = HasAuthoritativeEnemyFearVfx(actor)
                        ? (byte)(eliteKind | EnemyStatusWire.FearVfxFlag)
                        : eliteKind;
                    if (flags != 0 || (eliteAndFear & EnemyStatusWire.FearVfxFlag) != 0) sawStatus = true;
                    int flashCollider;
                    byte flashSeq = FlashSeqOf(kv.Key, out flashCollider);
                    EnemyStatusSample last;
                    bool changed = !enemyStatusState.LastSent.TryGetValue(kv.Key, out last)
                        || last.eliteKind != eliteAndFear
                        || last.flashSeq != flashSeq
                        || last.flashCollider != flashCollider
                        || last.flags != flags
                        || Mathf.Abs(last.tint.r - tint.r) > 0.02f
                        || Mathf.Abs(last.tint.g - tint.g) > 0.02f
                        || Mathf.Abs(last.tint.b - tint.b) > 0.02f
                        || Mathf.Abs(last.tint.a - tint.a) > 0.02f;
                    if (!changed && !refresh) continue;
                    if (changed) enemyStatusState.Changes++;
                    if (enemyStatusState.enemyStatusLogged < 4)
                    {
                        enemyStatusState.enemyStatusLogged++;
                        LogBoth("enemy status tx id=" + kv.Key + " flags=" + flags
                            + " tint=" + tint.r.ToString("F2") + "," + tint.g.ToString("F2")
                            + "," + tint.b.ToString("F2") + "," + tint.a.ToString("F2"));
                    }
                    EnemyStatusSample sample = last ?? new EnemyStatusSample();
                    sample.eliteKind = eliteAndFear;
                    sample.flags = flags;
                    sample.tint = tint;
                    sample.flashSeq = flashSeq;
                    sample.flashCollider = flashCollider;
                    enemyStatusState.LastSent[kv.Key] = sample;
                    int off = EnemyStatusWire.HeaderSize + count * EnemyStatusRecordSize;
                    ProjectileWire.WriteUInt16(packet, off, (ushort)kv.Key);
                    packet[off + 2] = flags;
                    packet[off + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.r * 255f), 0, 255);
                    packet[off + 4] = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.g * 255f), 0, 255);
                    packet[off + 5] = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.b * 255f), 0, 255);
                    packet[off + 6] = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.a * 255f), 0, 255);
                    // 第 8 个字节从"保留"变成**闪光序号**：接收端看到它变了就按原生时间线在本地闪一下。
                    // 序号只在权威端由 `HealthHaver.FlashOnHit` 的 prefix 递增（见 `NoteEnemyFlash`），
                    // 所以"闪了几次"是原生事实，不是采样猜出来的。
                    packet[off + 7] = flashSeq;
                    if (++enemyStatusState.Sequence == 0) enemyStatusState.Sequence++;
                    ProjectileWire.WriteUInt32(packet, off + 8, enemyStatusState.Sequence);
                    ProjectileWire.WriteUInt32(packet, off + EnemyStatusWire.FlashColliderOffset, unchecked((uint)flashCollider));
                    packet[off + EnemyStatusWire.EliteKindOffset] = eliteAndFear;
                    count++;
                }
                catch (Exception error)
                {
                    if (Time.unscaledTime >= enemyStatusState.ErrorLogAt)
                    {
                        enemyStatusState.ErrorLogAt = Time.unscaledTime + 5f;
                        LogBoth("enemy status sample failed id=" + kv.Key.ToString() + ": " + error.Message);
                    }
                }
                if (count >= EnemyStatusSendLimit)
                {
                    SendEnemyStatusPacket(packet, count);
                    count = 0;
                }
            }
            if (count > 0) SendEnemyStatusPacket(packet, count);
            // 下一拍用哪个间隔：这一拍只要还有敌人带着状态（或正在闪），就继续快采。
            enemyStatusState.Active = sawStatus;
        }

        private void SendEnemyStatusPacket(byte[] packet, int count)
        {
            // 头四个字节必须是产品自己的 magic：接收端的 `IsCompleteWorldEnvelope` 会对
            // 内层载荷再跑一次 `IsCompletePacket`，那里第一件事就是校验 magic。
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = MsgEnemyStatus;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            if (count != EnemyStatusSendLimit)
            {
                byte[] exact = enemyStatusState.PacketScratch[count];
                if (exact == null) exact = enemyStatusState.PacketScratch[count] = new byte[EnemyStatusWire.HeaderSize + count * EnemyStatusRecordSize];
                Buffer.BlockCopy(packet, 0, exact, 0, exact.Length);
                packet = exact;
            }
            BroadcastWorldPacket(packet);
            enemyStatusState.Sent += count;
        }

        // 接收端：按**同一个原生入口**登记/注销覆盖色——原生 `ApplyEffect` 做的就是
        // `RegisterOverrideColor(TintColor, effectIdentifier)`，`RemoveEffect` 做的是
        // `DeregisterOverrideColor(effectIdentifier)`，这里一字不差地照做，只是不跑 effect 本身。
        private void HandleEnemyStatus(byte[] data)
        {
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int off = EnemyStatusWire.HeaderSize + i * EnemyStatusRecordSize;
                if (off + EnemyStatusRecordSize > data.Length) break;
                int id = BitConverter.ToUInt16(data, off);
                byte flags = data[off + 2];
                Color tint = new Color(data[off + 3] / 255f, data[off + 4] / 255f,
                    data[off + 5] / 255f, data[off + 6] / 255f);
                byte flashSeq = data[off + 7];
                uint sequence = BitConverter.ToUInt32(data, off + 8);
                int flashCollider = BitConverter.ToInt32(data, off + EnemyStatusWire.FlashColliderOffset);
                byte eliteKind = data[off + EnemyStatusWire.EliteKindOffset];
                enemyStatusState.enemyStatusReceived++;
                if (IsEnemyTombstoned(id)) continue;
                uint seen;
                if (enemyStatusSequenceSeen.TryGetValue(id, out seen)
                    && unchecked((int)(sequence - seen)) <= 0) continue;
                EnemyState state;
                AIActor actor = null;
                if (enemyStates.TryGetValue(id, out state)) actor = state.actor;
                if (actor == null)
                {
                    // 实体定义还没到（新生成实体的定义比状态晚一个往返，实测每个客户端每轮
                    // 3 条）。**先存下来**，等镜像建出来再落上去：直接丢的话，颜色不再变化的
                    // 稳态状态在这一端就永远不显示（上一版就是直接丢，计数 `miss=3`）。
                    enemyStatusState.enemyStatusMissing++;
                    DeferEnemyStatus(id, flags, tint, flashSeq, flashCollider, eliteKind);
                    if (enemyStatusPending.ContainsKey(id)) enemyStatusSequenceSeen[id] = sequence;
                    continue;
                }
                enemyStatusSequenceSeen[id] = sequence;
                enemyStatusPending.Remove(id);
                // 闪光序号变了就按**原生时间线**在本地闪一下：0.04 秒里由本端的帧把材质拉到白，
                // 到点再放回稳态色。这样闪的时长不受采样时点影响（§11.82 第 8 节那条未决项）。
                ReceiveEnemyFlashSequence(id, flashSeq, flashCollider);
                ApplyEnemyStatusToActor(id, actor, flags, tint, eliteKind);
            }
        }

        // 闪光记录没有射手或命中 ID；同一碰撞体上的近时接触也不能证明是同一次命中。
        // 首份快照建立基线，不把迟到实体/重连收到的历史累计序号伪装成新受击。
        // 即时和待定记录走同一入口；序号回绕仍由不等比较识别。
        private void ReceiveEnemyFlashSequence(int id, byte flashSeq, int flashCollider = -1)
        {
            byte seen;
            if (enemyFlashSeqSeen.TryGetValue(id, out seen) && seen != flashSeq)
            {
                EnemyFlashState flash;
                if (!enemyFlashByEntity.TryGetValue(id, out flash))
                {
                    flash = new EnemyFlashState();
                    enemyFlashByEntity[id] = flash;
                }
                flash.elapsed = 0f;
                flash.firstFrame = true;
                flash.hitCollider = flashCollider;
                enemyStatusState.enemyStatusFlashStarted++;
            }
            enemyFlashSeqSeen[id] = flashSeq;
        }

        // 权威端：`HealthHaver.FlashOnHit` 的 prefix 在这里记一次"这一具开始闪了"。
        // 只计数，不改变原生行为（prefix 返回 true，原方法照跑）。
        private void NoteEnemyFlash(HealthHaver haver, PixelCollider hitPixelCollider)
        {
            if (haver == null || haver.gameActor == null) return;
            int instance = haver.gameActor.gameObject != null
                ? haver.gameActor.gameObject.GetInstanceID() : 0;
            if (instance == 0) return;
            int id = EnemyIdOfInstance(instance);
            if (id < 0) return;
            EnemyFlashState flash;
            if (!enemyFlashByEntity.TryGetValue(id, out flash))
            {
                flash = new EnemyFlashState();
                enemyFlashByEntity[id] = flash;
            }
            flash.seq++;
            flash.hitCollider = -1;
            Dictionary<PixelCollider, tk2dBaseSprite> independent =
                (Dictionary<PixelCollider, tk2dBaseSprite>)IndependentDamageFlashersField.GetValue(haver);
            if (hitPixelCollider != null && independent != null && independent.ContainsKey(hitPixelCollider))
                flash.hitCollider = haver.specRigidbody.PixelColliders.IndexOf(hitPixelCollider);
            enemyStatusState.FlashNative++;
        }

        // 本端实体表里，这个 GameObject 实例对应哪个线上 id（权威端自己那一份）。
        private int EnemyIdOfInstance(int instance)
        {
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                AIActor actor = kv.Value.actor;
                if (actor == null || actor.gameObject == null) continue;
                if (actor.gameObject.GetInstanceID() == instance) return kv.Key;
            }
            return -1;
        }

        private byte FlashSeqOf(int id, out int flashCollider)
        {
            EnemyFlashState flash;
            enemyFlashByEntity.TryGetValue(id, out flash);
            flashCollider = flash != null ? flash.hitCollider : -1;
            return flash != null ? flash.seq : (byte)0;
        }

        // 客户端按原生游戏delta推进白→稳态的渐退曲线，结束时恢复当前源色。
        private void TickEnemyFlash(float dt)
        {
            if (enemyFlashByEntity.Count == 0) return;
            enemyStatusFlashScratch.Clear();
            foreach (KeyValuePair<int, EnemyFlashState> kv in enemyFlashByEntity)
            {
                EnemyState state;
                AIActor actor = null;
                if (enemyStates.TryGetValue(kv.Key, out state)) actor = state.actor;
                if (actor == null)
                {
                    RestoreEnemyFlash(null, kv.Value);
                    enemyStatusFlashScratch.Add(kv.Key);
                    continue;
                }
                if (kv.Value.elapsed < 0f) continue; // 权威端那份只有计数，没有时间线
                if (kv.Value.firstFrame)
                {
                    if (kv.Value.surfaces.Count != 0) RestoreEnemyFlash(actor, kv.Value);
                    kv.Value.firstFrame = false;
                    kv.Value.statusBefore = actor.CurrentOverrideColor;
                    kv.Value.independent = kv.Value.hitCollider >= 0;
                    kv.Value.targetSprite = null;
                    if (kv.Value.independent)
                    {
                        Dictionary<PixelCollider, tk2dBaseSprite> independent =
                            (Dictionary<PixelCollider, tk2dBaseSprite>)IndependentDamageFlashersField.GetValue(actor.healthHaver);
                        if (independent != null && kv.Value.hitCollider < actor.specRigidbody.PixelColliders.Count)
                            independent.TryGetValue(actor.specRigidbody.PixelColliders[kv.Value.hitCollider], out kv.Value.targetSprite);
                    }
                    actor.OverrideColorOverridden = true;
                }
                else kv.Value.elapsed += BraveTime.DeltaTime;
                if (kv.Value.elapsed < EnemyFlashSeconds)
                {
                    try
                    {
                        List<tk2dBaseSprite> bodies = actor.healthHaver.bodySprites;
                        for (int index = -1; index < bodies.Count; index++)
                        {
                            tk2dBaseSprite sprite = index < 0 ? actor.sprite : bodies[index];
                            if (!kv.Value.independent || sprite == kv.Value.targetSprite)
                                AddEnemyFlashSprite(actor, kv.Value, sprite, false);
                        }
                        float t = 1f - kv.Value.elapsed / EnemyFlashSeconds;
                        foreach (EnemyFlashSurface surface in kv.Value.surfaces)
                            if (surface.tint != null)
                                surface.tint.Paint(kv.Value, Color.Lerp(surface.outline
                                    ? surface.outlineColor : actor.CurrentOverrideColor, Color.white, t));
                    }
                    catch (Exception) { }
                    continue;
                }
                kv.Value.elapsed = -1f;
                try
                {
                    RestoreEnemyFlash(actor, kv.Value);
                }
                catch (Exception) { }
                enemyStatusState.enemyStatusFlashFinished++;
            }
            for (int i = 0; i < enemyStatusFlashScratch.Count; i++)
            {
                enemyFlashByEntity.Remove(enemyStatusFlashScratch[i]);
                enemyFlashSeqSeen.Remove(enemyStatusFlashScratch[i]);
            }
        }

        private static void AddEnemyFlashSprite(AIActor actor, EnemyFlashState flash, tk2dBaseSprite sprite, bool registered)
        {
            if (sprite == null || sprite.renderer == null) return;
            if (!AddEnemyFlashSurface(actor, flash, sprite, false, registered)) return;
            tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(sprite);
            for (int index = 0; index < outlines.Length; index++)
                AddEnemyFlashSurface(actor, flash, outlines[index], true, registered);
        }

        private static bool AddEnemyFlashSurface(AIActor actor, EnemyFlashState flash, tk2dBaseSprite sprite, bool outline, bool registered)
        {
            if (sprite == null || sprite.renderer == null) return false;
            Renderer renderer = sprite.renderer;
            for (int i = 0; i < flash.surfaces.Count; i++)
            {
                EnemyFlashSurface existing = flash.surfaces[i];
                if (existing.renderer != renderer) continue;
                if (existing.tint != null && existing.tint.IsCurrent(flash)) return false;
                // The renderer survived a material swap. Retire only the old lease;
                // Release never writes its baseline over an external replacement.
                if (existing.tint != null) existing.tint.End(flash);
                flash.surfaces.RemoveAt(i);
                break;
            }
            ScopedPresentationTint tint = ScopedPresentationTint.Begin(renderer, flash, outline ? null : sprite);
            if (tint == null) return false;
            Color source = outline ? renderer.sharedMaterial.GetColor("_OverrideColor") : actor.CurrentOverrideColor;
            flash.surfaces.Add(new EnemyFlashSurface { sprite = sprite, renderer = renderer, tint = tint, outline = outline, outlineColor = source });
            if (registered) tint.Paint(flash, Color.Lerp(source, Color.white, 1f - flash.elapsed / EnemyFlashSeconds));
            return true;
        }

        private void SyncRegisteredEnemyStatusBodies(AIActor actor)
        {
            if (!actor.OverrideColorOverridden)
            {
                SyncMirrorOverrideMaterial(actor);
                return;
            }
            foreach (KeyValuePair<int, EnemyFlashState> pair in enemyFlashByEntity)
            {
                EnemyState state;
                if (pair.Value.elapsed < 0f || !enemyStates.TryGetValue(pair.Key, out state) || state.actor != actor) continue;
                foreach (tk2dBaseSprite sprite in actor.healthHaver.bodySprites)
                    if (!pair.Value.independent || sprite == pair.Value.targetSprite)
                        AddEnemyFlashSprite(actor, pair.Value, sprite, true);
                return;
            }
        }

        private void ApplyEnemyFlashToBossChild(int id, AIActor actor, BossChildView part)
        {
            EnemyFlashState flash;
            if (!enemyFlashByEntity.TryGetValue(id, out flash) || flash.elapsed < 0f || flash.firstFrame) return;
            tk2dBaseSprite source = part.source, sprite = part.sprite;
            if (flash.independent)
            {
                if (source != flash.targetSprite) return;
            }
            else if (part.statusMaterial == null && !actor.healthHaver.bodySprites.Contains(source)) return;
            AddEnemyFlashSprite(actor, flash, sprite, true);
        }

        private void DropEnemyFlash(int id, AIActor actor)
        {
            EnemyFlashState flash;
            if (enemyFlashByEntity.TryGetValue(id, out flash) && flash.elapsed >= 0f)
                RestoreEnemyFlash(actor, flash);
            enemyFlashByEntity.Remove(id);
            enemyFlashSeqSeen.Remove(id);
        }

        private static void RestoreEnemyFlash(AIActor actor, EnemyFlashState flash)
        {
            Color color = actor != null ? actor.CurrentOverrideColor : default(Color);
            bool statusChanged = actor != null && !color.Equals(flash.statusBefore);
            foreach (EnemyFlashSurface surface in flash.surfaces)
            {
                if (surface.tint == null) continue;
                Material material = surface.tint.End(flash);
                if (!surface.outline && statusChanged && material != null && material.HasProperty("_OverrideColor")
                    && !material.GetColor("_OverrideColor").Equals(color))
                {
                    if (surface.sprite != null) surface.sprite.usesOverrideMaterial = true;
                    OwnedPresentationMaterial.Get(surface.renderer).SetColor("_OverrideColor", color);
                }
            }
            flash.surfaces.Clear();
            if (actor != null) actor.OverrideColorOverridden = false;
        }

        // 镜像只同步标识、覆盖色与 VFX，不跑 effect。
        private void ApplyEnemyStatusToActor(int id, AIActor actor, byte flags, Color tint, byte eliteKind)
        {
            byte pureEliteKind = (byte)(eliteKind & EnemyStatusWire.EliteKindMask);
            bool fearVfx = (eliteKind & EnemyStatusWire.FearVfxFlag) != 0;
            SyncEnemyEliteMarker(id, actor, pureEliteKind);
            // 与 `StatusIdentifiers` 一一对应（Revision 65 起 5 项：四个原生标识符 + 合成 key）。
            for (int b = 0; b < StatusIdentifiers.Length; b++)
            {
                bool wanted = (flags & StatusBits[b]) != 0;
                bool present = false;
                try { present = actor.HasSourcedOverrideColor(StatusIdentifiers[b]); }
                catch (Exception) { enemyStatusState.enemyStatusFailed++; continue; }
                try
                {
                    if (wanted && !present)
                    {
                        actor.RegisterOverrideColor(tint, StatusIdentifiers[b]);
                        enemyStatusState.enemyStatusApplied++;
                    }
                    else if (!wanted && present)
                    {
                        actor.DeregisterOverrideColor(StatusIdentifiers[b]);
                        enemyStatusState.enemyStatusCleared++;
                    }
                    else if (wanted && present)
                    {
                        // 颜色本身在变（中毒计量渐入）：同一个来源名重复注册就是覆盖，
                        // 与原生 `RegisterOverrideColor` 的行为一致。
                        actor.RegisterOverrideColor(tint, StatusIdentifiers[b]);
                    }
                }
                catch (Exception e)
                {
                    enemyStatusState.enemyStatusFailed++;
                    if (enemyStatusState.enemyStatusLogged < 4)
                    {
                        enemyStatusState.enemyStatusLogged++;
                        LogBoth("enemy status rx failed src=" + StatusIdentifiers[b]
                            + " err=" + e.GetType().Name + ":" + e.Message);
                    }
                }
            }
            actor.CanTargetPlayers = (flags & StatusCharmBit) == 0;
            if ((flags & EnemyDeathProfiles.StatusFrozen) == 0 && actor.IsFrozen) actor.IsFrozen = false;
            SyncMirrorOverrideMaterial(actor);
            BossChildren children;
            if (!actor.OverrideColorOverridden && bossChildren.TryGetValue(id, out children))
                foreach (BossChildView part in children.statusViews)
                {
                    Material material = OwnedPresentationMaterial.Get(part.sprite.renderer);
                    if (material != null) material.SetColor("_OverrideColor", actor.CurrentOverrideColor);
                }
            // R10/R11（用户报告「怪物死亡的粒子特效在非主机端不渲染」）：状态效果**自己挂在身上**的
            // VFX（`GameActorEffect.OverheadVFX`）也是同一条道理——接收端不跑 effect，所以它从来没被
            // 建出来过（实测 `r1-20260918-021211-888`：毒死时主机有 `VFX_Poison_Status`，
            // 三个客户端 `missing=[VFX_Poison_Status,...]`）。这里按原生 `GameActor.ApplyEffect`
            // 的同一串调用补一份**纯表现**的：位置/高度/挂到身体精灵上照做，不登记 effect、
            // 不跑 tick、不产生任何伤害或抗性。
            SyncEnemyStatusVfx(id, actor, flags, fearVfx);
        }

        // 这一具镜像身上"状态 VFX"的登记表：实体没了/状态清了就要销毁，不能让它们留在场景里。
        private sealed class EnemyStatusVfx
        {
            public readonly List<string> identifiers = new List<string>();
            public readonly List<GameObject> objects = new List<GameObject>();
            public GameObject stunVfx;
            public tk2dSpriteAnimator fearVfx;
            public tk2dBaseSprite debuffVfx;
            public bool redFire, greenFire;
            // 燃烧中持续爆发的两个计数器（原生 `GameActorFireEffect.EffectTick` 的同一套速率）。
            public float emberCounter;
            public float flameCounter;
            public float greenEmberCounter;
            public float greenFlameCounter;
        }

        private readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity =
            new Dictionary<int, EnemyStatusVfx>();

        private static AIActorDebuffEffect WolfDebuffVisualEffect()
        {
            if (wolfDebuffVisualEffect == null)
            {
                CompanionItem item = PickupObjectDatabase.GetById(492) as CompanionItem;
                if (item == null || string.IsNullOrEmpty(item.CompanionGuid)) return null;
                wolfDebuffVisualEffect = ResolveWolfDebuff(new Guid(item.CompanionGuid));
            }
            return wolfDebuffVisualEffect;
        }

        // 按 `effectIdentifier` 从**本端自己的** goop 定义表里找那个效果（定义表是 R4 同步过来的，
        // 所以四端拿到的是同一份数据；找不到就计数，不猜预制体名）。
        private GameActorEffect StatusEffectFor(string identifier)
        {
            GameActorEffect cached;
            if (enemyStatusState.EffectCache.TryGetValue(identifier, out cached) && cached != null) return cached;
            if (identifier == "green_fire")
            {
                Gun source = (Gun)PickupObjectDatabase.GetById(722);
                GameActorFireEffect green = source.DefaultModule.projectiles[0].fireEffect;
                enemyStatusState.EffectCache[identifier] = green;
                return green;
            }
            GameActorEffect found = null;
            GameActorEffect typed = null;
            try
            {
                for (int i = 0; i < goopState.goopDefinitions.Count; i++)
                {
                    GoopDefinition definition = goopState.goopDefinitions[i];
                    if (definition == null) continue;
                    GameActorEffect[] candidates = { definition.fireEffect, definition.HealthModifierEffect,
                        definition.SpeedModifierEffect, definition.CharmModifierEffect,
                        definition.CheeseModifierEffect };
                    for (int c = 0; c < candidates.Length; c++)
                    {
                        GameActorEffect candidate = candidates[c];
                        if (candidate == null) continue;
                        // 1) 标识精确匹配且真的带 `OverheadVFX` 的优先（毒就是这一路）。
                        if (found == null && candidate.effectIdentifier == identifier
                            && candidate.OverheadVFX != null) found = candidate;
                        // 2) 火的可见表现不在 `OverheadVFX` 上（这个构建里它是空的），而在
                        //    `GameActorFireEffect` 自己的速率参数上，所以按**效果类型**兜底：
                        //    标识叫什么由数据决定，不能假设它就叫 "fire"
                        //    （实测 `r1-20260918-024710-071`：客户端 `peak=0` 而主机 `host=37`）。
                        if (typed == null && identifier == "fire" && candidate is GameActorFireEffect
                            && !((GameActorFireEffect)candidate).IsGreenFire)
                            typed = candidate;
                    }
                }
            }
            catch (Exception) { }
            if (found == null) found = typed;
            if (found != null) enemyStatusState.EffectCache[identifier] = found;
            return found;
        }

        private void SyncEnemyStatusVfx(int id, AIActor actor, byte flags, bool fearVfx)
        {
            if (actor == null) return;
            // 只有四个**原生**标识符有配对的 `OverheadVFX`（`GameActorEffect` 预制体）；
            // Revision 65 的 bit4（合成 key "etgm-other-tint"）是纯染色——终值色已由
            // `ApplyEnemyStatusToActor` 登记，原生不存在叫这个名字的 effect ⇒ 下面的循环在第 4 项
            // 止步：既不越界索引 `bits[4]`，也不会拿合成名去 `StatusEffectFor` 空查、每拍误增
            // `enemyStatusVfxMissing`。
            EnemyStatusVfx entry;
            if (!enemyStatusVfxByEntity.TryGetValue(id, out entry))
            {
                if (!fearVfx && (flags == 0 || flags == StatusOtherTintBit)) return;
                entry = new EnemyStatusVfx();
                enemyStatusVfxByEntity[id] = entry;
            }
            if ((flags & StatusStunVfxBit) != 0 && entry.stunVfx == null)
            {
                entry.stunVfx = actor.PlayEffectOnActor(ResourceCache.Acquire("Global VFX/VFX_Stun") as GameObject,
                    (actor.sprite.WorldTopCenter - actor.CenterPosition).WithX(0f),
                    attached: true, alreadyMiddleCenter: true);
                enemyStatusState.VfxSpawned++;
            }
            else if ((flags & StatusStunVfxBit) == 0 && entry.stunVfx != null)
            {
                entry.stunVfx.transform.parent = null;
                SpawnManager.Despawn(entry.stunVfx);
                entry.stunVfx = null;
                enemyStatusState.VfxRemoved++;
            }
            if (fearVfx && entry.fearVfx == null)
            {
                GameObject fearPrefab = ResourceCache.Acquire("Global VFX/VFX_Fear") as GameObject;
                if (fearPrefab != null && actor.sprite != null)
                {
                    GameObject fearObj = actor.PlayEffectOnActor(fearPrefab,
                        (actor.sprite.WorldTopCenter - actor.CenterPosition).WithX(0f),
                        attached: true, alreadyMiddleCenter: true);
                    if (fearObj != null)
                    {
                        entry.fearVfx = fearObj.GetComponent<tk2dSpriteAnimator>();
                        if (entry.fearVfx != null && !entry.fearVfx.IsPlaying("fear_face_vfx"))
                            entry.fearVfx.Play("fear_face_vfx");
                        enemyStatusState.VfxSpawned++;
                    }
                }
            }
            else if (fearVfx && entry.fearVfx != null)
            {
                if (!entry.fearVfx.IsPlaying("fear_face_vfx"))
                    entry.fearVfx.Play("fear_face_vfx");
            }
            else if (!fearVfx && entry.fearVfx != null)
            {
                if (entry.fearVfx.IsPlaying("fear_face_vfx"))
                {
                    entry.fearVfx.Play("fear_face_vfx_out");
                }
                else if (!entry.fearVfx.Playing)
                {
                    entry.fearVfx.transform.parent = null;
                    SpawnManager.Despawn(entry.fearVfx.gameObject);
                    entry.fearVfx = null;
                    enemyStatusState.VfxRemoved++;
                }
            }
            entry.redFire = (flags & EnemyDeathProfiles.StatusBurning) != 0;
            entry.greenFire = (flags & StatusGreenFireBit) != 0;
            if ((flags & StatusWolfDebuffBit) != 0 && entry.debuffVfx == null)
            {
                AIActorDebuffEffect wolfDebuff = WolfDebuffVisualEffect();
                if (wolfDebuff != null && wolfDebuff.OverheadVFX != null)
                {
                    GameObject clone = UnityEngine.Object.Instantiate(wolfDebuff.OverheadVFX);
                    clone.transform.parent = actor.transform;
                    tk2dBaseSprite sprite = clone.GetComponent<tk2dBaseSprite>();
                    if (actor.healthHaver.IsBoss)
                        clone.transform.position = actor.specRigidbody.HitboxPixelCollider.UnitTopCenter;
                    else
                    {
                        Bounds bounds = actor.sprite.GetBounds();
                        Vector3 position = actor.transform.position
                            + new Vector3((bounds.max.x + bounds.min.x) / 2f, bounds.max.y, 0f).Quantize(0.0625f);
                        clone.transform.position = actor.sprite.WorldCenter.ToVector3ZUp().WithY(position.y);
                    }
                    sprite.HeightOffGround = 0.5f;
                    actor.sprite.AttachRenderer(sprite);
                    sprite.renderer.enabled = !actor.IsGone;
                    entry.debuffVfx = sprite;
                    enemyStatusState.VfxSpawned++;
                }
            }
            else if ((flags & StatusWolfDebuffBit) == 0 && entry.debuffVfx != null)
            {
                UnityEngine.Object.Destroy(entry.debuffVfx.gameObject);
                entry.debuffVfx = null;
                enemyStatusState.VfxRemoved++;
            }
            for (int b = 0; b < 4 && b < StatusIdentifiers.Length; b++)
            {
                string identifier = StatusIdentifiers[b];
                bool wanted = (flags & StatusBits[b]) != 0;
                bool present = false;
                for (int i = 0; i < entry.identifiers.Count; i++)
                {
                    if (entry.identifiers[i] != identifier) continue;
                    if (identifier == "fire" || (i < entry.objects.Count && entry.objects[i] != null)) present = true;
                    break;
                }
                if (wanted == present) continue;
                if (wanted)
                {
                    GameActorEffect effect = StatusEffectFor(identifier);
                    if (effect == null)
                    {
                        enemyStatusState.VfxMissing++;
                        continue;
                    }
                    try
                    {
                        // 名字保持原生预制体自己的名字（不加前缀）：接收端建出来的对象要和权威端
                        // 那一刻出现的对象**同名**，逐端按名字对比才有意义；来源 identifier 只记账。
                        int spawned = 0;
                        if (effect.OverheadVFX != null)
                        {
                            GameObject clone = UnityEngine.Object.Instantiate(effect.OverheadVFX);
                            clone.transform.parent = actor.transform;
                            tk2dBaseSprite sprite = clone.GetComponent<tk2dBaseSprite>();
                            if (actor.sprite != null)
                            {
                                Bounds bounds = actor.sprite.GetBounds();
                                float y = actor.transform.position.y + bounds.max.y;
                                if (effect.PlaysVFXOnActor) y = actor.transform.position.y + bounds.min.y;
                                clone.transform.position = actor.sprite.WorldCenter.ToVector3ZUp().WithY(y);
                            }
                            else
                            {
                                clone.transform.position = actor.transform.position;
                            }
                            if (sprite != null)
                            {
                                sprite.HeightOffGround = 0.5f;
                                if (actor.sprite != null) actor.sprite.AttachRenderer(sprite);
                            }
                            entry.objects.Add(clone);
                            spawned++;
                        }
                        // 注意：这个构建**没有**"挂在身上的火焰 sprite"这一路——`GameActorFireEffect.FlameVfx`
                        // 只被声明、从不实例化（反编译里除了声明只剩判空），四端实测
                        // `flamesOnBody=0`（连主机自己也没有，`r1-20260918-023733-170`），所以这里
                        // 也**不**建它：接收端的画面必须与权威端**看得见的东西**一致，不能多放。
                        // 燃烧在画面上真正可见的两样是覆盖色（上面已同步）与持续冒的火星/火苗
                        // （`EffectTick` 的两个爆发，见 `TickBurningSparks`）。
                        // 燃烧这一路**没有**对象要建（`OverheadVFX` 是空的），它的可见表现由
                        // `TickBurningSparks` 每帧发火星/火苗负责——所以"这一具身上有火"这件事
                        // 必须照样登记，否则那条 tick 永远看不到它（第一次实跑
                        // `r1-20260918-024333-558` 就是这里：客户端 `peak=0`，主机 `host=37`）。
                        bool ticked = effect is GameActorFireEffect;
                        if (spawned == 0 && !ticked)
                        {
                            enemyStatusState.VfxMissing++;
                            continue;
                        }
                        if (spawned == 0) entry.objects.Add(null);
                        entry.identifiers.Add(identifier);
                        enemyStatusState.VfxSpawned += spawned;
                    }
                    catch (Exception error)
                    {
                        enemyStatusState.VfxMissing++;
                        if (enemyStatusState.enemyStatusLogged < 8)
                        {
                            enemyStatusState.enemyStatusLogged++;
                            LogBoth("enemy status vfx spawn failed src=" + identifier
                                + " err=" + error.GetType().Name + ":" + error.Message);
                        }
                    }
                }
                else
                {
                    for (int i = entry.identifiers.Count - 1; i >= 0; i--)
                    {
                        if (entry.identifiers[i] != identifier) continue;
                        entry.identifiers.RemoveAt(i);
                        if (i >= entry.objects.Count) continue;
                        GameObject existing = entry.objects[i];
                        entry.objects.RemoveAt(i);
                        if (existing == null) continue;
                        try { UnityEngine.Object.Destroy(existing); enemyStatusState.VfxRemoved++; }
                        catch (Exception) { }
                    }
                }
            }
        }

        // 客户端：燃烧中的敌人身上**持续**冒的火星与火苗。原生 `GameActorFireEffect.EffectTick`
        // 每帧按速率累加再爆发（`decompiled/GameActorFireEffect.cs:74-114`）：
        //   * 火星 `EMBERS_SWIRLING`：30/秒，且只在 `ShaderQuality == HIGH` 时发；
        //   * 火苗 `STRAIGHT_UP_FIRE`（绿火是 `STRAIGHT_UP_GREEN_FIRE`）：
        //     `round(flameNumPerSquareUnit * 0.5 * min(30, 面积))`/秒。
        // 接收端不跑 effect，所以这两股"看得见的火"要按同一套公式自己发；伤害与点燃判定仍然只在
        // 权威端（这里只调用 `GlobalSparksDoer`，不碰 `HealthHaver`）。
        private void TickBurningSparks(float dt)
        {
            if (dt <= 0f) return;
            float quality = 1f;
            try
            {
                quality = GameManager.Options != null
                    && GameManager.Options.ShaderQuality == GameOptions.GenericHighMedLowOption.HIGH
                    ? 1f : 0f;
            }
            catch (Exception) { quality = 0f; }
            foreach (KeyValuePair<int, EnemyStatusVfx> pair in enemyStatusVfxByEntity)
            {
                EnemyStatusVfx entry = pair.Value;
                if (entry == null || (!entry.redFire && !entry.greenFire)) continue;
                AIActor actor = null;
                try
                {
                    EnemyState state;
                    if (enemyStates.TryGetValue(pair.Key, out state)) actor = state.actor;
                }
                catch (Exception) { actor = null; }
                if (actor == null || actor.specRigidbody == null
                    || actor.specRigidbody.HitboxPixelCollider == null) continue;
                Vector2 bottomLeft = actor.specRigidbody.HitboxPixelCollider.UnitBottomLeft;
                Vector2 topRight = actor.specRigidbody.HitboxPixelCollider.UnitTopRight;
                Vector2 dimensions = actor.specRigidbody.HitboxPixelCollider.UnitDimensions;
                Vector2 half = dimensions / 2f;
                Vector2 min = bottomLeft;
                Vector2 max = topRight;
                PixelCollider ground = actor.specRigidbody.GetPixelCollider(ColliderType.Ground);
                if (ground != null && ground.ColliderGenerationMode == PixelCollider.PixelColliderGeneration.Manual)
                {
                    min = Vector2.Min(min, ground.UnitBottomLeft);
                    max = Vector2.Max(max, ground.UnitTopRight);
                }
                min += Vector2.Min(half * 0.15f, new Vector2(0.25f, 0.25f));
                max -= Vector2.Min(half * 0.15f, new Vector2(0.25f, 0.25f));
                max.y -= Mathf.Min(half.y * 0.1f, 0.1f);
                for (int fireIndex = 0; fireIndex < 2; fireIndex++)
                {
                    bool green = fireIndex == 1;
                    if (!(green ? entry.greenFire : entry.redFire)) continue;
                    GameActorFireEffect fire = StatusEffectFor(green ? "green_fire" : "fire") as GameActorFireEffect;
                    float embers = green ? entry.greenEmberCounter : entry.emberCounter;
                    if (quality > 0f)
                    {
                        embers += 30f * dt;
                        if (embers > 1f)
                        {
                            int count = Mathf.FloorToInt(embers);
                            embers -= count;
                            try
                            {
                                GlobalSparksDoer.DoRandomParticleBurst(count, bottomLeft, topRight,
                                    new Vector3(1f, 1f, 0f), 120f, 0.75f, null, null, null,
                                    GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
                                enemyStatusState.BurningBursts++;
                            }
                            catch (Exception) { }
                        }
                    }
                    if (green) entry.greenEmberCounter = embers;
                    else entry.emberCounter = embers;
                    if (fire == null) continue;
                    int perSecond = Mathf.RoundToInt((float)fire.flameNumPerSquareUnit * 0.5f
                        * Mathf.Min(30f, dimensions.x * dimensions.y));
                    float flames = (green ? entry.greenFlameCounter : entry.flameCounter) + dt * perSecond;
                    if (flames > 1f)
                    {
                        int count = Mathf.FloorToInt(flames);
                        flames -= count;
                        try
                        {
                            GlobalSparksDoer.DoRandomParticleBurst(count, min, max, Vector3.zero, 0f, 0f,
                                null, null, null, fire.IsGreenFire
                                    ? GlobalSparksDoer.SparksType.STRAIGHT_UP_GREEN_FIRE
                                    : GlobalSparksDoer.SparksType.STRAIGHT_UP_FIRE);
                            enemyStatusState.BurningBursts++;
                        }
                        catch (Exception) { }
                    }
                    if (green) entry.greenFlameCounter = flames;
                    else entry.flameCounter = flames;
                }
            }
        }

        // 实体退场（死亡/移除）时把它身上的状态 VFX 一起收掉：镜像身体马上就要销毁，
        // 挂在它下面的对象会跟着走，但登记表不能留下已销毁的条目。
        private void DropEnemyStatusVfx(int id)
        {
            DropEnemyEliteMarker(id);
            enemyStatusPending.Remove(id);
            EnemyStatusVfx entry;
            if (!enemyStatusVfxByEntity.TryGetValue(id, out entry)) return;
            for (int i = 0; i < entry.objects.Count; i++)
            {
                GameObject existing = entry.objects[i];
                if (existing == null) continue;
                try { UnityEngine.Object.Destroy(existing); enemyStatusState.VfxRemoved++; }
                catch (Exception) { }
            }
            if (entry.stunVfx != null)
            {
                entry.stunVfx.transform.parent = null;
                SpawnManager.Despawn(entry.stunVfx);
                enemyStatusState.VfxRemoved++;
            }
            if (entry.fearVfx != null)
            {
                entry.fearVfx.transform.parent = null;
                SpawnManager.Despawn(entry.fearVfx.gameObject);
                enemyStatusState.VfxRemoved++;
            }
            if (entry.debuffVfx != null)
            {
                UnityEngine.Object.Destroy(entry.debuffVfx.gameObject);
                enemyStatusState.VfxRemoved++;
            }
            enemyStatusVfxByEntity.Remove(id);
        }

        // 实体定义还没到就收到的状态记录：按 id 存起来，等镜像建出来再落上去。
        // 上限与寿命都是硬的（一个越界的 id 不会把内存拖住），过期只是少显示一次状态，
        // 不会留下错误的颜色。
        private void DeferEnemyStatus(int id, byte flags, Color tint, byte flashSeq, int flashCollider, byte eliteKind)
        {
            float now = Time.unscaledTime;
            // 收包可能先于定时清理，覆盖同一敌人的记录前先计入已到期的旧状态。
            PendingEnemyStatus prior;
            if (enemyStatusPending.TryGetValue(id, out prior))
            {
                if (now >= prior.until) enemyStatusState.enemyStatusDeferredExpired++;
            }
            else if (enemyStatusPending.Count >= EnemyStatusPendingMax)
            {
                ExpirePendingEnemyStatus(now);
                if (enemyStatusPending.Count >= EnemyStatusPendingMax)
                {
                    enemyStatusState.enemyStatusDeferredExpired++;
                    return;
                }
            }
            PendingEnemyStatus pending = new PendingEnemyStatus();
            pending.eliteKind = eliteKind;
            pending.flags = flags;
            pending.tint = tint;
            pending.flashSeq = flashSeq;
            pending.flashCollider = flashCollider;
            pending.until = now + EnemyStatusPendingSeconds;
            enemyStatusPending[id] = pending;
            enemyStatusState.enemyStatusDeferred++;
            // 记下"哪个实体"的状态被推迟了：归档时要能说清是哪一个（不然只剩一个计数）。
            if (enemyStatusState.enemyStatusDeferLogged < 8)
            {
                enemyStatusState.enemyStatusDeferLogged++;
                LogBoth("enemy status deferred id=" + id + " flags=" + flags
                    + " (definition not here yet)");
            }
        }

        // `HandleEnemySpawn` 建出镜像之后立刻调用：把等着的那条状态落上去。
        private void ApplyPendingEnemyStatus(int id, AIActor actor)
        {
            if (actor == null) return;
            PendingEnemyStatus pending;
            if (!enemyStatusPending.TryGetValue(id, out pending)) return;
            enemyStatusPending.Remove(id);
            if (Time.unscaledTime >= pending.until)
            {
                enemyStatusState.enemyStatusDeferredExpired++;
                return;
            }
            ReceiveEnemyFlashSequence(id, pending.flashSeq, pending.flashCollider);
            ApplyEnemyStatusToActor(id, actor, pending.flags, pending.tint, pending.eliteKind);
            enemyStatusState.enemyStatusDeferredApplied++;
            if (enemyStatusState.enemyStatusDeferLogged < 8)
            {
                enemyStatusState.enemyStatusDeferLogged++;
                LogBoth("enemy status deferred applied id=" + id + " flags=" + pending.flags);
            }
        }

        // 客户端侧：过期的待定记录不再有意义（实体一直没来）。
        private void TickPendingEnemyStatus(float dt)
        {
            if (enemyStatusPending.Count == 0) return;
            enemyStatusState.PendingTimer += dt;
            if (enemyStatusState.PendingTimer < 0.5f) return;
            enemyStatusState.PendingTimer = 0f;
            ExpirePendingEnemyStatus(Time.unscaledTime);
        }

        private void ExpirePendingEnemyStatus(float now)
        {
            enemyStatusState.PendingScratch.Clear();
            foreach (KeyValuePair<int, PendingEnemyStatus> kv in enemyStatusPending)
                if (now >= kv.Value.until) enemyStatusState.PendingScratch.Add(kv.Key);
            for (int i = 0; i < enemyStatusState.PendingScratch.Count; i++)
            {
                enemyStatusPending.Remove(enemyStatusState.PendingScratch[i]);
                enemyStatusState.enemyStatusDeferredExpired++;
            }
        }

        // 楼层/会话级清理：待定记录和"上次发过的样本"都不该跟着进新楼层。
        private void ResetEnemyStatusState()
        {
            enemyStatusState.ErrorLogAt = 0f;
            enemyStatusPending.Clear();
            enemyStatusState.DawnCharges.Clear();
            enemyStatusState.PendingTimer = 0f;
            enemyStatusState.LastSent.Clear();
            Array.Clear(enemyStatusState.BaselineBindings, 0, enemyStatusState.BaselineBindings.Length);
            ResetEnemyEliteMarkers();
            enemyStatusState.RefreshTimer = 0f;
            enemyStatusState.Sequence = 0;
            enemyStatusSequenceSeen.Clear();
            foreach (KeyValuePair<int, EnemyFlashState> pair in enemyFlashByEntity)
            {
                EnemyState state;
                if (pair.Value.elapsed >= 0f)
                    RestoreEnemyFlash(enemyStates.TryGetValue(pair.Key, out state) ? state.actor : null, pair.Value);
            }
            enemyFlashByEntity.Clear();
            enemyFlashSeqSeen.Clear();
            // 状态 VFX 是本端建出来的对象，换层/复位时必须自己收掉（不能留给下一层）。
            enemyStatusState.VfxScratch.Clear();
            foreach (KeyValuePair<int, EnemyStatusVfx> pair in enemyStatusVfxByEntity)
                enemyStatusState.VfxScratch.Add(pair.Key);
            for (int i = 0; i < enemyStatusState.VfxScratch.Count; i++) DropEnemyStatusVfx(enemyStatusState.VfxScratch[i]);
            enemyStatusVfxByEntity.Clear();
            enemyStatusState.VfxScratch.Clear();
        }

        // 与原生 `OnOverrideColorsChanged` 对身体精灵做的事逐字对应（`decompiled/GameActor.cs:1044-1058`）：
        // 先置 `usesOverrideMaterial`（不置的话 tk2d 下一次换帧会把集合共享材质换回来，颜色静默丢失），
        // 再把 `CurrentOverrideColor`（原生覆盖色栈顶）写进 `_OverrideColor`。
        private void SyncMirrorOverrideMaterial(AIActor actor)
        {
            if (actor == null || actor.OverrideColorOverridden) return;
            try
            {
                List<tk2dBaseSprite> bodies = actor.healthHaver.bodySprites;
                for (int index = -1; index < bodies.Count; index++)
                {
                    tk2dBaseSprite sprite = index < 0 ? actor.sprite : bodies[index];
                    if (index >= 0 && sprite == actor.sprite) continue;
                    if (sprite == null || sprite.renderer == null) continue;
                    Material material = sprite.renderer.sharedMaterial;
                    if (material == null || !material.HasProperty("_OverrideColor")) continue;
                    sprite.usesOverrideMaterial = true;
                    material = OwnedPresentationMaterial.Get(sprite.renderer);
                    if (material != null) material.SetColor("_OverrideColor", actor.CurrentOverrideColor);
                }
                enemyStatusState.Syncs++;
            }
            catch (Exception) { enemyStatusState.enemyStatusFailed++; }
        }

        // 权威端：给原生 `HealthHaver.FlashOnHit` 装一个只计数的 prefix（返回 true，原方法照跑）。
        // 装不上不是静默的：日志里记一行——没有它，客户端就只能靠采样去猜闪光。

        // Enemy health and boss DPS are registered separately in RegisterDifficultyScalingPatches.
        private void InstallEnemyStatusHooks(HarmonyLib.Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun", new[] { typeof(float), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyStunPrefix"));

            System.Reflection.MethodInfo flash = HarmonyLib.AccessTools.Method(typeof(HealthHaver),
                "FlashOnHit", new Type[] { typeof(DamageCategory), typeof(PixelCollider) });
            if (flash == null)
            {
                LogBoth("enemy flash hook missing: HealthHaver.FlashOnHit not found");
                return;
            }
            harmony.Patch(flash, prefix: new HarmonyLib.HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("EnemyFlashPrefix")));
        }

        public static bool EnemyStunPrefix(BehaviorSpeculator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.EnemyIdForActor(__instance.aiActor) < 0;
        }

        // prefix 只记录"这一具开始闪了"，不改变原方法的任何行为。
        public static void EnemyFlashPrefix(HealthHaver __instance, PixelCollider hitPixelCollider)
        {
            if (Instance == null) return;
            Instance.NoteEnemyFlash(__instance, hitPixelCollider);
        }

        private string DescribeEnemyStatus()
        {
            return "enemyStatus[sent=" + enemyStatusState.Sent + ":chg=" + enemyStatusState.Changes
                + ":got=" + enemyStatusState.enemyStatusReceived + ":applied=" + enemyStatusState.enemyStatusApplied
                + ":cleared=" + enemyStatusState.enemyStatusCleared + ":sync=" + enemyStatusState.Syncs
                + ":miss=" + enemyStatusState.enemyStatusMissing + ":fail=" + enemyStatusState.enemyStatusFailed
                + ":defer=" + enemyStatusState.enemyStatusDeferred + ":deferOk=" + enemyStatusState.enemyStatusDeferredApplied
                + ":deferGone=" + enemyStatusState.enemyStatusDeferredExpired
                + ":pending=" + enemyStatusPending.Count
                + ":flashNative=" + enemyStatusState.FlashNative
                + ":flashLocal=" + enemyStatusState.enemyStatusFlashStarted
                + ":flashDone=" + enemyStatusState.enemyStatusFlashFinished + "]";
        }
    }
}
