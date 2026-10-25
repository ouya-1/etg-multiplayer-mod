using System;
using HarmonyLib;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    // #78 旧子弹王：独立资源与真实死亡链的观察。通用 #77 接管适用于同一个
    // BulletKingDeathController，原生 king_die / 爆炸 / 王座由它恢复，不另造一份精灵驱动。
    // 在插件 Awake 的现有 Harmony 链中接线，并复用 EnemyEnableHook 的 AIActor.OnEnable。
    // 这里不改原生 intro，也不改变任何伤害或房间权威。
    public partial class EtgMultiplayerPlugin
    {
        private const string OldKingGuid = "5729c8b5ffa7415bb3d01205663a33ef";
        private const string OldKingCollectionName = "Boss_Old_Bullet_King_Collection";
        private const string OldKingAnimationName = "Boss_Old_Bullet_King_Animation";
        private const string OldKingThroneName = "OldBulletKingThrone";

        private static Harmony oldKingHarmony;
        private static int oldKingBindLogs;
        internal int oldKingDeathEntries;
        internal int oldKingDeathRetirements;
        internal string oldKingDeathLastPhase = "-";
        internal bool oldKingIdentityBound;
        internal int oldKingTrackedToken;
        internal int oldKingLedgerBegunAtDeath;
        internal int oldKingActiveAtRetire;
        internal string oldKingRetireReason = "-";
        internal int oldKingLedgerDisposedAtDeath;
        internal int oldKingLedgerDisposedAtRetire;
        internal int oldKingLedgerMismatchesAtRetire;
        internal bool oldKingRetireTokenMatched;

        private void EnsureOldKingPresentationHooks(Harmony harmony)
        {
            if (oldKingHarmony != null || harmony == null) return;
            try
            {
                System.Text.StringBuilder detail = new System.Text.StringBuilder();
                int installed = 0;
                oldKingHarmony = new Harmony("etgm.oldking.presentation." + Guid.NewGuid().ToString("N"));
                // Replay/retire are product-owned methods with direct observation calls below.
                // Only the original native controller needs Harmony here.
                installed += InstallOldKingPatch(AccessTools.Method(typeof(BulletKingDeathController), "OnBossDeath",
                    new Type[] { typeof(Vector2) }),
                    OldKingStatic("OldKingDeathEntryPrefix"), null, "BulletKingDeathController.OnBossDeath", detail);
                LogBoth("OLDKING-HOOK installed=" + installed + " detail=" + detail);
            }
            catch (Exception error)
            {
                try { if (oldKingHarmony != null) oldKingHarmony.UnpatchSelf(); } catch (Exception) { }
                oldKingHarmony = null;
                LogBoth("OLDKING-HOOK installed=0 error=" + error.GetType().Name + ":" + error.Message);
            }
        }

        private void ObserveOldKingReplay(EnemyState st)
        {
            if (!IsClient || st == null || st.actor == null || st.actor.EnemyGuid != OldKingGuid) return;
            AIActor actor = st.actor;
            oldKingTrackedToken = actor.gameObject != null ? actor.gameObject.GetInstanceID() : 0;
            oldKingLedgerBegunAtDeath = (int)retiringVisuals.Begun;
            oldKingLedgerDisposedAtDeath = (int)retiringVisuals.Disposed;
            oldKingDeathLastPhase = "replay";
        }

        private void ObserveOldKingRetireEntry(int token)
        {
            if (oldKingTrackedToken == 0 || token != oldKingTrackedToken) return;
            oldKingRetireTokenMatched = true;
            oldKingActiveAtRetire = (int)retiringVisuals.Active;
            oldKingDeathLastPhase = "retire-entry";
        }

        private static MethodInfo OldKingStatic(string name)
        {
            return typeof(EtgMultiplayerPlugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static int InstallOldKingPatch(MethodInfo target, MethodInfo prefix, MethodInfo postfix,
            string label, System.Text.StringBuilder detail)
        {
            if (target == null || (prefix == null && postfix == null))
            {
                detail.Append(" missing:").Append(label);
                return 0;
            }
            try
            {
                oldKingHarmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(prefix),
                    postfix == null ? null : new HarmonyMethod(postfix));
                return 1;
            }
            catch (Exception error)
            {
                detail.Append(" fail:").Append(label).Append('(').Append(error.GetType().Name).Append(')');
                return 0;
            }
        }

        internal void ObserveOldKingActor(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != OldKingGuid || oldKingBindLogs >= 4) return;
            oldKingBindLogs++;
            try
            {
                string collection = actor.sprite != null && actor.sprite.Collection != null
                    ? actor.sprite.Collection.name : "-";
                string library = actor.spriteAnimator != null && actor.spriteAnimator.Library != null
                    ? actor.spriteAnimator.Library.name : "-";
                BulletKingDeathController death = actor.GetComponent<BulletKingDeathController>();
                string throne = death != null && death.thronePrefab != null ? death.thronePrefab.name : "-";
                AIAnimator root = actor.aiAnimator;
                string child = root != null && root.ChildAnimator != null ? root.ChildAnimator.name : "-";
                GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                string card = intro != null && intro.portraitSlideSettings != null
                    ? intro.portraitSlideSettings.bossNameString + "|" + intro.portraitSlideSettings.bossSubtitleString
                    : "-";
                bool bound = collection == OldKingCollectionName && library == OldKingAnimationName
                    && throne == OldKingThroneName;
                if (bound) oldKingIdentityBound = true;
                LogBoth("OLDKING-BIND side=" + (IsClient ? "client" : "host")
                    + " guid=" + actor.EnemyGuid + " collection=" + collection + " library=" + library
                    + " throne=" + throne + " child=" + child + " card=" + card
                    + " bound=" + (bound ? "ok" : "mismatch"));
            }
            catch (Exception error)
            {
                LogBoth("OLDKING-BIND error=" + error.GetType().Name + ":" + error.Message);
            }
        }

        private static void OldKingDeathEntryPrefix(BulletKingDeathController __instance)
        {
            try
            {
                AIActor actor = __instance == null ? null : __instance.GetComponent<AIActor>();
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || actor == null || actor.EnemyGuid != OldKingGuid) return;
                plugin.oldKingDeathEntries++;
                plugin.oldKingDeathLastPhase = "entry";
                plugin.LogBoth("OLDKING-DEATH phase=entry side=" + (plugin.IsClient ? "client" : "host")
                    + " count=" + plugin.oldKingDeathEntries + " t=" + Time.unscaledTime.ToString("F2"));
            }
            catch (Exception) { }
        }

        private void ObserveOldKingRetired(int token, RetiringVisualReason reason)
        {
            if (!oldKingRetireTokenMatched || token != oldKingTrackedToken) return;
            oldKingDeathRetirements++;
            oldKingRetireReason = reason.ToString();
            oldKingLedgerDisposedAtRetire = (int)retiringVisuals.Disposed;
            oldKingLedgerMismatchesAtRetire = (int)retiringVisuals.Mismatches;
            oldKingDeathLastPhase = "retire:" + reason;
            // Do not match a later unrelated actor if Unity reuses this completed instance id.
            oldKingTrackedToken = 0;
            LogBoth("OLDKING-DEATH phase=retire reason=" + reason
                + " token=" + token + " count=" + oldKingDeathRetirements
                + " disposedDelta=" + (oldKingLedgerDisposedAtRetire
                    - oldKingLedgerDisposedAtDeath)
                + " t=" + Time.unscaledTime.ToString("F2"));
        }
    }
}
