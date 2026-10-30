// #88 compliant named Boss fixture: the real floor-3 (Black Powder Mine) Treadnaught boss room.
//
// Read-only observation only. This driver never spawns or moves an actor, never triggers the native
// intro, never damages the boss, never clears a normal room, never advances floor progression and
// never repeats a product path. The shared #84 fixture owns the elevator, the boss-door gathering,
// the original character attack, native damage and the HealthHaver lifecycle; none of those paths
// are replaced here. Every sample is bounded and counted; an overflow is reported as unobserved
// instead of being dropped silently.
//
// Client-side entrance: the premise below was written when the generic client replay really was
// GatlingGull-only, and #317 has since landed the generic material channel for every GenericIntro
// boss (src/EtgMultiplayerBosses.cs:365-400 "通用入场素材" + :781-811 DrawBossIntroActors), so the
// old blanket token would have reported a false product gap. What replaces it is a *measured* row:
// the shared fixture records the client's own `clientBossIntro` frame count and the phases the
// client actually saw (BossFixtureClientIntroSprites / BossFixtureClientPhases), and N1 prints them.
// TankTreaderIntroDoer is a SpecificIntroDoer (decompiled/TankTreaderIntroDoer.cs:6), so the boss
// still has no *dedicated* client entrance driver of its own -- the entrance is covered by the
// generic channel plus the 0xAD head/guy/hatch child mirror, and the row says which one was seen.
// No acceptance claim is made from a boss death, a received packet or a log line.
//
// Sampling surface follows the ticket matrix docs/current/boss-presentation-discovery-20261016.md
// :771-798 (N1 entrance, N2 fight, N3 no independent transition, N4 death, N5 retirement):
//   * host (role A): the native TankTreaderController / TankTreaderMiniTurretController /
//     TankTreaderIntroDoer / TankTreaderDeathController objects of the real room boss -- turret aim
//     mode and override angle, the driver (guy) and hatch (hatch_open) clips and frames, the one-shot
//     m_hasPoppedHatch latch, the independent VFX_TankFart exhaust ParticleSystems, and the death
//     controller's own prefab lists;
//   * client (role B): the same frozen replica components (what the client actually shows), plus the
//     product's own replica tables (enemyStates, bossFrames, bossChildrenFrames, bossDeathShows);
//   * both ends: the number of spawns whose prefab is a member of the death controller's own
//     explosionVfx / bigExplosionVfx / debrisObjects lists, plus ExplosionDebrisLauncher.Launch calls.
//     The Harmony methods below only count and read; they never change an argument or a result.
//
// The accumulation/formatting half is the pure C# Treadnaught88Model below. It has no Unity member in
// any signature, so compile-gate.ps1 compiles this same file with a harness stub and self-check.ps1
// drives the model with synthetic frames offline: every N1..N5 field must come out with a real value,
// a removed input must be reported as unobserved(field-missing:<field>), and a phase that really did
// not happen is reported as unobserved(phase-absent:<reason>). The retired not-implemented marker
// must never be produced by this model; self-check.ps1 asserts that over all five fields.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string Treadnaught88TestId = "boss-presentation-treadnaught-room";
    private const int Treadnaught88Issue = 88;
    private const float Treadnaught88BudgetSeconds = 240f;
    private const float Treadnaught88SampleInterval = 0.1f;
    private const float Treadnaught88LogInterval = 0.5f;
    private const float Treadnaught88TailSeconds = 1.5f;
    private const int Treadnaught88LogLinesCap = 96;
    private const int Treadnaught88TurretCap = 8;
    private const int Treadnaught88ExhaustCap = 8;

    private static readonly BossPresentationFixtureObservation TreadnaughtObservation =
        new BossPresentationFixtureObservation();

    // Harmony observation state. Installed once per process, only counts spawns and reads fields.
    private static bool treadnaught88HooksInstalled;
    private static bool treadnaught88WitnessArmed;
    private static string treadnaught88HookStatus = "not-installed";
    private static readonly List<GameObject> treadnaught88ExplosionPrefabs = new List<GameObject>();
    private static readonly List<GameObject> treadnaught88BigExplosionPrefabs = new List<GameObject>();
    private static readonly List<GameObject> treadnaught88DebrisPrefabs = new List<GameObject>();
    private static ExplosionDebrisLauncher treadnaught88Launcher;
    private static int treadnaught88ExplosionSpawns;
    private static int treadnaught88BigExplosionSpawns;
    private static int treadnaught88DebrisSpawns;
    private static int treadnaught88LauncherCalls;
    private static int treadnaught88OutsideRectSpawns;
    private static AIActor treadnaught88RectBoss;
    private string treadnaught88BindSource = "none";
    private int treadnaught88BindId = -1;
    private string treadnaught88BindGuid = "-";
    private string treadnaught88BindName = "-";
    private int treadnaught88BindInstance = -1;

    private readonly Treadnaught88Model treadnaught88Model = new Treadnaught88Model();
    private AIActor treadnaught88Boss;
    private bool treadnaught88BossSeen;
    private bool treadnaught88BossRetired;
    private int treadnaught88Samples;
    private bool treadnaught88ActorDestroyedSeen;
    private bool treadnaught88ReplicaSeen;
    private bool treadnaught88ReplicaRetired;
    private int treadnaught88LogLines;
    private string treadnaught88FirstError = "-";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-treadnaught-room", issue = 88,
            bossGuid = "fa76c8cfdf1c4a88b55173666b4bc7fb",
            targetFloor = 3, expectedRoom = "TankTreaderRoom",
            observationSeconds = 240f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveTreadnaughtPresentation(room);
        },
        TreadnaughtObservation);
        TreadnaughtObservation.status = "INCOMPLETE(read-only-sample-only)";
        TreadnaughtObservation.notes = "read-only bounded sample; no acceptance claim is made by this observer";
    }

    private IEnumerator ObserveTreadnaughtPresentation(RoomHandler room)
    {
        Treadnaught88InstallHooks();
        BossFixtureLogBoth(Treadnaught88TestId + " observer start role=" + role
            + " readOnly=1 budget=" + Treadnaught88BudgetSeconds.ToString("0", CultureInfo.InvariantCulture)
            + " sampleHz=" + (1f / Treadnaught88SampleInterval).ToString("0", CultureInfo.InvariantCulture)
            + " hooks=" + treadnaught88HookStatus);
        float nextSample = 0f;
        float nextLog = 0f;
        float deadline = Time.realtimeSinceStartup + Treadnaught88BudgetSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool finished = false;
            try
            {
                float now = Time.realtimeSinceStartup;
                if (now >= nextSample)
                {
                    nextSample = now + Treadnaught88SampleInterval;
                    Treadnaught88Sample(room);
                }
                if (now >= nextLog)
                {
                    nextLog = now + Treadnaught88LogInterval;
                    Treadnaught88PublishObservation();
                    Treadnaught88LogSample();
                }
                if (Treadnaught88Finished()) finished = true;
            }
            catch (Exception error)
            {
                if (treadnaught88FirstError == "-")
                {
                    treadnaught88FirstError = error.GetType().Name + ":" + error.Message;
                    treadnaught88Model.ReportError(treadnaught88FirstError);
                    BossFixtureLogBoth(Treadnaught88TestId + " sample threw role=" + role
                        + " error=" + treadnaught88FirstError);
                }
            }
            if (finished)
            {
                yield return new WaitForSeconds(Treadnaught88TailSeconds);
                break;
            }
            yield return null;
        }
        Treadnaught318FlushAudit();
        treadnaught88WitnessArmed = false;
        Treadnaught88PublishObservation();
        BossFixtureLogBoth(Treadnaught88TestId + " SUMMARY " + treadnaught88Model.Summary());
    }

    private bool Treadnaught88Finished()
    {
        if (treadnaught88Samples < 5) return false;
        if (treadnaught88Model.DeathSeen() == false) return false;
        if (role == "A") return treadnaught88BossRetired || treadnaught88ActorDestroyedSeen;
        return treadnaught88ReplicaSeen && (treadnaught88ReplicaRetired || treadnaught88BossRetired || treadnaught88ActorDestroyedSeen);
    }

    private void Treadnaught88PublishObservation()
    {
        TreadnaughtObservation.status = "INCOMPLETE(read-only-sample-only)";
        TreadnaughtObservation.N1 = treadnaught88Model.N1();
        TreadnaughtObservation.N2 = treadnaught88Model.N2();
        TreadnaughtObservation.N3 = treadnaught88Model.N3();
        TreadnaughtObservation.N4 = treadnaught88Model.N4();
        TreadnaughtObservation.N5 = treadnaught88Model.N5();
        TreadnaughtObservation.notes = treadnaught88Model.Notes();
    }

    private void Treadnaught88LogSample()
    {
        if (treadnaught88LogLines >= Treadnaught88LogLinesCap) return;
        treadnaught88LogLines++;
        BossFixtureLogBoth(Treadnaught88TestId + " sample " + treadnaught88Model.Summary());
    }

    // 主机侧主体查找：共享夹具的 BossFixtureFindBoss 只认 `healthHaver.IsAlive`
    // （tests/RealPlayBossPresentationFixture.cs:1084），而 TankTreaderDeathController 走的是
    // `ManualDeathHandling`——血量到 0 的同一帧起主体仍然在场、仍在跑它自己的爆炸/碎屑序列，
    // 直到 OnDeathExplosionsCR 末尾才 `Object.Destroy(base.gameObject)`
    // （decompiled/TankTreaderDeathController.cs:60-130）。t1 窗口因此把「刚死、演出中」当成
    // 「已消失/已退休」：A 在 spawns=1/25 时报 bossRetired=1，观察器随即提前收尾，
    // deathSeen / launcherCalls / 碎屑全部停在死亡前。这里按房间活体列表取目标，找不到才退回
    // 上一次绑定的引用（Unity 的空引用即真的被销毁）。
    private AIActor Treadnaught88FindBoss(RoomHandler room)
    {
        AIActor alive = BossFixtureFindBoss(room);
        if (alive != null || role != "A") return alive;
        try
        {
            List<AIActor> enemies = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
            {
                for (int i = 0; i < enemies.Count; i++)
                {
                    AIActor enemy = enemies[i];
                    if (enemy == null || enemy.healthHaver == null) continue;
                    if (BossFixtureIsTargetGuid(enemy.EnemyGuid)) return enemy;
                }
            }
        }
        catch (Exception) { }
        return treadnaught88Boss;
    }

    // 只按产品自己的登记表取 id：不在表里的 actor（房敌人表里的普通原生单位）返回 -1，
    // 让「绑的是副本」与「绑的是房敌人」在读数上可区分，而不是都写成 replica=seen=1。
    private int Treadnaught88ProductEnemyId(AIActor actor)
    {
        if (actor == null) return -1;
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states == null) return -1;
            foreach (DictionaryEntry entry in states)
            {
                if (ReferenceEquals(BossFixtureMemberValue(entry.Value, "actor"), actor))
                    return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception) { }
        return -1;
    }

    private static bool Treadnaught88HasReplicaComponent(AIActor actor)
    {
        if (actor == null) return false;
        Component[] components = actor.GetComponentsInParent<Component>();
        for (int i = 0; i < components.Length; i++)
            if (components[i] != null
                && components[i].GetType().FullName == "EtgMultiplayer.NetworkEnemyReplica") return true;
        return false;
    }

    private void Treadnaught88Sample(RoomHandler room)
    {
        AIActor actor = null;
        if (role == "A") actor = Treadnaught88FindBoss(room);
        else actor = BossFixtureFindReplicaBoss();
        // t2/t3：客机在产品回收副本之后，房敌人表里仍能查到同 GUID 的 actor，旧的两级回退
        // 会把那个对象当成副本继续采样，于是 N5 报 `replica=seen=1 retired=0`，与产品自己那句
        // `client replica boss gone` 直接矛盾。现在：副本查找失败就是「副本已被回收」这个事实本身，
        // 不再用房敌人表（另一个对象）去掩盖它；采样继续，但绑定来源如实写成 none。
        treadnaught88BindId = Treadnaught88ProductEnemyId(actor);
        treadnaught88BindSource = actor == null ? "none"
            : Treadnaught88HasReplicaComponent(actor) ? "replica-object"
            : treadnaught88BindId >= 0 ? "table"
            : "native";
        treadnaught88BindGuid = actor == null ? "-" : (actor.EnemyGuid ?? "-");
        treadnaught88BindName = actor == null || actor.gameObject == null ? "-" : actor.gameObject.name;
        treadnaught88BindInstance = actor == null || actor.gameObject == null
            ? -1 : actor.gameObject.GetInstanceID();
        bool replicaBound = treadnaught88BindSource == "table" || treadnaught88BindSource == "replica-object";
        if (role != "A" && treadnaught88ReplicaSeen && !replicaBound) treadnaught88ReplicaRetired = true;
        if (actor == null)
        {
            if (treadnaught88BossSeen) treadnaught88ActorDestroyedSeen = true;
            if (role == "A" && treadnaught88Boss != null) treadnaught88BossRetired = true;
            Treadnaught88ApplyFrame(Treadnaught88BuildFrame(room, null));
            return;
        }
        treadnaught88Boss = actor;
        if (role == "A") treadnaught88RectBoss = actor;
        treadnaught88Samples++;
        if (!treadnaught88BossSeen)
        {
            treadnaught88BossSeen = true;
            BossFixtureLogBoth(Treadnaught88TestId + " boss bound role=" + role
                + " guid=" + (actor.EnemyGuid ?? "-")
                + " name=" + (actor.gameObject != null ? actor.gameObject.name : "-")
                + " frame=" + Time.frameCount);
        }
        // 只有产品登记表里那个副本、或带副本组件的对象才算 replica；房敌人表里的普通原生单位不算。
        if (role != "A" && replicaBound)
        {
            treadnaught88ReplicaSeen = true;
            treadnaught88ReplicaRetired = false;
        }
        Treadnaught318Audit(actor);
        Treadnaught88ApplyFrame(Treadnaught88BuildFrame(room, actor));
    }

    // #318：独立只读量具；沿用 100 ms 节奏，记录实际粒子与纯视图，不判性能。
    private readonly List<string> treadnaught318Rows = new List<string>();
    private int treadnaught318RowCount, treadnaught318Dropped;
    private bool treadnaught318Header;
    private static string Treadnaught318Num(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static bool Treadnaught318SpawnName(string name, string prefab)
    {
        if (string.IsNullOrEmpty(prefab) || name == null || !name.StartsWith(prefab, StringComparison.Ordinal)) return false;
        string tail = name.Substring(prefab.Length);
        if (tail.StartsWith("(Clone)", StringComparison.Ordinal)) tail = tail.Substring(7);
        if (tail.Length == 0) return name != prefab;
        for (int i = 0; i < tail.Length; i++) if (tail[i] < '0' || tail[i] > '9') return false;
        return true;
    }
    private void Treadnaught318Row(AIActor actor, string kind, string source, GameObject go,
        bool renderer, string emission, int particles, int sprite, Color color)
    {
        if (++treadnaught318RowCount > 20000) { treadnaught318Dropped++; return; }
        Vector3 p = go.transform.position, s = go.transform.lossyScale;
        string safe = source.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        treadnaught318Rows.Add(string.Join("\t", new string[] { role, Treadnaught318Num(Time.realtimeSinceStartup),
            Time.frameCount.ToString(CultureInfo.InvariantCulture), treadnaught88BindId.ToString(CultureInfo.InvariantCulture),
            kind, safe, go.activeInHierarchy ? "1" : "0", renderer ? "1" : "0", emission,
            particles.ToString(CultureInfo.InvariantCulture), sprite.ToString(CultureInfo.InvariantCulture),
            go.layer.ToString(CultureInfo.InvariantCulture), Treadnaught318Num(p.x), Treadnaught318Num(p.y),
            Treadnaught318Num(p.z), Treadnaught318Num(s.x), Treadnaught318Num(s.y),
            Treadnaught318Num(color.r), Treadnaught318Num(color.g), Treadnaught318Num(color.b),
            Treadnaught318Num(color.a), actor.IsBlackPhantom ? "1" : "0", (DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond).ToString("R", CultureInfo.InvariantCulture) }));
        if (treadnaught318Rows.Count >= 64) Treadnaught318FlushAudit();
    }
    private void Treadnaught318FlushAudit()
    {
        if (treadnaught318Rows.Count == 0) return;
        string path = System.IO.Path.Combine(output, "treadnaught318-visual.tsv");
        if (!treadnaught318Header)
        {
            System.IO.File.WriteAllText(path, "role\ttime\tframe\tenemy\tkind\tsource\tactive\trenderer\temission\tparticles\tsprite\tlayer\tx\ty\tz\tsx\tsy\tr\tg\tb\ta\tjammed\tutc\n");
            treadnaught318Header = true;
        }
        System.IO.File.AppendAllText(path, string.Join("\n", treadnaught318Rows.ToArray()) + "\n");
        treadnaught318Rows.Clear();
        System.IO.File.WriteAllText(System.IO.Path.Combine(output, "treadnaught318-audit-status.txt"),
            "rows=" + Math.Min(treadnaught318RowCount, 20000) + " dropped=" + treadnaught318Dropped);
    }
    private readonly HashSet<string> treadnaught318ResourceKeys = new HashSet<string>();
    private bool treadnaught318ResourceHeader;
    private static string Treadnaught318Safe(object value)
    {
        return value == null ? "<null>" : Convert.ToString(value, CultureInfo.InvariantCulture).Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }
    private object Treadnaught318Product()
    {
        System.Reflection.FieldInfo field = typeof(RealPlayProbe).GetField("mod", BindingFlags.Instance | BindingFlags.NonPublic);
        object product = field == null ? null : field.GetValue(this);
        if (product == null) throw new InvalidOperationException("Treadnaught product read binding missing");
        return product;
    }
    private bool Treadnaught318Captured(tk2dSprite sprite)
    {
        IDictionary owners = Field<IDictionary>("treadnaughtOwners");
        if (owners == null || !owners.Contains(treadnaught88BindId)) return false;
        IEnumerable sources = BossFixtureMemberValue(owners[treadnaught88BindId], "sources") as IEnumerable;
        if (sources == null) return false;
        foreach (object source in sources)
            if (object.ReferenceEquals(BossFixtureMemberValue(source, "sprite"), sprite)) return true;
        return false;
    }
    private void Treadnaught318Resource(string category, string kind, tk2dSprite sprite)
    {
        if (sprite == null) return;
        tk2dSpriteCollectionData collection = sprite.Collection;
        tk2dSpriteDefinition definition = collection != null && collection.spriteDefinitions != null
            && sprite.spriteId >= 0 && sprite.spriteId < collection.spriteDefinitions.Length
            ? collection.spriteDefinitions[sprite.spriteId] : null;
        Material actual = sprite.renderer == null ? null : sprite.renderer.sharedMaterial;
        Material authored = definition == null ? null : definition.material;
        bool captured = role == "A" && category == "live" && Treadnaught318Captured(sprite);
        string key = category + "|" + kind + "|" + sprite.GetInstanceID() + "|" + sprite.spriteId + "|"
            + sprite.gameObject.layer + "|" + sprite.usesOverrideMaterial + "|" + Treadnaught318Safe(actual) + "|" + captured;
        if (treadnaught318ResourceKeys.Contains(key)) return;
        if (treadnaught318ResourceKeys.Count >= 256) throw new InvalidOperationException("Treadnaught resource audit capacity");
        treadnaught318ResourceKeys.Add(key);
        System.Reflection.MethodInfo collectionMethod = HarmonyLib.AccessTools.Method(Treadnaught318Product().GetType(), "TreadnaughtCollectionKey");
        System.Reflection.MethodInfo materialMethod = HarmonyLib.AccessTools.Method(Treadnaught318Product().GetType(), "TreadnaughtMaterialKey");
        if (collectionMethod == null || materialMethod == null) throw new InvalidOperationException("Treadnaught key methods missing");
        object collectionKey = collectionMethod.Invoke(null, new object[] { collection, sprite.spriteId });
        object materialKey = materialMethod.Invoke(null, new object[] { actual });
        object authoredKey = materialMethod.Invoke(null, new object[] { authored });
        string path = System.IO.Path.Combine(output, "treadnaught318-resources.tsv");
        if (!treadnaught318ResourceHeader)
        {
            System.IO.File.WriteAllText(path, "role\tcategory\tkind\tobject\tinstance\tframe\tlayer\toverride\tcaptured\tcollection\tcollectionKey\tcollider\tphysicsEngine\tactualMaterial\tactualShader\tactualTexture\tactualKey\tauthoredMaterial\tauthoredShader\tauthoredKey\tutc\n");
            treadnaught318ResourceHeader = true;
        }
        System.IO.File.AppendAllText(path, string.Join("\t", new string[] {
            role, category, kind, Treadnaught318Safe(sprite.gameObject.name), sprite.GetInstanceID().ToString(CultureInfo.InvariantCulture),
            sprite.spriteId.ToString(CultureInfo.InvariantCulture), sprite.gameObject.layer.ToString(CultureInfo.InvariantCulture),
            sprite.usesOverrideMaterial ? "1" : "0", captured ? "1" : "0", Treadnaught318Safe(collection == null ? null : collection.name),
            Treadnaught318Safe(collectionKey), Treadnaught318Safe(definition == null ? null : (object)definition.colliderType), Treadnaught318Safe(definition == null ? null : (object)definition.physicsEngine),
            Treadnaught318Safe(actual == null ? null : actual.name), Treadnaught318Safe(actual == null || actual.shader == null ? null : actual.shader.name),
            Treadnaught318Safe(actual == null || actual.mainTexture == null ? null : actual.mainTexture.name), Treadnaught318Safe(materialKey),
            Treadnaught318Safe(authored == null ? null : authored.name), Treadnaught318Safe(authored == null || authored.shader == null ? null : authored.shader.name),
            Treadnaught318Safe(authoredKey), (DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond).ToString("R", CultureInfo.InvariantCulture)
        }) + "\n");
    }
    private void Treadnaught318AuthoredResources(TankTreaderController tank)
    {
        if (tank.hatchPopObject != null)
            foreach (tk2dSprite sprite in tank.hatchPopObject.GetComponentsInChildren<tk2dSprite>(true))
                Treadnaught318Resource("prefab", "flyer", sprite);
        if (tank.hatchPopVfx != null && tank.hatchPopVfx.effects != null)
            foreach (VFXComplex complex in tank.hatchPopVfx.effects)
                if (complex != null && complex.effects != null)
                    foreach (VFXObject effect in complex.effects)
                        if (effect != null && effect.effect != null)
                            foreach (tk2dSprite sprite in effect.effect.GetComponentsInChildren<tk2dSprite>(true))
                                Treadnaught318Resource("prefab", "pop", sprite);
    }

    private bool treadnaught318OwnerHeader;
    private void Treadnaught318Owner(AIActor actor)
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        object state = states != null && states.Contains(treadnaught88BindId) ? states[treadnaught88BindId] : null;
        System.Reflection.MethodInfo gate = HarmonyLib.AccessTools.Method(Treadnaught318Product().GetType(), "CanCreateEnemyDummies");
        if (gate == null) throw new InvalidOperationException("Treadnaught owner gate missing");
        string path = System.IO.Path.Combine(output, "treadnaught318-owner.tsv");
        if (!treadnaught318OwnerHeader)
        {
            System.IO.File.WriteAllText(path, "role	utc	enemy	canCreate	stateVisible	stateFloor	actorActive	isGone	isDead\n");
            treadnaught318OwnerHeader = true;
        }
        System.IO.File.AppendAllText(path, string.Join("	", new string[] { role,
            (DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond).ToString("R", CultureInfo.InvariantCulture),
            treadnaught88BindId.ToString(CultureInfo.InvariantCulture), Treadnaught318Safe(gate.Invoke(Treadnaught318Product(), null)),
            Treadnaught318Safe(BossFixtureMemberValue(state, "visible")), Treadnaught318Safe(BossFixtureMemberValue(state, "floor")),
            Treadnaught318Safe(actor.gameObject.activeInHierarchy), Treadnaught318Safe(actor.IsGone),
            actor.healthHaver == null ? "<missing>" : Treadnaught318Safe(actor.healthHaver.IsDead) }) + "\n");
    }
    private void Treadnaught318Audit(AIActor actor)
    {
        if (actor == null || actor.gameObject == null) return;
        try
        {
            TankTreaderController tank = actor.GetComponent<TankTreaderController>();
            if (tank == null) return;
            Treadnaught318AuthoredResources(tank);
            Treadnaught318Owner(actor);
            ParticleSystem[] systems = actor.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i]; Renderer r = ps.GetComponent<Renderer>(); string path = "";
                for (Transform node = ps.transform; node != null && node != actor.transform; node = node.parent)
                    path = node.name + "/" + path;
                Treadnaught318Row(actor, "particle", path + "#" + i, ps.gameObject, r != null && r.enabled,
                    ps.emission.enabled ? "1" : "0", ps.particleCount, -1, Color.white);
            }
            tk2dSprite[] sprites = UnityEngine.Object.FindObjectsOfType<tk2dSprite>();
            string prefix = "EtgmTreadnaught_" + treadnaught88BindId + "_";
            foreach (tk2dSprite sprite in sprites)
            {
                if (sprite == null || sprite.gameObject == null || sprite.IsOutlineSprite) continue;
                string kind = null, source = sprite.gameObject.name;
                if (role != "A")
                {
                    if (!source.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string suffix = source.Substring(prefix.Length);
                    if (suffix.StartsWith("1_", StringComparison.Ordinal) || suffix.StartsWith("Flyer_", StringComparison.Ordinal)) kind = "flyer";
                    else if (suffix.StartsWith("2_", StringComparison.Ordinal) || suffix.StartsWith("Pop_", StringComparison.Ordinal)) kind = "pop";
                    else kind = "unclassified-view";
                }
                else
                {
                    for (Transform node = sprite.transform; node != null && kind == null; node = node.parent)
                    {
                        if (tank.hatchPopObject != null && Treadnaught318SpawnName(node.name, tank.hatchPopObject.name)) kind = "flyer";
                        VFXPool pool = tank.hatchPopVfx;
                        if (kind == null && pool != null && pool.effects != null)
                            foreach (VFXComplex complex in pool.effects)
                                if (complex != null && complex.effects != null)
                                    foreach (VFXObject effect in complex.effects)
                                        if (effect != null && effect.effect != null && Treadnaught318SpawnName(node.name, effect.effect.name)) kind = "pop";
                    }
                    if (kind == null) continue;
                }
                Treadnaught318Resource(role == "A" ? "live" : "pure", kind, sprite);
                Treadnaught318Row(actor, kind, source, sprite.gameObject,
                    sprite.renderer != null && sprite.renderer.enabled, "-", -1, sprite.spriteId, sprite.color);
            }
        }
        catch (Exception error)
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(output, "treadnaught318-audit-errors.txt"),
                error.GetType().Name + ":" + error.Message + "\n");
        }
    }

    private void Treadnaught88ApplyFrame(Treadnaught88Frame frame)
    {
        if (frame == null) return;
        frame.hooks = treadnaught88HookStatus;
        frame.error = treadnaught88FirstError;
        frame.bossRetired = treadnaught88BossRetired;
        frame.actorDestroyed = treadnaught88ActorDestroyedSeen;
        frame.replicaSeen = treadnaught88ReplicaSeen;
        frame.replicaRetired = treadnaught88ReplicaRetired;
        frame.bindSource = treadnaught88BindSource;
        frame.bindId = treadnaught88BindId;
        frame.bindGuid = treadnaught88BindGuid;
        frame.bindName = treadnaught88BindName;
        frame.bindInstance = treadnaught88BindInstance;
        treadnaught88Model.Apply(frame);
    }

    private Treadnaught88Frame Treadnaught88BuildFrame(RoomHandler room, AIActor actor)
    {
        Treadnaught88Frame frame = new Treadnaught88Frame();
        frame.role = role;
        try
        {
            frame.clientIntroSeen = BossFixtureIntroSeen;
            frame.clientIntroFrames = BossFixtureClientIntroSprites.Count;
            frame.clientPhases = BossFixtureClientPhases.ToArray();
            frame.hasClientIntro = true;
            frame.roomCleared = BossFixtureRoomClearedState;
            frame.deathChain = BossFixtureDeathChain;
            // No installed hooks means no spawn observation at all: report the field as missing instead
            // of publishing a silent zero.
            frame.hasSpawns = treadnaught88HookStatus == "installed";
            frame.spawnExplosions = treadnaught88ExplosionSpawns;
            frame.spawnBigExplosions = treadnaught88BigExplosionSpawns;
            frame.spawnDebris = treadnaught88DebrisSpawns;
            frame.launcherCalls = treadnaught88LauncherCalls;
            frame.outsideRectSpawns = treadnaught88OutsideRectSpawns;
        }
        catch (Exception) { }
        // #88 t4：客机的死亡回放计数器 `bossDeathShows` 挂在常驻插件上，副本被回收之后仍然可读。
        // 旧写法在这里提前 return，于是客机在 `boss death show started` 之后的所有采样都读不到
        // 这个计数器（t4 全程 95 次 `deathShows=0`，与产品自己的日志冲突）。
        if (actor == null)
        {
            Treadnaught88FillProductTables(frame);
            return frame;
        }
        frame.bossSeen = true;
        try
        {
            TankTreaderController controller = actor.GetComponent<TankTreaderController>();
            TankTreaderIntroDoer introDoer = actor.GetComponent<TankTreaderIntroDoer>();
            GenericIntroDoer generic = actor.GetComponent<GenericIntroDoer>();
            TankTreaderDeathController death = actor.GetComponent<TankTreaderDeathController>();
            if (generic != null)
            {
                frame.hasIntro = true;
                frame.phase = Treadnaught88Int(BossFixtureMemberValue(generic, "m_currentPhase"), -1);
                frame.introRunning = Treadnaught88Bool(BossFixtureMemberValue(generic, "m_isRunning"), false);
                frame.introFinished = introDoer != null && introDoer.IsIntroFinished;
            }
            if (controller != null)
            {
                if (controller.guy != null)
                {
                    frame.hasGuy = true;
                    frame.guyClip = Treadnaught88Clip(controller.guy);
                    frame.guyFrame = Treadnaught88Frame(controller.guy);
                    frame.guyActive = controller.guy.gameObject != null && controller.guy.gameObject.activeSelf;
                    frame.guyVisible = Treadnaught88RendererOn(controller.guy);
                }
                if (controller.hatch != null)
                {
                    frame.hasHatch = true;
                    frame.hatchClip = Treadnaught88Clip(controller.hatch);
                    frame.hatchFrame = Treadnaught88Frame(controller.hatch);
                }
                frame.poppedHatch = Treadnaught88Bool(BossFixtureMemberValue(controller, "m_hasPoppedHatch"), false);
                if (frame.poppedHatch) frame.poppedHatchFrame = Time.frameCount;
                Treadnaught88FillTurrets(frame, controller);
                Treadnaught88FillExhaust(frame, controller, actor);
            }
            else if (role != "A")
            {
                // A frozen replica may not have run TankTreaderController.Start(); the components are
                // still on the prefab, so the same native objects are sampled through a child scan.
                Treadnaught88FillTurretsFromActor(frame, actor);
                Treadnaught88FillExhaustFromActor(frame, actor);
            }
            if (death != null)
            {
                frame.hasDeathConfig = true;
                frame.deathExplosions = death.explosionCount;
                frame.deathBigExplosions = death.bigExplosionCount;
                frame.deathDebris = death.debrisCount;
                frame.deathLauncherPresent = death.debrisLauncher != null;
                Treadnaught88RefreshDeathPrefabs(death);
                if (death.debrisLauncher != null) treadnaught88Launcher = death.debrisLauncher;
            }
            if (actor.healthHaver != null && actor.healthHaver.IsDead)
            {
                frame.deathSeen = true;
                frame.deathFrame = Time.frameCount;
            }
        }
        catch (Exception error)
        {
            if (treadnaught88FirstError == "-")
            {
                treadnaught88FirstError = "frame:" + error.GetType().Name;
                BossFixtureLogBoth(Treadnaught88TestId + " frame error role=" + role + " " + treadnaught88FirstError);
            }
        }
        Treadnaught88FillProductTables(frame);
        return frame;
    }

    private void Treadnaught88FillTurrets(Treadnaught88Frame frame, TankTreaderController controller)
    {
        TankTreaderMiniTurretController[] turrets = null;
        object member = BossFixtureMemberValue(controller, "m_miniTurrets");
        turrets = member as TankTreaderMiniTurretController[];
        if (turrets == null || turrets.Length == 0)
            turrets = controller.GetComponentsInChildren<TankTreaderMiniTurretController>(true);
        Treadnaught88FillTurretArrays(frame, turrets);
    }

    private void Treadnaught88FillTurretsFromActor(Treadnaught88Frame frame, AIActor actor)
    {
        Treadnaught88FillTurretArrays(frame, actor.GetComponentsInChildren<TankTreaderMiniTurretController>(true));
    }

    private void Treadnaught88FillTurretArrays(Treadnaught88Frame frame, TankTreaderMiniTurretController[] turrets)
    {
        if (turrets == null) return;
        int count = turrets.Length < Treadnaught88TurretCap ? turrets.Length : Treadnaught88TurretCap;
        frame.hasTurrets = true;
        frame.turretCount = turrets.Length;
        frame.turretAim = new int[count];
        frame.turretOverride = new bool[count];
        frame.turretAngle = new float[count];
        frame.turretEnabled = new bool[count];
        frame.turretSprite = new int[count];
        for (int i = 0; i < count; i++)
        {
            TankTreaderMiniTurretController turret = turrets[i];
            if (turret == null)
            {
                frame.turretAim[i] = 0;
                frame.turretAngle[i] = float.NaN;
                frame.turretSprite[i] = -1;
                continue;
            }
            try
            {
                frame.turretAim[i] = turret.aimMode == TankTreaderMiniTurretController.AimMode.AtPlayer ? 1 : 2;
                float? overrideAngle = turret.OverrideAngle;
                frame.turretOverride[i] = overrideAngle.HasValue;
                float angle = turret.transform.eulerAngles.z;
                if (overrideAngle.HasValue) angle = overrideAngle.Value;
                frame.turretAngle[i] = Treadnaught88NormalizeDegrees(angle);
                frame.turretEnabled[i] = turret.enabled;
                tk2dBaseSprite sprite = turret.sprite;
                frame.turretSprite[i] = sprite == null ? -1 : sprite.spriteId;
            }
            catch (Exception)
            {
                frame.turretAim[i] = 0;
                frame.turretAngle[i] = float.NaN;
                frame.turretSprite[i] = -1;
            }
        }
    }

    private void Treadnaught88FillExhaust(Treadnaught88Frame frame, TankTreaderController controller, AIActor actor)
    {
        ParticleSystem[] systems = null;
        object member = BossFixtureMemberValue(controller, "m_exhaustParticleSystems");
        systems = member as ParticleSystem[];
        frame.exhaustSource = systems != null && systems.Length > 0 ? "controller" : "scan";
        if (systems == null || systems.Length == 0) systems = actor.GetComponentsInChildren<ParticleSystem>(true);
        Treadnaught88FillExhaustArrays(frame, systems, actor);
    }

    private void Treadnaught88FillExhaustFromActor(Treadnaught88Frame frame, AIActor actor)
    {
        frame.exhaustSource = "scan";
        Treadnaught88FillExhaustArrays(frame, actor.GetComponentsInChildren<ParticleSystem>(true), actor);
    }

    private void Treadnaught88FillExhaustArrays(Treadnaught88Frame frame, ParticleSystem[] systems, AIActor actor)
    {
        if (systems == null) return;
        int count = systems.Length < Treadnaught88ExhaustCap ? systems.Length : Treadnaught88ExhaustCap;
        frame.hasExhaust = true;
        frame.exhaustCount = systems.Length;
        frame.exhaustEmission = new bool[count];
        frame.exhaustRenderer = new bool[count];
        frame.exhaustParticles = new int[count];
        frame.exhaustIndependent = new bool[count];
        frame.exhaustPaths = new string[count];
        for (int i = 0; i < count; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null)
            {
                frame.exhaustIndependent[i] = true;
                frame.exhaustPaths[i] = "-";
                continue;
            }
            try
            {
                try { frame.exhaustEmission[i] = system.emission.enabled; } catch (Exception) { }
                Renderer renderer = system.GetComponent<Renderer>();
                frame.exhaustRenderer[i] = renderer != null && renderer.enabled;
                try { frame.exhaustParticles[i] = system.particleCount; } catch (Exception) { }
                bool independent = true;
                Transform node = system.transform;
                while (node != null && actor != null && node != actor.transform)
                {
                    if (node.GetComponent<TankTreaderMiniTurretController>() != null) independent = false;
                    node = node.parent;
                }
                frame.exhaustIndependent[i] = independent;
                frame.exhaustPaths[i] = Treadnaught88Path(system.transform, actor == null ? null : actor.transform);
            }
            catch (Exception)
            {
                frame.exhaustIndependent[i] = true;
                frame.exhaustPaths[i] = "-";
            }
        }
    }

    private void Treadnaught88FillProductTables(Treadnaught88Frame frame)
    {
        if (role == "A") return;
        frame.hasProduct = true;
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            frame.replicaEnemyStates = states == null ? -1 : states.Count;
        }
        catch (Exception) { frame.replicaEnemyStates = -1; }
        try
        {
            IDictionary children = Field<IDictionary>("bossChildrenFrames");
            frame.replicaChildFrames = children == null ? -1 : children.Count;
        }
        catch (Exception) { frame.replicaChildFrames = -1; }
        try
        {
            IDictionary frames = Field<IDictionary>("bossFrames");
            if (frames != null)
            {
                frame.replicaFrames = frames.Count;
                List<int> flags = new List<int>();
                List<int> phases = new List<int>();
                foreach (DictionaryEntry entry in frames)
                {
                    if (flags.Count >= 8 && phases.Count >= 8) break;
                    object value = entry.Value;
                    int flag = Treadnaught88Int(BossFixtureMemberValue(value, "flags"), -1);
                    int phase = Treadnaught88Int(BossFixtureMemberValue(value, "phase"), -1);
                    if (flag >= 0 && !flags.Contains(flag) && flags.Count < 8) flags.Add(flag);
                    if (phase >= 0 && !phases.Contains(phase) && phases.Count < 8) phases.Add(phase);
                }
                frame.replicaFlags = flags.ToArray();
                frame.replicaPhases = phases.ToArray();
            }
        }
        catch (Exception) { }
        try
        {
            long shows = Field<long>("bossDeathShows");
            frame.hasDeathShows = true;
            frame.deathShows = shows;
        }
        catch (Exception) { }
    }

    private void Treadnaught88RefreshDeathPrefabs(TankTreaderDeathController death)
    {
        if (death == null) return;
        Treadnaught88CopyPrefabs(treadnaught88ExplosionPrefabs, death.explosionVfx);
        Treadnaught88CopyPrefabs(treadnaught88BigExplosionPrefabs, death.bigExplosionVfx);
        Treadnaught88CopyPrefabs(treadnaught88DebrisPrefabs, death.debrisObjects);
    }

    private static void Treadnaught88CopyPrefabs(List<GameObject> target, List<GameObject> source)
    {
        if (target == null || source == null || source.Count == 0 || target.Count == source.Count) return;
        target.Clear();
        for (int i = 0; i < source.Count; i++) target.Add(source[i]);
    }

    private static float Treadnaught88NormalizeDegrees(float angle)
    {
        if (float.IsNaN(angle) || float.IsInfinity(angle)) return float.NaN;
        angle = angle % 360f;
        if (angle > 180f) angle -= 360f;
        else if (angle < -180f) angle += 360f;
        return angle;
    }

    private static string Treadnaught88Clip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null || string.IsNullOrEmpty(clip.name) ? "-" : clip.name;
        }
        catch (Exception) { return "?"; }
    }

    private static int Treadnaught88FrameOf(tk2dSpriteAnimator animator)
    {
        if (animator == null) return -1;
        try { return animator.CurrentFrame; }
        catch (Exception) { return -1; }
    }

    private static int Treadnaught88Frame(tk2dSpriteAnimator animator)
    {
        return Treadnaught88FrameOf(animator);
    }

    private static bool Treadnaught88RendererOn(tk2dSpriteAnimator animator)
    {
        if (animator == null) return false;
        try
        {
            tk2dBaseSprite sprite = animator.Sprite;
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    private static string Treadnaught88Path(Transform node, Transform root)
    {
        string path = "";
        while (node != null && node != root)
        {
            int ordinal = 0;
            if (node.parent != null)
                for (int i = 0; i < node.GetSiblingIndex(); i++)
                    if (node.parent.GetChild(i).name == node.name) ordinal++;
            path = node.name + "[" + ordinal.ToString(CultureInfo.InvariantCulture) + "]/" + path;
            node = node.parent;
        }
        return path.Length == 0 ? "-" : path;
    }

    private static int Treadnaught88Int(object value, int fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return fallback; }
    }

    private static bool Treadnaught88Bool(object value, bool fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return fallback; }
    }

    private static bool Treadnaught88In(List<GameObject> list, GameObject prefab)
    {
        if (list == null || prefab == null) return false;
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], prefab)) return true;
        return false;
    }

    // t4：`spawns=25/8/10`（配置 25/6/10）证明「按 prefab 引用归类」不足以证明归属 ——
    // 死亡控制器自己的注释里，同一批 prefab 也可能被别的系统生成。原生三段的生成点都落在
    // `specRigidbody.HitboxPixelCollider` 的矩形内（decompiled/TankTreaderDeathController.cs:60-123），
    // 所以按位置归属：只在 boss 碰撞体矩形内的生成才算进这三栏，矩形外的计入 `outside`。
    // 这是纯几何判据，不用名字、不用计数猜测。
    private static void Treadnaught88RecordSpawn(GameObject prefab, Vector3 position)
    {
        if (!treadnaught88WitnessArmed || prefab == null) return;
        bool mine = false;
        if (Treadnaught88In(treadnaught88ExplosionPrefabs, prefab)) { mine = true; }
        else if (Treadnaught88In(treadnaught88BigExplosionPrefabs, prefab)) { mine = true; }
        else if (Treadnaught88In(treadnaught88DebrisPrefabs, prefab)) { mine = true; }
        if (!mine) return;
        if (!Treadnaught88InsideDeathRect(position))
        {
            treadnaught88OutsideRectSpawns++;
            return;
        }
        if (Treadnaught88In(treadnaught88ExplosionPrefabs, prefab)) treadnaught88ExplosionSpawns++;
        else if (Treadnaught88In(treadnaught88BigExplosionPrefabs, prefab)) treadnaught88BigExplosionSpawns++;
        else treadnaught88DebrisSpawns++;
    }

    private static bool Treadnaught88InsideDeathRect(Vector3 position)
    {
        AIActor boss = treadnaught88RectBoss;
        if (boss == null || boss.specRigidbody == null) return true;
        try
        {
            PixelCollider collider = boss.specRigidbody.HitboxPixelCollider;
            if (collider == null) return true;
            Vector2 point = position.XY();
            Vector2 min = collider.UnitBottomLeft;
            Vector2 max = collider.UnitTopRight;
            // 原生在矩形内随机取点，`RandomVector2(min,max,(1,1))` 下限包含、上限不包含；
            // 这里留半格余量，避免把正好落在边界的原生点误判成矩形外。
            return point.x >= min.x - 0.5f && point.x <= max.x + 0.5f
                && point.y >= min.y - 0.5f && point.y <= max.y + 0.5f;
        }
        catch (Exception) { return true; }
    }

    private static void Treadnaught88InstallHooks()
    {
        if (treadnaught88HooksInstalled) return;
        treadnaught88HooksInstalled = true;
        treadnaught88WitnessArmed = true;
        try
        {
            MethodInfo spawnVfx3 = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            MethodInfo spawnVfx4 = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            MethodInfo spawnDebris = AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            MethodInfo launcher = AccessTools.Method(typeof(ExplosionDebrisLauncher), "Launch", new Type[0]);
            if (spawnVfx3 == null || spawnVfx4 == null || spawnDebris == null || launcher == null)
            {
                treadnaught88HookStatus = "missing-target";
                return;
            }
            Harmony harmony = new Harmony("com.local.etg.realplay.treadnaught88");
            harmony.Patch(spawnVfx3, postfix: new HarmonyMethod(typeof(RealPlayProbe), "Treadnaught88SpawnVfx3Postfix"));
            harmony.Patch(spawnVfx4, postfix: new HarmonyMethod(typeof(RealPlayProbe), "Treadnaught88SpawnVfx4Postfix"));
            harmony.Patch(spawnDebris, postfix: new HarmonyMethod(typeof(RealPlayProbe), "Treadnaught88SpawnDebrisPostfix"));
            harmony.Patch(launcher, prefix: new HarmonyMethod(typeof(RealPlayProbe), "Treadnaught88LauncherPrefix"));
            treadnaught88HookStatus = "installed";
        }
        catch (Exception error)
        {
            treadnaught88HookStatus = "failed:" + error.GetType().Name;
        }
    }

    // Read-only listeners: no argument is changed and no result is replaced.
    private static void Treadnaught88SpawnVfx3Postfix(GameObject prefab, Vector3 position)
    {
        Treadnaught88RecordSpawn(prefab, position);
    }

    private static void Treadnaught88SpawnVfx4Postfix(GameObject prefab, Vector3 position)
    {
        Treadnaught88RecordSpawn(prefab, position);
    }

    private static void Treadnaught88SpawnDebrisPostfix(GameObject prefab, Vector3 position)
    {
        Treadnaught88RecordSpawn(prefab, position);
    }

    private static void Treadnaught88LauncherPrefix(ExplosionDebrisLauncher __instance)
    {
        if (!treadnaught88WitnessArmed || __instance == null) return;
        if (treadnaught88Launcher != null && ReferenceEquals(__instance, treadnaught88Launcher))
            treadnaught88LauncherCalls++;
    }
}

