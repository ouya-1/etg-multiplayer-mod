using System;

// The shots fixture measures one staged weapon class at a time and then asks a single question:
// did the teammates actually see the projectile that class produced?  The measurements are taken
// on the shooter (what the native game really created, and what the product put on 0x77) and on
// every receiver (a replica drawn, moving, with real pixels).  This module is the rule that turns
// those readings into GREEN/RED plus the FIRST broken link, so a red run names the mechanism that
// lost the shot instead of just failing.
//
// It is deliberately pure .NET (no UnityEngine): the same rule is machine-checked by
// ShotsVisibilityCounterexamples without starting the game, and the running fixture feeds it the
// live readings.  `Reason` is ordered so the earliest break in the chain wins: a shot the product
// never captured is reported as "not-captured" even though the receiver also has no replica.
public static class ShotsVisibilityAccounting
{
    // Carriers.  A normal projectile is drawn from a sprite replica (0x77/0x78); a beam or
    // continuous projectile is carried as geometry (0x79/0x7A) and is excluded from 0x77.
    public const string SpriteCarrier = "sprite";
    public const string MeshCarrier = "mesh";

    // Reason codes.  `none` is the only verdict a visible shot may carry.
    public const string None = "none";
    public const string NotFired = "not-fired";
    public const string ChargeNotReleased = "charge-not-released";
    public const string OwnerNotShooter = "owner-not-shooter";
    public const string SpriteNotReady = "sprite-not-ready";
    public const string TemplateUnresolved = "template-unresolved";
    public const string NotCaptured = "not-captured";
    public const string CarrierMismatch = "carrier-mismatch";
    public const string BeamAlsoOnSprite = "beam-also-on-sprite";
    public const string NoMeshGeometry = "no-mesh-geometry";
    public const string NoReplica = "no-replica";
    public const string StaleReplica = "stale-replica";
    public const string DimReplica = "dim-replica";
    // 第 19 轮口径（主控批准）：
    //  * 复现体的**采样窗口**比判动阈值还短（`ClassSampleSpan < ShotClassMotionSeconds`）⇒ 位移测得到、
    //    "没动"归因不了 ⇒ 与 `unmeasured` 同类的豁免原因码，**不判红**（实测 6 条 `stale-replica` 全是这一类：
    //    位移 0.456~1.720 全过阈值，只有 span 13~55ms < 250ms）；
    //  * 像素**没测到**（`litPixels<0 && changedPixels<0`）或**采样框太小**（面积 < 8px，例如退化的 69×1）
    //    ⇒ 也豁免，绝不把"没测到"当"画得暗"（实测 `none@0x0-visual-destroyed`、`target@69x1` 各一条）。
    public const string InsufficientWindow = "insufficient-window";
    public const string UnmeasuredPixels = "unmeasured-pixels";
    // The replica was never drawn inside the camera view during the whole window: the fixture cannot
    // see the shot at all, so the honest reading is a fixture gap rather than a product red.  The
    // window is the whole screen, so this only fires for a shot spawned off-screen (the tiger).
    public const string OffscreenWindow = "offscreen-window";
    // The scenario cannot create the condition at all (the fixture's declared capability gap).
    // Recorded as a reading of its own so a gap is never mistaken for a passing weapon class.
    public const string NoCapability = "no-capability";

    // What one staged class produced, as measured.  Every field is a reading, never an
    // assumption: the fixture sets `fired` only after the native game really created the class's
    // projectile, and `captured` only after the product's own shot table holds that instance.
    public sealed class Reading
    {
        public string carrier = SpriteCarrier;
        public bool fired;
        public bool chargeRequired;
        public bool chargeFull;
        public bool ownerIsShooter;
        public bool beamProjectile;
        public bool spriteReady;
        public bool templateResolved;
        public bool captured;
        public bool shared;
        public bool moving;
        // 第 19 轮：`ClassSampleSpan` 与"没动"的归因必须分列（两者不同源）；采样框面积决定"没测到"。
        public string moveTarget = "unmeasured";
        public float classSampleSpanMs;
        public int rectWidth = -1;
        public int rectHeight = -1;
        public int litPixels;
        public int changedPixels;
        public int meshVertices;
        public int minPixels = 2;
        // Sticky: true once any sample found this slot's replica inside the camera view.  A reading
        // taken off-screen measures the background, not the shot.
        public bool onScreen = true;
        // Sticky: true once any sample found a drawable replica for this slot at all - identity and
        // camera aside.  `presented=false` on a receiver means the product never handed this end any
        // visual for the shot, which is a product reading; `presented=true && onScreen=false` is the
        // fixture gap (the replica existed but the camera never showed it).
        public bool presented = true;
        // The chain has two checkpoints: what the shooter's own game did with the projectile, and
        // what a receiver actually drew.  A shooter row sets this to false on purpose (it cannot
        // see the other three processes); the receiver rows are the ones that judge the drawing.
        public bool presentationJudged = true;
    }

    public static bool Visible(Reading reading)
    {
        return Reason(reading) == None;
    }

    public static string Verdict(Reading reading)
    {
        string reason = Reason(reading);
        return reason == None ? "GREEN" : "RED(" + reason + ")";
    }

