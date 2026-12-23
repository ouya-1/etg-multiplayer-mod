using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #81: Blobulord presentation, additive and self-installed so it does not take the
    // src/EtgMultiplayerBosses.cs (#80) or src/EtgMultiplayerBossDeath.cs (#77) write tokens.
    //
    // Hooks:
    //   DrawBossIntroActors   postfix -> replay the authored shadow alpha 0 -> 1 locally; also
    //                                   resets the replay on the clientBossIntro false->true edge
    //   EndClientBossIntro    postfix -> restore shadow alpha 1
    //   AIActor.Spawn         prefix  -> on a client, suppress the BlobulordDeathController's
    //                                   null-ParentRoom crawler spawn so the native coroutine
    //                                   reaches its own Object.Destroy at the authored time.
    public partial class EtgMultiplayerPlugin
    {
        private const string BlobulordPresentationHarmonyId = "etgm.blobulord.presentation";
        private const string BlobulordGuid = "1b5810fafbec445d89921a4efb4e42b7";
        private const string BlobulordCrawlerGuid = "d1c9781fdac54d9e8498ed89210a0238";
        // BlobulordIntroDoer.DoIntro: 0.33s hold at alpha 0, then 0.66s fade to 1.
        // GenericIntroDoer.Phase.PreIntroAnim == 2 (decompiled/GenericIntroDoer.cs:16-24, 315-322):
        // DoIntro only begins at PreIntroAnim, after CameraIntro (0) and InitialDelay (1).
        private const byte BlobulordIntroPhasePreIntroAnim = 2;
        private const float BlobulordShadowHoldSeconds = 0.33f;
        private const float BlobulordShadowFadeSeconds = 0.66f;

        private static Harmony blobulordPresentationHarmony;
        private static bool blobulordPresentationInstalled;
        private static bool blobulordPresentationFailed;

        private sealed class BlobulordPresentationState
        {
            internal bool blobulordShadowIntroSeen;
            internal bool blobulordShadowStarted;
            internal float blobulordShadowStartedAt;
            internal Color blobulordShadowBaseColor;
            internal AIActor blobulordShadowActor;
            internal AIActor blobulordCachedActor;
            internal BlobulordIntroDoer blobulordCachedIntroDoer;
            internal GameObject blobulordCachedShadowObject;
            internal tk2dSprite blobulordCachedShadowSprite;
            internal long blobulordShadowStarts;
            internal long blobulordShadowFailures;
            internal long blobulordCrawlerSpawnsSkipped;
        }

        private readonly BlobulordPresentationState blobulordState = new BlobulordPresentationState();

        // Self-install after the first scene load, matching the project-wide pattern.  On any
        // failure the hooks stay off, the class behaves exactly as before this file existed,
        // and the warning is the only trace.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BlobulordPresentationBootstrap()
        {
            try { InstallBlobulordPresentationHooks(); }
            catch (Exception error) { BlobulordPresentationLog("BLOBULORD-PRESENTATION installed=0 " + error.Message); }
        }

        private static void BlobulordPresentationLog(string message)
        {
            try
            {
                EtgMultiplayerPlugin instance = EtgMultiplayerPlugin.Instance;
                if (instance != null) instance.LogBoth(message);
                else Debug.Log(message);
            }
            catch (Exception) { }
        }

        private static bool InstallBlobulordPresentationHooks()
        {
            if (blobulordPresentationInstalled) return true;
            if (blobulordPresentationFailed) return false;
            Harmony harmony = null;
            try
            {
                Type type = typeof(EtgMultiplayerPlugin);
                MethodInfo draw = AccessTools.Method(type, "DrawBossIntroActors");
                MethodInfo endIntro = AccessTools.Method(type, "EndClientBossIntro");
                MethodInfo crawlerSpawn = AccessTools.Method(typeof(AIActor), "Spawn", new Type[]
                {
                    typeof(AIActor), typeof(IntVector2), typeof(RoomHandler), typeof(bool),
                    typeof(AIActor.AwakenAnimationType), typeof(bool)
                });
                MethodInfo drawPostfix = AccessTools.Method(type, "BlobulordDrawBossIntroPostfix");
                MethodInfo endPostfix = AccessTools.Method(type, "BlobulordEndClientIntroPostfix");
                MethodInfo spawnPrefix = AccessTools.Method(type, "BlobulordCrawlerSpawnPrefix");
                if (draw == null || endIntro == null || crawlerSpawn == null
                    || drawPostfix == null || endPostfix == null || spawnPrefix == null)
                    throw new MissingMethodException("blobulord presentation hook target missing");

                harmony = new Harmony(BlobulordPresentationHarmonyId);
                harmony.Patch(draw, postfix: new HarmonyMethod(drawPostfix));
                harmony.Patch(endIntro, postfix: new HarmonyMethod(endPostfix));
                harmony.Patch(crawlerSpawn, prefix: new HarmonyMethod(spawnPrefix));
                blobulordPresentationHarmony = harmony;
                blobulordPresentationInstalled = true;
                BlobulordPresentationLog("BLOBULORD-PRESENTATION installed=1 guid=" + BlobulordGuid);
                return true;
            }
            catch (Exception error)
            {
                blobulordPresentationFailed = true;
                try { if (harmony != null) harmony.UnpatchSelf(); } catch (Exception) { }
                BlobulordPresentationLog("BLOBULORD-PRESENTATION installed=0 " + error.Message);
                return false;
            }
        }

        // Kept for lifecycle symmetry; the plugin lives for the process, and re-install is a no-op.
        private static void UninstallBlobulordPresentationHooks()
        {
            try { if (blobulordPresentationHarmony != null) blobulordPresentationHarmony.UnpatchSelf(); }
            catch (Exception) { }
            blobulordPresentationHarmony = null;
            blobulordPresentationInstalled = false;
            blobulordPresentationFailed = false;
        }

        private static void BlobulordEndClientIntroPostfix(EtgMultiplayerPlugin __instance)
        {
            if (__instance != null) __instance.FinishBlobulordShadowReplay();
        }

        private static void BlobulordDrawBossIntroPostfix(EtgMultiplayerPlugin __instance, BossFrame frame, AIActor actor)
        {
            if (__instance == null || frame == null || actor == null) return;
            __instance.ApplyBlobulordIntroShadow(frame, actor);
        }

        private static bool BlobulordCrawlerSpawnPrefix(AIActor prefabActor, RoomHandler source, ref AIActor __result)
        {
            if (source != null || prefabActor == null) return true;
            EtgMultiplayerPlugin instance = EtgMultiplayerPlugin.Instance;
            if (instance == null || !instance.IsClient) return true;
            if (!string.Equals(prefabActor.EnemyGuid, BlobulordCrawlerGuid, StringComparison.OrdinalIgnoreCase)) return true;

            // Native BlobulordDeathController calls AIActor.Spawn(crawler, pos, base.aiActor.ParentRoom).
            // A client replica never receives ConfigureOnPlacement, so ParentRoom is null and the
            // native call would NRE at AIActor.cs:855 before Object.Destroy at :87.  Returning null
            // here lets the rest of the native coroutine run: it skips the crawler and destroys the
            // boss root at the authored ~3.3s (25*0.12 + 0.3).  The host-spawned crawler arrives
            // through the enemy-spawn channel; spawning a second one locally would duplicate it.
            __result = null;
            instance.blobulordState.blobulordCrawlerSpawnsSkipped++;
            instance.LogBoth("BLOBULORD-CRAWLER local-spawn skipped=" + instance.blobulordState.blobulordCrawlerSpawnsSkipped + " (host replica owns crawler)");
            return false;
        }

        private void ClearBlobulordShadowCache()
        {
            blobulordState.blobulordCachedActor = null;
            blobulordState.blobulordCachedIntroDoer = null;
            blobulordState.blobulordCachedShadowObject = null;
            blobulordState.blobulordCachedShadowSprite = null;
        }

        private void ApplyBlobulordIntroShadow(BossFrame frame, AIActor actor)
        {
            if (actor == null) return;
            if (!clientBossIntro)
            {
                // BeginClientBossIntro is called every frame while a boss is running, so it
                // cannot be used as a one-shot reset hook (it early-returns after the first
                // frame).  Track the transition here instead.
                if (blobulordState.blobulordShadowIntroSeen)
                {
                    blobulordState.blobulordShadowIntroSeen = false;
                    ClearBlobulordShadowCache();
                }
                return;
            }
            if (!blobulordState.blobulordShadowIntroSeen)
            {
                blobulordState.blobulordShadowIntroSeen = true;
                blobulordState.blobulordShadowStarted = false;
                blobulordState.blobulordShadowStartedAt = 0f;
                blobulordState.blobulordShadowActor = null;
                ClearBlobulordShadowCache();
            }
            if ((frame.flags & 1) == 0) return;
            if (!blobulordState.blobulordShadowStarted && frame.phase != BlobulordIntroPhasePreIntroAnim) return;
            try
            {
                if (!ReferenceEquals(blobulordState.blobulordCachedActor, actor))
                {
                    blobulordState.blobulordCachedActor = actor;
                    blobulordState.blobulordCachedIntroDoer = actor.GetComponent<BlobulordIntroDoer>();
                    blobulordState.blobulordCachedShadowObject = null;
                    blobulordState.blobulordCachedShadowSprite = null;
                }
                if (blobulordState.blobulordCachedIntroDoer == null) return;
                GameObject shadowObject = actor.ShadowObject;
                if (!ReferenceEquals(blobulordState.blobulordCachedShadowObject, shadowObject))
                {
                    blobulordState.blobulordCachedShadowObject = shadowObject;
                    blobulordState.blobulordCachedShadowSprite = shadowObject != null ? shadowObject.GetComponent<tk2dSprite>() : null;
                }
                tk2dSprite shadow = blobulordState.blobulordCachedShadowSprite;
                if (shadow == null) return;
                if (!blobulordState.blobulordShadowStarted)
                {
                    blobulordState.blobulordShadowStarted = true;
                    blobulordState.blobulordShadowStartedAt = Time.unscaledTime;
                    blobulordState.blobulordShadowBaseColor = shadow.color;
                    blobulordState.blobulordShadowActor = actor;
                    blobulordState.blobulordShadowStarts++;
                    LogBoth("BLOBULORD-SHADOW start actor=" + actor.GetInstanceID() + " starts=" + blobulordState.blobulordShadowStarts);
                }
                float elapsed = Time.unscaledTime - blobulordState.blobulordShadowStartedAt;
                float alpha;
                if (elapsed < BlobulordShadowHoldSeconds) alpha = 0f;
                else if (elapsed < BlobulordShadowHoldSeconds + BlobulordShadowFadeSeconds)
                    alpha = Mathf.Clamp01((elapsed - BlobulordShadowHoldSeconds) / BlobulordShadowFadeSeconds);
                else alpha = 1f;
                Color color = blobulordState.blobulordShadowBaseColor;
                color.a = alpha;
                shadow.color = color;
            }
            catch (Exception error)
            {
                blobulordState.blobulordShadowFailures++;
                LogBoth("BLOBULORD-SHADOW failed=" + blobulordState.blobulordShadowFailures + ": " + error.Message);
            }
        }

        private void FinishBlobulordShadowReplay()
        {
            if (!blobulordState.blobulordShadowStarted)
            {
                ClearBlobulordShadowCache();
                return;
            }
            blobulordState.blobulordShadowStarted = false;
            try
            {
                AIActor actor = blobulordState.blobulordShadowActor;
                tk2dSprite shadow = ReferenceEquals(blobulordState.blobulordCachedActor, actor) && blobulordState.blobulordCachedShadowSprite != null
                    ? blobulordState.blobulordCachedShadowSprite
                    : (actor != null && actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null);
                if (shadow != null)
                {
                    Color color = shadow.color;
                    color.a = 1f;
                    shadow.color = color;
                }
                LogBoth("BLOBULORD-SHADOW end actor=" + (actor != null ? actor.GetInstanceID() : 0));
            }
            catch (Exception error)
            {
                LogBoth("BLOBULORD-SHADOW end-failed: " + error.Message);
            }
            blobulordState.blobulordShadowActor = null;
            ClearBlobulordShadowCache();
        }
    }
}
