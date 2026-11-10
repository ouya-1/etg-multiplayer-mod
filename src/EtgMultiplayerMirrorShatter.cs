using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<MirrorController> mirrorShatters = new HashSet<MirrorController>();

        private void InstallMirrorShatterHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(MirrorController), "HandleShatter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterFactoryPrefix"));
            foreach (Type[] arguments in new Type[][] { Type.EmptyTypes, new Type[] { typeof(Vector2) } })
                harmony.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", arguments),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterBreakPostfix"));
        }

        public static void MirrorShatterFactoryPrefix(MirrorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance != null)
                plugin.mirrorShatters.Add(__instance);
        }

        public static void MirrorShatterBreakPostfix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || !__instance.IsBroken) return;
            MirrorController mirror = __instance.GetComponentInParent<MirrorController>();
            if (mirror == null || !plugin.mirrorShatters.Add(mirror)) return;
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
