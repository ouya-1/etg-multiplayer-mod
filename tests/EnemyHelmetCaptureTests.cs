using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

// #370 离线回归：真实 `src/EtgMultiplayerEnemyDeathDrop.cs` 的 CaptureHelmetDrop / HelmetIndexFor /
// BeginDebrisCapture / EndDebrisCapture / FlattenDebrisSources / IndexOfDebrisSource /
// NoteDeathDropDeathId / DeathDropIdForInstance，与真实 `src/EtgMultiplayerMod.cs` 的 EnemyIdForActor。
// 覆盖真实分配出的wire id 0及活体表移除后同具死亡归属的捕获行为。
//
// 边界（不得外推）：
//   1. 被测方法由 `tests/test_enemy_helmet_capture.ps1` 从产品源逐字切出后编译，本文件不重写
//      任何被测 guard；本文件里的 UnityEngine 形状只是满足切片调用形状的桩，不是引擎真实执行。
//   2. CaptureDeathDrop 是显式观测桩：只记录真实方法交出的 Record。不模拟 Unity SpawnDebris、
//      不发送、不重放客机，因此这里全部通过也不构成 native 或产品验收。
//   3. ShardTriggerForce / StartingHeightOf 不在切片内，本文件给的是仅辅助记录形状的桩：固定返回
//      力/高度，不模拟原生触发、不模拟客机回放，也不参与 id 判断。
//   4. 旧产品源由runner的-ProductSource指定；取消零号拒绝前的源在id0捕获变红，
//      已修零号但尚未读取死亡归属的源仅在两个late-id捕获变红，按所选基线解释red control。
public static class EnemyHelmetCaptureTests
{
    private static int checks;
    private static int failures;

    private static void Check(string label, bool ok)
    {
        checks++;
        if (ok) return;
        failures++;
        Console.WriteLine("FAIL " + label);
    }

    // 每个用例独立兜底：异常变成带 label 的失败，绝不让 NullReference 之类把期待中的
    // red control 变成「看起来通过」。
    private static void Run(string label, Action body)
    {
        try
        {
            body();
        }
        catch (Exception error)
        {
            checks++;
            failures++;
            Console.WriteLine("FAIL " + label + " exception=" + error.GetType().Name + ":" + error.Message);
        }
    }