// One sample of the native/replica objects. Sentinel values mean "this sample did not provide the
// field" and are never counted as a real observation by Treadnaught88Model.
public sealed class Treadnaught88Frame
{
    public string role = "A";
    public string hooks = "-";
    public string error = "-";
    public bool hasIntro;
    public int phase = -1;
    public bool introRunning;
    public bool introFinished;
    public bool hasGuy;
    public string guyClip;
    public int guyFrame = -1;
    public bool guyActive;
    public bool guyVisible;
    public bool hasHatch;
    public string hatchClip;
    public int hatchFrame = -1;
    public bool poppedHatch;
    public int poppedHatchFrame = -1;
    public bool hasTurrets;
    public int turretCount = -1;
    public int[] turretAim;
    public bool[] turretOverride;
    public float[] turretAngle;
    public bool[] turretEnabled;
    public int[] turretSprite;
    public bool hasExhaust;
    public int exhaustCount = -1;
    public string exhaustSource = "-";
    public bool[] exhaustEmission;
    public bool[] exhaustRenderer;
    public int[] exhaustParticles;
    public bool[] exhaustIndependent;
    public string[] exhaustPaths;
    public bool hasDeathConfig;
    public int deathExplosions = -1;
    public int deathBigExplosions = -1;
    public int deathDebris = -1;
    public bool deathLauncherPresent;
    public bool deathSeen;
    public int deathFrame = -1;
    public string bindSource = "none";
    public int bindId = -1;
    public string bindGuid = "-";
    public string bindName = "-";
    public int bindInstance = -1;
    public bool hasSpawns;
    public int spawnExplosions;
    public int spawnBigExplosions;
    public int spawnDebris;
    public int launcherCalls;
    public int outsideRectSpawns;
    public bool hasProduct;
    public int replicaChildFrames = -1;
    public int replicaFrames = -1;
    public int replicaEnemyStates = -1;
    public int[] replicaFlags;
    public int[] replicaPhases;
    public bool hasDeathShows;
    public long deathShows;
    public bool hasClientIntro;
    public bool clientIntroSeen;
    public int clientIntroFrames;
    public int[] clientPhases;
    public bool bossSeen;
    public bool bossRetired;
    public bool actorDestroyed;
    public bool replicaSeen;
    public bool replicaRetired;
    public bool roomCleared;
    public bool deathChain;
}

