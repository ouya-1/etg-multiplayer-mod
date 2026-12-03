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
        private static readonly FieldInfo BossLightHealth = AccessTools.Field(typeof(BossLightHelper), "m_bossHealth");
        private static readonly FieldInfo BossLightLamp = AccessTools.Field(typeof(BossLightHelper), "m_light");
        private static readonly FieldInfo BossLightSpot = AccessTools.Field(typeof(BossLightHelper), "m_lightHelper");
        private static readonly FieldInfo BossLightRotation = AccessTools.Field(typeof(BossLightHelper), "m_startRotation");
        private static readonly FieldInfo BossLightIntensity = AccessTools.Field(typeof(BossLightHelper), "m_startIntensity");
        private Dungeon bossLightDungeon;
        private readonly List<KeyValuePair<RoomHandler, BossLightHelper>> bossLightHelpers =
            new List<KeyValuePair<RoomHandler, BossLightHelper>>();

        private void InstallBossLightHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BossLightHelper), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossLightStartPrefix"));
        }

        public static bool BossLightStartPrefix(BossLightHelper __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient) return true;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (!ReferenceEquals(plugin.bossLightDungeon, dungeon))
            {
                plugin.ClearBossLightHelpers();
                plugin.bossLightDungeon = dungeon;
            }
            RoomHandler room = dungeon.GetRoomFromPosition(__instance.transform.position.IntXY());
            plugin.bossLightHelpers.Add(new KeyValuePair<RoomHandler, BossLightHelper>(room, __instance));
            if (BossLightHealth.GetValue(__instance) == null)
            {
                foreach (EnemyVfxDyingBody dying in plugin.enemyVfxDying.Values)
                {
                    AIActor actor = dying.actor;
                    if (room == null || actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss
                        || BraveTime.ScaledTimeSinceStartup > dying.until
                        || dungeon.GetRoomFromPosition(actor.transform.position.IntXY()) != room) continue;
                    plugin.BossLightEnemyDying(actor);
                    return false;
                }
                __instance.enabled = false;
                plugin.StartCoroutine(plugin.BindNetworkBossLight(__instance, dungeon, room));
            }
            return false;
        }

        private IEnumerator BindNetworkBossLight(BossLightHelper helper, Dungeon dungeon, RoomHandler room)
        {
            while (helper != null && IsClient && ReferenceEquals(dungeon, bossLightDungeon)
                && ReferenceEquals(dungeon, GameManager.Instance.Dungeon) && BossLightHealth.GetValue(helper) == null)
            {
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != myFloor || actor == null || actor.healthHaver == null
                        || !actor.healthHaver.IsBoss) continue;
                    if (dungeon.GetRoomFromPosition(actor.transform.position.IntXY()) != room) continue;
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

        private void BossLightEnemyDying(AIActor actor)
        {
            if (!IsClient || actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (!ReferenceEquals(bossLightDungeon, dungeon))
            {
                ClearBossLightHelpers();
                return;
            }
            if (bossLightHelpers.Count == 0) return;
            RoomHandler room = dungeon.GetRoomFromPosition(actor.transform.position.IntXY());
            if (room == null) return;
            bool bound = false;
            foreach (KeyValuePair<RoomHandler, BossLightHelper> entry in bossLightHelpers)
            {
                BossLightHelper helper = entry.Value;
                if (entry.Key != room || helper == null) continue;
                object current = BossLightHealth.GetValue(helper);
                if (current == null) InitializeBossLight(helper, actor.healthHaver);
                else if (!object.ReferenceEquals(current, actor.healthHaver)) continue;
                bound = true;
            }
            if (!bound) return;
            actor.healthHaver.ForceSetCurrentHealth(0f);
            actor.healthHaver.Armor = 0f;
        }

        private void ClearBossLightHelpers()
        {
            bossLightHelpers.Clear();
            bossLightDungeon = null;
        }
    }
}
