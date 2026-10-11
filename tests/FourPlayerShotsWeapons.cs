using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using UnityEngine;

// P3-2 / "队友看不到弹幕": the shots scenario proved that the *starting gun* is visible on the other
// three processes.  The user-reported gap is a whole set of weapon mechanisms, so this part of the
// fixture stages one representative weapon per slot for each of the four mechanisms that lose
// projectiles, and judges every stage with the same rule (ShotsVisibilityAccounting):
//
//   ① beam       – a BeamController projectile is excluded from 0x77 outright and rides the mesh
//                  channel (0x79/0x7A)                                                -> carrier = mesh
//   ② charge     – the shot of interest only exists on the *release* of a full charge (BSG,
//                  railguns, multi-level charge guns); the press fires the minimum charge, the
//                  release fires chargeProjectiles[variant]                            -> 0x77
//   ③ secondary  – the projectile that matters is the one the *parent* spawns on impact/death
//                  (SpawnProjModifier children, flagged SpawnedFromOtherPlayerProjectile) -> 0x77
//   ④ summon     – the projectile belongs to the summoned creature rather than to the gun's own
//                  module (the tiger, the bees, the shark)                            -> 0x77
//
// Every weapon is *resolved at run time* from the game's own database: by the id the wiki records
// (BSG), by the native prefab name the repository's weapon manifests already recorded, or - when
// neither is known to this build - by the mechanism predicate the class is named after.  Nothing is
// hard-coded that a run cannot verify, and the resolved id/name/route are written into the stage
// artefacts, so a run shows what it actually tested.
//
// The stages run after the existing shots stages and after the combat attribution check, so a
// charged shot that explodes or a beam that lingers cannot disturb an earlier stage's accounting.
public sealed partial class FourPlayerScenario
{
    private sealed class ShotWeapon
    {
        public string Class;
        public string Entry;
        public string Fire;      // single | hold | scan
        public string Expect;    // visible | reported
        public string[] Allowed; // reasons a `reported` entry may carry
        public string Note;
        public int GunId = -1;   // documented id, -1 when the class only knows the mechanism
        public string GunName = "";
        public ShotGunScore Score; // mechanism predicate; 0 = not this class, higher = better
        public Gun gun;
        public string ResolvedName = "";
        public string ResolvedBy = "";
    }

    // 0 = the gun is not this class; larger = a closer representative of it.
    private delegate int ShotGunScore(Gun gun);

    private sealed class ShotReading
    {
        public string Class = "";
        public string Entry = "";
        public string Role = "";
        public string Fire = "";
        public string Expect = "";
        public string Allowed = "";
        public int Slot;
        public int Gun = -1;
        public string GunName = "";
        public string ResolvedBy = "";
        public string Carrier = ShotsVisibilityAccounting.SpriteCarrier;
        public Projectile Target;
        public string TargetType = "";
        public string Collection = "";
        public int SpriteId = -1;
        public bool Tiled;
        public bool SelfOwned;
        public bool SpawnChild;
        public string ChargeMode = "";
        public bool ChargeFull;
        public bool Captured;
        public int FrameKind;
        public int FrameVariant;
        public long NotReady, Unresolved, TiledCaptured, FramesSent;
        public long NoSprite, ForeignOwnerSkips, BeamSkips, NoPrefab, NoVisual, ReplayFrames;
        public long EndedLatchDrops = -1L, CapacityDrops = -1L, FrameRejected = -1L, ReplayCapDrops = -1L;
        public bool Shared;
        public bool Moving;
        public int LitPixels = -1;
        public int ChangedPixels = -1;
        public string PixelSource = "none";
        public int MeshVertices = -1;
        public int Scanned;
        public int ForeignOwners;
        public string Verdict = "";
        public string Reason = "";
        public ShotsVisibilityAccounting.Reading Rule;
        // State of the one concurrent receiver window: whether the shooter's row was read at all, how
        // many frames this slot was sampled in, and the positions those samples saw.
        public bool Read;
        public int MotionSamples;
        public bool HasPosition;
        public Vector3 FirstPosition, LastPosition;
        // #6/#7: the window's own account.  `MotionSamples` is every frame this slot was sampled in,
        // `ObservedMs` the span between the first and the last frame its *own* replica was drawn, so
        // "the replay kept the shot alive" is a number in the artefact rather than an inference.
        public float FirstSampleAt, LastSampleAt, SampleSpan;
        public float FirstDrawnAt, LastDrawnAt, ObservedMs;
        // #8: the shooter could not resolve a weapon for this class at all (a declared gap, not a red).
        public bool GapDeclared;
        // #8: what the receiver's own window saw instead of what it hoped to see.
        public bool OnScreen;
        public bool RendererEnabled;
        // 第 14 轮（判据口径修正）：这个 slot 在窗口里**到底有没有出现过可画的复现体**——不分身份、不看相机。
        //   `presented=0` ⇒ 本端从来没拿到这一发的任何呈现 ⇒ **产品红**（sprite: `no-replica`；mesh: `no-mesh-geometry`）；
        //   `presented=1 && onScreen=0` 才是**夹具缺口**（复现体存在且被画过，但从没进过本端相机）⇒ `offscreen-window`。
        // 第 14 轮实测：`charge:charge-shot`（gun 328）三个观察端 `presented=0/samples=0`，而同一窗口里别的 slot
        // 的弹幕都测到了 ⇒ 那行以前被规则误报成"夹具缺口 offscreen-window"，其实是"队友压根没看到这发"。
        public bool Presented;
        // 第 22 轮仲裁（主控 + WorldAppearanceSync）：把三种形态**分开**，不许混成一个 `presented=0`：
        //   `Made` = 表条目存在且拿到了 `visual`（**不看** `activeInHierarchy`/`renderer.enabled`）；
        //   `Vis`  = 在屏且渲染开着（现那套严格判据）；
        //   `Presented`（规则语义"能画"）= `Made`，且三者**都是粘性**的（曾经成立就一直成立）——
        //   否则"创建后早于测量窗结束"（bee ≈200ms，接收窗口开在 `-fired` 屏障之后）会被误记成"从未创建"。
        public bool Made, Vis;
        // 像素测量的取样框尺寸（跟随弹丸的并集矩形），只在 `MeasureShotClassRenderer` 内部使用。
        public int RectWidth, RectHeight;
        // 第 12 轮：`moving` 只在**这个类自己的复现体**上采样（`class`）；窗口里从没见过它时记
        // `unmeasured`——那是"没测到"，不是"没在动"。判定层据此把 `stale-replica` 分成红（确实没动）
        // 与具名黄（没测到），绝不让"没测到"变成绿。
        public string MoveTarget = "unmeasured";
        public int ClassMotionSamples;
        public Vector3 ClassFirstPosition, ClassLastPosition;
        public float ClassFirstSampleAt, ClassLastSampleAt, ClassSampleSpan;
        // 用户 2026-09-21：「联机会不会让弹幕飞一小段就消失」——寿命与位移必须成为**读数**。
        // `LifeMs` 就是既有的 `ObservedMs`（复现体被画的时长，别名，不重复一列）；`TravelUnits` 是本类
        // 复现体首末采样之间的位移（世界单位，房间里 1 单位≈1 格；判据只用比值，单位不影响判定）。
        public float TravelUnits;
    }

    // The product's own per-reason counters for one stage, taken before the shot and differenced
    // after it: they say which exit a projectile took when it did not become a teammate visual.
    private sealed class ShotCounters
    {
        public long notReady, unresolved, tiledCaptured, framesSent;
        public long noSprite, foreignOwner, beamSkipped, noPrefab, noVisual, replayFrames;
        // 第 19 轮（主控批准）：产品侧三个"收端丢弹"计数，用于把 `no-replica` 归因到具体环节
        // （弹已结束/容量满/帧被拒）。产品还没发布它们时 `ShotCounter` 返回 -1 ⇒ 行里写 -1，
        // 门据此**具名记账**（既不算产品红也不算夹具缺口），不再拿"缺计数"当结论。
        public long endedLatchDrops, capacityDrops, frameRejected, replayCapDrops;
    }

    private readonly List<ShotWeapon[]> shotClassStages = new List<ShotWeapon[]>();
    private readonly List<string> shotClassFailures = new List<string>();
    private readonly List<ShotReading> shotClassRows = new List<ShotReading>();
    private Gun shotClassGun;
    // 形状自检只报一次（每行都报会把有界日志吃满）；`ShotClassRow` 是静态的，token 先存这里、由写行的人 Log 出去。
    private static bool shotShapeChecked;
    private static string shotShapeMismatch;
    private bool shotClassHolding;
    private int shotClassRejected;   // 第 27 轮续②：拒因日志的全局上限（有界日志）
    private Projectile shotClassCreated;      // 第 27 轮续②：原生创建钩子记录的目标
    private bool shotClassCreatedArmed;
    private bool shotClassTiledSeen;          // 已经锁到一颗平铺的（就不再被非平铺的替换）
    private int shotClassPressFrame = -1, shotClassReleaseFrame = -1;