// Pure C# accumulation/formatting half of the #88 observer (no Unity type in any signature). It is
// driven by real samples in game and by synthetic frames in self-check.ps1 offline.
public sealed class Treadnaught88Model
{
    public const string FieldMissing = "unobserved(field-missing:";
    public const string PhaseAbsent = "unobserved(phase-absent:";
    private const int ClipCap = 24;
    private const int SpriteCap = 8;
    private const int FlagsCap = 8;
    private const int PathCap = 8;

    private string role = "";
    private int samples;
    private int frames;
    private bool sawIntro;
    private int phaseMin = -1;
    private int phaseMax = -1;
    private bool introPhaseMissing;
    private int introRunningFrames;
    private bool introFinishedSeen;
    private bool sawGuy;
    private readonly List<string> guyClips = new List<string>();
    private int guyFrameMin = -1;
    private int guyFrameMax = -1;
    private int guyActiveFrames;
    private int guyVisibleFrames;
    private bool guyFireSeen;
    private bool sawHatch;
    private readonly List<string> hatchClips = new List<string>();
    private int hatchFrameMin = -1;
    private int hatchFrameMax = -1;
    private bool hatchOpenSeen;
    private bool poppedHatchSeen;
    private int poppedHatchFrame = -1;
    private bool sawTurrets;
    private int turretCount = -1;
    private int turretAimAtPlayer;
    private int turretAimAway;
    private int turretOverride;
    private int turretEnabled;
    private int turretAngleSeen;
    private bool turretValuesMissing;
    private float turretAngleMin = 999f;
    private float turretAngleMax = -999f;
    private readonly List<int> turretSpriteIds = new List<int>();
    private bool sawExhaust;
    private int exhaustCount = -1;
    private bool exhaustValuesMissing;
    private string exhaustSource = "-";
    private int exhaustOn;
    private int exhaustOff;
    private int exhaustParticleMax;
    private bool exhaustIndependent = true;
    private readonly List<string> exhaustPaths = new List<string>();
    private bool sawDeathConfig;
    private int deathExplosions = -1;
    private bool deathConfigInvalid;
    private int deathBigExplosions = -1;
    private int deathDebris = -1;
    private bool deathLauncherPresent;
    private bool deathSeen;
    private int deathFrame = -1;
    private bool sawSpawns;
    private int spawnExplosions;
    private int spawnBigExplosions;
    private int spawnDebris;
    private int launcherCalls;
    private int outsideRectSpawns;
    private int replicaChildFrames = -1;
    private int replicaFrames = -1;
    private int replicaEnemyStates = -1;
    private readonly List<int> replicaFlags = new List<int>();
    private readonly List<int> replicaPhases = new List<int>();
    private bool sawDeathShows;
    private long deathShowsStart = -1;
    private long deathShowsEnd = -1;
    private bool sawClientIntro;
    private bool clientIntroSeen;
    private int clientIntroFrames;
    private readonly List<int> clientPhases = new List<int>();
    private bool bossSeen;
    private bool bossRetired;
    private bool actorDestroyed;
    private bool replicaSeen;
    private bool replicaRetired;
    private bool roomCleared;
    private bool deathChain;
    private int replicaExhaustOn;
    private int replicaExhaustParticleMax;
    private string hooks = "-";
    private string error = "-";
    private string lastBindSource = "none";
    private int lastBindId = -1;
    private string lastBindGuid = "-";
    private string lastBindName = "-";
    private int lastBindInstance = -1;