    // 与产品同口径的 unchecked uint epoch-ms：只在真实调用前后各取一次作为观察窗口端点，
    // 不给产品的 Time / 方法 / 字段赋值，也不做原生时标同步验收。
    private static uint UtcEpochMsNow()
    {
        return unchecked((uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0,
            DateTimeKind.Utc)).TotalMilliseconds);
    }

    private static AIActor NewActor()
    {
        AIActor actor = new AIActor();
        actor.gameObject = new GameObject();
        actor.gameObject.name = "EnemyA";
        actor.transform = new Transform();
        actor.transform.position = new Vector3(4f, 8f, 0f);
        actor.IsFalling = false;
        return actor;
    }

    // 组件枚举的第一个头盔是诱饵，真实头盔落在索引 1：这样记录里的 index 必须来自真实的
    // HelmetIndexFor 遍历，而不是「恰好等于 0」。
    private static HelmetController NewHelmet(AIActor actor, bool listed)
    {
        HelmetController decoy = new HelmetController();
        decoy.aiActor = actor;
        actor.gameObject.AddForTest(decoy);
        HelmetController helmet = new HelmetController();
        helmet.aiActor = actor;
        helmet.helmetEffect = new GameActorEffect();
        helmet.helmetEffect.name = "HelmetGold";
        helmet.helmetForce = 50f;
        helmet.specRigidbody = new SpecRigidbody();
        helmet.specRigidbody.UnitTopLeft = new Vector2(-1.5f, 2.25f);
        if (listed) actor.gameObject.AddForTest(helmet);
        return helmet;
    }

    private static EtgMultiplayerPlugin NewPlugin(int id, AIActor actor)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.TestSetEnemyState(id, actor);
        return plugin;
    }

    private static bool CapturedOnce(EtgMultiplayerPlugin plugin, string label)
    {
        bool ok = plugin.TestCaptures.Count == 1;
        Check(label, ok);
        return ok;
    }

    private static void AllocatorStartsAtZero()
    {
        int next = 0;
        ushort id = 7;
        Check("allocator-ok", EntityIdAllocator.TryAllocate(ref next, out id));
        Check("allocator-id-zero", id == 0);
        Check("allocator-next-advanced", next == 1);
    }

    // 正控：id 来自真实分配器的第一次分配（0），敌人表里确实有同 actor 的记录。
    private static void IdZeroIsCaptured()
    {
        int next = 0;
        ushort id = 7;
        EntityIdAllocator.TryAllocate(ref next, out id);
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin((int)id, actor);
        Time.frameCount = 4242;
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(3f, 4f));
        if (!CapturedOnce(plugin, "id0-captured-once")) return;
        Check("id0-record-id", plugin.TestCaptures[0].id == 0);
        Check("id0-dropped-zero", plugin.TestDropped == 0);
    }

    // 捕获到的字段逐项核实际值：kind/index/nameHash/force/spawn/height/spin/hostFrame。
    private static void IdZeroRecordFields()
    {
        int next = 0;
        ushort id = 7;
        EntityIdAllocator.TryAllocate(ref next, out id);
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin((int)id, actor);
        Time.frameCount = 4242;
        uint utcBeforeMs = UtcEpochMsNow();
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(3f, 4f));
        uint utcAfterMs = UtcEpochMsNow();
        if (!CapturedOnce(plugin, "fields-captured-once")) return;
        EnemyDeathDropWire.Record record = plugin.TestCaptures[0];
        Check("field-id", record.id == 0);
        Check("field-kind", record.kind == EnemyDeathDropWire.KindHelmet);
        Check("field-index", record.index == 1);
        Check("field-namehash", record.nameHash == EnemyDeathDropWire.NameHash("HelmetGold"));
        // 方向 (3,4) 归一化 = (0.6,0.8)，× helmetForce 50 = (30,40)。
        Check("field-force",
            record.forceX == EnemyDeathDropWire.QuantizeForce(30f)
            && record.forceY == EnemyDeathDropWire.QuantizeForce(40f));
        // specRigidbody 存在时取 UnitTopLeft (-1.5, 2.25)，不是根位置。
        Check("field-spawn",
            record.spawnX == EnemyDeathDropWire.QuantizeSpawn(-1.5f)
            && record.spawnY == EnemyDeathDropWire.QuantizeSpawn(2.25f));
        Check("field-height", record.height == EnemyDeathDropWire.QuantizeHeight(1f));
        Check("field-spin", record.spin == EnemyDeathDropWire.QuantizeSpin(1f));
        Check("field-hostframe", record.hostFrame == 4242u);
        // 记录的时标必须落在本次真实调用前后的两次观察之间；用 unchecked 无符号差值比较，
        // 跨 uint 回绕的短窗口也成立，不再依赖绝对阈值。
        Check("field-hostutcms",
            unchecked(record.hostUtcMs - utcBeforeMs) <= unchecked(utcAfterMs - utcBeforeMs));
        Check("field-dropped-zero", plugin.TestDropped == 0);
    }

    private static void IdOneIsCaptured()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(1, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        if (!CapturedOnce(plugin, "id1-captured-once")) return;
        Check("id1-record-id", plugin.TestCaptures[0].id == 1);
    }

    private static void IdMaxIsCaptured()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(65535, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        if (!CapturedOnce(plugin, "id65535-captured-once")) return;
        Check("id65535-record-id", plugin.TestCaptures[0].id == 65535);
    }

    // -1 是 EnemyIdForActor 的「没有 id」返回值（无记录或空 actor）。
    private static void NegativeIdRejected()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(-1, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        Check("idneg1-captured-zero", plugin.TestCaptures.Count == 0);
        Check("idneg1-dropped-zero", plugin.TestDropped == 0);
    }

    // 敌人表键是 int，可以出现 ushort 之外的键：>65535 必须仍被拒。
    private static void AboveUshortRejected()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(65536, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        Check("id65536-captured-zero", plugin.TestCaptures.Count == 0);
        Check("id65536-dropped-zero", plugin.TestDropped == 0);
    }

    private static void UnknownActorRejected()
    {
        AIActor actor = NewActor();
        AIActor other = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(0, other);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        Check("unknown-actor-captured-zero", plugin.TestCaptures.Count == 0);
        Check("unknown-actor-dropped-zero", plugin.TestDropped == 0);
    }

    private static void NullActorRejected()
    {
        HelmetController helmet = new HelmetController();
        helmet.aiActor = null;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(1f, 0f));
        Check("null-actor-captured-zero", plugin.TestCaptures.Count == 0);
        Check("null-actor-dropped-zero", plugin.TestDropped == 0);
    }

    private static void NullGameObjectRejected()
    {
        AIActor actor = NewActor();
        actor.gameObject = null;
        HelmetController helmet = new HelmetController();
        helmet.aiActor = actor;
        helmet.helmetEffect = new GameActorEffect();
        helmet.helmetEffect.name = "HelmetGold";
        EtgMultiplayerPlugin plugin = NewPlugin(0, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(1f, 0f));
        Check("null-gameobject-captured-zero", plugin.TestCaptures.Count == 0);
        Check("null-gameobject-dropped-zero", plugin.TestDropped == 0);
    }

    // 原生条件：正在坠落的身体不脱盔。
    private static void FallingRejected()
    {
        AIActor actor = NewActor();
        actor.IsFalling = true;
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = NewPlugin(0, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(1f, 0f));
        Check("falling-captured-zero", plugin.TestCaptures.Count == 0);
        Check("falling-dropped-zero", plugin.TestDropped == 0);
    }

    private static void NullEffectRejected()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        helmet.helmetEffect = null;
        EtgMultiplayerPlugin plugin = NewPlugin(0, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(1f, 0f));
        Check("null-effect-captured-zero", plugin.TestCaptures.Count == 0);
        Check("null-effect-dropped-zero", plugin.TestDropped == 0);
    }

    // 头盔不在该 actor 的组件枚举里：真实 HelmetIndexFor 返回 -1，必须整体放弃。
    private static void UnlistedHelmetRejected()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, false);
        EtgMultiplayerPlugin plugin = NewPlugin(0, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(1f, 0f));
        Check("unlisted-helmet-captured-zero", plugin.TestCaptures.Count == 0);
        Check("unlisted-helmet-dropped-zero", plugin.TestDropped == 0);
    }

    // 没有 specRigidbody 时位置退回 actor 根变换。
    private static void NoRigidbodySpawnFromActorRoot()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        helmet.specRigidbody = null;
        EtgMultiplayerPlugin plugin = NewPlugin(0, actor);
        plugin.TestCaptureHelmetDrop(helmet, new Vector2(0f, 1f));
        if (!CapturedOnce(plugin, "no-rigidbody-captured-once")) return;
        Check("no-rigidbody-spawn",
            plugin.TestCaptures[0].spawnX == EnemyDeathDropWire.QuantizeSpawn(4f)
            && plugin.TestCaptures[0].spawnY == EnemyDeathDropWire.QuantizeSpawn(8f));
    }

    private static void HelmetIndexMatchesRealArray()
    {
        AIActor actor = NewActor();
        HelmetController helmet = NewHelmet(actor, true);
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        Check("helmet-index-one", plugin.TestHelmetIndex(actor, helmet) == 1);
        Check("helmet-index-absent", plugin.TestHelmetIndex(actor, new HelmetController()) == -1);
        Check("helmet-index-null-actor", plugin.TestHelmetIndex(null, helmet) == -1);
    }

    private static void EnemyIdForActorReal()
    {
        AIActor actor = NewActor();
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        Check("enemyid-absent", plugin.TestEnemyIdFor(actor) == -1);
        plugin.TestSetEnemyState(0, actor);
        Check("enemyid-zero", plugin.TestEnemyIdFor(actor) == 0);
        Check("enemyid-null-actor", plugin.TestEnemyIdFor(null) == -1);
    }

    // ---- debris（ExplosionDebrisLauncher）通道 -------------------------------------------------

    // 诱饵源排在索引 0，真实源在索引 1：记录里的 index 必须来自真实 IndexOfDebrisSource 的匹配，
    // 而不是「恰好为 0」。源名与生成名用引擎实际形状 `<prefab>(Clone)`。
    private static ExplosionDebrisLauncher NewLauncher(AIActor actor, params string[] sourceNames)
    {
        ExplosionDebrisLauncher launcher = new ExplosionDebrisLauncher();
        launcher.SpecifyActor = actor;
        launcher.debrisSources = new DebrisObject[sourceNames.Length];
        for (int i = 0; i < sourceNames.Length; i++)
        {
            DebrisObject source = new DebrisObject();
            source.gameObject = new GameObject();
            source.gameObject.name = sourceNames[i];
            launcher.debrisSources[i] = source;
        }
        actor.gameObject.AddForTest(launcher);
        return launcher;
    }

    private static DebrisObject NewSpawnedDebris(string name)
    {
        DebrisObject debris = new DebrisObject { additionalHeightBoost = -3f };
        debris.gameObject = new GameObject();
        debris.gameObject.name = name;
        debris.transform = new Transform();
        debris.transform.position = new Vector3(2f, 3f, 0f);
        return debris;
    }

    private static AIActor NewDyingActor()
    {
        AIActor actor = NewActor();
        actor.healthHaver = new HealthHaver();
        actor.healthHaver.IsDead = true;
        return actor;
    }

    // 真实 BeginDebrisCapture 记差集基线，真实 EndDebrisCapture 在 dying 事务里枚举
    // StaticReferenceManager.AllDebris 并调用真实 FlattenDebrisSources / IndexOfDebrisSource。
    private static void DebrisCaptureForId(ushort id, string label, bool afterRemoval = false)
    {
        AIActor actor = NewDyingActor();
        ExplosionDebrisLauncher launcher = NewLauncher(actor, "DebrisSilver", "DebrisGold");
        EtgMultiplayerPlugin plugin = NewPlugin((int)id, actor);
        if (afterRemoval)
        {
            plugin.TestNoteDeathDropDeathId(actor.gameObject.GetInstanceID(), id);
            plugin.TestRemoveEnemyState(id);
            Check(label + "-live-id-absent", plugin.TestEnemyIdFor(actor) == -1);
        }
        StaticReferenceManager.AllDebris.Clear();
        DebrisObject spawned = NewSpawnedDebris("DebrisGold(Clone)");
        plugin.TestBeginDebrisCapture();
        StaticReferenceManager.AllDebris.Add(spawned);
        plugin.TestEndDebrisCapture(launcher);
        if (!CapturedOnce(plugin, label + "-captured-once")) return;
        EnemyDeathDropWire.Record record = plugin.TestCaptures[0];
        Check(label + "-id", record.id == id);
        Check(label + "-kind", record.kind == EnemyDeathDropWire.KindDebris);
        Check(label + "-index", record.index == 1);
        Check(label + "-dropped-zero", plugin.TestDropped == 0);
        Check(label + "-vertical-force", record.forceZ == 300);
        Check(label + "-native-negative-boost", record.additionalHeightBoost == -3000);
    }

    // 正控：id 来自真实分配器的第一次分配（0）。
    private static void IdZeroDebrisIsCaptured()
    {
        int next = 0;
        ushort id = 7;
        EntityIdAllocator.TryAllocate(ref next, out id);
        DebrisCaptureForId(id, "debris-id0");
    }

    private static void IdOneAndMaxDebrisAreCaptured()
    {
        DebrisCaptureForId(1, "debris-id1");
        DebrisCaptureForId(65535, "debris-id65535");
    }

    // 未知 actor：真实 EnemyIdForActor 返回 -1，EndDebrisCapture 必须整体放弃。
    private static void UnknownActorDebrisRejected()
    {
        AIActor actor = NewDyingActor();
        AIActor other = NewActor();
        ExplosionDebrisLauncher launcher = NewLauncher(actor, "DebrisGold");
        EtgMultiplayerPlugin plugin = NewPlugin(0, other);
        StaticReferenceManager.AllDebris.Clear();
        DebrisObject spawned = NewSpawnedDebris("DebrisGold(Clone)");
        plugin.TestBeginDebrisCapture();
        StaticReferenceManager.AllDebris.Add(spawned);
        plugin.TestEndDebrisCapture(launcher);
        Check("debris-unknown-actor-captured-zero", plugin.TestCaptures.Count == 0);
        Check("debris-unknown-actor-dropped-zero", plugin.TestDropped == 0);
    }

    public static int Main()
    {
        checks = 0;
        failures = 0;
        Run("allocator-starts-at-zero", AllocatorStartsAtZero);
        Run("id0-captured", IdZeroIsCaptured);
        Run("id0-fields", IdZeroRecordFields);
        Run("id1-captured", IdOneIsCaptured);
        Run("id65535-captured", IdMaxIsCaptured);
        Run("idneg1-rejected", NegativeIdRejected);
        Run("id65536-rejected", AboveUshortRejected);
        Run("unknown-actor-rejected", UnknownActorRejected);
        Run("null-actor-rejected", NullActorRejected);
        Run("null-gameobject-rejected", NullGameObjectRejected);
        Run("falling-rejected", FallingRejected);
        Run("null-effect-rejected", NullEffectRejected);
        Run("unlisted-helmet-rejected", UnlistedHelmetRejected);
        Run("no-rigidbody-spawn", NoRigidbodySpawnFromActorRoot);
        Run("helmet-index-real", HelmetIndexMatchesRealArray);
        Run("enemyid-real", EnemyIdForActorReal);
        Run("debris-id0-captured", IdZeroDebrisIsCaptured);
        Run("debris-id1-id65535-captured", IdOneAndMaxDebrisAreCaptured);
        Run("debris-late-id0-captured", delegate { DebrisCaptureForId(0, "debris-late-id0", true); });
        Run("debris-late-id60-captured", delegate { DebrisCaptureForId(60, "debris-late-id60", true); });
        Run("debris-unknown-actor-rejected", UnknownActorDebrisRejected);
        Console.WriteLine("ENEMY-HELMET-CAPTURE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}

namespace UnityEngine
{
    // 只覆盖被切出的真实方法用到的形状：Vector2 的 normalized 与 *、Vector3→Vector2 转换、
    // Mathf.Clamp、Time.frameCount、GameObject.GetComponentsInChildren。不是引擎实现。
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public Vector2 normalized
        {
            get
            {
                float magnitude = (float)Math.Sqrt(x * x + y * y);
                if (magnitude <= 0f) return new Vector2(0f, 0f);
                return new Vector2(x / magnitude, y / magnitude);
            }
        }

        public static Vector2 operator *(Vector2 value, float scale)
        {
            return new Vector2(value.x * scale, value.y * scale);
        }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static implicit operator Vector2(Vector3 value)
        {
            return new Vector2(value.x, value.y);
        }
    }

    public class Transform
    {
        public Vector3 position { get; set; }
    }

    public class GameObject
    {
        public string name { get; set; }
        private readonly List<object> components = new List<object>();
        // 最小实例身份：只够 GetInstanceID 作为差集键，不模拟 Unity 的分配/复用规则。
        private static int nextInstanceId = 1000;
        private readonly int instanceId = ++nextInstanceId;

        public int GetInstanceID()
        {
            return instanceId;
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            for (int i = 0; i < components.Count; i++)
            {
                T item = components[i] as T;
                if (item != null) found.Add(item);
            }
            return found.ToArray();
        }

        public void AddForTest(object component)
        {
            components.Add(component);
        }
    }

    public class MonoBehaviour
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get; set; }
    }

    public static class Mathf
    {
        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public static class Time
    {
        public static int frameCount;
        public static float unscaledTime;
    }
}

