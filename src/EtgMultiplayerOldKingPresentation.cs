using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #78 旧子弹王（Old Bullet King，AIActor.EnemyGuid = 5729c8b5ffa7415bb3d01205663a33ef）客机表现。
    //
    // 定位结论（证据见 docs/current/issue78-oldking-prereg.md）：
    //   prefab Assets/Data/Enemies/Bosses/OldBulletKing.prefab（CAB-42ab63df…），独立 sprite 集
    //   Boss_Old_Bullet_King_Collection、独立动画库 Boss_Old_Bullet_King_Animation（31 clips）、
    //   独立王座 OldBulletKingThrone、独立 Boss 卡串 #OLDBULLETKING_TITLE/#OLDBULLETKING_SUBTITLE。
    //   死亡演出由原生 BulletKingDeathController.OnDeathExplosionsCR 驱动：15 次爆炸（各 0.15s）
    //   -> 大爆炸并隐藏王儿子 -> 1s -> throne_fall -> 灯光 -> 放置王座 -> 销毁。
    //
    // 本文件只做旧王专属的两件事，不编辑任何共享文件（BossDeath/BossChildren/Mod/Bosses/World）：
    //   P1 身份自检：旧王副本/本体 Awake 时把独立资源绑定打进日志（OLDKING-BIND），把票面
    //      「尚未核得绑定」变成实机可核证据，同时是资源回归哨兵。
    //   P2 王儿子死亡姿（king_die，7 帧 @8fps）客机重放：0xAD 子精灵在移除时会被
    //      DropBossChildren 销毁，只有 DraGun 走保留路径（BossChildren.cs:86-114），所以主机的
    //      死亡姿客机看不到。这里在销毁前把「王儿子」那具镜像精灵的所有权从 BossChildren 的
    //      丢弃清单里摘出来，死亡展示确认后由本模块驱动它播一遍 king_die，并跟随原生
    //      ChildAnimator 的隐藏时机收束。纯表现对象：不参与玩法/碰撞、不跑原生动画器。
    //   P3 阶段观测（不改行为）：OLDKING-DEATH phase=… 供 #77 通用修复落地后双端对表。
    //
    // 安装方式（sisyphus 批准）：[RuntimeInitializeOnLoadMethod] 自装独立 Harmony 实例，
    // 幂等闩锁 + 唯一 id（含 GUID 后缀）+ 可 UnpatchSelf 反注册；装失败只打
    // OLDKING-HOOK installed=0 并停手，不改共享文件绕过。
    public partial class EtgMultiplayerPlugin
    {
        private const string OldKingGuid = "5729c8b5ffa7415bb3d01205663a33ef";
        private const string OldKingCollectionName = "Boss_Old_Bullet_King_Collection";
        private const string OldKingAnimationName = "Boss_Old_Bullet_King_Animation";
        private const string OldKingThroneName = "OldBulletKingThrone";
        private const string OldKingDeathClipName = "king_die";
        // 原生：15 次爆炸 x explosionMidDelay(0.15) = 2.25s 后立刻隐藏王儿子（子协程第 57 行）。
        private const float OldKingChildHideSeconds = 2.35f;
        private const float OldKingPosePendingSeconds = 2f;
        private const float OldKingPoseMaxSeconds = 6f;

        private sealed class OldKingDeathPose
        {
            public tk2dSprite sprite;
            public GameObject childRoot;
            public EtgmOldKingDeathPose driver;
            public float retainedAt;
        }

        private static readonly Dictionary<int, OldKingDeathPose> oldKingDeathPoses =
            new Dictionary<int, OldKingDeathPose>();

        private static Harmony oldKingHarmony;
        private static bool oldKingHooksAttempted;
        private static int oldKingBindLogs;

        // ------------------------------------------------------------------
        // 安装 / 反注册
        // ------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOldKingPresentationHooks()
        {
            if (oldKingHooksAttempted) return;
            oldKingHooksAttempted = true;
            System.Text.StringBuilder detail = new System.Text.StringBuilder();
            int installed = 0;
            try
            {
                oldKingHarmony = new Harmony("etgm.oldking.presentation." + Guid.NewGuid().ToString("N"));
                installed += InstallOldKingPatch(AccessTools.Method(typeof(AIActor), "Awake"),
                    null, OldKingStatic("OldKingActorAwakePostfix"), "AIActor.Awake", detail);
                installed += InstallOldKingPatch(
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "DropBossChildren",
                        new Type[] { typeof(int), typeof(bool) }),
                    OldKingStatic("OldKingDropChildrenPrefix"), null, "DropBossChildren", detail);
                installed += InstallOldKingPatch(
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReplayBossDeathShow"),
                    null, OldKingStatic("OldKingDeathShowPostfix"), "ReplayBossDeathShow", detail);
                installed += InstallOldKingPatch(AccessTools.Method(typeof(BulletKingDeathController), "OnBossDeath"),
                    OldKingStatic("OldKingDeathEntryPrefix"), null, "BulletKingDeathController.OnBossDeath", detail);
                installed += InstallOldKingPatch(
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "RetireBossBody"),
                    null, OldKingStatic("OldKingRetirePostfix"), "RetireBossBody", detail);
            }
            catch (Exception e)
            {
                OldKingLog("OLDKING-HOOK installed=0 error=" + e.GetType().Name + ":" + e.Message);
                return;
            }
            OldKingLog("OLDKING-HOOK installed=" + installed + " detail=" + detail);
        }

        private static MethodInfo OldKingStatic(string name)
        {
            return typeof(EtgMultiplayerPlugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static int InstallOldKingPatch(MethodInfo target, MethodInfo prefix, MethodInfo postfix,
            string label, System.Text.StringBuilder detail)
        {
            if (target == null)
            {
                detail.Append(" missing:").Append(label);
                return 0;
            }
            if (prefix == null && postfix == null)
            {
                detail.Append(" nohook:").Append(label);
                return 0;
            }
            try
            {
                oldKingHarmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(prefix),
                    postfix == null ? null : new HarmonyMethod(postfix));
                return 1;
            }
            catch (Exception e)
            {
                detail.Append(" fail:").Append(label).Append("(").Append(e.GetType().Name).Append(")");
                return 0;
            }
        }

        private static void UninstallOldKingPresentationHooks()
        {
            if (oldKingHarmony != null)
            {
                try { oldKingHarmony.UnpatchSelf(); }
                catch (Exception) { }
                oldKingHarmony = null;
            }
            oldKingHooksAttempted = false;
            foreach (KeyValuePair<int, OldKingDeathPose> entry in oldKingDeathPoses)
            {
                if (entry.Value == null || entry.Value.sprite == null) continue;
                UnityEngine.Object.Destroy(entry.Value.sprite.gameObject);
            }
            oldKingDeathPoses.Clear();
        }

        private static void OldKingLog(string msg)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                plugin.LogBoth(msg);
                return;
            }
            UnityEngine.Debug.Log("[ETGM][78] " + msg);
        }

        // ------------------------------------------------------------------
        // P1：身份自检（host + client 每进程最多 4 行）
        // ------------------------------------------------------------------

        private static void OldKingActorAwakePostfix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            plugin.ObserveOldKingActor(__instance);
        }

        private void ObserveOldKingActor(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != OldKingGuid) return;
            if (oldKingBindLogs >= 4) return;
            oldKingBindLogs++;
            try
            {
                string collection = actor.sprite != null && actor.sprite.Collection != null
                    ? actor.sprite.Collection.name : "-";
                string library = actor.spriteAnimator != null && actor.spriteAnimator.Library != null
                    ? actor.spriteAnimator.Library.name : "-";
                string throne = "-";
                BulletKingDeathController death = actor.GetComponent<BulletKingDeathController>();
                if (death != null && death.thronePrefab != null) throne = death.thronePrefab.name;
                string child = actor.aiAnimator != null && actor.aiAnimator.ChildAnimator != null
                    ? actor.aiAnimator.ChildAnimator.name : "-";
                string card = "-";
                GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                if (intro != null && intro.portraitSlideSettings != null)
                {
                    PortraitSlideSettings slide = intro.portraitSlideSettings;
                    card = slide.bossNameString + "|" + slide.bossSubtitleString + "|" + slide.bossQuoteString;
                }
                string vfx = "";
                if (actor.aiAnimator != null && actor.aiAnimator.OtherVFX != null)
                {
                    for (int i = 0; i < actor.aiAnimator.OtherVFX.Count && i < 8; i++)
                    {
                        AIAnimator.NamedVFXPool pool = actor.aiAnimator.OtherVFX[i];
                        if (pool == null) continue;
                        vfx = vfx.Length == 0 ? pool.name : vfx + "," + pool.name;
                    }
                }
                bool bound = collection == OldKingCollectionName
                    && library == OldKingAnimationName
                    && throne == OldKingThroneName;
                LogBoth("OLDKING-BIND side=" + (IsClient ? "client" : "host")
                    + " guid=" + actor.EnemyGuid
                    + " collection=" + collection
                    + " library=" + library
                    + " throne=" + throne
                    + " child=" + child
                    + " card=" + card
                    + " vfx=" + (vfx.Length == 0 ? "-" : vfx)
                    + " bound=" + (bound ? "ok" : "mismatch"));
            }
            catch (Exception e)
            {
                LogBoth("OLDKING-BIND error=" + e.GetType().Name + ":" + e.Message);
            }
        }

        // ------------------------------------------------------------------
        // P2：王儿子死亡姿重放（client）
        // ------------------------------------------------------------------

        private static void OldKingDropChildrenPrefix(EtgMultiplayerPlugin __instance, int id)
        {
            if (__instance == null || !__instance.IsClient) return;
            try
            {
                EnemyState st;
                if (!__instance.enemyStates.TryGetValue(id, out st) || st == null || st.actor == null) return;
                AIActor actor = st.actor;
                if (actor.EnemyGuid != OldKingGuid) return;
                if (oldKingDeathPoses.ContainsKey(id)) return;
                BossChildren children;
                if (!__instance.bossChildren.TryGetValue(id, out children) || children == null) return;

                BossChildView king = FindOldKingChild(children, actor);
                if (king == null || king.sprite == null) return;

                tk2dSprite mirror = king.sprite;
                // 把这一具从 BossChildren 的丢弃清单里摘出来（只影响这条即将被丢弃的记录）：
                // DropBossChildren 会 Destroy(part.sprite.gameObject) 与 part.material，置空后
                // 那两件资产由本模块接管，精灵的材质与描边子对象原样保留。
                king.sprite = null;
                king.material = null;

                mirror.transform.SetParent(null, true);
                mirror.renderer.enabled = false;
                mirror.gameObject.name = "EtgmOldKingDeathPose";

                EtgmOldKingDeathPose driver = mirror.gameObject.AddComponent<EtgmOldKingDeathPose>();
                driver.InitPending(OldKingPosePendingSeconds);

                OldKingDeathPose pose = new OldKingDeathPose();
                pose.sprite = mirror;
                pose.driver = driver;
                pose.childRoot = actor.aiAnimator != null && actor.aiAnimator.ChildAnimator != null
                    ? actor.aiAnimator.ChildAnimator.gameObject : null;
                pose.retainedAt = Time.unscaledTime;
                oldKingDeathPoses[id] = pose;
                __instance.LogBoth("OLDKING-DEATH pose=retain id=" + id
                    + " path=" + (king.path == null ? "-" : king.path)
                    + " child=" + (pose.childRoot == null ? "-" : pose.childRoot.name));
            }
            catch (Exception e)
            {
                __instance.LogBoth("OLDKING-DEATH pose=retain-error " + e.GetType().Name + ":" + e.Message);
            }
        }

        private static BossChildView FindOldKingChild(BossChildren children, AIActor actor)
        {
            if (children == null || children.parts == null) return null;
            BossChildView fallback = null;
            foreach (BossChildView part in children.parts.Values)
            {
                if (part == null || part.sprite == null || part.source == null) continue;
                if (actor.sprite != null && part.source == actor.sprite) continue;
                if (part.path != null && part.path.IndexOf("King", StringComparison.OrdinalIgnoreCase) >= 0)
                    return part;
                if (fallback == null) fallback = part;
            }
            return fallback;
        }

        private static void OldKingDeathShowPostfix(EtgMultiplayerPlugin __instance, EnemyState st)
        {
            if (__instance == null || st == null) return;
            int id = st.wireId;
            OldKingDeathPose pose;
            if (!oldKingDeathPoses.TryGetValue(id, out pose) || pose == null)
            {
                if (st.guid == OldKingGuid || (st.actor != null && st.actor.EnemyGuid == OldKingGuid))
                    __instance.LogBoth("OLDKING-DEATH pose=missing id=" + id);
                return;
            }
            oldKingDeathPoses.Remove(id);
            if (pose.sprite == null || pose.driver == null) return;
            try
            {
                tk2dSpriteAnimationClip clip = null;
                if (pose.childRoot != null)
                {
                    tk2dSpriteAnimator childAnimator = pose.childRoot.GetComponent<tk2dSpriteAnimator>();
                    if (childAnimator != null && childAnimator.Library != null)
                        clip = childAnimator.Library.GetClipByName(OldKingDeathClipName);
                }
                if (clip == null || clip.frames == null || clip.frames.Length == 0)
                {
                    __instance.LogBoth("OLDKING-DEATH pose=no-clip id=" + id);
                    UnityEngine.Object.Destroy(pose.sprite.gameObject);
                    return;
                }
                pose.driver.Confirm(clip, pose.childRoot);
                __instance.LogBoth("OLDKING-DEATH pose=spawn id=" + id
                    + " clip=" + clip.name + " frames=" + clip.frames.Length
                    + " fps=" + clip.fps.ToString("F1")
                    + " late=" + (Time.unscaledTime - pose.retainedAt).ToString("F3"));
            }
            catch (Exception e)
            {
                __instance.LogBoth("OLDKING-DEATH pose=spawn-error " + e.GetType().Name + ":" + e.Message);
                if (pose.sprite != null) UnityEngine.Object.Destroy(pose.sprite.gameObject);
            }
        }

        // ------------------------------------------------------------------
        // P3：阶段观测（不改行为）
        // ------------------------------------------------------------------

        private static void OldKingDeathEntryPrefix(BulletKingDeathController __instance)
        {
            try
            {
                if (__instance == null) return;
                AIActor actor = __instance.GetComponent<AIActor>();
                if (actor == null || actor.EnemyGuid != OldKingGuid) return;
                EtgMultiplayerPlugin plugin = Instance;
                OldKingLog("OLDKING-DEATH phase=entry side="
                    + (plugin != null && plugin.IsClient ? "client" : "host")
                    + " t=" + Time.unscaledTime.ToString("F2"));
            }
            catch (Exception) { }
        }

        private static void OldKingRetirePostfix(EtgMultiplayerPlugin __instance, AIActor actor,
            RetiringVisualReason reason)
        {
            if (__instance == null || actor == null) return;
            try
            {
                if (actor.EnemyGuid != OldKingGuid) return;
                __instance.LogBoth("OLDKING-DEATH phase=retire reason=" + reason
                    + " t=" + Time.unscaledTime.ToString("F2"));
            }
            catch (Exception) { }
        }
    }

    // #78 客机「王儿子死亡姿」的本地驱动：按原生 king_die 的帧表播一遍并保持末帧，
    // 在大爆炸隐藏王儿子的同一时刻（原生 ChildAnimator.gameObject.SetActive(false)）隐藏
    // 自己，随后销毁。纯表现对象：不参与玩法/碰撞、不跑任何原生动画器。
    internal sealed class EtgmOldKingDeathPose : MonoBehaviour
    {
        private tk2dSprite sprite;
        private tk2dSpriteAnimationClip clip;
        private GameObject childRoot;
        private float startedAt;
        private float pendingDeadline;
        private bool confirmed;
        private int frame = -1;

        public void InitPending(float seconds)
        {
            sprite = GetComponent<tk2dSprite>();
            pendingDeadline = Time.unscaledTime + seconds;
        }

        public void Confirm(tk2dSpriteAnimationClip animationClip, GameObject root)
        {
            clip = animationClip;
            childRoot = root;
            startedAt = Time.unscaledTime;
            confirmed = true;
            if (sprite != null) sprite.renderer.enabled = true;
        }

        private void Update()
        {
            if (sprite == null)
            {
                Destroy(gameObject);
                return;
            }
            float now = Time.unscaledTime;
            if (!confirmed)
            {
                if (now > pendingDeadline) Destroy(gameObject);
                return;
            }
            float elapsed = now - startedAt;
            if (elapsed > 6f || (childRoot != null && !childRoot.activeInHierarchy))
            {
                // 原生在大爆炸同一帧隐藏王儿子（BulletKingDeathController 子协程第 57 行）；
                // 副本被销毁时 childRoot 也一起消失，两条路径都在这里收束。
                Destroy(gameObject);
                return;
            }
            if (elapsed > 2.35f)
            {
                if (sprite.renderer.enabled) sprite.renderer.enabled = false;
                return;
            }
            if (clip == null || clip.frames == null || clip.frames.Length == 0)
            {
                Destroy(gameObject);
                return;
            }
            float fps = clip.fps > 0.01f ? clip.fps : 30f;
            int want = (int)(elapsed * fps);
            if (want > clip.frames.Length - 1) want = clip.frames.Length - 1;
            if (want == frame) return;
            frame = want;
            tk2dSpriteAnimationFrame next = clip.frames[want];
            if (next == null || next.spriteCollection == null) return;
            sprite.SetSprite(next.spriteCollection, next.spriteId);
        }
    }
}