    public int Samples() { return samples; }
    public int Frames() { return frames; }
    public bool DeathSeen() { return deathSeen; }
    public string Role() { return role; }

    public void ReportError(string value)
    {
        if (!string.IsNullOrEmpty(value)) error = value;
    }

    public void Apply(Treadnaught88Frame frame)
    {
        if (frame == null) return;
        frames++;
        samples++;
        if (string.IsNullOrEmpty(role) && !string.IsNullOrEmpty(frame.role)) role = frame.role;
        if (!string.IsNullOrEmpty(frame.bindSource))
        {
            lastBindSource = frame.bindSource;
            lastBindId = frame.bindId;
            lastBindGuid = frame.bindGuid ?? "-";
            lastBindName = frame.bindName ?? "-";
            lastBindInstance = frame.bindInstance;
        }
        if (!string.IsNullOrEmpty(frame.hooks)) hooks = frame.hooks;
        if (!string.IsNullOrEmpty(frame.error) && frame.error != "-") error = frame.error;
        bossSeen = bossSeen || frame.bossSeen;
        bossRetired = bossRetired || frame.bossRetired;
        actorDestroyed = actorDestroyed || frame.actorDestroyed;
        replicaSeen = replicaSeen || frame.replicaSeen;
        replicaRetired = replicaRetired || frame.replicaRetired;
        roomCleared = roomCleared || frame.roomCleared;
        deathChain = deathChain || frame.deathChain;
        if (frame.hasClientIntro)
        {
            sawClientIntro = true;
            clientIntroSeen = clientIntroSeen || frame.clientIntroSeen;
            if (frame.clientIntroFrames > clientIntroFrames) clientIntroFrames = frame.clientIntroFrames;
            if (frame.clientPhases != null)
                for (int i = 0; i < frame.clientPhases.Length; i++)
                    if (!clientPhases.Contains(frame.clientPhases[i]) && clientPhases.Count < FlagsCap)
                        clientPhases.Add(frame.clientPhases[i]);
        }
        if (frame.hasIntro)
        {
            sawIntro = true;
            if (frame.phase >= 0)
            {
                if (phaseMin < 0 || frame.phase < phaseMin) phaseMin = frame.phase;
                if (frame.phase > phaseMax) phaseMax = frame.phase;
            }
            else introPhaseMissing = true;
            if (frame.introRunning) introRunningFrames++;
            introFinishedSeen = introFinishedSeen || frame.introFinished;
        }
        if (frame.hasGuy)
        {
            sawGuy = true;
            AddClip(guyClips, frame.guyClip);
            if (frame.guyFrame >= 0)
            {
                if (guyFrameMin < 0 || frame.guyFrame < guyFrameMin) guyFrameMin = frame.guyFrame;
                if (frame.guyFrame > guyFrameMax) guyFrameMax = frame.guyFrame;
            }
            if (frame.guyActive) guyActiveFrames++;
            if (frame.guyVisible) guyVisibleFrames++;
            if (!string.IsNullOrEmpty(frame.guyClip)
                && (frame.guyClip == "guy_in_gun" || frame.guyClip.StartsWith("guy_fire", StringComparison.Ordinal)))
                guyFireSeen = true;
        }
        if (frame.hasHatch)
        {
            sawHatch = true;
            AddClip(hatchClips, frame.hatchClip);
            if (frame.hatchFrame >= 0)
            {
                if (hatchFrameMin < 0 || frame.hatchFrame < hatchFrameMin) hatchFrameMin = frame.hatchFrame;
                if (frame.hatchFrame > hatchFrameMax) hatchFrameMax = frame.hatchFrame;
            }
            if (!string.IsNullOrEmpty(frame.hatchClip) && frame.hatchClip == "hatch_open") hatchOpenSeen = true;
        }
        if (frame.poppedHatch)
        {
            if (!poppedHatchSeen && frame.poppedHatchFrame >= 0) poppedHatchFrame = frame.poppedHatchFrame;
            poppedHatchSeen = true;
        }
        if (frame.hasTurrets)
        {
            sawTurrets = true;
            if (frame.turretCount > turretCount) turretCount = frame.turretCount;
            if (frame.turretCount > 0 && (frame.turretAim == null || frame.turretAim.Length == 0))
                turretValuesMissing = true;
            int count = frame.turretAim == null ? 0 : frame.turretAim.Length;
            for (int i = 0; i < count; i++)
            {
                if (frame.turretAim[i] == 1) turretAimAtPlayer++;
                else if (frame.turretAim[i] == 2) turretAimAway++;
                if (frame.turretOverride != null && frame.turretOverride.Length > i && frame.turretOverride[i]) turretOverride++;
                if (frame.turretEnabled != null && frame.turretEnabled.Length > i && frame.turretEnabled[i]) turretEnabled++;
                if (frame.turretAngle != null && frame.turretAngle.Length > i
                    && !float.IsNaN(frame.turretAngle[i]) && !float.IsInfinity(frame.turretAngle[i]))
                {
                    turretAngleSeen++;
                    if (frame.turretAngle[i] < turretAngleMin) turretAngleMin = frame.turretAngle[i];
                    if (frame.turretAngle[i] > turretAngleMax) turretAngleMax = frame.turretAngle[i];
                }
                if (frame.turretSprite != null && frame.turretSprite.Length > i
                    && frame.turretSprite[i] >= 0 && turretSpriteIds.Count < SpriteCap
                    && !turretSpriteIds.Contains(frame.turretSprite[i]))
                    turretSpriteIds.Add(frame.turretSprite[i]);
            }
        }
        if (frame.hasExhaust)
        {
            sawExhaust = true;
            if (frame.exhaustCount > exhaustCount) exhaustCount = frame.exhaustCount;
            if (frame.exhaustCount > 0 && (frame.exhaustEmission == null || frame.exhaustEmission.Length == 0))
                exhaustValuesMissing = true;
            if (!string.IsNullOrEmpty(frame.exhaustSource)) exhaustSource = frame.exhaustSource;
            int count = frame.exhaustEmission == null ? 0 : frame.exhaustEmission.Length;
            for (int i = 0; i < count; i++)
            {
                bool emission = frame.exhaustEmission[i];
                if (emission) exhaustOn++; else exhaustOff++;
                if (frame.exhaustParticles != null && frame.exhaustParticles.Length > i
                    && frame.exhaustParticles[i] > exhaustParticleMax)
                    exhaustParticleMax = frame.exhaustParticles[i];
                if (frame.exhaustPaths != null && frame.exhaustPaths.Length > i
                    && !string.IsNullOrEmpty(frame.exhaustPaths[i]) && frame.exhaustPaths[i] != "-"
                    && exhaustPaths.Count < PathCap && !exhaustPaths.Contains(frame.exhaustPaths[i]))
                    exhaustPaths.Add(frame.exhaustPaths[i]);
                if (role != "A")
                {
                    if (emission) replicaExhaustOn++;
                    if (frame.exhaustParticles != null && frame.exhaustParticles.Length > i
                        && frame.exhaustParticles[i] > replicaExhaustParticleMax)
                        replicaExhaustParticleMax = frame.exhaustParticles[i];
                }
                if (frame.exhaustIndependent != null && frame.exhaustIndependent.Length > i && !frame.exhaustIndependent[i])
                    exhaustIndependent = false;
            }
        }
        if (frame.hasDeathConfig)
        {
            sawDeathConfig = true;
            if (frame.deathExplosions < 0 || frame.deathBigExplosions < 0 || frame.deathDebris < 0)
                deathConfigInvalid = true;
            deathExplosions = frame.deathExplosions;
            deathBigExplosions = frame.deathBigExplosions;
            deathDebris = frame.deathDebris;
            deathLauncherPresent = deathLauncherPresent || frame.deathLauncherPresent;
        }
        if (frame.deathSeen && !deathSeen)
        {
            deathSeen = true;
            deathFrame = frame.deathFrame;
        }
        if (frame.hasSpawns)
        {
            sawSpawns = true;
            if (frame.spawnExplosions > spawnExplosions) spawnExplosions = frame.spawnExplosions;
            if (frame.spawnBigExplosions > spawnBigExplosions) spawnBigExplosions = frame.spawnBigExplosions;
            if (frame.spawnDebris > spawnDebris) spawnDebris = frame.spawnDebris;
            if (frame.launcherCalls > launcherCalls) launcherCalls = frame.launcherCalls;
            if (frame.outsideRectSpawns > outsideRectSpawns) outsideRectSpawns = frame.outsideRectSpawns;
        }
        if (frame.hasProduct)
        {
            if (frame.replicaChildFrames >= 0) replicaChildFrames = frame.replicaChildFrames;
            if (frame.replicaFrames >= 0) replicaFrames = frame.replicaFrames;
            if (frame.replicaEnemyStates >= 0) replicaEnemyStates = frame.replicaEnemyStates;
            if (frame.replicaFlags != null)
                for (int i = 0; i < frame.replicaFlags.Length; i++)
                    if (!replicaFlags.Contains(frame.replicaFlags[i]) && replicaFlags.Count < FlagsCap)
                        replicaFlags.Add(frame.replicaFlags[i]);
            if (frame.replicaPhases != null)
                for (int i = 0; i < frame.replicaPhases.Length; i++)
                    if (!replicaPhases.Contains(frame.replicaPhases[i]) && replicaPhases.Count < FlagsCap)
                        replicaPhases.Add(frame.replicaPhases[i]);
        }
        if (frame.hasDeathShows)
        {
            sawDeathShows = true;
            if (deathShowsStart < 0) deathShowsStart = frame.deathShows;
            deathShowsEnd = frame.deathShows;
        }
    }

