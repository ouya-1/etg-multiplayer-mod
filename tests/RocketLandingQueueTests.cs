using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public struct Vector3 { public float x, y, z; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class GameObject { }
    public static class Object
    {
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation) { return new GameObject(); }
    }
}

public class ExplosionData
{
    public bool useDefaultExplosion, forceUseThisRadius, forcePreventSecretWallDamage;
    public bool doDamage = true, doForce = true, breakSecretWalls = true;
    public bool doDestroyProjectiles = true, isFreezeExplosion = true;
    public float damage = 25f, damageToPlayer = .5f, damageRadius = 4.5f, explosionDelay = .1f;
    public ExplosionData copiedFrom;
    public void CopyFrom(ExplosionData source) { copiedFrom = source; }
}

public class VfxPoolModel
{
    public int calls;
    public Vector2 position;
    public void SpawnAtPosition(Vector2 target) { calls++; position = target; }
}

public class SkyRocket
{
    public bool IgnoreExplosionQueues;
    public GameObject SpawnObject;
    public ExplosionData ExplosionData = new ExplosionData();
    public VfxPoolModel SpawnVfx = new VfxPoolModel();
}

public class DungeonSettingsModel { public ExplosionData DefaultExplosionData = new ExplosionData(); }
public class DungeonModel { public DungeonSettingsModel sharedSettingsPrefab = new DungeonSettingsModel(); }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public DungeonModel Dungeon = new DungeonModel();
}

public static class Exploder
{
    public sealed class Call
    {
        public Vector2 position, normal;
        public ExplosionData data;
        public Action begin;
        public bool ignoreQueues;
    }
    public static readonly List<Call> calls = new List<Call>();
    public static void Explode(Vector2 position, ExplosionData data, Vector2 sourceNormal,
        Action onExplosionBegin, bool ignoreQueues)
    {
        calls.Add(new Call { position = position, data = data, normal = sourceNormal,
            begin = onExplosionBegin, ignoreQueues = ignoreQueues });
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static void QueueConfigurationCase(bool ignoreQueues, bool useDefaults)
        {
            Exploder.calls.Clear();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            SkyRocket template = new SkyRocket { IgnoreExplosionQueues = ignoreQueues };
            template.ExplosionData.useDefaultExplosion = useDefaults;
            ExplosionData source = useDefaults
                ? GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData : template.ExplosionData;
            RocketFrame frame = new RocketFrame { flags = 4, target = new Vector2(6f, 9f),
                damage = 1f, radius = 3f, delay = .2f };
            plugin.ApplyRocketLanding(frame, template);
            string label = "ignoreQueues=" + ignoreQueues + " defaults=" + useDefaults;
            Check(Exploder.calls.Count == 1 && plugin.rocketLandingsApplied == 1, label + " one landing invocation");
            Exploder.Call call = Exploder.calls[0];
            Check(call.ignoreQueues == ignoreQueues, label + " template queue setting reaches Exploder");
            Check(ReferenceEquals(call.data.copiedFrom, source) && !ReferenceEquals(call.data, source),
                label + " selected data copied into local argument");
            Check(call.position.x == 6f && call.position.y == 9f && call.normal.x == 0f
                && call.normal.y == 0f && call.begin == null, label + " original position and callback arguments");
            Check(call.data.damage == 0f && call.data.damageToPlayer == 1f && call.data.doDamage
                && call.data.damageRadius == 3f && call.data.forceUseThisRadius && call.data.explosionDelay == .2f,
                label + " frame damage radius and delay retained");
            Check(!call.data.doForce && !call.data.breakSecretWalls && call.data.forcePreventSecretWallDamage
                && !call.data.doDestroyProjectiles && !call.data.isFreezeExplosion,
                label + " existing local authority limits retained");
            Check(source.damage == 25f && source.doForce && source.breakSecretWalls
                && source.doDestroyProjectiles && source.isFreezeExplosion && template.IgnoreExplosionQueues == ignoreQueues,
                label + " source configuration unchanged");
            Check(template.SpawnVfx.calls == 1 && template.SpawnVfx.position.x == 6f
                && template.SpawnVfx.position.y == 9f, label + " native VFX boundary invoked once");
        }

        public static int Main()
        {
            foreach (bool ignoreQueues in new bool[] { false, true })
                foreach (bool useDefaults in new bool[] { false, true })
                    QueueConfigurationCase(ignoreQueues, useDefaults);

            Exploder.calls.Clear();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            SkyRocket template = new SkyRocket();
            RocketFrame frame = new RocketFrame { target = new Vector2(2f, 3f), damage = 1f };
            plugin.ApplyRocketLanding(frame, template);
            Check(Exploder.calls.Count == 0 && template.SpawnVfx.calls == 1 && plugin.rocketLandingsApplied == 1,
                "nonexplosive landing keeps VFX without calling Exploder");
            frame.flags = 4;
            template.ExplosionData = null;
            plugin.ApplyRocketLanding(frame, template);
            Check(Exploder.calls.Count == 0 && template.SpawnVfx.calls == 2 && plugin.rocketLandingsApplied == 2,
                "missing explosion data keeps original no-explosion branch");
            template.ExplosionData = new ExplosionData();
            template.SpawnVfx = null;
            template.IgnoreExplosionQueues = true;
            frame.damage = 0f;
            plugin.ApplyRocketLanding(frame, template);
            Check(Exploder.calls.Count == 1 && !Exploder.calls[0].data.doDamage
                && Exploder.calls[0].ignoreQueues, "zero damage and absent VFX keep configured explosion call");
            Console.WriteLine("ROCKET_LANDING_QUEUE_BOUNDARY_MODEL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
