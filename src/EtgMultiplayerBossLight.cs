using System;
using System.Collections;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo BossLightHealth = AccessTools.Field(typeof(BossLightHelper), "m_bossHealth");
        private static readonly FieldInfo BossLightLamp = AccessTools.Field(typeof(BossLightHelper), "m_light");
        private static readonly FieldInfo BossLightSpot = AccessTools.Field(typeof(BossLightHelper), "m_lightHelper");
        private static readonly FieldInfo BossLightRotation = AccessTools.Field(typeof(BossLightHelper), "m_startRotation");
        private static readonly FieldInfo BossLightIntensity = AccessTools.Field(typeof(BossLightHelper), "m_startIntensity");

        private void InstallBossLightHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BossLightHelper), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossLightStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "NoteEnemyVfxDying"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossLightEnemyDyingPostfix"));
        }

        public static bool BossLightStartPrefix(BossLightHelper __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient) return true;
            if (BossLightHealth.GetValue(__instance) == null)
            {
                __instance.enabled = false;
                plugin.StartCoroutine(plugin.BindNetworkBossLight(__instance));
            }
            return false;
        }

        private IEnumerator BindNetworkBossLight(BossLightHelper helper)
        {
            RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(helper.transform.position.IntXY());
            while (helper != null && IsClient && BossLightHealth.GetValue(helper) == null)
            {
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != myFloor || actor == null || actor.healthHaver == null
                        || !actor.healthHaver.IsBoss) continue;
                    if (GameManager.Instance.Dungeon.GetRoomFromPosition(actor.transform.position.IntXY()) != room) continue;
                    InitializeBossLight(helper, actor.healthHaver);
                    yield break;
                }
                yield return null;
            }
        }

        private static void InitializeBossLight(BossLightHelper helper, HealthHaver health)
        {
            Light lamp = helper.GetComponent<Light>();
            SpotLightHelper spot = helper.GetComponent<SpotLightHelper>();
            BossLightHealth.SetValue(helper, health);
            BossLightLamp.SetValue(helper, lamp);
            BossLightSpot.SetValue(helper, spot);
            BossLightRotation.SetValue(helper, spot.rotationSpeed);
            BossLightIntensity.SetValue(helper, lamp.intensity);
            helper.enabled = true;
        }

        public static void BossLightEnemyDyingPostfix(EtgMultiplayerPlugin __instance, AIActor actor)
        {
            if (!__instance.IsClient || actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) return;
            RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(actor.transform.position.IntXY());
            if (room == null) return;
            bool bound = false;
            foreach (BossLightHelper helper in room.GetComponentsAbsoluteInRoom<BossLightHelper>())
            {
                object current = BossLightHealth.GetValue(helper);
                if (current == null) InitializeBossLight(helper, actor.healthHaver);
                else if (!ReferenceEquals(current, actor.healthHaver)) continue;
                bound = true;
            }
            if (!bound) return;
            actor.healthHaver.ForceSetCurrentHealth(0f);
            actor.healthHaver.Armor = 0f;
        }
    }
}