    public string N1()
    {
        if (!sawIntro && !sawClientIntro) return PhaseAbsent + "intro-not-observed)";
        string text = "observed(sample-only) ";
        text += sawIntro
            ? "introPhase=" + (introPhaseMissing ? FieldMissing + "intro-phase)" : Range(phaseMin, phaseMax))
              + " introRunning=" + introRunningFrames
              + " introFinished=" + (introFinishedSeen ? 1 : 0)
            : FieldMissing + "intro)";
        text += " clientIntro=" + (sawClientIntro
            ? "seen=" + (clientIntroSeen ? 1 : 0) + " frames=" + clientIntroFrames + " phases=" + IntList(clientPhases)
            : FieldMissing + "client-intro)");
        // #317 已泛化：原来的 Gull-only gap 不再成立，改为按测量结果分档，不写死「产品缺口」。
        text += " entranceChannel=" + (sawClientIntro && clientIntroFrames > 0
            ? "generic(#317)+children(0xAD) witnessed:intro-clip-sprites=" + clientIntroFrames
            : sawClientIntro ? "generic(#317); no-intro-clip-sprite-witnessed" : "unobserved(no-client-intro-row)");
        return text;
    }

    public string N2()
    {
        if (!sawTurrets && !sawGuy && !sawHatch && !sawExhaust) return PhaseAbsent + "fight-not-observed)";
        string text = "observed(sample-only) ";
        text += sawTurrets
            ? "turrets=" + turretCount
              + (turretValuesMissing
                  ? " values=" + FieldMissing + "turrets)"
                  : " aimAtPlayer=" + turretAimAtPlayer + " aimAway=" + turretAimAway
                    + " override=" + turretOverride + " enabled=" + turretEnabled
                    + " angle=" + Degrees() + " turretSpriteIds=" + IntList(turretSpriteIds))
            : FieldMissing + "turrets)";
        text += " guy=" + (sawGuy
            ? "clips=" + ClipList(guyClips) + " frames=" + Range(guyFrameMin, guyFrameMax)
              + " active=" + guyActiveFrames + " visible=" + guyVisibleFrames + " fire=" + (guyFireSeen ? 1 : 0)
            : FieldMissing + "guy)");
        text += " hatch=" + (sawHatch
            ? "clips=" + ClipList(hatchClips) + " frames=" + Range(hatchFrameMin, hatchFrameMax)
              + " open=" + (hatchOpenSeen ? 1 : 0)
            : FieldMissing + "hatch)");
        text += " poppedHatch=" + (poppedHatchSeen ? 1 : 0) + " popFrame=" + poppedHatchFrame;
        text += " exhaust=" + (sawExhaust
            ? exhaustValuesMissing
                ? "systems=" + exhaustCount + " values=" + FieldMissing + "exhaust)"
                : "systems=" + exhaustCount + " source=" + exhaustSource + " on=" + exhaustOn + " off=" + exhaustOff
                  + " particles=" + exhaustParticleMax + " independent=" + (exhaustIndependent ? 1 : 0)
                  + " paths=" + ClipList(exhaustPaths)
            : FieldMissing + "exhaust)");
        return text;
    }