namespace EtgMultiplayer
{
    // 真实 WireProtocol 在 src/EtgMultiplayerProtocol.cs；本 suite 不测试协议，
    // 只为真实 wire 源里 `MaxRecords` 的 const 初始化提供编译期常量（面板/口径与真源一致）。
    public static class WireProtocol
    {
        public const int MaxInnerPayload = 1164;
        // 仅编译期常量：真实 wire（117/170 字节）还要读 Magic；值取自现役 src/EtgMultiplayerProtocol.cs，
        // 不构成协议验收，也不改真实 wire/协议/预算。
        public const uint Magic = 0x4D475445;
    }

    public sealed class AIActor : UnityEngine.MonoBehaviour
    {
        public bool IsFalling;
        public HealthHaver healthHaver;
    }

    // 最小形状：只声明被切出的真实 EndDebrisCapture 读到的成员。
    public sealed class HealthHaver
    {
        public bool IsDead;
        public float GetCurrentHealth() { return IsDead ? 0f : 1f; }
    }

    public sealed class DebrisObject : UnityEngine.MonoBehaviour
    {
        public bool IsCorpse;
        public float additionalHeightBoost;
    }

    public sealed class ExplosionDebrisLauncher : UnityEngine.MonoBehaviour
    {
        public AIActor SpecifyActor;
        public AIActor aiActor;
        public DebrisObject[] debrisSources;
    }

