using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo HelicopterSnowBoss = AccessTools.Field(typeof(HelicopterSnowController), "m_helicopter");
        private readonly Dictionary<HelicopterSnowController, IEnumerator> helicopterSnowWaits =
            new Dictionary<HelicopterSnowController, IEnumerator>();

        private void InstallHelicopterSnowHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HelicopterSnowController), "OnEnable"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HelicopterSnowEnablePrefix"));
        }

        public static bool HelicopterSnowEnablePrefix(HelicopterSnowController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            IEnumerator previous;
            if (plugin.helicopterSnowWaits.TryGetValue(__instance, out previous))
            {
                plugin.StopCoroutine(previous);
                plugin.helicopterSnowWaits.Remove(__instance);
            }
            if (!plugin.IsClient) return true;
            HelicopterSnowBoss.SetValue(__instance, null);
            RoomHandler room = __instance.transform.position.GetAbsoluteRoom();
            IEnumerator pending = plugin.BindHelicopterSnow(__instance, room, plugin.myFloor);
            plugin.helicopterSnowWaits.Add(__instance, pending);
            plugin.StartCoroutine(pending);
            return false;
        }

        private IEnumerator BindHelicopterSnow(HelicopterSnowController helper, RoomHandler room, int floor)
        {
            while (helper != null && helper.isActiveAndEnabled && IsClient && floor == myFloor && room != null)
            {
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != floor || state.guid != "41ee1c8538e8474a82a74c4aff99c712" || actor == null) continue;
                    if (actor.transform.position.GetAbsoluteRoom() != room) continue;
                    HelicopterSnowBoss.SetValue(helper, actor);
                    helicopterSnowWaits.Remove(helper);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            helicopterSnowWaits.Remove(helper);
        }
    }
}