    public string N3()
    {
        return PhaseAbsent + "no-independent-transition-confirmed)";
    }

    // 绑定读数在三个面上同形：来源 + 产品 id + 这个对象自己的身份，便于和产品日志按
    // `BOSS-ANIM id=` / `name=TankTreader(Clone)` / instance 对上，而不是只能相信一个标签。
    private string BindText()
    {
        return lastBindSource + "(id=" + lastBindId + ",guid=" + lastBindGuid
            + ",name=" + lastBindName + ",instance=" + lastBindInstance + ")";
    }

    public string N4()
    {
        if (!sawDeathConfig && !deathSeen && !sawSpawns) return PhaseAbsent + "death-not-reached)";
        string text = "observed(sample-only) ";
        text += sawDeathConfig
            ? deathConfigInvalid
                ? "configured=" + FieldMissing + "death-config)"
                : "configuredExplosions=" + deathExplosions + " configuredBigExplosions=" + deathBigExplosions
                  + " configuredDebris=" + deathDebris + " launcherPresent=" + (deathLauncherPresent ? 1 : 0)
            : FieldMissing + "death-config)";
        text += " spawns=" + (sawSpawns
            ? spawnExplosions + "/" + spawnBigExplosions + "/" + spawnDebris + " launcherCalls=" + launcherCalls
              + " excludedOutsideBossRect=" + outsideRectSpawns
            : FieldMissing + "death-spawns)");
        // deathSeen 是原生 HealthHaver 的读数。客机副本不走这条：产品收到移除包后调用该 prefab
        // 自带的死亡控制器回放（src/EtgMultiplayerBossDeath.cs:60-160），副本随即被移除，
        // 所以客机这一格写清它是「副本移除路径」，不用 healthHaver 的 0 冒充「没死」。
        text += " deathSeen=" + (deathSeen ? "1"
            : role == "A" ? "0" : "0(healthhaver;client-path-is-replica-removal)")
            + " deathFrame=" + deathFrame;
        // bossDeathShows 只由客机回放路径累加（src/EtgMultiplayerBossDeath.cs:140），
        // 主机角色没有这个计数器；主机自己的死亡演出由同行的 spawns/launcherCalls 实测证明。
        text += " deathShow=" + (sawDeathShows ? DeathShowDelta()
            : role == "A" ? "not-applicable(host-role)" : FieldMissing + "death-shows)");
        return text;
    }

