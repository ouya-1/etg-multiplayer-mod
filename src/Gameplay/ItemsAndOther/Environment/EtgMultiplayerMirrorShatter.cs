using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly EtgMultiplayerMirrorShatterCore mirrorShatterCore = new EtgMultiplayerMirrorShatterCore();

        private void InstallMirrorShatterHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(MirrorController), "HandleShatter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterFactoryPrefix"));
            foreach (Type[] arguments in new Type[][] { Type.EmptyTypes, new Type[] { typeof(Vector2) } })
                harmony.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", arguments),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterBreakPostfix"));
        }

        public static bool MirrorShatterFactoryPrefix(MirrorController __instance, bool __1, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance != null)
            {
                plugin.mirrorShatterCore.RegisterFactory(__instance);
                if (!plugin.IsClient && plugin.mirrorShatterCore.TryConsumeRemoteInteraction(__instance))
                {
                    __result = HandleRemoteClientMirrorShatter(__instance, __1);
                    return false;
                }
            }
            return true;
        }

        private static IEnumerator HandleRemoteClientMirrorShatter(MirrorController mirror, bool skipInitialWait)
        {
            if (!skipInitialWait) yield return new WaitForSeconds(0.5f);
            if ((bool)mirror)
            {
                AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", mirror.gameObject);
                AkSoundEngine.PostEvent("Play_OBJ_pot_shatter_01", mirror.gameObject);
                AkSoundEngine.PostEvent("Play_OBJ_glass_shatter_01", mirror.gameObject);
                MinorBreakable childBreakable = mirror.GetComponentInChildren<MinorBreakable>();
                if ((bool)childBreakable) childBreakable.Break();
                while ((bool)childBreakable) yield return null;
                tk2dSpriteAnimator eyeBall = mirror.GetComponentInChildren<tk2dSpriteAnimator>();
                if ((bool)eyeBall) eyeBall.Play("haunted_mirror_eye");
                if ((bool)mirror.ShatterSystem) mirror.ShatterSystem.SetActive(true);
                yield return new WaitForSeconds(2.5f);
                if ((bool)mirror.ShatterSystem)
                {
                    ParticleSystem ps = mirror.ShatterSystem.GetComponent<ParticleSystem>();
                    if (ps != null) ps.Pause(false);
                }
            }
        }

        public static void MirrorShatterBreakPostfix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || !__instance.IsBroken) return;
            MirrorController mirror = __instance.GetComponentInParent<MirrorController>();
            if (mirror == null || !plugin.mirrorShatterCore.TryRegisterBreak(mirror)) return;
            if (plugin.IsClient && plugin.mirrorShatterCore.TryConsumeClientCurse(mirror))
            {
                PlayerController localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                if (localPlayer != null && localPlayer.stats != null)
                {
                    localPlayer.ownerlessStatModifiers.Add(new StatModifier
                    {
                        statToBoost = PlayerStats.StatType.Curse,
                        amount = mirror.CURSE_EXPOSED,
                        modifyType = StatModifier.ModifyMethod.ADDITIVE
                    });
                    localPlayer.stats.RecalculateStats(localPlayer);
                }
            }
            mirror.GetAbsoluteParentRoom().DeregisterInteractable(mirror);
            mirror.StartCoroutine(ReplayMirrorShatter(mirror, __instance));
        }

        private static IEnumerator ReplayMirrorShatter(MirrorController mirror, MinorBreakable childBreakable)
        {
            while (childBreakable) yield return null;
            tk2dSpriteAnimator eyeBall = mirror.GetComponentInChildren<tk2dSpriteAnimator>();
            if (eyeBall) eyeBall.Play("haunted_mirror_eye");
            if (mirror.ShatterSystem) mirror.ShatterSystem.SetActive(true);
            yield return new WaitForSeconds(2.5f);
            if (mirror.ShatterSystem) mirror.ShatterSystem.GetComponent<ParticleSystem>().Pause(false);
        }
    }
}