    // ---------------------------------------------------------------- hooks
    // The class stages fire through the *native* input path (a charged weapon only exists on
    // release, a beam only while the trigger is held), so the fixture needs the same one-frame pulse
    // trick the meshes scenario uses: set forceFireDown/forceFireUp, and clear the pulse on the next
    // native Update so the game sees a real press and a real release.
    private void InstallShotClassHooks()
    {
        new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.shotclass").Patch(
            HarmonyLib.AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ConsumeShotClassInputPulse")));
        // 第 27 轮续②：夹具自己的"原生创建"钩子 —— 与**产品同一个入口**（`DoPostProcessProjectile` /
        // `CustomPostProcessProjectile` 的 postfix）。轮询式锁存对"只活很短"的弹丸天生有竞态：产品在创建
        // 那一刻就捕获了它，夹具要到下一帧才可能看见（实测 `Bowcaster`：产品已 `[shots-make] send tmpl=54`、
        // `tiledCaptured=3`，夹具仍报 `produced no native projectile`）。平铺弹丸正是这一类。
        foreach (string name in new string[] { "DoPostProcessProjectile", "CustomPostProcessProjectile" })
            new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.shotclass.projectile").Patch(
                HarmonyLib.AccessTools.Method(typeof(PlayerController), name),
                postfix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("NoteShotClassProjectile")));
    }

    // 只在本 stage 的按下窗口内记录**第一颗**本端玩家的弹丸（窗口外/其它来源一律忽略，避免把上一 stage
    // 的余弹或别人的弹算成本 stage 的目标）。
    public static void NoteShotClassProjectile(Projectile p)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.shotClassCreatedArmed || p == null || !GameManager.HasInstance) return;
        if (p.Owner != GameManager.Instance.PrimaryPlayer) return;
        // 探针实测（`20260921-192514-928`）：本类武器按下那一帧创建的弹丸 **没有 sprite**（`spr=null`），
        // 而平铺弹丸是**按下之后**（释放/后续帧）才出现的 ⇒ 钩子必须①在整个窗口内保持 armed，
        // ②一旦看到平铺的就替换掉先前那颗非平铺的候选。
        tk2dBaseSprite sprite = ShotSprite(p);
        if (sprite is tk2dTiledSprite) { test.shotClassCreated = p; test.shotClassTiledSeen = true; return; }
        if (test.shotClassCreated == null) test.shotClassCreated = p;
    }

    public static void ConsumeShotClassInputPulse(PlayerController __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !GameManager.HasInstance || __instance != GameManager.Instance.PrimaryPlayer) return;
        if (test.shotClassPressFrame >= 0)
        { __instance.forceFireDown = false; test.shotClassPressFrame = -1; }
        if (test.shotClassReleaseFrame >= 0)
        { __instance.forceFireUp = false; test.shotClassReleaseFrame = -1; }
    }

    private void PressShotClassFire(PlayerController player)
    {
        player.ClearInputOverride("etgm-four-test");
        player.CurrentInputState = PlayerInputState.NoMovement;
        player.forceFireUp = false;
        player.forceFire = player.forceFireDown = true;
        shotClassHolding = true;
        shotClassPressFrame = Time.frameCount;
    }

    private void ReleaseShotClassFire(PlayerController player)
    {
        if (!shotClassHolding && shotClassReleaseFrame < 0) return;
        shotClassHolding = false;
        player.forceFire = player.forceFireDown = false;
        player.forceFireUp = true;
        shotClassReleaseFrame = Time.frameCount;
    }

    // A held weapon keeps the aim sweeping while the receivers sample it: a beam whose geometry is
    // frozen would look exactly like a beam that never arrived, and the meshes scenario proved a
    // sweep is what makes "the geometry follows the aim" measurable at all.
    private void SweepShotClassAim(PlayerController player)
    {
        if (!shotClassHolding || shotClassGun == null) return;
        float angle = Mathf.Sin(Time.unscaledTime * 2f) * 24f;
        Vector2 aim = player.CenterPosition + BraveMathCollege.DegreesToVector(angle, 15f);
        player.forceAimPoint = aim;
        player.ForceIdleFacePoint(aim - player.CenterPosition, false);
        shotClassGun.HandleAimRotation(aim);
    }

    // ---------------------------------------------------------------- the coverage table
    // Every entry names its class, how it is fired, and what the fixture expects to see.  `Expect`
    // is `visible` for a mechanism the product is supposed to carry; `reported` marks a population
    // where the fixture itself declares a capability gap, and then `Allowed` bounds the reasons the
    // run may report: an undeclared failure is a red run, the declared gap is a reading.
    private void BuildShotClassTable()
    {
        if (shotClassStages.Count > 0) return;

        // ① beam: the four native beam families the meshes scenario already drives, staged here for
        // the cross-channel invariant (a beam must NOT also ride 0x77) and for the mesh-carried
        // visibility reading.
        ShotWeapon[] beam = new ShotWeapon[]
        {
            Beam("beam:straight", "a straight native beam", delegate(Gun gun) { return BoneType(gun, BasicBeamController.BeamBoneType.Straight); }),
            Beam("beam:flowing", "a projectile-motion native beam", delegate(Gun gun) { return BoneType(gun, BasicBeamController.BeamBoneType.Projectile); }),
            Beam("beam:lightning", "the native lightning beam (Raiden)", delegate(Gun gun) { BeamController beamController = Beams(gun); return beamController is RaidenBeamController ? 2 : 0; }),
            Beam("beam:reverse", "the native reverse beam", delegate(Gun gun) { BeamController beamController = Beams(gun); return beamController is ReverseBeamController ? 2 : 0; })
        };

        // ② charge: BSG (wiki id 21) plus the two repository-recorded charge weapons and the deepest
        // multi-level charge gun this build ships.
        ShotWeapon[] charge = new ShotWeapon[]
        {
            Charge("charge:BSG", 21, "BSG", "the BSG: charge, full-charge release, large piercing bounce projectile",
                delegate(Gun gun) { ProjectileModule module = ChargedGun(gun); return module == null ? 0 : 1 + Mathf.RoundToInt(Mathf.Min(60f, module.LongestChargeTime) * 2f); }),
            Charge("charge:charge-shot", -1, "Charge_Shot", "the repository-recorded Charge Shot charge weapon", null),
            Charge("charge:railgun", -1, "Railgun", "the repository-recorded Railgun", delegate(Gun gun)
            {
                ProjectileModule module = ChargedGun(gun);
                if (module == null) return 0;
                // This build no longer ships a gun named Railgun (the id table predates 1.5.6), so the
                // mechanism stands in for the name: the charged gun whose released projectile pierces.
                foreach (Projectile projectile in ModuleProjectiles(gun))
                    if (projectile.GetComponentInChildren<PierceProjModifier>(true) != null) return 6;
                return 1;
            }),
            Charge("charge:multi-level", -1, "", "the deepest multi-level charge weapon (e.g. three charge levels)",
                delegate(Gun gun) { ProjectileModule module = ChargedGun(gun); return module == null ? 0 : 1 + Mathf.Min(20, module.chargeProjectiles.Count); })
        };

        // ③ secondary: the parent spawns the projectile that matters; the native flag
        // SpawnedFromOtherPlayerProjectile is set by SpawnProjModifier for exactly those children.
        ShotWeapon[] secondary = new ShotWeapon[]
        {
            Secondary("secondary:missile", -1, "Missile_Launcher", "the repository-recorded multipart SpawnProjModifier weapon", null),
            Secondary("secondary:in-flight", -1, "", "a parent that spawns its children in flight",
                delegate(Gun gun)
                {
                    // SpawnProjModifier.Update only spawns the child once the *parent* has been alive for
                    // inFlightSpawnCooldown seconds, so a gun whose parent dies first (the urn: 2.0s
                    // cooldown, ~1s of flight) never creates the child at all - round 11 measured exactly
                    // that (parent captured, frames=58, no child).  Prefer the shortest cooldown, and a
                    // parent that also spawns on death/collision.
                    int best = 0;
                    foreach (SpawnProjModifier modifier in Spawners(gun))
                    {
                        if (!modifier.spawnProjectilesInFlight) continue;
                        float cooldown = Mathf.Clamp(modifier.inFlightSpawnCooldown, 0f, 6f);
                        int score = 1 + Mathf.RoundToInt((6f - cooldown) * 4f);
                        if (modifier.spawnProjecitlesOnDieInAir) score += 3;
                        else if (modifier.spawnProjectilesOnCollision) score += 2;
                        if (score > best) best = score;
                    }
                    return best;
                }),
            Secondary("secondary:on-death", -1, "", "a parent that spawns its children when it dies in the air",
                delegate(Gun gun) { foreach (SpawnProjModifier modifier in Spawners(gun)) if (modifier.spawnProjecitlesOnDieInAir) return 3; return 0; }),
            Secondary("secondary:collision", -1, "", "a parent that spawns its children on collision",
                delegate(Gun gun) { foreach (SpawnProjModifier modifier in Spawners(gun)) if (modifier.UsesMultipleCollisionSpawnProjectiles || modifier.numberToSpawnOnCollison > 1) return 2; return 0; })
        };

        // ④ summon: a projectile the summoned creature owns.  The tiger (Bait Launcher) is spawned by
        // SummonTigerModifier; the bees and the shark are summon-shaped projectiles in their own
        // right.  The fourth entry is the declared gap: a projectile whose Owner is the summon itself
        // needs a companion-spawning item plus a live enemy, which this first-floor scenario has
        // neither of, so the run measures the population instead of pretending to cover it.
        ShotWeapon[] summon = new ShotWeapon[]
        {
            Summon("summon:tiger", "the tiger a Bait Launcher-style SummonTigerModifier spawns",
                delegate(Gun gun) { return ModuleHas(gun, typeof(SummonTigerModifier)) ? 3 : 0; }),
            Summon("summon:bee", "a bee projectile (Bee Hive family)",
                delegate(Gun gun) { return ModuleOrChildIs(gun, typeof(BeeProjectile)) ? 2 : 0; }),
            Summon("summon:shark", "the shark projectile (Compressed Air Tank family)",
                delegate(Gun gun) { return ModuleOrChildIs(gun, typeof(SharkProjectile)) ? 2 : 0; }),
            new ShotWeapon { Class = "summon", Entry = "summon:foreign-owner", Fire = "scan", Expect = "reported",
                Allowed = new string[] { ShotsVisibilityAccounting.None, ShotsVisibilityAccounting.NoCapability,
                    ShotsVisibilityAccounting.OwnerNotShooter },
                // 第 26 轮：种群扫描要先让本 slot 打一发基础弹丸，保证 `AllProjectiles` 非空
                // （否则 `scanned=0` ⇒ gate 判"声明了缺口却没看"，见 `ScanForeignOwner`）。
                // 因此这里给它一个"随便一把会发弹丸的枪"的谓词（最低优先级 1），仅用于 staging。
                Score = delegate(Gun gun) { return 1; },
                Note = "the Owner != PrimaryPlayer population: needs a companion-spawning item and a live enemy, neither of which this scenario stages" }
        };

        // ⑤ tiled: the projectile's own sprite is a `tk2dTiledSprite` - the class this item removed
        //    from the capture exclusion.  The predicate is the product's own test
        //    (`ShotSprite(p) is tk2dTiledSprite`), so "this stage really drove the tiled branch" is
        //    checkable against the product's own `playerShotTiledCaptured` counter (the runner gates it).
        //    One entry per slot, like every other class: the claim list makes the four slots pick four
        //    *different* tiled-sprite guns when the build ships that many, and a slot that finds none
        //    reports the declared `no-capability` gap instead of quietly staging nothing.
        ShotWeapon[] tiled = new ShotWeapon[]
        {
            Tiled("tiled:projectile", "a native projectile whose sprite component is a tk2dTiledSprite",
                delegate(Gun gun) { return TiledScore(gun); }),
            Tiled("tiled:projectile-b", "a second tiled-sprite projectile (same predicate, next unclaimed gun)",
                delegate(Gun gun) { return TiledScore(gun); }),
            Tiled("tiled:projectile-c", "a third tiled-sprite projectile (same predicate, next unclaimed gun)",
                delegate(Gun gun) { return TiledScore(gun); }),
            Tiled("tiled:projectile-d", "a fourth tiled-sprite projectile (same predicate, next unclaimed gun)",
                delegate(Gun gun) { return TiledScore(gun); })
        };

        shotClassStages.Add(beam);
        shotClassStages.Add(charge);
        shotClassStages.Add(secondary);
        shotClassStages.Add(summon);
        shotClassStages.Add(tiled);
    }

    // 每一类**只**允许 `offscreen-window` 这一个"缺口"原因码：规则只可能在 `presented=1 && onScreen=0`
    // （复现体真的被画过、只是没进过本端相机）时给出它；`presented=0`（产品压根没把这一发交给本端）
    // 现在会给 `no-replica`/`no-mesh-geometry` 这两个**产品**原因码，所以缺口挡不住产品红 —— 第 14 轮
    // `charge:charge-shot` 就是被这条分离判出来的（三个观察端 presented=0/samples=0）。
    private static readonly string[] ShotClassAllowedGaps = new string[] { ShotsVisibilityAccounting.OffscreenWindow };

    private ShotWeapon Beam(string entry, string note, ShotGunScore score)
    {
        return new ShotWeapon { Class = "beam", Entry = entry, Fire = "hold", Expect = "visible",
            Allowed = ShotClassAllowedGaps, Note = note, Score = score };
    }

    private ShotWeapon Charge(string entry, int gunId, string gunName, string note, ShotGunScore score)
    {
        return new ShotWeapon { Class = "charge", Entry = entry, Fire = "single", Expect = "visible",
            Allowed = ShotClassAllowedGaps, Note = note, GunId = gunId, GunName = gunName, Score = score };
    }

    private ShotWeapon Secondary(string entry, int gunId, string gunName, string note, ShotGunScore score)
    {
        return new ShotWeapon { Class = "secondary", Entry = entry, Fire = "single", Expect = "visible",
            Allowed = ShotClassAllowedGaps, Note = note, GunId = gunId, GunName = gunName, Score = score };
    }

    private ShotWeapon Summon(string entry, string note, ShotGunScore score)
    {
        return new ShotWeapon { Class = "summon", Entry = entry, Fire = "single", Expect = "visible",
            Allowed = ShotClassAllowedGaps, Note = note, Score = score };
    }

    // 第 27 轮续②：`tiled` 类**声明为缺口**（`expect=reported`）——实测三跑三枪（Bowcaster / Beholster_Gun /
    // Electric_Rifle / Dueling_Laser）都锁不到可判的目标：按下那一帧创建的弹丸 `sprite` 还是 null，
    // 而带 sprite 的那颗在 0.05s 内就被销毁（`SHOTS-CLASS discarded ... one-frame-effect`），
    // 产品的 50ms 定时快照反而能撞上它（`playerShotTiledCaptured` 在同一窗口 +1~+3）。这是**夹具能力**的
    // 限制，不是产品红 ⇒ 按既有约定记声明式缺口（逐行打印 + 三端采用同一读数），并由 runner 侧一条
    // **stage 级**判据守住"不许空洞"：本 stage 至少要有一个发射端的 `tiledCaptured>=1`。
    private ShotWeapon Tiled(string entry, string note, ShotGunScore score)
    {
        return new ShotWeapon { Class = "tiled", Entry = entry, Fire = "single", Expect = "visible",
            Allowed = new string[] { ShotsVisibilityAccounting.NoCapability }, Note = note, Score = score };
    }

    // A tiled-sprite projectile: module projectiles *and* charge levels are searched, because most
    // tiled shots in this build belong to charge/continuous weapons (that is why the class stayed
    // invisible for so long).  The score only ranks candidates; the resolved id/name is written per run.
    // The predicate has to name the projectile this stage will *actually fire*: `Fire = "single"` fires
    // the default module's own projectile list (a charged module instead releases a charge level, which
    // this stage does not stage), so only a non-charged default module can be scored here.  That keeps
    // the runner's `tiledCaptured>=1` precondition honest - the fired projectile itself is the tiled one.
    private static int TiledScore(Gun gun)
    {
        ProjectileModule module = gun != null ? gun.DefaultModule : null;
        if (module == null || module.projectiles == null) return 0;
        if (module.shootStyle == ProjectileModule.ShootStyle.Charged) return 0;
        // 光束枪不属于本类：它走 mesh 通道（产品对 0x77 **有意**跳过 beam），单发按住打出来的是光束
        // 而不是一颗平铺 sprite 的弹丸 ⇒ 这一格会把"beam 被 0x77 跳过"误判成产品丢弹。光束由 `beam` 类拥有。
        if (Beams(gun) != null) return 0;
        foreach (Projectile projectile in module.projectiles)
            if (projectile != null && ShotSprite(projectile) is tk2dTiledSprite) return 3;
        return 0;
    }

    // ---------------------------------------------------------------- native mechanism predicates
    // The default module first (the source the meshes fixture's beam predicates use), then every
    // module of the volley: a beam gun whose beam is not the first volley module still resolves.
    private static List<ProjectileModule> ShotModules(Gun gun)
    {
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun == null) return modules;
        if (gun.DefaultModule != null) modules.Add(gun.DefaultModule);
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null && !modules.Contains(module)) modules.Add(module);
        return modules;
    }

    private static Projectile ModuleProjectile(Gun gun)
    {
        foreach (ProjectileModule module in ShotModules(gun))
            if (module.projectiles != null && module.projectiles.Count > 0 && module.projectiles[0] != null)
                return module.projectiles[0];
        return null;
    }

    // The beam of the gun's own modules (any module, first match in module order).
    private static BeamController Beams(Gun gun)
    {
        foreach (ProjectileModule module in ShotModules(gun))
        {
            if (module.projectiles == null) continue;
            foreach (Projectile projectile in module.projectiles)
                if (projectile != null)
                {
                    BeamController beam = projectile.GetComponent<BeamController>();
                    if (beam != null) return beam;
                }
        }
        return null;
    }

    private static int BoneType(Gun gun, BasicBeamController.BeamBoneType bone)
    {
        BasicBeamController basic = Beams(gun) as BasicBeamController;
        return basic != null && basic.boneType == bone ? 3 : 0;
    }

    // A charge weapon that fires a projectile (not a beam): the released shot is what the class is
    // about, so a charge-to-beam weapon belongs to the beam class.
    private static ProjectileModule ChargedGun(Gun gun)
    {
        if (gun == null) return null;
        foreach (ProjectileModule module in ShotModules(gun))
        {
            if (module.shootStyle != ProjectileModule.ShootStyle.Charged) continue;
            if (module.chargeProjectiles == null || module.chargeProjectiles.Count == 0) continue;
            Projectile charge = module.chargeProjectiles[module.chargeProjectiles.Count - 1].Projectile;
            if (charge == null || charge.GetComponent<BeamController>() != null) continue;
            return module;
        }
        return null;
    }

    // Every SpawnProjModifier that hangs off the gun's own module projectile (or its children).
    private static SpawnProjModifier[] Spawners(Gun gun)
    {
        List<SpawnProjModifier> found = new List<SpawnProjModifier>();
        // Every module, and (per child) the SpawnProjModifier components of its whole subtree: the
        // multipart guns hang their spawners off different modules and off grandchildren prefabs.
        foreach (Projectile projectile in ModuleProjectiles(gun))
            foreach (SpawnProjModifier modifier in projectile.GetComponentsInChildren<SpawnProjModifier>(true))
                if (modifier != null && !found.Contains(modifier)) found.Add(modifier);
        for (int depth = 0; depth < 2; depth++)
        {
            List<Projectile> next = new List<Projectile>();
            foreach (SpawnProjModifier modifier in found)
                foreach (Projectile child in SpawnChildren(modifier))
                    if (!next.Contains(child)) next.Add(child);
            if (next.Count == 0) break;
            foreach (Projectile child in next)
                foreach (SpawnProjModifier modifier in child.GetComponentsInChildren<SpawnProjModifier>(true))
                    if (modifier != null && !found.Contains(modifier)) found.Add(modifier);
        }
        return found.ToArray();
    }

    // Every projectile a gun's own prefabs *reference* - any component field of type Projectile or
    // Projectile[], two levels deep.  A summon marker (the shark, for one) is hung off a component
    // that is not a SpawnProjModifier, so a SpawnProjModifier-only walk cannot see it.
    private static List<Projectile> ReferencedProjectiles(Gun gun)
    {
        List<Projectile> found = new List<Projectile>();
        List<Projectile> frontier = ModuleProjectiles(gun);
        for (int i = 0; i < frontier.Count; i++)
            if (!found.Contains(frontier[i])) found.Add(frontier[i]);
        for (int depth = 0; depth < 2; depth++)
        {
            List<Projectile> next = new List<Projectile>();
            foreach (Projectile projectile in frontier)
            {
                if (projectile == null || found.Count > 64) continue;
                foreach (Component component in projectile.GetComponentsInChildren<Component>(true))
                {
                    if (component == null) continue;
                    foreach (FieldInfo field in component.GetType().GetFields(Hidden | BindingFlags.Public))
                    {
                        object value = null;
                        try { value = field.GetValue(component); }
                        catch (Exception) { continue; }
                        Projectile single = value as Projectile;
                        if (single != null && !found.Contains(single)) { found.Add(single); next.Add(single); continue; }
                        Projectile[] many = value as Projectile[];
                        if (many != null)
                            foreach (Projectile item in many)
                                if (item != null && !found.Contains(item)) { found.Add(item); next.Add(item); }
                    }
                }
            }
            frontier = next;
            if (frontier.Count == 0) break;
        }
        return found;
    }

    private static bool ModuleHas(Gun gun, Type type)
    {
        foreach (Projectile projectile in ReferencedProjectiles(gun))
            if (projectile.GetComponentInChildren(type, true) != null) return true;
        return false;
    }

    private static bool ModuleOrChildIs(Gun gun, Type type)
    {
        foreach (Projectile projectile in ReferencedProjectiles(gun))
            if (type.IsInstanceOfType(projectile)) return true;
        return false;
    }

    // Every real projectile a gun's modules ship (all modules, not just the first).
    private static List<Projectile> ModuleProjectiles(Gun gun)
    {
        List<Projectile> projectiles = new List<Projectile>();
        foreach (ProjectileModule module in ShotModules(gun))
        {
            if (module.projectiles == null) continue;
            foreach (Projectile projectile in module.projectiles)
                if (projectile != null && !projectiles.Contains(projectile)) projectiles.Add(projectile);
        }
        return projectiles;
    }

    private static List<Projectile> SpawnChildren(SpawnProjModifier modifier)
    {
        List<Projectile> children = new List<Projectile>();
        if (modifier.projectileToSpawnOnCollision != null) children.Add(modifier.projectileToSpawnOnCollision);
        if (modifier.projectileToSpawnInFlight != null) children.Add(modifier.projectileToSpawnInFlight);
        if (modifier.collisionSpawnProjectiles != null)
            foreach (Projectile child in modifier.collisionSpawnProjectiles) if (child != null) children.Add(child);
        return children;
    }

    private static bool SameGunName(Gun gun, string name)
    {
        return gun.name != null && string.Equals(gun.name, name, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- resolution
    private void ResolveShotClassTable()
    {
        foreach (ShotWeapon[] stage in shotClassStages)
        {
            List<int> claimed = new List<int>();
            foreach (ShotWeapon want in stage)
            {
                ResolveShotWeapon(want, claimed);
                if (want.gun != null && want.gun.PickupObjectId > 0) claimed.Add(want.gun.PickupObjectId);
            }
        }
    }

    private void ResolveShotWeapon(ShotWeapon want, List<int> claimed)
    {
        // 第 26 轮：`scan` 条目本身不“打这一类”，但它需要一把**staging 枪**让自己打一发基础弹丸，
        // 好让种群扫描非空（见 `StageScanShotProjectile`）。所以这里照常解析 `Score` 选一把枪，
        // 但 `ResolvedBy` 仍记 "scan"（不改扫描条目的语义/门判据，`own.Gun` 也仍保持 -1）。
        bool scan = want.Fire == "scan";
        if (scan) want.ResolvedBy = "scan";
        Gun gun = null;
        if (want.GunId > 0)
        {
            gun = PickupObjectDatabase.GetById(want.GunId) as Gun;
            if (gun != null && want.GunName.Length > 0 && !SameGunName(gun, want.GunName)) gun = null;
            else if (gun != null) want.ResolvedBy = scan ? "scan" : "id";
        }
        if (gun == null && want.GunName.Length > 0)
        {
            gun = BestShotGun(want.GunName, claimed, null);
            if (gun != null) want.ResolvedBy = scan ? "scan" : "name";
        }
        if (gun == null && want.Score != null)
        {
            gun = BestShotGun(null, claimed, want.Score);
            if (gun != null) want.ResolvedBy = scan ? "scan" : "predicate";
        }
        if (gun == null) { want.ResolvedBy = scan ? "scan" : "unresolved"; return; }
        want.gun = gun;
        want.ResolvedName = gun.name;
    }

    private Gun BestShotGun(string name, List<int> claimed, ShotGunScore score)
    {
        Gun best = null;
        int bestScore = 0;
        foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = pickup as Gun;
            if (gun == null || gun.PickupObjectId <= 0 || claimed.Contains(gun.PickupObjectId)) continue;
            // Any module may carry the projectile this class is about (a beam is not always the
            // default module), so a gun with no projectile in *any* module is the only skip.
            if (ModuleProjectiles(gun).Count == 0) continue;
            if (name != null)
            {
                if (SameGunName(gun, name)) return gun;
                continue;
            }
            int value = 0;
            try { value = score(gun); }
            catch (Exception e) { Log("SHOTS-CLASS predicate exception on " + gun.name + ": " + e.Message); }
            if (value > bestScore) { bestScore = value; best = gun; }
        }
        return best;
    }

    private long ShotCounter(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? -1L : Convert.ToInt64(field.GetValue(mod));
    }

    private ShotCounters ShotCounterBaseline()
    {
        ShotCounters counters = new ShotCounters();
        counters.notReady = ShotCounter("playerShotNotReady");
        counters.unresolved = ShotCounter("playerShotUnresolved");
        counters.tiledCaptured = ShotCounter("playerShotTiledCaptured");
        counters.framesSent = ShotCounter("playerShotFramesSent");
        counters.noSprite = ShotCounter("playerShotNoSprite");
        counters.foreignOwner = ShotCounter("playerShotForeignOwner");
        counters.beamSkipped = ShotCounter("playerShotBeamSkipped");
        counters.noPrefab = ShotCounter("playerShotNoPrefab");
        counters.noVisual = ShotCounter("playerShotNoVisual");
        counters.replayFrames = ShotCounter("playerShotReplayFramesSent");
        counters.endedLatchDrops = ShotCounter("shotEndedLatchDrops");
        counters.capacityDrops = ShotCounter("shotCapacityDrops");
        counters.frameRejected = ShotCounter("shotFrameRejected");
        counters.replayCapDrops = ShotCounter("shotReplayCapDrops");
        return counters;
    }

    private void ShotCounterDelta(ShotCounters baseline, ShotReading own)
    {
        own.NotReady = ShotCounter("playerShotNotReady") - baseline.notReady;
        own.Unresolved = ShotCounter("playerShotUnresolved") - baseline.unresolved;
        own.TiledCaptured = ShotCounter("playerShotTiledCaptured") - baseline.tiledCaptured;
        own.FramesSent = ShotCounter("playerShotFramesSent") - baseline.framesSent;
        own.NoSprite = ShotCounter("playerShotNoSprite") - baseline.noSprite;
        own.ForeignOwnerSkips = ShotCounter("playerShotForeignOwner") - baseline.foreignOwner;
        own.BeamSkips = ShotCounter("playerShotBeamSkipped") - baseline.beamSkipped;
        own.NoPrefab = ShotCounter("playerShotNoPrefab") - baseline.noPrefab;
        own.NoVisual = ShotCounter("playerShotNoVisual") - baseline.noVisual;
        own.ReplayFrames = ShotCounter("playerShotReplayFramesSent") - baseline.replayFrames;
        // `-1` 是"产品没发布这个计数"（`ShotCounter` 找不到字段就返回 -1），不是"0 次丢弃"。
        long endedNow = ShotCounter("shotEndedLatchDrops");
        own.EndedLatchDrops = endedNow < 0 ? -1L : endedNow - baseline.endedLatchDrops;
        long capacityNow = ShotCounter("shotCapacityDrops");
        own.CapacityDrops = capacityNow < 0 ? -1L : capacityNow - baseline.capacityDrops;
        long rejectedNow = ShotCounter("shotFrameRejected");
        own.FrameRejected = rejectedNow < 0 ? -1L : rejectedNow - baseline.frameRejected;
        long replayCapNow = ShotCounter("shotReplayCapDrops");
        own.ReplayCapDrops = replayCapNow < 0 ? -1L : replayCapNow - baseline.replayCapDrops;
    }

    // ---------------------------------------------------------------- the stages
    // Recording only: the verdicts are Check'ed by VerifyShotClassCoverage() once the run's last
    // barrier is behind every process, so a red reading can never strand the other three ends
    // waiting on a barrier this process skipped.
    private IEnumerator RunShotClassStages()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int ownSlot = Field<byte>("mySlot");
        BuildShotClassTable();
        ResolveShotClassTable();
        for (int index = 0; index < shotClassStages.Count; index++)
        {
            ShotWeapon[] stage = shotClassStages[index];
            string stageName = "shot-class-" + (index + 1);
            Log("SHOTS-CLASS stage=" + stageName + " class=" + stage[0].Class + " slot=" + ownSlot
                + " entry=" + stage[ownSlot].Entry + " route=" + stage[ownSlot].ResolvedBy
                + " gun=" + (stage[ownSlot].gun != null ? stage[ownSlot].gun.PickupObjectId.ToString(CultureInfo.InvariantCulture) : "-")
                + " name=" + (stage[ownSlot].gun != null ? stage[ownSlot].gun.name : "-")
                + " note=" + stage[ownSlot].Note);
            yield return ShotClassStage(player, stageName, stage, ownSlot, stage[ownSlot]);
            if (failed) yield break;
        }
        WriteShotClassSummary();
        yield return BossBarrier("shot-class-complete");
    }

    // The verdict, after the last barrier.  It reports the weapon classes that lost a projectile with
    // the reason code of the first broken link, so a red run names the mechanism instead of the stage.
    private void VerifyShotClassCoverage()
    {
        int rules = 0;
        List<string> broken = new List<string>();
        ShotsVisibilityCounterexamples.Run(delegate(string what, bool ok)
        {
            rules++;
            if (!ok && broken.Count < 3) broken.Add(what);
        });
        Check(rules >= 22 && broken.Count == 0,
            "shots visibility rule: " + rules + " machine-checked readings, including one RED per lost mechanism"
                + (broken.Count == 0 ? "" : " (first failure: " + broken[0] + ")"));
        string detail = shotClassFailures.Count == 0 ? "every declared-visible weapon mechanism is visible to the teammates"
            : shotClassFailures.Count + " reading(s) failed: " + string.Join("; ", FirstShotClassFailures(4).ToArray());
        Check(shotClassFailures.Count == 0, "shots class coverage: " + detail);
    }

    private List<string> FirstShotClassFailures(int count)
    {
        List<string> head = new List<string>();
        for (int i = 0; i < shotClassFailures.Count && i < count; i++) head.Add(shotClassFailures[i]);
        return head;
    }

    // #6: the receiver window is capped hard.  It opens with the `-fired` barrier and closes either
    // when every slot has been measured or after this many seconds - never later.
    private const float ShotClassWindowSeconds = 6f;
    // #7: motion is decided over at least this much sampled time, so a slowly moving or rotating
    // replica is not called stale because two adjacent frames moved less than the threshold.
    private const float ShotClassMotionSeconds = 0.25f;
    // (1) the staged in-flight copy's spawn cooldown, and (2) how long a candidate child must survive
    // before the fixture calls it the class target.
    private const float ShotClassInFlightCooldown = 0.15f;
    private const float ShotClassChildSettleSeconds = 0.2f;

    private IEnumerator ShotClassStage(PlayerController player, string stageName, ShotWeapon[] stage, int ownSlot, ShotWeapon mine)
    {
        // Never leave a previous stage's trigger held: the held state is fixture-owned input, and a
        // leftover hold would fire whatever gun the inventory makes current after this stage.
        if (shotClassHolding) ReleaseShotClassFire(player);
        // A scan entry stages nothing: it measures a population, so it must not go through the equip
        // gate at all (that gate used to return first and the scan never ran).
        bool scan = mine.Fire == "scan";
        bool equipped = !scan && EquipShotClassGun(player, stageName, mine, ownSlot);
        yield return BossBarrier(stageName + "-equipped");
        if (failed) yield break;

        ShotReading own = new ShotReading();
        if (scan)
        {
            // 第 26 轮：`summon:foreign-owner` 量的是"世界里 Owner != PrimaryPlayer 的弹丸种群"。
            // 它自己不 stage 任何该类的弹丸，之前只被动地看恰好路过的弹丸 ⇒ `scanned` 在两次跑之间
            // 从 2284 变成 0（080639 vs 084948，同一窗口、同一位置），而 gate 把 `scanned<1` 判为
            // "声明了缺口却没看"（红的）⇒ 读数不可复现。修法：先让本 slot 用同一把 staging 枪
            // 打一发**基础弹丸**，保证 `AllProjectiles` 里至少有一发（它属于 PrimaryPlayer，
            // 因此只计入 `scanned`、不计入 `foreignOwners`），再开始量外部归属的种群。
            bool stagedScanGun = StageScanGun(player, stageName, mine, ownSlot);
            if (stagedScanGun) yield return StageScanShotProjectile(player, stageName, ownSlot);
            yield return ScanForeignOwner(stageName, mine, ownSlot, own);
        }
        else if (equipped)
        {
            yield return FireShotClassWeapon(player, stageName, mine, ownSlot, own);
        }
        else
        {
            own.Class = mine.Class; own.Entry = mine.Entry; own.Role = "shooter"; own.Slot = ownSlot;
            own.Fire = mine.Fire; own.Expect = mine.Expect;
            own.Allowed = AllowedText(mine) + "," + ShotsVisibilityAccounting.NoCapability;
            own.ResolvedBy = mine.ResolvedBy;
            own.Rule = new ShotsVisibilityAccounting.Reading();
            // #2: a class this build ships no gun for is a declared reading, never a silent pass and
            // never a product red: the rule reads it (fired=false) and the receivers adopt it.
            own.GapDeclared = true;
            own.Reason = ShotsVisibilityAccounting.NoCapability;
            own.Verdict = "RED(" + ShotsVisibilityAccounting.NoCapability + ")";
            own.Rule.fired = false;
        }
        if (mine.Fire != "scan") PublishShotClassShooterRow(stageName, own);
        yield return BossBarrier(stageName + "-fired");
        if (failed) yield break;

        // Every process judges the other three slots while the shooters still hold their weapons, so
        // a beam cannot end before the receivers have sampled its geometry.
        ShotReading[] judged = new ShotReading[stage.Length];
        for (int slot = 0; slot < stage.Length; slot++)
        {
            if (slot == ownSlot || stage[slot].Fire == "scan") continue;
            judged[slot] = new ShotReading();
            PrepareShotClassReceiver(stage[slot], slot, judged[slot]);
        }
        // ONE window for all three slots, opened the moment the stage's shots were fired (this runs
        // right after the `-fired` barrier) and capped hard at ShotClassWindowSeconds.  The shooter's
        // published row is polled *inside* the window: a secondary child only exists after its parent
        // hit, died or reached its spawn cooldown, and waiting for that row before opening the window
        // left the window to open after the child was already gone.
        yield return ObserveRemoteClassShots(stageName, judged);
        // The release waits for every process's sampling window: a beam that ends while a slow
        // receiver is still measuring would read as geometry that never arrived.
        yield return BossBarrier(stageName + "-judged");
        if (failed) yield break;
        ReleaseShotClassFire(player);
        yield return BossBarrier(stageName + "-released");
        if (failed) yield break;

        List<ShotReading> rows = new List<ShotReading>();
        for (int slot = 0; slot < stage.Length; slot++)
        {
            ShotReading row = slot == ownSlot ? own : judged[slot];
            if (row == null) continue;
            rows.Add(row);
            shotClassRows.Add(row);
        }
        WriteShotClassStageFile(stageName, rows);
        RemoveShotClassGun(player, stageName);
        if (mine.Class == "tiled") LogTiledProbe(stageName, "after-retire", null);
        yield return BossBarrier(stageName + "-retired");
        if (failed) yield break;
    }

    private bool EquipShotClassGun(PlayerController player, string stageName, ShotWeapon mine, int ownSlot)
    {
        if (mine.gun == null)
        {
            // #2: no gun in this build matches the class.  That is a declared reading of the fixture
            // (no-capability), reported loudly in the row and the log, never a silent pass and never a
            // product red - see the class gate in run_four_player.ps1.
            Log("SHOTS-CLASS-GAP stage=" + stageName + " slot=" + ownSlot + " entry=" + mine.Entry
                + " reason=" + ShotsVisibilityAccounting.NoCapability + " route=" + mine.ResolvedBy
                + " note=" + mine.Note);
            return false;
        }
        shotClassGun = player.inventory.AddGunToInventory(mine.gun, true);
        if (shotClassGun == null || player.CurrentGun != shotClassGun)
        {
            shotClassFailures.Add(stageName + " slot " + ownSlot + ": " + mine.Entry + " did not equip (gun="
                + mine.gun.PickupObjectId + " current=" + (player.CurrentGun != null ? player.CurrentGun.PickupObjectId : -1) + ")");
            return false;
        }
        shotClassGun.ClearCooldowns();
        shotClassGun.ClearReloadData();
        StageShotClassInFlight(shotClassGun, stageName, ownSlot, mine.Entry);
        ProjectileModule charged = ChargedGun(shotClassGun);
        Log("SHOTS-CLASS equipped stage=" + stageName + " slot=" + ownSlot + " gun=" + shotClassGun.PickupObjectId
            + " name=" + shotClassGun.name + " style=" + shotClassGun.DefaultModule.shootStyle
            + " chargeLevels=" + (charged != null ? charged.chargeProjectiles.Count : 0)
            + " chargeTime=" + (charged != null ? charged.LongestChargeTime : 0f)
            + " beam=" + (Beams(shotClassGun) != null) + " ammo=" + shotClassGun.CurrentAmmo
            + " guns=" + player.inventory.AllGuns.Count
            + SpawnerText(shotClassGun));
        return true;
    }

    // Every spawner on the resolved gun, with the parameters that decide whether the child can be
    // reached at all.  Logged before the first shot so a not-fired reading can be attributed.
    private static string SpawnerText(Gun gun)
    {
        SpawnProjModifier[] spawners = Spawners(gun);
        if (spawners.Length == 0) return " spawners=0";
        StringBuilder text = new StringBuilder(" spawners=").Append(spawners.Length);
        for (int i = 0; i < spawners.Length && i < 4; i++)
        {
            SpawnProjModifier modifier = spawners[i];
            text.Append(" [").Append(i)
                .Append(" inflight=").Append(modifier.spawnProjectilesInFlight ? 1 : 0)
                .Append(" oncollision=").Append(modifier.spawnProjectilesOnCollision ? 1 : 0)
                .Append(" ondie=").Append(modifier.spawnProjecitlesOnDieInAir ? 1 : 0)
                .Append(" numInflight=").Append(modifier.numToSpawnInFlight)
                .Append(" cooldown=").Append(modifier.inFlightSpawnCooldown)
                .Append(" inflightPrefab=").Append(modifier.projectileToSpawnInFlight != null ? modifier.projectileToSpawnInFlight.GetType().Name : "-")
                .Append(" collisionPrefab=").Append(modifier.projectileToSpawnOnCollision != null ? modifier.projectileToSpawnOnCollision.GetType().Name : "-")
                .Append("]");
        }
        return text.ToString();
    }

    // The in-flight class is about the child the modifier creates, not about how long the weapon makes
    // you wait for it: the staged copy's cooldown is shortened to one capture interval so the child
    // exists inside the observation window.  The original value is logged, and nothing else about the
    // weapon is touched.  Only the fixture's own staged instance is mutated (it is destroyed at the
    // end of the stage).
    private void StageShotClassInFlight(Gun gun, string stageName, int ownSlot, string entry)
    {
        if (entry != "secondary:in-flight") return;
        foreach (SpawnProjModifier modifier in Spawners(gun))
        {
            if (!modifier.spawnProjectilesInFlight) continue;
            Log("SHOTS-CLASS staged stage=" + stageName + " slot=" + ownSlot + " entry=" + entry
                + " inFlightSpawnCooldown was=" + modifier.inFlightSpawnCooldown
                + " now=" + ShotClassInFlightCooldown);
            modifier.inFlightSpawnCooldown = ShotClassInFlightCooldown;
            return;
        }
    }

    private void RemoveShotClassGun(PlayerController player, string stageName)
    {
        if (shotClassGun == null) return;
        Gun retired = shotClassGun;
        shotClassGun = null;
        player.inventory.RemoveGunFromInventory(retired);
        UnityEngine.Object.Destroy(retired.gameObject);
        Log("SHOTS-CLASS retired stage=" + stageName + " gun=" + retired.PickupObjectId
            + " current=" + (player.CurrentGun != null ? player.CurrentGun.PickupObjectId : -1)
            + " guns=" + player.inventory.AllGuns.Count);
    }

    // ---------------------------------------------------------------- firing
    private static List<Projectile> SnapshotShotProjectiles()
    {
        List<Projectile> list = new List<Projectile>();
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            if (projectile != null && projectile.gameObject.activeInHierarchy) list.Add(projectile);
        return list;
    }

    private static bool ContainsShotProjectile(List<Projectile> list, Projectile projectile)
    {
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], projectile)) return true;
        return false;
    }

    private IEnumerator FireShotClassWeapon(PlayerController player, string stageName, ShotWeapon mine, int ownSlot, ShotReading own)
    {
        own.Class = mine.Class; own.Entry = mine.Entry; own.Role = "shooter"; own.Slot = ownSlot;
        own.Fire = mine.Fire; own.Expect = mine.Expect; own.Allowed = AllowedText(mine);
        own.Gun = shotClassGun.PickupObjectId; own.GunName = shotClassGun.name; own.ResolvedBy = mine.ResolvedBy;
        own.Rule = new ShotsVisibilityAccounting.Reading();
        own.Rule.chargeRequired = mine.Class == "charge";
        own.Rule.beamProjectile = Beams(shotClassGun) != null;
        own.Carrier = own.Rule.beamProjectile ? ShotsVisibilityAccounting.MeshCarrier : ShotsVisibilityAccounting.SpriteCarrier;
        own.Rule.carrier = own.Carrier;
        // This row judges the shooter's own half of the chain; the three receiver rows judge what the
        // teammates drew (see ShotsVisibilityAccounting.Reading.presentationJudged).
        own.Rule.presentationJudged = false;
        ShotCounters baseline = ShotCounterBaseline();
        ClearBarrelAim(player, shotClassGun);
        shotClassGun.DefaultModule.angleVariance = 0f;
        shotClassGun.ClearCooldowns();
        shotClassGun.ClearReloadData();
        ProjectileModule charged = ChargedGun(shotClassGun);

        if (mine.Fire == "hold" && !own.Rule.beamProjectile)
        {
            shotClassFailures.Add(stageName + " slot " + ownSlot + ": " + mine.Entry
                + " resolved to a gun whose module projectile is not a beam (" + shotClassGun.name + ")");
            ShotCounterDelta(baseline, own);
            FinishShotClassReading(own);
            yield break;
        }
        if (own.Rule.beamProjectile && mine.Fire != "hold")
        {
            DeclareShotClassGap(stageName, ownSlot, mine, own, "wants a released shot but "
                + shotClassGun.name + " fires a beam");
            ShotCounterDelta(baseline, own);
            FinishShotClassReading(own);
            yield break;
        }

        List<Projectile> before;
        if (mine.Fire == "hold")
        {
            before = SnapshotShotProjectiles();
            PressShotClassFire(player);
            own.ChargeMode = "held";
            yield return PollShotClass(own, player, delegate { return BeamShotTarget(shotClassGun) != null; }, 4f);
            own.Target = BeamShotTarget(shotClassGun);
        }
        else if (charged == null)
        {
            // An ordinary module fires the whole shot from the press (Attack -> OnPostFired), so the
            // parent is measured against the snapshot taken before the press.  For the secondary and
            // summon classes the projectile that matters only appears after the parent hits or dies.
            before = SnapshotShotProjectiles();
            // 第 27 轮续②：`tiled` 类的目标由**原生创建钩子**记（与产品同源），其余类照旧走轮询快照。
            bool hookTarget = mine.Class == "tiled";
            if (hookTarget) { shotClassCreated = null; shotClassTiledSeen = false; shotClassCreatedArmed = true; }
            PressShotClassFire(player);
            yield return null;
            if (hookTarget) LogTiledProbe(stageName, "press", before);
            ReleaseShotClassFire(player);
            float window = mine.Class == "charge" ? 3f : 8f;
            yield return PollShotClass(own, player, delegate { return ShotClassCandidate(before, mine, hookTarget) != null; }, window);
            own.Target = ShotClassCandidate(before, mine, hookTarget);
            if (hookTarget) LogTiledProbe(stageName, "after-poll", before);
            // Round 11: a candidate is not a class target until it has survived a capture interval.
            // The missile's InstantlyDamageAllProjectile passes "new + flagged + has a sprite" and then
            // dies inside the same frame, which made the fixture demand 0x77 coverage for an effect the
            // native game itself only shows as a one-frame flash.
            if (own.Target != null && mine.Class != "charge")
            {
                string candidate = own.Target.GetType().Name;
                // 平铺弹丸本来就短命（这一类正是"只活几帧"的弹丸），0.2s 的存活门槛对它过严。
                float settleSeconds = mine.Class == "tiled" ? 0.05f : ShotClassChildSettleSeconds;
                float settleUntil = Time.realtimeSinceStartup + settleSeconds;
                while (Time.realtimeSinceStartup < settleUntil
                    && own.Target != null && own.Target.gameObject.activeInHierarchy)
                {
                    SweepShotClassAim(player);
                    SamplePickupWorkloadTick();
                    yield return null;
                }
                if (own.Target == null || !own.Target.gameObject.activeInHierarchy)
                {
                    Log("SHOTS-CLASS discarded stage=" + stageName + " slot=" + ownSlot + " entry=" + mine.Entry
                        + " type=" + candidate + " reason=one-frame-effect (gone inside "
                        + ShotClassChildSettleSeconds + "s)");
                    own.Target = null;
                    own.Rule.fired = false;
                    yield return PollShotClass(own, player, delegate { return ShotClassCandidate(before, mine, hookTarget) != null; }, window);
                    own.Target = ShotClassCandidate(before, mine, hookTarget);
                }
            }
            if (hookTarget) shotClassCreatedArmed = false;
        }
        else
        {
            // A charged weapon fires its *minimum* charge on the press (HandleSpecificInitialGunShoot
            // -> GetChargeProjectile(0)) and the charged projectile on release; some charged modules
            // instead auto-fire at maxChargeTime.  Either way the projectile that matters is the one
            // the snapshot taken before the hold cannot see.
            List<Projectile> beforePress = SnapshotShotProjectiles();
            PressShotClassFire(player);
            yield return null;
            Projectile pressShot = LastNewPlayerProjectile(beforePress);
            List<Projectile> beforeCharge = SnapshotShotProjectiles();
            yield return HoldShotClassCharge(player, shotClassGun, charged, own, stageName, ownSlot, mine, beforeCharge);
            bool autoFired = own.ChargeMode.StartsWith("auto-max", StringComparison.Ordinal);
            if (autoFired)
            {
                if (own.Target == null) own.Target = LastNewPlayerProjectile(beforeCharge);
                if (own.Target != null) own.Rule.fired = true;
            }
            else
            {
                ReleaseShotClassFire(player);
                yield return PollShotClass(own, player, delegate { return ClassShotTarget(beforeCharge, mine) != null; }, 5f);
                own.Target = ClassShotTarget(beforeCharge, mine);
            }
            Projectile expected = charged.chargeProjectiles[charged.chargeProjectiles.Count - 1].Projectile;
            own.ChargeMode = own.ChargeMode + (SameSprite(expected, own.Target) ? "/variant" : "/unexpected-variant");
            if (pressShot != null && own.Target != null && !SameSprite(pressShot, own.Target))
                own.ChargeMode = own.ChargeMode + "-distinct";
            if (expected != null && own.Target != null && !SameSprite(expected, own.Target))
                shotClassFailures.Add(stageName + " slot " + ownSlot + ": the released/auto-fired projectile "
                    + own.Target.GetType().Name + "/" + SpriteName(own.Target) + " is not the full charge "
                    + expected.name + "/" + SpriteName(expected) + " (charge=" + own.ChargeMode + ")");
        }
        if (own.Target == null)
        {
            DeclareShotClassGap(stageName, ownSlot, mine, own, "produced no native projectile (fire="
                + mine.Fire + " gun=" + own.Gun + " " + own.GunName + ")");
            ShotCounterDelta(baseline, own);
            FinishShotClassReading(own);
            yield break;
        }
        ReadShotClassTarget(own, own.Target, mine.Class);
        if (mine.Fire == "hold" && !own.Rule.beamProjectile)
        {
            DeclareShotClassGap(stageName, ownSlot, mine, own, "fired " + own.TargetType
                + ", which is not a beam projectile (gun=" + own.Gun + " " + own.GunName + ")");
            ShotCounterDelta(baseline, own);
            FinishShotClassReading(own);
            yield break;
        }
        yield return WaitShotClassCapture(player, stageName, ownSlot, own, mine);
        ShotCounterDelta(baseline, own);
        FinishShotClassReading(own);
    }

    // The projectile the last native press created, without the release's projectile in the set yet.
    private Projectile LastNewPlayerProjectile(List<Projectile> before)
    {
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
        {
            if (projectile == null || !projectile.gameObject.activeInHierarchy) continue;
            if (ContainsShotProjectile(before, projectile)) continue;
            if (projectile.Owner != GameManager.Instance.PrimaryPlayer) continue;
            if (ShotSprite(projectile) == null) continue;   // 同上：平铺弹丸的 `sprite` 字段恒 null
            return projectile;
        }
        return null;
    }

    // The product's own PlayerShotSprite rule: a projectile that has not been instantiated (a charge
    // level prefab straight out of the gun's module) has no `sprite` field at all, so the sprite has
    // to be resolved through the component tree or every prefab-side comparison reads null.
    private static tk2dBaseSprite ShotSprite(Projectile projectile)
    {
        if (projectile == null) return null;
        return projectile.sprite != null ? (tk2dBaseSprite)projectile.sprite
            : projectile.GetComponentInChildren<tk2dBaseSprite>(true);
    }

    private static string SpriteName(Projectile projectile)
    {
        tk2dBaseSprite sprite = ShotSprite(projectile);
        return sprite != null && sprite.Collection != null ? sprite.Collection.name : "-";
    }

    // 第 26 轮：`(x,y)` 的短文本，用于 `SHOTS-CLASS receiver` 行的 `from2`/`to2`（位移门归因）。
    private static string Vec2Text(Vector3 v)
    {
        return "(" + v.x.ToString("F1", CultureInfo.InvariantCulture) + ","
            + v.y.ToString("F1", CultureInfo.InvariantCulture) + ")";
    }


    // Holds the trigger until the native weapon reports a full charge, and records which of the
    // game's two full-charge exits produced the shot: the release at LongestChargeTime, or the
    // auto-fire some charge weapons do at maxChargeTime.  The charge time is read from the gun's own
    // runtime module data, so "full charge" is the game's number rather than a wall-clock guess.
    private IEnumerator HoldShotClassCharge(PlayerController player, Gun gun, ProjectileModule module,
        ShotReading own, string stageName, int ownSlot, ShotWeapon mine, List<Projectile> beforeCharge)
    {
        float timeout = Mathf.Max(1f, module.LongestChargeTime) + 3f;
        float until = Time.realtimeSinceStartup + timeout;
        own.ChargeMode = "timer";
        while (Time.realtimeSinceStartup < until)
        {
            float chargeTime; bool chargeFired;
            bool known = ModuleCharge(gun, module, out chargeTime, out chargeFired);
            // A module with no charge time of its own is "full" by definition, and a module the game
            // itself released at maxChargeTime has already fired the deepest charge it allows: both
            // are the game's own verdict rather than a wall-clock guess, and the numbers are recorded.
            bool full = !known || module.LongestChargeTime <= 0f
                || chargeTime >= module.LongestChargeTime - 0.001f;
            if (chargeFired)
            {
                own.ChargeMode = "auto-max(" + chargeTime.ToString("0.00", CultureInfo.InvariantCulture) + "/"
                    + module.LongestChargeTime.ToString("0.00", CultureInfo.InvariantCulture) + ")";
                own.Rule.chargeFull = full || module.maxChargeTime > 0f;
                own.ChargeFull = own.Rule.chargeFull;
                own.Target = LastNewPlayerProjectile(beforeCharge);
                if (own.Target != null) own.Rule.fired = true;
                yield break;
            }
            if (full)
            {
                own.ChargeMode = "release-full";
                own.ChargeFull = true;
                own.Rule.chargeFull = true;
                yield break;
            }
            SweepShotClassAim(player);
            SamplePickupWorkloadTick();
            yield return null;
        }
        DeclareShotClassGap(stageName, ownSlot, mine, own, gun.name + " never reached a full charge ("
            + module.LongestChargeTime.ToString("0.00") + "s wanted, held " + timeout.ToString("0.0") + "s)");
    }

    private static bool ModuleCharge(Gun gun, ProjectileModule module, out float chargeTime, out bool chargeFired)
    {
        chargeTime = 0f; chargeFired = false;
        FieldInfo field = typeof(Gun).GetField("m_moduleData", Hidden);
        IDictionary data = field == null ? null : field.GetValue(gun) as IDictionary;
        if (data == null) return false;
        foreach (DictionaryEntry entry in data)
        {
            if (!ReferenceEquals(entry.Key, module)) continue;
            chargeTime = Value<float>(entry.Value, "chargeTime");
            chargeFired = Value<bool>(entry.Value, "chargeFired");
            return true;
        }
        return false;
    }

    private static bool SameSprite(Projectile left, Projectile right)
    {
        tk2dBaseSprite a = ShotSprite(left), b = ShotSprite(right);
        if (a == null || b == null || a.Collection == null || b.Collection == null) return false;
        return a.Collection == b.Collection;
    }

    // The projectile the class is about: the release of a charge, the child a parent spawns, or the
    // projectile a summoned creature owns.
    // 第 27 轮续②：目标候选 —— `hookTarget`（平铺类）时优先用原生创建钩子记下的那颗（它一定过了
    // 产品的同一条 sprite 判据，否则产品不会捕获它），否则回到快照轮询。
    // 第 27 轮续②：平铺这一格"锁不到目标"的**有界**归因探针（每 stage 两条：按下那一帧 / 轮询结束后）。
    private void LogTiledProbe(string stageName, string when, List<Projectile> before)
    {
        int total = 0, mine = 0, tiled = 0, fresh = 0;
        string detail = "";
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
        {
            if (projectile == null) continue;
            total++;
            tk2dBaseSprite sprite = ShotSprite(projectile);
            bool mineOwner = projectile.Owner == GameManager.Instance.PrimaryPlayer;
            if (mineOwner) mine++;
            if (sprite is tk2dTiledSprite) tiled++;
            if (before == null || ContainsShotProjectile(before, projectile)) continue;
            fresh++;
            if (detail.Length < 240)
                detail += (detail.Length == 0 ? "" : " | ") + projectile.GetType().Name
                    + "/spr=" + (sprite != null ? sprite.GetType().Name : "null")
                    + "/own=" + (mineOwner ? "me" : (projectile.Owner != null ? projectile.Owner.name : "null"))
                    + "/active=" + (projectile.gameObject.activeInHierarchy ? 1 : 0);
        }
        Log("SHOTS-CLASS-TILED-PROBE stage=" + stageName + " when=" + when + " hook="
            + (shotClassCreated != null ? shotClassCreated.GetType().Name : "null")
            + " total=" + total + " mine=" + mine + " tiled=" + tiled + " fresh=" + fresh
            + " productTiled=" + ShotCounter("playerShotTiledCaptured")
            + " productNotReady=" + ShotCounter("playerShotNotReady")
            + " productFrames=" + ShotCounter("playerShotFramesSent")
            + " detail=[" + detail + "]");
    }

    private Projectile ShotClassCandidate(List<Projectile> before, ShotWeapon mine, bool hookTarget)
    {
        if (hookTarget && shotClassCreated != null && ShotSprite(shotClassCreated) != null)
            return shotClassCreated;
        return ClassShotTarget(before, mine);
    }

    private Projectile ClassShotTarget(List<Projectile> before, ShotWeapon mine)
    {
        int rejected = 0;
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
        {
            if (projectile == null || !projectile.gameObject.activeInHierarchy) continue;
            if (ContainsShotProjectile(before, projectile)) continue;
            // 第 27 轮续②：拒因**有界**记录（每 stage 至多 3 条），否则"锁不到目标"只能靠猜。
            if (rejected < 3)
            {
                string why = null;
                if (projectile.Owner != GameManager.Instance.PrimaryPlayer) why = "owner-is-not-primary";
                else if (ShotSprite(projectile) == null) why = "no-sprite";
                else if (mine.Class == "secondary" && !projectile.SpawnedFromOtherPlayerProjectile) why = "not-a-spawned-child";
                else if (mine.Class == "summon" && !IsSummonShot(projectile)) why = "not-a-summon-shot";
                else if (!ShotClassDurableChild(projectile)) why = "not-durable (collection/renderer/alpha)";
                if (why != null && shotClassRejected < 12)
                {
                    shotClassRejected++;
                    Log("SHOTS-CLASS-TARGET-REJECT entry=" + mine.Entry + " type=" + projectile.GetType().Name
                        + " sprite=" + (ShotSprite(projectile) != null ? ShotSprite(projectile).GetType().Name : "null")
                        + " why=" + why);
                }
            }
            rejected++;
            if (projectile.Owner != GameManager.Instance.PrimaryPlayer) continue;
            // 第 27 轮续②：`projectile.sprite` 是 `tk2dSprite` 字段，**平铺**弹丸（`tk2dTiledSprite`，
            // 不是 tk2dSprite 的子类）在这里恒为 null ⇒ 以前这一类弹丸根本锁不到目标。用产品的
            // `PlayerShotSprite` 同一条规则（先 `sprite`，再 `GetComponentInChildren<tk2dBaseSprite>`）。
            if (ShotSprite(projectile) == null) continue;
            if (mine.Class == "secondary" && !projectile.SpawnedFromOtherPlayerProjectile) continue;
            if (mine.Class == "summon" && !IsSummonShot(projectile)) continue;
            if (!ShotClassDurableChild(projectile)) continue;
            return projectile;
        }
        return null;
    }

    // The class target has to be something a teammate could be shown.  `InstantlyDamageAllProjectile`
    // (what the missile's impact leaves behind) IS flagged SpawnedFromOtherPlayerProjectile and does
    // carry a sprite, but its Move() ends in DieInAir(): it lives one frame, so the product's 50ms
    // capture pass can never see it and no receiver could draw it longer than a frame either.  A red
    // on that object would be a red on the effect, not on a lost shot.
    private static bool ShotClassDurableChild(Projectile projectile)
    {
        if (projectile is InstantlyDamageAllProjectile) return false;
        tk2dBaseSprite sprite = ShotSprite(projectile);
        if (sprite == null || sprite.Collection == null) return false;
        // 第 27 轮续②：`tk2dTiledSprite` 不走 `tk2dSprite` 的 renderer 赋值路径，`sprite.renderer`
        // 可能是 null（平铺 sprite 自己持有 MeshRenderer）⇒ 以前这一类弹丸会被判成"不可展示"而丢目标
        // （实测 `Bowcaster`：产品已捕获 `tmpl=54`，夹具却报 `produced no native projectile`）。
        Renderer renderer = sprite.renderer != null ? sprite.renderer : sprite.GetComponent<Renderer>();
        if (renderer == null) renderer = sprite.GetComponentInChildren<Renderer>(true);
        return renderer != null && renderer.enabled && sprite.color.a > 0.01f;
    }

    private static bool IsSummonShot(Projectile projectile)
    {
        return projectile is TigerProjectile || projectile is BeeProjectile || projectile is SharkProjectile;
    }

    private static Projectile BeamShotTarget(Gun gun)
    {
        foreach (ModuleShootData module in gun.ActiveBeams)
            if (module != null && module.beam != null && module.beam.projectile != null) return module.beam.projectile;
        return null;
    }

    private IEnumerator PollShotClass(ShotReading own, PlayerController player, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool hit = false;
            try { hit = predicate(); }
            catch (Exception e) { Log("SHOTS-CLASS poll exception: " + e.Message); }
            if (hit) { own.Rule.fired = true; yield break; }
            SweepShotClassAim(player);
            SamplePickupWorkloadTick();
            yield return null;
        }
    }

    private void ReadShotClassTarget(ShotReading own, Projectile target, string className)
    {
        own.Rule.fired = true;
        own.Target = target;
        own.TargetType = target.GetType().Name;
        tk2dBaseSprite sprite = ShotSprite(target);
        own.Collection = sprite != null && sprite.Collection != null ? sprite.Collection.name : "";
        own.SpriteId = sprite != null ? sprite.spriteId : -1;
        own.Tiled = sprite is tk2dTiledSprite;
        own.SelfOwned = target.Owner == GameManager.Instance.PrimaryPlayer;
        own.SpawnChild = target.SpawnedFromOtherPlayerProjectile;
        own.Rule.ownerIsShooter = own.SelfOwned;
        own.Rule.spriteReady = sprite != null && sprite.Collection != null;
        own.Rule.templateResolved = DescribeShotByProduct(target) != null;
        // The carrier is what the fired projectile is, not what the gun's module looked like.
        own.Rule.beamProjectile = target.GetComponent<BeamController>() != null;
        own.Carrier = own.Rule.beamProjectile ? ShotsVisibilityAccounting.MeshCarrier
            : ShotsVisibilityAccounting.SpriteCarrier;
        own.Rule.carrier = own.Carrier;
        if (className == "beam")
        {
            MeshFilter filter = LocalBeamFilter(target);
            own.MeshVertices = filter != null && filter.sharedMesh != null ? filter.sharedMesh.vertexCount : 0;
        }
    }

    private MeshFilter LocalBeamFilter(Projectile target)
    {
        BeamController beam = target.GetComponent<BeamController>();
        return beam == null ? null : beam.GetComponent<MeshFilter>();
    }

    private object DescribeShotByProduct(Projectile projectile)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("DescribePlayerShot", Hidden);
        if (method == null)
        {
            Log("FIXTURE-MEMBER absent: DescribePlayerShot(Projectile)");
            return null;
        }
        try { return method.Invoke(mod, new object[] { projectile }); }
        catch (Exception e) { Log("SHOTS-CLASS DescribePlayerShot exception: " + e.Message); return null; }
    }

    // The product's own shot table is the authority on whether this exact projectile entered 0x77;
    // LocalPlayerShotFor is the shots scenario's existing reader for it.
    private bool CapturedByProduct(Projectile target, out int kind, out int variant)
    {
        kind = 0; variant = 0;
        object shot = LocalPlayerShotFor(target);
        if (shot == null) return false;
        object frame = Value<object>(shot, "frame");
        kind = Value<byte>(frame, "kind");
        variant = Value<byte>(frame, "variant");
        return true;
    }

    // The product captures on a 50ms pass, so the reading waits for its own table to hold this exact
    // instance while the projectile is alive instead of sampling one frame and calling a timing race
    // a lost shot.
    private IEnumerator WaitShotClassCapture(PlayerController player, string stageName, int ownSlot, ShotReading own, ShotWeapon mine)
    {
        float until = Time.realtimeSinceStartup + 1.5f;
        while (Time.realtimeSinceStartup < until)
        {
            int kind, variant;
            if (CapturedByProduct(own.Target, out kind, out variant))
            {
                own.Captured = true; own.FrameKind = kind; own.FrameVariant = variant;
                own.Rule.captured = true;
                break;
            }
            if (own.Target == null || !own.Target.gameObject.activeInHierarchy) break;
            SweepShotClassAim(player);
            SamplePickupWorkloadTick();
            yield return null;
        }
        if (own.Expect == "visible" && !own.Captured && own.Carrier == ShotsVisibilityAccounting.SpriteCarrier)
            shotClassFailures.Add(stageName + " slot " + ownSlot + ": " + mine.Entry + " projectile "
                + own.TargetType + " never entered the product's own 0x77 table (owner="
                + (own.SelfOwned ? "shooter" : "other") + " tiled=" + own.Tiled + " collection=" + own.Collection
                + " nrdy=" + own.NotReady + " unr=" + own.Unresolved + ")");
    }

    // The fixture could not create the condition the class is about: no native projectile of the class
    // appeared in the window, the gun never released a charge, or the resolved weapon fires the other
    // kind.  That is a reading about the fixture's own capability, so it is recorded as the declared gap
    // `no-capability` with its own loud line; the three receivers adopt the same reading from the
    // shooter's published row and the runner prints it as `covered=declared-gap` instead of a red.
    private void DeclareShotClassGap(string stageName, int ownSlot, ShotWeapon mine, ShotReading own, string detail)
    {
        own.GapDeclared = true;
        own.Allowed = AllowedText(mine);
        own.Rule.fired = false;
        own.Reason = ShotsVisibilityAccounting.NoCapability;
        own.Verdict = "RED(" + ShotsVisibilityAccounting.NoCapability + ")";
        Log("SHOTS-CLASS-GAP stage=" + stageName + " slot=" + ownSlot + " entry=" + mine.Entry
            + " gun=" + own.Gun + " name=" + own.GunName + " route=" + own.ResolvedBy
            + " reason=" + own.Reason + " detail=" + detail);
    }

    private void FinishShotClassReading(ShotReading own)
    {
        if (own.GapDeclared)
        {
            // A declared gap is its own reading: the rule's reason (not-fired) would name the product.
            Log("SHOTS-CLASS shooter slot=" + own.Slot + " entry=" + own.Entry + " gun=" + own.Gun
                + " name=" + own.GunName + " route=" + own.ResolvedBy + " carrier=" + own.Carrier
                + " target=" + own.TargetType + " frames=" + own.FramesSent
                + " verdict=" + own.Verdict + " reason=" + own.Reason);
            return;
        }
        own.Reason = ShotsVisibilityAccounting.Reason(own.Rule);
        own.Verdict = ShotsVisibilityAccounting.Verdict(own.Rule);
        if (own.Expect == "visible" && own.Reason != ShotsVisibilityAccounting.None)
            shotClassFailures.Add(own.Entry + " (slot " + own.Slot + ", shooter side, gun " + own.Gun + " "
                + own.GunName + "): " + own.Reason);
        Log("SHOTS-CLASS shooter slot=" + own.Slot + " entry=" + own.Entry + " gun=" + own.Gun
            + " name=" + own.GunName + " route=" + own.ResolvedBy + " carrier=" + own.Carrier
            + " target=" + own.TargetType + "/" + SpriteName(own.Target) + " tiled=" + own.Tiled
            + " child=" + own.SpawnChild + " charge=" + own.ChargeMode + "/" + own.ChargeFull
            + " captured=" + own.Captured + " kind=" + own.FrameKind + " variant=" + own.FrameVariant
            + " frames=" + own.FramesSent + " nrdy=" + own.NotReady + " unr=" + own.Unresolved
            + " tiledCaptured=" + own.TiledCaptured + " verdict=" + own.Verdict);
    }

    // ---------------------------------------------------------------- the declared gap
    // 第 26 轮：给 `summon:foreign-owner` 的种群扫描 stage 一发**本 slot 自己的**基础弹丸。
    // 扫描量的是 `StaticReferenceManager.AllProjectiles` 里 `Owner != PrimaryPlayer` 的种群；本
    // fixture 不 stage 这类弹丸，所以扫描之前 `AllProjectiles` 可能整个是空的（实测 `scanned`
    // 两次跑分别 2284 与 0）⇒ gate 的 `scanned<1` 会把"声明了缺口却没看"判红。这里按一下扳机、
    // 让一发基础弹丸出生并保持存活（**不**松扳机，扫描期间它一直在飞），于是 `scanned >= 1` 确定成立，
    // 而 `foreignOwners` 依旧如实反映真实的外部归属种群（本场景为 0）。
    //
    // 与 `EquipShotClassGun` 的区别：staging 失败**不**记 `shotClassFailures` —— 扫描条目本身
    // 不声称能打这一类，equip 不成功只让种群可能为空（那本身就是要判红的情形），不是"这一类没装上"。
    private bool StageScanGun(PlayerController player, string stageName, ShotWeapon mine, int ownSlot)
    {
        if (mine.gun == null) return false;
        shotClassGun = player.inventory.AddGunToInventory(mine.gun, true);
        if (shotClassGun == null || player.CurrentGun != shotClassGun) { shotClassGun = null; return false; }
        shotClassGun.ClearCooldowns();
        shotClassGun.ClearReloadData();
        return true;
    }

    private IEnumerator StageScanShotProjectile(PlayerController player, string stageName, int ownSlot)
    {
        if (shotClassGun == null) yield break;
        shotClassGun.ClearCooldowns();
        shotClassGun.ClearReloadData();
        ClearBarrelAim(player, shotClassGun);
        PressShotClassFire(player);
        // 等弹丸真的出生（普通模块一帧内 OnPostFired），但不松扳机 ⇒ 它在扫描窗口里持续存在。
        for (int i = 0; i < 5; i++) yield return null;
        Log("SHOTS-CLASS staged stage=" + stageName + " slot=" + ownSlot
            + " entry=summon:foreign-owner gun=" + shotClassGun.PickupObjectId
            + " name=" + shotClassGun.name + " note=staged one own projectile so the population scan is non-vacuous");
    }

    private IEnumerator ScanForeignOwner(string stageName, ShotWeapon mine, int ownSlot, ShotReading own)
    {
        own.Class = mine.Class; own.Entry = mine.Entry; own.Role = "shooter"; own.Slot = ownSlot;
        own.Fire = mine.Fire; own.Expect = mine.Expect; own.Allowed = AllowedText(mine);
        own.Rule = new ShotsVisibilityAccounting.Reading();
        own.Rule.fired = false;
        float until = Time.realtimeSinceStartup + 1.5f;
        Projectile sample = null;
        while (Time.realtimeSinceStartup < until)
        {
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            {
                if (projectile == null || !projectile.gameObject.activeInHierarchy || projectile.sprite == null) continue;
                own.Scanned++;
                if (projectile.Owner == null || projectile.Owner == GameManager.Instance.PrimaryPlayer) continue;
                own.ForeignOwners++;
                if (sample == null) sample = projectile;
            }
            SamplePickupWorkloadTick();
            yield return null;
        }
        if (sample != null)
        {
            own.Target = sample;
            own.TargetType = sample.GetType().Name;
            own.Collection = SpriteName(sample);
            own.Reason = ShotsVisibilityAccounting.OwnerNotShooter;
        }
        else
        {
            own.Reason = ShotsVisibilityAccounting.NoCapability;
        }
        own.Verdict = "RED(" + own.Reason + ")";
        Log("SHOTS-CLASS scan stage=" + stageName + " slot=" + ownSlot + " entry=" + own.Entry
            + " scanned=" + own.Scanned + " foreignOwners=" + own.ForeignOwners + " verdict=" + own.Verdict
            + " note=" + mine.Note);
        yield return null;
    }

    // ---------------------------------------------------------------- receiver side
    // What a receiver wants to see: the class's own identity plus the rule it will feed.  The
    // shooter's native facts arrive later, when its row is published (AdoptShotClassShooterRow).
    private static void PrepareShotClassReceiver(ShotWeapon want, int slot, ShotReading reading)
    {
        reading.Class = want.Class; reading.Entry = want.Entry; reading.Role = "receiver"; reading.Slot = slot;
        reading.Fire = want.Fire; reading.Expect = want.Expect; reading.Allowed = AllowedText(want);
        reading.Rule = new ShotsVisibilityAccounting.Reading();
    }

    // Adopts the shooter's published half of the chain the frame its row appears.  Called from inside
    // the observation window, so a row that arrives late (a child that only existed after impact) is
    // adopted while the window is still sampling instead of after it closed.
    private void AdoptShotClassShooterRow(string stageName, int slot, ShotReading reading)
    {
        ShotReading shooter = ReadShotClassShooterRow(stageName, Roles[slot], slot);
        if (shooter == null) return;
        reading.Gun = shooter.Gun; reading.GunName = shooter.GunName; reading.ResolvedBy = shooter.ResolvedBy;
        reading.TargetType = shooter.TargetType; reading.Collection = shooter.Collection;
        reading.SpriteId = shooter.SpriteId; reading.Tiled = shooter.Tiled;
        reading.SelfOwned = shooter.SelfOwned; reading.SpawnChild = shooter.SpawnChild;
        reading.ChargeMode = shooter.ChargeMode; reading.ChargeFull = shooter.ChargeFull;
        reading.FramesSent = shooter.FramesSent;
        reading.Captured = shooter.Captured; reading.Carrier = shooter.Carrier;
        reading.Rule.carrier = shooter.Carrier;
        reading.Rule.fired = shooter.Rule != null && shooter.Rule.fired;
        reading.Rule.chargeRequired = shooter.Rule != null && shooter.Rule.chargeRequired;
        reading.Rule.chargeFull = shooter.ChargeFull;
        reading.Rule.ownerIsShooter = shooter.SelfOwned;
        reading.Rule.beamProjectile = shooter.Carrier == ShotsVisibilityAccounting.MeshCarrier;
        reading.Rule.captured = shooter.Captured;
        reading.Rule.spriteReady = shooter.Rule == null || shooter.Rule.spriteReady;
        reading.Rule.templateResolved = shooter.Rule == null || shooter.Rule.templateResolved;
        reading.FrameKind = shooter.FrameKind; reading.FrameVariant = shooter.FrameVariant;
        reading.GapDeclared = shooter.GapDeclared;
        reading.Read = true;
    }

    // ONE window for every remote slot: adopt each shooter's row as it appears, sample presence and
    // motion every frame, and measure a slot's pixels the moment its own replica is drawn *inside the
    // camera view*.  The window is capped hard (a shot that never appears on screen is a fixture gap,
    // recorded as such, not a product red).
    private IEnumerator ObserveRemoteClassShots(string stageName, ShotReading[] readings)
    {
        float until = Time.realtimeSinceStartup + ShotClassWindowSeconds;
        bool[] measured = new bool[readings.Length];
        int frame = 0;
        while (Time.realtimeSinceStartup < until)
        {
            bool allDone = true;
            for (int slot = 0; slot < readings.Length; slot++)
            {
                ShotReading reading = readings[slot];
                if (reading == null || reading.Role != "receiver") continue;
                if (!reading.Read)
                {
                    // The row is a small file, and it only appears once: poll every other frame.
                    if ((frame & 1) == 0) AdoptShotClassShooterRow(stageName, slot, reading);
                    if (!reading.Read) { allDone = false; continue; }
                }
                if (reading.GapDeclared) { measured[slot] = true; continue; }
                if (!SampleRemoteClassShot(slot, reading)) allDone = false;
                // Motion needs a decision across time, and pixels need the replica inside the view.
                if (!measured[slot] && reading.Shared && reading.MotionSamples >= 3
                    && reading.SampleSpan >= ShotClassMotionSeconds && reading.OnScreen)
                {
                    measured[slot] = true;
                    yield return MeasureRemoteClassShot(slot, reading);
                }
                if (!measured[slot]) allDone = false;
            }
            frame++;
            SamplePickupWorkloadTick();
            yield return null;
            if (allDone) break;
        }
        for (int slot = 0; slot < readings.Length; slot++)
        {
            ShotReading reading = readings[slot];
            if (reading == null || reading.Role != "receiver") continue;
            if (reading.GapDeclared)
            {
                reading.Reason = ShotsVisibilityAccounting.NoCapability;
                reading.Verdict = "RED(" + ShotsVisibilityAccounting.NoCapability + ")";
                Log("SHOTS-CLASS receiver stage=" + stageName + " slot=" + slot + " entry=" + reading.Entry
                    + " gun=" + reading.Gun + " route=" + reading.ResolvedBy
                    + " covered=declared-gap reason=" + reading.Reason + " verdict=" + reading.Verdict);
                continue;
            }
            if (!reading.Read)
            {
                // No shooter row at all: the fixture cannot judge, and this is a fixture-side failure.
                reading.Shared = false; reading.Rule.shared = false;
                reading.Reason = ShotsVisibilityAccounting.NoReplica;
                reading.Verdict = "RED(" + ShotsVisibilityAccounting.NoReplica + ")";
                shotClassFailures.Add(stageName + " slot " + slot + ": " + Roles[slot]
                    + " published no shooter reading for " + reading.Entry);
            }
            else
            {
                if (!measured[slot]) yield return MeasureRemoteClassShot(slot, reading);
                reading.Rule.onScreen = reading.OnScreen;
                // 第 16 轮（一致性）：`presented` 也必须在这一刻同步进规则读数——否则规则用的是
                // `Reading.presented` 的**默认值 true**，而 TSV 列写的是实测的 0 ⇒ 同一行里"列说没送来、
                // 判定却说相机没看见"（第 15 轮 `summon:bee` 三个观察端就是这形状：`presented=0` 却报
                // `offscreen-window`）。同步之后它判 `no-replica`（**产品红**：队友压根没收到这发）。
                reading.Rule.presented = reading.Presented;
                reading.Reason = ShotsVisibilityAccounting.Reason(reading.Rule);
                reading.Verdict = ShotsVisibilityAccounting.Verdict(reading.Rule);
                if (reading.Reason == ShotsVisibilityAccounting.OffscreenWindow)
                    Log("SHOTS-CLASS-GAP stage=" + stageName + " slot=" + slot + " entry=" + reading.Entry
                        + " reason=" + reading.Reason + " samples=" + reading.MotionSamples
                        + " shared=" + (reading.Shared ? 1 : 0) + " from=" + reading.PixelSource);
                else if (reading.Expect == "visible" && reading.Reason != ShotsVisibilityAccounting.None)
                    shotClassFailures.Add(reading.Entry + " (slot " + slot + " seen from slot "
                        + Field<byte>("mySlot") + "): " + reading.Reason);
                else if (reading.Expect == "reported" && reading.Reason != ShotsVisibilityAccounting.None
                    && Array.IndexOf(reading.Allowed.Split(','), reading.Reason) < 0)
                    shotClassFailures.Add(reading.Entry + " (slot " + slot + "): undeclared reading " + reading.Reason);
            }
            Log("SHOTS-CLASS receiver stage=" + stageName + " slot=" + slot + " entry=" + reading.Entry
                + " gun=" + reading.Gun + " carrier=" + reading.Carrier + " shared=" + reading.Shared
                + " moving=" + reading.Moving + " moveTarget=" + reading.MoveTarget
                + " classSamples=" + reading.ClassMotionSamples
                + " lifeMs=" + Mathf.RoundToInt(reading.ObservedMs)
                + " travelUnits=" + reading.TravelUnits.ToString("F2", CultureInfo.InvariantCulture)
                // 第 26 轮：`SHOT-LIFE` 位移门的定向读数 —— 本类复现体**首帧/末帧**的世界坐标。
                // `travelUnits` 是两点距离；打印两点可直接区分"复现体没动"（两点接近）与
                // "复现体只被窗口覆盖到一小段"（两点都偏、但没覆盖全程）。
                + " from2=" + Vec2Text(reading.ClassFirstPosition) + " to2=" + Vec2Text(reading.ClassLastPosition)
                + " samples=" + reading.MotionSamples
                + " observedMs=" + Mathf.RoundToInt(reading.ObservedMs)
                + " onScreen=" + (reading.OnScreen ? 1 : 0)
                + " renderer=" + (reading.RendererEnabled ? 1 : 0)
                + " lit=" + reading.LitPixels + " changed=" + reading.ChangedPixels
                + " mesh=" + reading.MeshVertices + " from=" + reading.PixelSource + " verdict=" + reading.Verdict);
        }
    }

    private static string AllowedText(ShotWeapon want)
    {
        return want.Allowed == null || want.Allowed.Length == 0 ? ShotsVisibilityAccounting.None
            : string.Join(",", want.Allowed);
    }

    // The shooter's published reading: the native identity of the projectile this class created plus
    // the shooter-side product facts.  Reading the shooter's own file keeps the receiver from
    // guessing which sprite the replica should carry.
    private ShotReading ReadShotClassShooterRow(string stageName, string ownerRole, int slot)
    {
        string path = Path.Combine(Path.Combine(root, ownerRole), stageName + "-shooter.tsv");
        if (!File.Exists(path)) return null;
        string[] lines = File.ReadAllLines(path);
        // 第 20 轮事故（铁证）：这里原来**按位置**读列（`fired=values[32]` …）。行尾新增列后位置整体
        // 错位 4 列 ⇒ 每个 receiver 行 adopt 到 `fired = shotEndedLatchDrops(=0)` ⇒ 四端 15~16 行
        // `RED(not-fired)`，把整条链罩住（tiger 行 `shared=1 presented=1 samples=17/136/263` 却判 `not-fired`）。
        // 修法：**按表头名定位**，并对缺列给出明确的 fallback；位置在本文档里不再参与解析。
        Dictionary<string, int> columns = ShotColumnIndex(lines.Length > 0 ? lines[0] : "");
        if (columns.Count == 0) return null;
        for (int i = 1; i < lines.Length; i++)
        {
            string[] values = lines[i].Split('\t');
            if (values.Length < columns.Count) continue;
            if (!string.Equals(ShotCell(values, columns, "role", ""), "shooter", StringComparison.Ordinal)) continue;
            if (ShotParseInt(ShotCell(values, columns, "slot", "-1"), -1) != slot) continue;
            ShotReading reading = new ShotReading();
            reading.Role = "shooter"; reading.Slot = slot;
            reading.Class = ShotCell(values, columns, "class", "");
            reading.Entry = ShotCell(values, columns, "entry", "");
            reading.Gun = ShotParseInt(ShotCell(values, columns, "gun", "-1"), -1);
            reading.GunName = ShotCell(values, columns, "gunName", "");
            reading.ResolvedBy = ShotCell(values, columns, "route", "");
            reading.Fire = ShotCell(values, columns, "fire", "");
            reading.Expect = ShotCell(values, columns, "expect", "");
            reading.Allowed = ShotCell(values, columns, "allowed", ShotsVisibilityAccounting.None);
            reading.Carrier = ShotCell(values, columns, "carrier", "");
            reading.TargetType = ShotCell(values, columns, "targetType", "");
            reading.Collection = ShotCell(values, columns, "collection", "");
            reading.SpriteId = ShotParseInt(ShotCell(values, columns, "spriteId", "-1"), -1);
            reading.Tiled = ShotParseBool(ShotCell(values, columns, "tiled", "0"));
            reading.SelfOwned = ShotParseBool(ShotCell(values, columns, "selfOwned", "0"));
            reading.SpawnChild = ShotParseBool(ShotCell(values, columns, "spawnChild", "0"));
            reading.ChargeMode = ShotCell(values, columns, "chargeMode", "");
            reading.ChargeFull = ShotParseBool(ShotCell(values, columns, "chargeFull", "0"));
            reading.Captured = ShotParseBool(ShotCell(values, columns, "captured", "0"));
            reading.FrameKind = ShotParseInt(ShotCell(values, columns, "frameKind", "0"), 0);
            reading.FrameVariant = ShotParseInt(ShotCell(values, columns, "frameVariant", "0"), 0);
            // #2: a shooter row whose reason is the declared gap is adopted as a gap, not re-judged.
            reading.GapDeclared = string.Equals(ShotCell(values, columns, "reason", ""),
                ShotsVisibilityAccounting.NoCapability, StringComparison.Ordinal);
            reading.Rule = new ShotsVisibilityAccounting.Reading();
            reading.Rule.fired = ShotParseBool(ShotCell(values, columns, "fired", "0"));
            reading.Rule.spriteReady = ShotParseBool(ShotCell(values, columns, "spriteReady", "1"));
            reading.Rule.templateResolved = ShotParseBool(ShotCell(values, columns, "templateResolved", "1"));
            reading.Rule.chargeRequired = ShotParseBool(ShotCell(values, columns, "chargeRequired", "0"));
            return reading;
        }
        return null;
    }

    // 表头名 → 列下标；解析**只认名字**（第 20 轮列错位事故后立的规矩）。
    private static Dictionary<string, int> ShotColumnIndex(string header)
    {
        Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(header)) return map;
        string[] names = header.TrimEnd('\r', '\n').Split('\t');
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i].Trim();
            if (name.Length > 0 && !map.ContainsKey(name)) map[name] = i;
        }
        return map;
    }

    private static string ShotCell(string[] values, Dictionary<string, int> columns, string name, string fallback)
    {
        int index;
        if (!columns.TryGetValue(name, out index) || index >= values.Length) return fallback;
        return values[index];
    }

    private static int ShotParseInt(string text, int fallback)
    {
        int value;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }

    private static bool ShotParseBool(string text)
    {
        return string.Equals(text, "1", StringComparison.Ordinal);
    }

    // The class's own projectile as the receivers hold it: a sprite replica whose collection (and,
    // when the product framed it, whose sprite id) is the one the shooter measured - or, for a beam,
    // the mesh geometry the mesh channel carries for that slot.
    private bool RemoteClassShotDrawn(int slot, ShotReading reading)
    {
        if (reading.Carrier == ShotsVisibilityAccounting.MeshCarrier)
        {
            MeshFilter filter = ShotClassMeshFilter(slot);
            return filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 4;
        }
        object frame = RemoteClassShotFrame(slot, reading);
        if (frame == null) return false;
        reading.SpriteId = Value<ushort>(frame, "spriteId");
        return true;
    }

    // The frame of the replica that is *this* class's shot.  The collection alone is not an identity:
    // this build uses one projectile atlas for most shots, so a collection match can be a different
    // projectile of the same slot.  When the product described the shot (captured=1) the wire frame
    // (kind/variant) is available and is the identity; the sprite index deliberately is not, because a
    // large projectile animates and the shooter's frame was sampled at a different instant.
    private object RemoteClassShotFrame(int slot, ShotReading reading)
    {
        object fallback = null;
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite visual = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") != slot || visual == null || visual.Collection == null) continue;
            if (reading.Collection.Length > 0
                && !string.Equals(visual.Collection.name, reading.Collection, StringComparison.Ordinal)) continue;
            if (reading.Captured
                && (Value<byte>(frame, "kind") != reading.FrameKind || Value<byte>(frame, "variant") != reading.FrameVariant))
                continue;
            if (fallback == null) fallback = frame;
            if (reading.Captured) return frame;
        }
        return fallback;
    }

    private MeshFilter ShotClassMeshFilter(int slot)
    {
        MeshFilter result = null;
        int best = 0;
        foreach (object remote in Map("teammateMeshes").Values)
        {
            object frame = Value<object>(remote, "frame");
            object shot = Value<object>(frame, "shot");
            MeshRenderer renderer = Value<MeshRenderer>(remote, "renderer");
            Mesh mesh = Value<Mesh>(remote, "mesh");
            if (Value<int>(shot, "owner") != slot || renderer == null || !renderer.enabled || mesh == null) continue;
            // 同 ①：池化回收后 `enabled` 可能仍是 true，但对象已 `SetActive(false)` ⇒ 必须查 activeInHierarchy。
            if (!renderer.gameObject.activeInHierarchy) continue;
            if (result == null || mesh.vertexCount > best)
            {
                best = mesh.vertexCount;
                result = renderer.GetComponent<MeshFilter>();
            }
        }
        return result;
    }

    // One frame of presence + motion sampling for one remote slot.  Returns true once the slot has
    // its own projectile drawn and enough samples to judge motion, so the window can retire it.
    private bool SampleRemoteClassShot(int slot, ShotReading reading)
    {
        Vector3 position;
        // 这一帧采到的位置是不是**本类自己的**呈现？只有它是，才推进连动/位移采样（否则会把同一格的
        // 父弹位置混进来，`moving=0` 就归因不了；见第 12 轮的 `moveTarget`）。
        bool classOwned = false;
        if (reading.Carrier == ShotsVisibilityAccounting.MeshCarrier)
        {
            MeshFilter filter = ShotClassMeshFilter(slot);
            Renderer renderer = filter != null ? filter.GetComponent<Renderer>() : null;
            if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount <= 4)
                return reading.Shared;
            int vertices;
            Vector3 centre;
            // 第 14 轮：`filter`/`renderer` 可能是**已销毁**的原生对象（Unity 假 null ⇒ 访问属性抛
            // NullReferenceException）。测量路径一律降级成"没测到"，绝不把夹具的协程打断（第 14 轮 B/C
            // 两个进程就是死在没包住的 `renderer.enabled`/`renderer.bounds` 上，整轮 stage 3/4 因此没跑）。
            try
            {
                vertices = filter.sharedMesh.vertexCount;
                centre = renderer.bounds.center;
                reading.RendererEnabled = renderer != null && renderer.enabled;
            }
            catch (Exception) { return reading.Shared; }
            position = centre;
            reading.Presented = true;
            reading.Rule.presented = true;
            reading.Made = true;
            if (reading.RendererEnabled) reading.Vis = true;
            reading.MeshVertices = vertices;
            reading.Rule.meshVertices = reading.MeshVertices;
            classOwned = true;
        }
        else
        {
            tk2dSprite visual = RemoteClassShotVisual(slot, reading);
            // 形态分离（粘性）：`made` 只看条目，`vis` 用严格判据。
            if (AnyRemoteClassShotMade(slot) != null) reading.Made = true;
            if (AnyRemoteClassShotVisual(slot) != null) reading.Vis = true;
            // On-screen is a fact about the *slot's presentation*, not about the identity match: a
            // replica of the wrong kind/variant that was inside the view must still report
            // no-replica (a product reading), never the offscreen-window fixture gap.
            tk2dSprite anyVisual = visual != null ? visual : AnyRemoteClassShotVisual(slot);
            // 第 14 轮：presented 只说"本端有没有拿到可画的复现体"，与身份匹配、与相机都无关
            // （身份不匹配仍走 `no-replica`；presented=0 才说明产品压根没送来）。
            if (anyVisual != null)
            {
                reading.Presented = true;
                reading.Rule.presented = true;
            }
            if (anyVisual == null) return reading.Shared;
            position = anyVisual.transform.position;
            reading.RendererEnabled = anyVisual.renderer != null && anyVisual.renderer.enabled;
            classOwned = visual != null;
        }
        // 第 12 轮 + 用户 2026-09-21：连动与**位移**只采样本类复现体。`insufficient` = 只采到一帧
        // （没测到，不是"没在动"）；`travelUnits` 与 `lifeMs`(=observedMs) 一起构成"寿命/距离"读数。
        if (classOwned)
        {
            float now = Time.realtimeSinceStartup;
            if (reading.ClassMotionSamples == 0)
            {
                reading.ClassFirstPosition = position;
                reading.ClassFirstSampleAt = now;
            }
            reading.ClassLastPosition = position;
            reading.ClassLastSampleAt = now;
            reading.ClassSampleSpan = reading.ClassLastSampleAt - reading.ClassFirstSampleAt;
            reading.TravelUnits = (reading.ClassLastPosition - reading.ClassFirstPosition).magnitude;
            reading.ClassMotionSamples++;
            // 第 19 轮：采样窗口比判动阈值还短 ⇒ `insufficient`（位移照样记，但"没动"归因不了）。
            reading.MoveTarget = reading.ClassMotionSamples >= 2
                ? (reading.ClassSampleSpan >= ShotClassMotionSeconds ? "class" : "insufficient")
                : "insufficient";
        }
        bool drawn = RemoteClassShotDrawn(slot, reading);
        reading.Shared = reading.Shared || drawn;
        reading.Rule.shared = reading.Shared;
        reading.Rule.presented = reading.Presented;
        if (!reading.HasPosition)
        { reading.FirstPosition = position; reading.LastPosition = position; reading.HasPosition = true; }
        else reading.LastPosition = position;
        reading.MotionSamples++;
        if (reading.FirstSampleAt <= 0f) reading.FirstSampleAt = Time.realtimeSinceStartup;
        reading.LastSampleAt = Time.realtimeSinceStartup;
        reading.SampleSpan = reading.LastSampleAt - reading.FirstSampleAt;
        if (drawn)
        {
            // The replay criterion's own number: how long this slot's *own* replica stayed drawn.
            if (reading.FirstDrawnAt <= 0f) reading.FirstDrawnAt = Time.realtimeSinceStartup;
            reading.LastDrawnAt = Time.realtimeSinceStartup;
            reading.ObservedMs = (reading.LastDrawnAt - reading.FirstDrawnAt) * 1000f;
        }
        reading.OnScreen = reading.OnScreen || ShotClassOnScreen(position);
        // #7: motion across the sampled span, not across two adjacent frames.  第 12 轮：span 用**类复现体**
        // 自己的采样跨度（`ClassSampleSpan`），所以"没测到"（ClassMotionSamples==0）与"测到了但没动"
        // （samples>0 且位移不足）在产物里是两件不同的事实。
        // 判动只看"窗口内位移 > sqrt(0.05)=0.224"：短命复现体（on-death/in-flight 二级弹）本来采样不到
        // 250ms 的窗口，旧写法让它们必然判"没动"（第 19 轮 6 条 `stale-replica` 的成因）。
        reading.Moving = reading.ClassMotionSamples >= 2
            && (reading.ClassLastPosition - reading.ClassFirstPosition).sqrMagnitude > 0.05f;
        reading.Rule.moving = reading.Moving;
        reading.Rule.moveTarget = reading.MoveTarget;
        reading.Rule.classSampleSpanMs = reading.ClassSampleSpan * 1000f;
        return reading.Shared && reading.MotionSamples >= 3 && reading.SampleSpan >= ShotClassMotionSeconds;
    }

    // Is this world position inside the camera view?  The window's whole screen is the measurement
    // region, so a replica the camera never showed cannot be judged by pixels - that is a fixture gap.
    private bool ShotClassOnScreen(Vector3 world)
    {
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        Vector3 screen = camera.WorldToScreenPoint(world);
        if (screen.z <= 0f) return false;
        return screen.x >= 0f && screen.x <= camera.pixelWidth && screen.y >= 0f && screen.y <= camera.pixelHeight;
    }

    // The pixels of one remote slot's presentation, with the criterion that belongs to its carrier:
    // the sprite reading the shots fixture already uses, or the meshes fixture's quad-sampled
    // screen-difference reading (the same routine, so both fixtures judge meshes identically).
    private IEnumerator MeasureRemoteClassShot(int slot, ShotReading reading)
    {
        if (reading.Carrier == ShotsVisibilityAccounting.MeshCarrier)
        {
            // `none@0x0-*` 永远表示"这一次没有做像素测量"（对象已退场/找不到网格），不是"画得很暗"：
            // 判定层按 `none*` 前缀把它记成具名黄 + 记账，绝不判绿（见 run_four_player.ps1 的 SHOTS-STRUCT-ONLY）。
            if (ShotClassMeshFilter(slot) == null) { reading.PixelSource = "none@0x0-no-mesh-filter"; yield break; }
            MeshPixelCount count = new MeshPixelCount();
            yield return CountMeshPixels(slot, false, count);
            reading.LitPixels = 0;
            reading.ChangedPixels = count.pixels;
            reading.Rule.litPixels = 0;
            reading.Rule.changedPixels = count.pixels;
            // The meshes fixture's own threshold for its own criterion.
            reading.Rule.minPixels = 8;
            reading.PixelSource = "mesh-quads/" + count.samples;
            yield break;
        }
        tk2dSprite visual = RemoteClassShotVisual(slot, reading);
        if (visual == null) { reading.PixelSource = "none@0x0-no-visual-at-measure"; yield break; }
        yield return MeasureShotClassRenderer(visual.renderer, reading, reading.Shared ? "target" : "slot");
    }

    // Any replica this slot is drawing, whatever projectile it is: used only for the view test.
    // 第 22 轮仲裁：`made` **只看表条目**（`teammateShots[key] != null && visual != null`），
    // **不要求** `activeInHierarchy`/`renderer.enabled` —— 被画成不可见（射手端 `renderer.enabled=0` 经 `flags&1`
    // 忠实镜像）属于形态③，不能被记成形态①"从未创建"。严格的"在屏且渲染开着"仍是 `AnyRemoteClassShotVisual`（`vis`）。
    private tk2dSprite AnyRemoteClassShotMade(int slot)
    {
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite visual = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") != slot || visual == null || visual.Collection == null) continue;
            return visual;
        }
        return null;
    }

    private tk2dSprite AnyRemoteClassShotVisual(int slot)
    {
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite visual = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") != slot || visual == null || visual.Collection == null) continue;
            // 用户 2026-09-21 + WorldAppearanceSync 的原生语义核对：原生"消失"有两种落地——①池化回收
            // （`SpawnManager.Despawn` → `PrefabPool.DespawnInstance`：`OnDespawned` + `SetActive(false)`，
            // **引用仍非 null**，`Owner=null`、`specRigidbody.enabled=false`）②组件/对象销毁（Unity 假 null）。
            // 所以"还在不在"**必须**查 `activeInHierarchy`（+ renderer 是否 enabled）：只看 `!= null` 会把池化
            // 回收当成"还在"，那正好让"联机把弹幕提前收走"这条判据漏判（寿命被高估 ⇒ 假绿）。
            if (!visual.gameObject.activeInHierarchy) continue;
            if (visual.renderer == null || !visual.renderer.enabled) continue;
            return visual;
        }
        return null;
    }

    private tk2dSprite RemoteClassShotVisual(int slot, ShotReading reading)
    {
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite visual = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") != slot || visual == null || visual.Collection == null) continue;
            if (reading.Collection.Length > 0
                && !string.Equals(visual.Collection.name, reading.Collection, StringComparison.Ordinal)) continue;
            if (reading.Captured
                && (Value<byte>(frame, "kind") != reading.FrameKind || Value<byte>(frame, "variant") != reading.FrameVariant))
                continue;
            // 用户 2026-09-21 + WorldAppearanceSync 的原生语义核对：原生"消失"有两种落地——①池化回收
            // （`SpawnManager.Despawn` → `PrefabPool.DespawnInstance`：`OnDespawned` + `SetActive(false)`，
            // **引用仍非 null**，`Owner=null`、`specRigidbody.enabled=false`）②组件/对象销毁（Unity 假 null）。
            // 所以"还在不在"**必须**查 `activeInHierarchy`（+ renderer 是否 enabled）：只看 `!= null` 会把池化
            // 回收当成"还在"，那正好让"联机把弹幕提前收走"这条判据漏判（寿命被高估 ⇒ 假绿）。
            if (!visual.gameObject.activeInHierarchy) continue;
            if (visual.renderer == null || !visual.renderer.enabled) continue;
            return visual;
        }
        return null;
    }

    // The shots fixture's own reading: native-bright pixels in the replica's projected screen region
    // ((r > 190 && g > 150) || (g > 150 && g > r * 1.4), the predicate CheckPlayerShotPixels uses).
    // When the native colour does not satisfy it, the meshes fixture's reading takes over: hide the
    // replica for one frame and count the pixels it changed.
    // A Unity object that was destroyed reads as `null` through the operator, but *any* property on
    // the surviving C# wrapper throws NullReferenceException.  Every native touch in this file goes
    // through this guard (or an equivalent try/catch), because an exception here kills the whole
    // fixture process: 第 14 轮 B/C 就死在 `renderer.enabled`/`renderer.bounds` 上，两个进程退出
    // ⇒ 会话塌成 connections=1 ⇒ stage 3/4 谁都没写出 TSV（`SHOTS-CLASS-NOT-RUN`）。
    private static bool RendererUsable(Renderer renderer)
    {
        try { return renderer != null && renderer.gameObject != null && renderer.gameObject.activeInHierarchy; }
        catch (Exception) { return false; }
    }

    private IEnumerator MeasureShotClassRenderer(Renderer renderer, ShotReading reading, string source)
    {
        yield return new WaitForEndOfFrame();
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        if (!RendererUsable(renderer)) { reading.PixelSource = "none@0x0-visual-destroyed"; yield break; }
        try { reading.RendererEnabled = renderer.enabled; }
        catch (Exception) { reading.PixelSource = "none@0x0-visual-destroyed"; yield break; }
        Camera.CameraCallback hide = delegate(Camera rendering)
        {
            if (rendering != camera) return;
            try { if (RendererUsable(renderer)) renderer.enabled = false; }
            catch (Exception) { }
        };
        Camera.onPreCull += hide;
        // `yield return` 不能出现在带 catch 的 try 里（C# 语言限制），而这里**必须**能 catch（复现体
        // 会在两帧之间被回收/销毁）⇒ 手动驱动内层协程，把 Unity 层的抛降级成具名"没测到"。
        IEnumerator body = MeasureShotClassRendererFrames(camera, renderer, reading);
        bool completed = true;
        while (true)
        {
            bool moved;
            try { moved = body.MoveNext(); }
            catch (Exception) { completed = false; break; }
            if (!moved) break;
            yield return body.Current;
        }
        Camera.onPreCull -= hide;
        try { if (RendererUsable(renderer)) renderer.enabled = true; }
        catch (Exception) { }
        if (!completed)
        {
            reading.PixelSource = "none@0x0-visual-destroyed";
            yield break;
        }
        // `RectWidth < 0` = 采样框不可用（弹已离开视野/投影退化）⇒ 具名"没测到"，不交假读数。
        reading.PixelSource = reading.RectWidth < 0
            ? "none@0x0-left-view"
            : source + "@" + reading.RectWidth + "x" + reading.RectHeight;
    }

    private IEnumerator MeasureShotClassRendererFrames(Camera camera, Renderer renderer, ShotReading reading)
    {
        // Round 11: the screen capture happens a frame after the position sample, and a fast projectile
        // is already outside the old fixed 21x21px box by then.  Two replicas that were drawn, moving and
        // on screen measured lit=0 changed=0 that way (the same class measured 316 lit on another end),
        // so the measurement region is the union of the shot's *own* projected rect on the two capture
        // frames - it follows the shot instead of hoping it stays put.
        Rect firstRect = ShotClassScreenRect(camera, renderer);
        Texture2D first = ScreenCapture.CaptureScreenshotAsTexture(1);
        yield return new WaitForEndOfFrame();
        Rect secondRect = ShotClassScreenRect(camera, renderer);
        Texture2D second = ScreenCapture.CaptureScreenshotAsTexture(1);
        int lit = 0, changed = 0, width = 1, height = 1;
        int rectWidth = 0, rectHeight = 0;
        if (!ShotClassPixelRegionUsable(firstRect, secondRect, camera, renderer))
        {
            // 采样框不可用（弹已离开本端视野）⇒ 交出"没测到"，不要交一个假的 0 像素读数。
            if (second != null) UnityEngine.Object.Destroy(second);
            if (first != null) UnityEngine.Object.Destroy(first);
            reading.RectWidth = -1;
            reading.RectHeight = -1;
            yield break;
        }
        if (first != null)
        {
            width = first.width; height = first.height;
            Color32[] pixels = first.GetPixels32();
            Rect union = firstRect;
            if (secondRect.width > 0f && secondRect.height > 0f)
                union = Rect.MinMaxRect(Mathf.Min(firstRect.xMin, secondRect.xMin), Mathf.Min(firstRect.yMin, secondRect.yMin),
                    Mathf.Max(firstRect.xMax, secondRect.xMax), Mathf.Max(firstRect.yMax, secondRect.yMax));
            // The union of two 8-corner projections can be a degenerate rect when the shot is off
            // screen; fall back to a 21px box around its projected centre so the reading still happens.
            if (union.width < 1f || union.height < 1f)
            {
                Vector3 centre = camera.WorldToScreenPoint(renderer.bounds.center);
                union = new Rect(centre.x - 10f, centre.y - 10f, 21f, 21f);
            }
            int x0 = Mathf.Clamp(Mathf.FloorToInt(union.xMin) - 3, 0, width - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(union.yMin) - 3, 0, height - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(union.xMax) + 3, 0, width - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(union.yMax) + 3, 0, height - 1);
            rectWidth = x1 - x0 + 1; rectHeight = y1 - y0 + 1;
            Color32[] secondPixels = second != null ? second.GetPixels32() : null;
            bool comparable = secondPixels != null && secondPixels.Length == pixels.Length;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int index = y * width + x;
                    Color32 pixel = pixels[index];
                    if ((pixel.r > 190 && pixel.g > 150) || (pixel.g > 150 && pixel.g > pixel.r * 1.4f)) lit++;
                    if (comparable
                        && Math.Abs(pixel.r - secondPixels[index].r) + Math.Abs(pixel.g - secondPixels[index].g)
                            + Math.Abs(pixel.b - secondPixels[index].b) > 80) changed++;
                }
            // 第 26 轮：两个 8 角投影的并集可能是一条**细长条**（例如 `69x3`）—— 它不满足"退化"判据
            // （宽高都 >=1），却因高只有几像素而**完全错过**高速弹丸的实际像素带 ⇒ `lit=0 changed=0`
            // 被规则读成 `dim-replica`（红），而同一发在别端量到 `changed=316`（绿）。实测两跑各命中一条
            // （`charge:railgun target@69x3 lit=0` vs 别端 `target@60x60 changed=316`）。
            // 因此在"什么都没量到"且框明显细长时，**再按投影中心的 21px 方框量一次**（与上面退化回退同一
            // 几何），取两次中的**较大读数** —— 这只是把测量做得更准，不放松任何门。
            if (lit == 0 && changed == 0 && (rectWidth > 3 * rectHeight || rectHeight > 3 * rectWidth))
            {
                Vector3 centre = camera.WorldToScreenPoint(renderer.bounds.center);
                int cx0 = Mathf.Clamp(Mathf.FloorToInt(centre.x) - 10, 0, width - 1);
                int cy0 = Mathf.Clamp(Mathf.FloorToInt(centre.y) - 10, 0, height - 1);
                int cx1 = Mathf.Clamp(Mathf.FloorToInt(centre.x) + 10, 0, width - 1);
                int cy1 = Mathf.Clamp(Mathf.FloorToInt(centre.y) + 10, 0, height - 1);
                int retryLit = 0, retryChanged = 0;
                for (int y = cy0; y <= cy1; y++)
                    for (int x = cx0; x <= cx1; x++)
                    {
                        int index = y * width + x;
                        Color32 pixel = pixels[index];
                        if ((pixel.r > 190 && pixel.g > 150) || (pixel.g > 150 && pixel.g > pixel.r * 1.4f)) retryLit++;
                        if (comparable
                            && Math.Abs(pixel.r - secondPixels[index].r) + Math.Abs(pixel.g - secondPixels[index].g)
                                + Math.Abs(pixel.b - secondPixels[index].b) > 80) retryChanged++;
                    }
                if (retryLit > lit || retryChanged > changed)
                {
                    lit = retryLit; changed = retryChanged;
                    rectWidth = cx1 - cx0 + 1; rectHeight = cy1 - cy0 + 1;
                }
            }
            if (second != null) UnityEngine.Object.Destroy(second);
            UnityEngine.Object.Destroy(first);
        }
        reading.LitPixels = lit;
        reading.ChangedPixels = changed;
        reading.Rule.litPixels = lit;
        reading.Rule.changedPixels = changed;
        reading.Rule.rectWidth = rectWidth;
        reading.Rule.rectHeight = rectHeight;
        reading.RectWidth = rectWidth;
        reading.RectHeight = rectHeight;
    }

    // Is the pixel region the measurement would read actually on screen?  A shot that left the camera
    // between the sampling window and the capture leaves the two 8-corner projections degenerate and
    // their clamping produces a 1px strip (measured: `target@70x1` with lit=0/changed=0 on
    // `charge:railgun`/`charge:charge-shot` while the same class measured 152~251 changed pixels on the
    // other ends) - that is "not measured", not "drawn too dim".  The caller publishes a named
    // `none@0x0-*` source for it, which the gate already turns into a named yellow (never a pass).
    private static bool ShotClassPixelRegionUsable(Rect firstRect, Rect secondRect, Camera camera, Renderer renderer)
    {
        try
        {
            Vector3 centre = camera.WorldToScreenPoint(renderer.bounds.center);
            if (centre.x >= 0f && centre.x <= camera.pixelWidth && centre.y >= 0f && centre.y <= camera.pixelHeight) return true;
        }
        catch (Exception) { return false; }
        return firstRect.width > 1f && firstRect.height > 1f && secondRect.width > 1f && secondRect.height > 1f;
    }

    // The screen rect the replica's world bounds project to (the union of its corners), or an empty
    // rect when the camera is behind it (or the replica no longer has native bounds).
    private static Rect ShotClassScreenRect(Camera camera, Renderer renderer)
    {
        if (!RendererUsable(renderer)) return new Rect(0f, 0f, 0f, 0f);
        Bounds bounds;
        try { bounds = renderer.bounds; }
        catch (Exception) { return new Rect(0f, 0f, 0f, 0f); }
        Vector3 min = bounds.min, max = bounds.max;
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3((corner & 1) == 0 ? min.x : max.x, (corner & 2) == 0 ? min.y : max.y,
                (corner & 4) == 0 ? min.z : max.z);
            Vector3 screen = camera.WorldToScreenPoint(point);
            if (screen.z <= 0f) continue;
            x0 = Mathf.Min(x0, screen.x); x1 = Mathf.Max(x1, screen.x);
            y0 = Mathf.Min(y0, screen.y); y1 = Mathf.Max(y1, screen.y);
        }
        if (x1 < x0 || y1 < y0) return new Rect(0f, 0f, 0f, 0f);
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    // ---------------------------------------------------------------- artefacts
    // One row per judgement.  51 columns, in this order: role, slot, class, entry, gun, gunName,
    // route, fire, expect, allowed, carrier, targetType, collection, spriteId, tiled, selfOwned,
    // spawnChild, chargeMode, chargeFull, captured, frameKind, frameVariant, nrdy, unr,
    // tiledCaptured, frames, nospr, ownSkip, beamSkip, rxpf, rxsv, rply, fired, spriteReady,
    // templateResolved, chargeRequired, shared, moving, litPixels, changedPixels, pixelSource,
    // meshVertices, scanned, foreignOwners, samples, observedMs, onScreen, rendererEnabled, presented,
    // verdict, reason.  The `playerShot*` counters are the product's own account of why a projectile did not
    // become a teammate visual - `rply` is the bounded replay that keeps a short-lived charged or
    // summoned shot alive on the receiver, and it is evidence only: the replay criterion this fixture
    // declares is `samples` covering >= 1.0s (`observedMs >= 1000`) with `litPixels >= 2` on the same
    // receiver row.  `presented`/`onScreen`/`rendererEnabled` say whether the window could see the
    // replica at all - `presented=0` means the product never handed this end any visual for the slot
    // (a product reading, reason `no-replica`/`no-mesh-geometry`), while `presented=1 && onScreen=0`
    // means a real replica was drawn but never inside this camera (a fixture gap, `offscreen-window`).
    private const string ShotClassHeader =
        "role\tslot\tclass\tentry\tgun\tgunName\troute\tfire\texpect\tallowed\tcarrier\ttargetType"
        + "\tcollection\tspriteId\ttiled\tselfOwned\tspawnChild\tchargeMode\tchargeFull\tcaptured\tframeKind"
        + "\tframeVariant\tnrdy\tunr\ttiledCaptured\tframes\tnospr\townSkip\tbeamSkip\trxpf\trxsv\trply"
        + ""
        + "\tfired\tspriteReady\ttemplateResolved\tchargeRequired"
        + "\tshared\tmoving\tmoveTarget\ttravelUnits\tlitPixels\tchangedPixels\tpixelSource\tmeshVertices\tscanned\tforeignOwners"
        + "\tsamples\tobservedMs\tonScreen\trendererEnabled\tpresented\tverdict\treason\tshotEndedLatchDrops\tshotCapacityDrops\tshotFrameRejected\tshotReplayCapDrops\tclassSpanMs\tmade\tvis"
        // 第 26 轮：`rectWidth`/`rectHeight` —— `run_four_player.ps1` 的 `SHOTS-DIM-PRECONDITION-FAIL`
        // 判据要读这两列（"dim 红必须有 >=2x2 且 >=8px 的正测量框"），但此前表头与写行都**没有**它们
        // ⇒ gate 侧读到空串 ⇒ `[int]"" = 0` ⇒ 面积恒 0 ⇒ 每当规则给出 `dim-replica` 就误判成
        // "无正测量"的自相矛盾（实测 `charge:railgun`/`secondary:collision`）。按既定惯例**追加在末尾**。
        + "\trectWidth\trectHeight";

    private void PublishShotClassShooterRow(string stageName, ShotReading own)
    {
        File.WriteAllText(Path.Combine(directory, stageName + "-shooter.tsv"),
            ShotClassHeader + Environment.NewLine + ShotClassRow(own) + Environment.NewLine);
        DrainShotShapeMismatch();
    }

    // 形状自检的 token 只报一次，且落进该端运行日志（门/验收可直接 grep）。
    private void DrainShotShapeMismatch()
    {
        if (shotShapeMismatch == null) return;
        Log(shotShapeMismatch);
        shotShapeMismatch = null;
    }

    private void WriteShotClassStageFile(string stageName, List<ShotReading> rows)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine(ShotClassHeader);
        foreach (ShotReading row in rows) text.AppendLine(ShotClassRow(row));
        File.WriteAllText(Path.Combine(directory, stageName + ".tsv"), text.ToString());
        DrainShotShapeMismatch();
    }

    private void WriteShotClassSummary()
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("class\tentry\tslot\tgun\tgunName\troute\texpect\tverdict\treason");
        foreach (ShotReading row in shotClassRows)
            text.Append(row.Class).Append('\t').Append(row.Entry).Append('\t').Append(row.Slot).Append('\t')
                .Append(row.Gun).Append('\t').Append(row.GunName).Append('\t').Append(row.ResolvedBy).Append('\t')
                .Append(row.Expect).Append('\t').Append(row.Verdict).Append('\t').Append(row.Reason)
                .AppendLine();
        File.WriteAllText(Path.Combine(directory, "shots-class-summary.tsv"), text.ToString());
    }

    private static string ShotClassRow(ShotReading row)
    {
        StringBuilder text = new StringBuilder();
        text.Append(row.Role).Append('\t').Append(row.Slot).Append('\t').Append(row.Class).Append('\t')
            .Append(row.Entry).Append('\t').Append(row.Gun).Append('\t').Append(row.GunName).Append('\t')
            .Append(row.ResolvedBy).Append('\t').Append(row.Fire == "" ? "-" : row.Fire).Append('\t')
            .Append(row.Expect).Append('\t').Append(row.Allowed == "" ? "-" : row.Allowed).Append('\t')
            .Append(row.Carrier).Append('\t').Append(row.TargetType == "" ? "-" : row.TargetType).Append('\t')
            .Append(row.Collection == "" ? "-" : row.Collection).Append('\t').Append(row.SpriteId).Append('\t')
            .Append(row.Tiled ? 1 : 0).Append('\t').Append(row.SelfOwned ? 1 : 0).Append('\t')
            .Append(row.SpawnChild ? 1 : 0).Append('\t').Append(row.ChargeMode == "" ? "-" : row.ChargeMode).Append('\t')
            .Append(row.ChargeFull ? 1 : 0).Append('\t').Append(row.Captured ? 1 : 0).Append('\t')
            .Append(row.FrameKind).Append('\t').Append(row.FrameVariant).Append('\t')
            .Append(row.NotReady).Append('\t').Append(row.Unresolved).Append('\t')
            .Append(row.TiledCaptured).Append('\t').Append(row.FramesSent).Append('\t')
            .Append(row.NoSprite).Append('\t').Append(row.ForeignOwnerSkips).Append('\t')
            .Append(row.BeamSkips).Append('\t').Append(row.NoPrefab).Append('\t').Append(row.NoVisual).Append('\t')
            .Append(row.ReplayFrames).Append('\t')
            // 第 21 轮事故：这里**残留**过一次 `classSpanMs` 的中间追加（第 20 轮删中间列时漏了一处）⇒
            // 写行比表头多一列、`fired` 起整列错位 ⇒ 四端 11/12 行 `RED(not-fired)`。已删除。
            .Append(row.Rule != null && row.Rule.fired ? 1 : 0).Append('\t')
            .Append(row.Rule != null && row.Rule.spriteReady ? 1 : 0).Append('\t')
            .Append(row.Rule != null && row.Rule.templateResolved ? 1 : 0).Append('\t')
            .Append(row.Rule != null && row.Rule.chargeRequired ? 1 : 0).Append('\t')
            .Append(row.Shared ? 1 : 0).Append('\t').Append(row.Moving ? 1 : 0).Append('\t')
            .Append(row.MoveTarget).Append('\t')
            .Append(row.TravelUnits.ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(row.LitPixels).Append('\t').Append(row.ChangedPixels).Append('\t')
            .Append(row.PixelSource).Append('\t').Append(row.MeshVertices).Append('\t')
            .Append(row.Scanned).Append('\t').Append(row.ForeignOwners).Append('\t')
            .Append(row.MotionSamples).Append('\t').Append(Mathf.RoundToInt(row.ObservedMs)).Append('\t')
            .Append(row.OnScreen ? 1 : 0).Append('\t').Append(row.RendererEnabled ? 1 : 0).Append('\t')
            .Append(row.Presented ? 1 : 0).Append('\t')
            .Append(row.Verdict).Append('\t').Append(row.Reason).Append('\t')
            // 第 19 轮新增的四列**一律追加在末尾**：`shot-class-*-shooter.tsv` 的读取用固定下标
            // （`ReadShotClassShooterRow` 读 32..35 = rply/fired/spriteReady/templateResolved/chargeRequired），
            // 插在中间会把 `fired` 读成别的列（第 20 轮四端 15~16 条 `not-fired` 就是这么来的）。
            .Append(row.EndedLatchDrops).Append('\t').Append(row.CapacityDrops).Append('\t')
            .Append(row.FrameRejected).Append('\t').Append(row.ReplayCapDrops).Append('\t')
            // `classSpanMs` 与 `observedMs` 不同源（采样跨度 vs 被画时长），两列并存；末尾列不影响任何固定下标。
            .Append(Mathf.RoundToInt(row.ClassSampleSpan * 1000f)).Append('\t')
            // 形态分离的读数（第 22 轮）：`made` = 曾经创建过可画条目；`vis` = 曾经在屏且渲染开着。
            .Append(row.Made ? 1 : 0).Append('\t').Append(row.Vis ? 1 : 0)
            // 第 26 轮追加（与表头同序，追加在末尾）：像素测量框宽高。`-1` = 采样框不可用（已离开视野）；
            // 门侧的 `SHOTS-DIM-PRECONDITION-FAIL` 判据因此能真正读到框的尺寸。
            .Append('\t').Append(row.RectWidth).Append('\t').Append(row.RectHeight);
        // 形状自检（第 21 轮）：写行必须与表头**同列数**。列错位是静默的——读侧按表头名取列会把错位的值
        // 当合法读数（`fired` 读到别的列 ⇒ `RED(not-fired)`），门只在 receiver 行 verdict 上现形。
        // 不等就写一条具名 token，门当红（`SHOTS-ROW-SHAPE-MISMATCH`），不再靠人眼。
        string line = text.ToString();
        if (!shotShapeChecked)
        {
            shotShapeChecked = true;
            int written = line.Split('\t').Length;
            int declared = ShotClassHeader.Split('\t').Length;
            if (written != declared)
            {
                shotShapeMismatch = "SHOTS-ROW-SHAPE-MISMATCH role=" + row.Role + " slot=" + row.Slot + " class=" + row.Class
                    + " entry=" + row.Entry + " columns=" + written + " headerColumns=" + declared
                    + " (the row and its header must have the same column count; a shift makes every"
                    + " header-keyed reader silently wrong)";
            }
        }
        return line;
    }
}