    public string N5()
    {
        if (frames == 0) return PhaseAbsent + "boss-not-observed)";
        // 绑的是谁必须写出来：客机退回房敌人表时那个 actor 不是产品在画的副本，
        // `replica=seen=1` 会变成假证据（t2 就出现了这条与产品日志矛盾的读数）。
        string text = "observed(sample-only) bind=" + BindText()
            + " bossSeen=" + (bossSeen ? 1 : 0)
            + " bossRetired=" + (bossRetired ? 1 : 0)
            + " actorDestroyed=" + (actorDestroyed ? 1 : 0);
        if (role == "A")
            text += " replica=not-applicable(host-role)";
        else
            text += " replica=" + (replicaSeen
                ? "seen=1 retired=" + (replicaRetired ? 1 : 0) + " exhaustOn=" + replicaExhaustOn
                  + " particles=" + replicaExhaustParticleMax
                : FieldMissing + "replica)");
        text += " roomCleared=" + (roomCleared ? 1 : 0) + " deathChain=" + (deathChain ? 1 : 0);
        return text;
    }

    public string Notes()
    {
        return Summary() + " | unobserved: " + N3()
            + ", client exhaust particles (UNCOVERED(product-gap:treadnaught-exhaust-particles)),"
            + " client hatch pop flyer and pop VFX (UNCOVERED(product-gap:treadnaught-hatch-pop)),"
            + " boss-specific light/screen/audio (U in the ticket matrix); no acceptance claim";
    }