    public static class StaticReferenceManager
    {
        public static readonly List<DebrisObject> AllDebris = new List<DebrisObject>();
    }

    public sealed class GameActorEffect
    {
        public string name;
    }

    public sealed class SpecRigidbody
    {
        public UnityEngine.Vector2 UnitTopLeft;
    }

    public sealed class HelmetController : UnityEngine.MonoBehaviour
    {
        public AIActor aiActor;
        public GameActorEffect helmetEffect;
        public SpecRigidbody specRigidbody;
        public float helmetForce;
    }

    // 最小形状：只声明被切出的真实方法读到的成员。真实 EnemyState 的其它字段不参与本轴。
    public sealed partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private int deathDropDropped;
        private bool hosting = true;
        private const float DeathDropDeathIdSeconds = 30f;
        private const int DeathDropDeathIdMax = 512;
        private readonly Dictionary<int, ushort> deathDropDeathIds = new Dictionary<int, ushort>();
        private readonly Dictionary<int, float> deathDropDeathIdAt = new Dictionary<int, float>();
        private readonly List<int> deathDropDeathIdStale = new List<int>();

        private sealed class EnemyState
        {
            public AIActor actor;
        }

        // 与真实 BeginDebrisCapture / EndDebrisCapture 共享的差集与深度字段；只有形状，不含行为。
        private readonly HashSet<int> deathDropBeforeIds = new HashSet<int>();
        private int deathDropCaptureDepth;