    // The first broken link in the chain, in the order the shot actually travels.
    public static string Reason(Reading reading)
    {
        if (reading == null) return NotFired;
        if (!reading.fired) return NotFired;
        if (reading.chargeRequired && !reading.chargeFull) return ChargeNotReleased;
        if (!reading.ownerIsShooter) return OwnerNotShooter;
        // 第 14 轮（最重要的口径修正）：先问"产品到底有没有把这一发交给本端"（`presented`），
        // 再问"本端相机看没看见"（`onScreen`）。以前只有 `onScreen`，于是"产品压根没送来"和
        // "送来了但在相机外"都落进 `offscreen-window`（夹具缺口），把**产品红洗成缺口**。
        // 实测：`charge:charge-shot`（gun 328）三个观察端 `presented=0/samples=0`，同一窗口里别的
        // slot 都测得到 ⇒ 那是"队友看不到这发"，不是夹具测不了。
        if (reading.presentationJudged && !reading.presented)
            return reading.carrier == MeshCarrier ? NoMeshGeometry : NoReplica;
        if (reading.presentationJudged && !reading.onScreen) return OffscreenWindow;
        if (reading.carrier == MeshCarrier)
        {
            // A mesh-carried projectile must be a beam, must NOT also ride the sprite channel
            // (that would draw it twice) and must contribute real geometry on the receiver.
            if (!reading.beamProjectile) return CarrierMismatch;
            if (reading.captured) return BeamAlsoOnSprite;
            if (!reading.presentationJudged) return None;
            if (!reading.shared || reading.meshVertices <= 0) return NoMeshGeometry;
            // 第 19 轮：`dim-replica` 只在"**有正测量**"时才允许出现；守卫必须在 `!presentationJudged`
            // 豁免**之后**——射手行天然没有像素读数（`pixelSource=none`、`lit/changed=-1`、
            // `presentationJudged=false`），守卫提前就会把射手行判成 RED（第 20 轮 15~16 行假红）。
            if (!MeasuredPixels(reading)) return UnmeasuredPixels;
            return Lit(reading) ? None : DimReplica;
        }
        if (reading.beamProjectile) return CarrierMismatch;
        if (!reading.spriteReady) return SpriteNotReady;
        if (!reading.templateResolved) return TemplateUnresolved;
        if (!reading.captured) return NotCaptured;
        if (!reading.presentationJudged) return None;
        if (!reading.shared) return NoReplica;
        if (!reading.moving) return reading.moveTarget == "insufficient" ? InsufficientWindow : StaleReplica;
            // 第 19 轮：`dim-replica` 只在"**有正测量**"时才允许出现；守卫必须在 `!presentationJudged`
            // 豁免**之后**——射手行天然没有像素读数（`pixelSource=none`、`lit/changed=-1`、
            // `presentationJudged=false`），守卫提前就会把射手行判成 RED（第 20 轮 15~16 行假红）。
            if (!MeasuredPixels(reading)) return UnmeasuredPixels;
        return Lit(reading) ? None : DimReplica;
    }

    // The shots fixture's original reading is "bright pixels in the projected region"; the screens
    // technique of the meshes fixture is the equivalent reading for a native colour the bright
    // predicate does not catch.  Either one proving the receiver draws the replica is enough.
    private static bool Lit(Reading reading)
    {
        return reading.litPixels >= reading.minPixels || reading.changedPixels >= reading.minPixels;
    }

    // 判据表（第 22 轮对齐，主控裁定）——"没测到"与"测到但没点亮"必须分开：
    //
    //   litPixels=-1 && changedPixels=-1                ⇒ **没测到**（`unmeasured-pixels`，豁免）
    //   pixelSource 退化（none/left-view 且框 0x0）     ⇒ **没测到**（同上）
    //   任一侧 >= minPixels（有正读数）                 ⇒ **测到了**（照常判 GREEN / dim / stale）
    //   两侧都 >= 0 但都低于阈值：框可用(>=2x2 且 >=8px) ⇒ 测到了 ⇒ `dim-replica`（**红**）
    //                              框退化(<2x2 或 <8px) ⇒ 没测到（`unmeasured-pixels`）
    //
    // 关键点：**有正读数就不看框**。实测反例（第 22 轮 A 侧 4 条）：`litPixels=0 changedPixels=820
    // pixelSource=mesh-quads/950 samples=23 presented=1` —— 有真像素源、有像素变化、已被呈现，这类
    // 绝不能被当"没测到"豁免掉（mesh 载体的读数本来就不走投影框）。
    private static bool MeasuredPixels(Reading reading)
    {
        if (reading.litPixels < 0 && reading.changedPixels < 0) return false;
        if (reading.litPixels >= reading.minPixels || reading.changedPixels >= reading.minPixels) return true;
        // 面积 >= 8px 且**两个方向都 >= 2px**：实测 `charge:railgun` 的框退化成 69x1（弹已离开视野、投影被
        // 钳到 1px 高），面积够 8px 但形状没有意义 ⇒ 同样算"没测到"（那一发曾被误判 `dim-replica`）。
        if (reading.rectWidth < 2 || reading.rectHeight < 2) return false;
        if (reading.rectWidth * reading.rectHeight < 8) return false;
        return true;
    }
}