    public string Summary()
    {
        return "role=" + (role.Length == 0 ? "-" : role)
            + " frames=" + frames
            + " bossSeen=" + (bossSeen ? 1 : 0)
            + " bossRetired=" + (bossRetired ? 1 : 0)
            + " actorDestroyed=" + (actorDestroyed ? 1 : 0)
            + " introPhase=" + Range(phaseMin, phaseMax)
            + " introRunning=" + introRunningFrames
            + " guyClips=" + ClipList(guyClips)
            + " guyFrames=" + Range(guyFrameMin, guyFrameMax)
            + " guyFire=" + (guyFireSeen ? 1 : 0)
            + " hatchClips=" + ClipList(hatchClips)
            + " hatchFrames=" + Range(hatchFrameMin, hatchFrameMax)
            + " hatchOpen=" + (hatchOpenSeen ? 1 : 0)
            + " poppedHatch=" + (poppedHatchSeen ? 1 : 0)
            + " popFrame=" + poppedHatchFrame
            + " turrets=" + turretCount
            + " aim=" + turretAimAtPlayer + "/" + turretAimAway
            + " override=" + turretOverride
            + " turretEnabled=" + turretEnabled
            + " turretAngle=" + Degrees()
            + " turretSprites=" + IntList(turretSpriteIds)
            + " exhaust=" + exhaustCount
            + " exhaustSource=" + exhaustSource
            + " exhaustOn=" + exhaustOn
            + " exhaustOff=" + exhaustOff
            + " exhaustParticles=" + exhaustParticleMax
            + " exhaustIndependent=" + (exhaustIndependent ? 1 : 0)
            + " exhaustPaths=" + ClipList(exhaustPaths)
            + " deathSeen=" + (deathSeen ? 1 : 0)
            + " deathFrame=" + deathFrame
            + " bind=" + BindText()
            + " configured=" + deathExplosions + "/" + deathBigExplosions + "/" + deathDebris
            + " deathSpawns=" + spawnExplosions + "/" + spawnBigExplosions + "/" + spawnDebris
            + " launcherCalls=" + launcherCalls
            + " outsideRect=" + outsideRectSpawns
            + " replicaSeen=" + (replicaSeen ? 1 : 0)
            + " replicaFrames=" + replicaFrames
            + " replicaChildFrames=" + replicaChildFrames
            + " replicaEnemyStates=" + replicaEnemyStates
            + " replicaFlags=" + IntList(replicaFlags)
            + " replicaPhases=" + IntList(replicaPhases)
            + " replicaExhaustOn=" + replicaExhaustOn
            + " replicaParticles=" + replicaExhaustParticleMax
            + " deathShows=" + (sawDeathShows ? DeathShowDelta() : "unmeasured")
            + " roomCleared=" + (roomCleared ? 1 : 0)
            + " deathChain=" + (deathChain ? 1 : 0)
            + " clientIntro=" + (sawClientIntro ? (clientIntroSeen ? 1 : 0) + "/" + clientIntroFrames : "unmeasured")
            + " clientPhases=" + IntList(clientPhases)
            + " hooks=" + hooks
            + " error=" + error
            + " verdict=INCOMPLETE(sample-only;no-acceptance-claim)";
    }

    private string DeathShowDelta()
    {
        if (deathShowsStart < 0 || deathShowsEnd < 0) return "unmeasured";
        return (deathShowsEnd - deathShowsStart).ToString(CultureInfo.InvariantCulture);
    }

    private string Degrees()
    {
        if (turretAngleSeen == 0) return "unobserved(field-missing:turret-angle)";
        return turretAngleMin.ToString("0.0", CultureInfo.InvariantCulture) + ".."
            + turretAngleMax.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string Range(int min, int max)
    {
        if (min < 0) return "unknown";
        return min == max ? min.ToString(CultureInfo.InvariantCulture)
            : min.ToString(CultureInfo.InvariantCulture) + ".." + max.ToString(CultureInfo.InvariantCulture);
    }

    private static string ClipList(List<string> clips)
    {
        if (clips == null || clips.Count == 0) return "-";
        return string.Join(",", clips.ToArray());
    }

    private static string IntList(List<int> values)
    {
        if (values == null || values.Count == 0) return "-";
        string text = "";
        for (int i = 0; i < values.Count; i++)
        {
            if (text.Length > 0) text += ",";
            text += values[i].ToString(CultureInfo.InvariantCulture);
        }
        return text;
    }

    private static void AddClip(List<string> clips, string clip)
    {
        if (clips == null || string.IsNullOrEmpty(clip) || clip == "-") return;
        if (clips.Count >= ClipCap || clips.Contains(clip)) return;
        clips.Add(clip);
    }
}