        // 显式观测桩：只记录真实 CaptureHelmetDrop 交出的 Record，不做任何发送或重放。
        internal readonly List<EnemyDeathDropWire.Record> TestCaptures =
            new List<EnemyDeathDropWire.Record>();

        private void CaptureDeathDrop(EnemyDeathDropWire.Record record)
        {
            TestCaptures.Add(record);
        }

        private void LogDeathDropOnce(string kind)
        {
        }

        // 日志为显式观测桩，不在此suite测试环境变量、写盘或原生Launch钩子。
        private static bool DeathDropTraceAll() { return false; }
        private static uint DeathDropClock() { return unchecked((uint)Environment.TickCount); }
        private void DeathDropTrace(string text) { }

        private void LogBoth(string text)
        {
        }

        // 仅辅助记录形状的桩：固定返回力/高度，不模拟原生 Trigger、不发送、不模拟客机回放，
        // 也不参与 EndDebrisCapture 的 id 判断。
        private UnityEngine.Vector3 ShardTriggerForce(DebrisObject debris)
        {
            return new UnityEngine.Vector3(1f, 2f, 3f);
        }

        private static float StartingHeightOf(DebrisObject debris)
        {
            return 0.5f;
        }

        internal void TestCaptureHelmetDrop(HelmetController helmet, UnityEngine.Vector2 direction)
        {
            CaptureHelmetDrop(helmet, direction);
        }

        internal void TestBeginDebrisCapture()
        {
            BeginDebrisCapture();
        }

        internal void TestEndDebrisCapture(ExplosionDebrisLauncher launcher)
        {
            EndDebrisCapture(launcher);
        }

        internal void TestSetEnemyState(int id, AIActor actor)
        {
            EnemyState state = new EnemyState();
            state.actor = actor;
            enemyStates[id] = state;
        }

        internal void TestNoteDeathDropDeathId(int instance, int id)
        {
            NoteDeathDropDeathId(instance, id);
        }

        internal void TestRemoveEnemyState(int id)
        {
            enemyStates.Remove(id);
        }

        internal int TestEnemyIdFor(AIActor actor)
        {
            return EnemyIdForActor(actor);
        }

        internal int TestHelmetIndex(AIActor actor, HelmetController helmet)
        {
            return HelmetIndexFor(actor, helmet);
        }

        internal int TestDropped
        {
            get { return deathDropDropped; }
        }
    }
}
