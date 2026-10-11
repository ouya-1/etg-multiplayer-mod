using System;

// Game-free counterexamples for the shots visibility rule (ShotsVisibilityAccounting).  The point
// of the rule is that it can go RED: each of the four mechanism classes the fixture covers has a
// population the product is known to lose, and a rule that cannot name that loss would pass every
// weapon class no matter what.  Every case below is one reading with exactly one field changed, so
// the asserted reason is the first broken link and nothing else.
//
// The suite is pure .NET: it runs inside the shots scenario (each rule is reported as a check) and
// it can be executed without starting the game, together with its accounting module.
public static class ShotsVisibilityCounterexamples
{
    public static void Run(Action<string, bool> check)
    {
        if (check == null) return;

        // ---- control: a healthy sprite-carried shot is visible ----
        ShotsVisibilityAccounting.Reading healthy = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        check("shots rule: a healthy sprite-carried shot is GREEN",
            ShotsVisibilityAccounting.Visible(healthy)
            && ShotsVisibilityAccounting.Verdict(healthy) == "GREEN");

        // ---- control: the original 亮像素 reading still decides, and 1 pixel is not enough ----
        healthy.litPixels = 1;
        check("shots rule: one lit pixel is not a visible shot",
            ShotsVisibilityAccounting.Reason(healthy) == ShotsVisibilityAccounting.DimReplica);
        healthy.litPixels = 2;
        check("shots rule: the fixture's own 亮像素>=2 reading passes a lit replica",
            ShotsVisibilityAccounting.Visible(healthy));

        // ---- gap 1 (charge class): the trigger was never charged to release ----
        ShotsVisibilityAccounting.Reading unreleased = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        unreleased.chargeRequired = true;
        unreleased.chargeFull = false;
        check("counterexample: a charged weapon that never reached a full charge is RED as charge-not-released",
            ShotsVisibilityAccounting.Reason(unreleased) == ShotsVisibilityAccounting.ChargeNotReleased);
        unreleased.chargeFull = true;
        check("control: the full-charge release passes the same reading",
            ShotsVisibilityAccounting.Visible(unreleased));

        // ---- gap 2 (summon class): the projectile belongs to the summon, not the shooter ----
        ShotsVisibilityAccounting.Reading foreignOwner = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        foreignOwner.ownerIsShooter = false;
        check("counterexample: a projectile owned by the summoned actor is RED as owner-not-shooter",
            ShotsVisibilityAccounting.Reason(foreignOwner) == ShotsVisibilityAccounting.OwnerNotShooter);

        // ---- gap 3 (secondary class): the parent was captured, the child never was ----
        ShotsVisibilityAccounting.Reading droppedChild = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        droppedChild.captured = false;
        check("counterexample: a projectile the product never captured is RED as not-captured",
            ShotsVisibilityAccounting.Reason(droppedChild) == ShotsVisibilityAccounting.NotCaptured);

        // ---- gap 4 (beam class): the beam rides the mesh channel, and the mesh never arrived ----
        ShotsVisibilityAccounting.Reading beamNoMesh = Reading(ShotsVisibilityAccounting.MeshCarrier);
        beamNoMesh.beamProjectile = true;
        beamNoMesh.meshVertices = 0;
        beamNoMesh.shared = false;
        check("counterexample: a beam whose geometry never arrived is RED as no-mesh-geometry",
            ShotsVisibilityAccounting.Reason(beamNoMesh) == ShotsVisibilityAccounting.NoMeshGeometry);
        ShotsVisibilityAccounting.Reading beamHealthy = Reading(ShotsVisibilityAccounting.MeshCarrier);
        beamHealthy.beamProjectile = true;
        beamHealthy.meshVertices = 128;
        check("control: the same beam is GREEN once the receivers hold its geometry",
            ShotsVisibilityAccounting.Visible(beamHealthy));

        // ---- the product's remaining capture exits, one reading each ----
        ShotsVisibilityAccounting.Reading notReady = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        notReady.spriteReady = false;
        check("counterexample: a charge frame whose sprite has no collection yet is RED as sprite-not-ready",
            ShotsVisibilityAccounting.Reason(notReady) == ShotsVisibilityAccounting.SpriteNotReady);
        ShotsVisibilityAccounting.Reading unresolved = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        unresolved.templateResolved = false;
        check("counterexample: a projectile with no gun template is RED as template-unresolved",
            ShotsVisibilityAccounting.Reason(unresolved) == ShotsVisibilityAccounting.TemplateUnresolved);
        ShotsVisibilityAccounting.Reading notCaptured = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        notCaptured.captured = false;
        notCaptured.shared = false;
        check("counterexample: a shot the product never framed is RED as not-captured, not as no-replica",
            ShotsVisibilityAccounting.Reason(notCaptured) == ShotsVisibilityAccounting.NotCaptured);
        ShotsVisibilityAccounting.Reading noReplica = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        noReplica.shared = false;
        check("counterexample: a captured shot no receiver drew is RED as no-replica",
            ShotsVisibilityAccounting.Reason(noReplica) == ShotsVisibilityAccounting.NoReplica);
        ShotsVisibilityAccounting.Reading staticReplica = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        staticReplica.moving = false;
        check("counterexample: a replica that never moves is RED as stale-replica",
            ShotsVisibilityAccounting.Reason(staticReplica) == ShotsVisibilityAccounting.StaleReplica);

        // ---- mis-classified carriers are refused instead of silently passing ----
        ShotsVisibilityAccounting.Reading beamOnSprite = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        beamOnSprite.beamProjectile = true;
        check("counterexample: a beam projectile on the sprite carrier is RED as carrier-mismatch",
            ShotsVisibilityAccounting.Reason(beamOnSprite) == ShotsVisibilityAccounting.CarrierMismatch);
        ShotsVisibilityAccounting.Reading beamTwice = Reading(ShotsVisibilityAccounting.MeshCarrier);
        beamTwice.beamProjectile = true;
        beamTwice.meshVertices = 128;
        beamTwice.captured = true;
        check("counterexample: a mesh-carried beam that 0x77 also captured is RED as beam-also-on-sprite",
            ShotsVisibilityAccounting.Reason(beamTwice) == ShotsVisibilityAccounting.BeamAlsoOnSprite);
        ShotsVisibilityAccounting.Reading meshWithoutBeam = Reading(ShotsVisibilityAccounting.MeshCarrier);
        meshWithoutBeam.beamProjectile = false;
        meshWithoutBeam.meshVertices = 128;
        check("counterexample: mesh geometry for a projectile that is not a beam is RED as carrier-mismatch",
            ShotsVisibilityAccounting.Reason(meshWithoutBeam) == ShotsVisibilityAccounting.CarrierMismatch);

        // ---- the mesh carrier keeps the meshes fixture's own threshold ----
        ShotsVisibilityAccounting.Reading meshThin = Reading(ShotsVisibilityAccounting.MeshCarrier);
        meshThin.minPixels = 8;
        meshThin.litPixels = 0;
        meshThin.changedPixels = 3;
        meshThin.meshVertices = 128;
        // 第 19 轮两条新口径的**反例 + 控制**：没测到 ≠ 画得暗；窗口太短 ≠ 没在动。
        ShotsVisibilityAccounting.Reading notMeasured = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        notMeasured.litPixels = -1;
        notMeasured.changedPixels = -1;
        check("counterexample: a replica the sampling never measured (lit/changed both negative) is not-measured, not dim-replica",
            ShotsVisibilityAccounting.Reason(notMeasured) == ShotsVisibilityAccounting.UnmeasuredPixels);
        ShotsVisibilityAccounting.Reading degenerateBox = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        degenerateBox.litPixels = 0;
        degenerateBox.changedPixels = 0;
        degenerateBox.rectWidth = 69;
        degenerateBox.rectHeight = 1;
        check("counterexample: a degenerate 69x1 sampling box (measured 2026-09-21 on charge:railgun) is not-measured, not dim-replica",
            ShotsVisibilityAccounting.Reason(degenerateBox) == ShotsVisibilityAccounting.UnmeasuredPixels);
        // 第 22 轮反例（实测 A 侧 4 条）：有真像素源 + 有像素变化 + 已被呈现 ⇒ **不是**"没测到"，
        // 即使 `litPixels=0`、即使投影框退化（mesh 载体的读数本来就不走投影框）。
        ShotsVisibilityAccounting.Reading changedButNotLit = Reading(ShotsVisibilityAccounting.MeshCarrier);
        changedButNotLit.litPixels = 0;
        changedButNotLit.changedPixels = 820;
        changedButNotLit.rectWidth = 0;
        changedButNotLit.rectHeight = 0;
        changedButNotLit.meshVertices = 950;
        changedButNotLit.minPixels = 8;
        check("counterexample: a presented mesh class with changedPixels=820 and a degenerate box is measured, not unmeasured",
            ShotsVisibilityAccounting.Reason(changedButNotLit) != ShotsVisibilityAccounting.UnmeasuredPixels);
        ShotsVisibilityAccounting.Reading litButNoChange = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        litButNoChange.litPixels = 12;
        litButNoChange.changedPixels = 0;
        litButNoChange.rectWidth = 0;
        litButNoChange.rectHeight = 0;
        check("control: a positive lit reading is measured even with a degenerate box (the box only matters when nothing read positive)",
            ShotsVisibilityAccounting.Visible(litButNoChange));
        ShotsVisibilityAccounting.Reading controlBox = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        controlBox.litPixels = 0;
        controlBox.changedPixels = 0;
        check("control: a 0-pixel reading on a healthy box still reds dim-replica (a real dim replica)",
            ShotsVisibilityAccounting.Reason(controlBox) == ShotsVisibilityAccounting.DimReplica);
        ShotsVisibilityAccounting.Reading shortWindow = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        shortWindow.moving = false;
        shortWindow.moveTarget = "insufficient";
        shortWindow.classSampleSpanMs = 41f;
        check("counterexample: a replica sampled for only 41ms of the 250ms motion window is insufficient-window, not stale-replica",
            ShotsVisibilityAccounting.Reason(shortWindow) == ShotsVisibilityAccounting.InsufficientWindow);
        ShotsVisibilityAccounting.Reading frozen = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        frozen.moving = false;
        frozen.moveTarget = "class";
        frozen.classSampleSpanMs = 500f;
        check("control: a replica sampled across the full window that still does not move reds stale-replica",
            ShotsVisibilityAccounting.Reason(frozen) == ShotsVisibilityAccounting.StaleReplica);
        ShotsVisibilityAccounting.Reading shooterNoPixels = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        shooterNoPixels.presentationJudged = false;
        shooterNoPixels.shared = false;
        shooterNoPixels.moving = false;
        shooterNoPixels.litPixels = -1;
        shooterNoPixels.changedPixels = -1;
        check("control: a shooter-side row with no pixel reading at all stays GREEN (the shooter never judges the drawing)",
            ShotsVisibilityAccounting.Visible(shooterNoPixels));

        check("counterexample: mesh geometry below the meshes fixture's 8-pixel threshold is RED as dim-replica",
            ShotsVisibilityAccounting.Reason(meshThin) == ShotsVisibilityAccounting.DimReplica);
        meshThin.changedPixels = 8;
        check("control: the same geometry at the meshes fixture's 8-pixel threshold is GREEN",
            ShotsVisibilityAccounting.Visible(meshThin));

        // ---- the shooter row stops at the capture checkpoint; the receivers own the rest ----
        ShotsVisibilityAccounting.Reading shooterRow = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        shooterRow.presentationJudged = false;
        shooterRow.shared = false;
        shooterRow.moving = false;
        shooterRow.litPixels = 0;
        check("shots rule: the shooter-side reading is GREEN once the product framed its own projectile",
            ShotsVisibilityAccounting.Visible(shooterRow));
        ShotsVisibilityAccounting.Reading shooterGap = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        shooterGap.presentationJudged = false;
        shooterGap.captured = false;
        check("counterexample: the shooter-side reading still reds a projectile the product never framed",
            ShotsVisibilityAccounting.Reason(shooterGap) == ShotsVisibilityAccounting.NotCaptured);
        ShotsVisibilityAccounting.Reading shooterBeam = Reading(ShotsVisibilityAccounting.MeshCarrier);
        shooterBeam.presentationJudged = false;
        shooterBeam.meshVertices = 0;
        shooterBeam.shared = false;
        check("control: the shooter-side reading of a mesh-carried beam only checks the exclusion invariant",
            ShotsVisibilityAccounting.Visible(shooterBeam));

        // ---- #8 (fixture gap): a replica the camera never showed is a measurement gap, not a red ----
        // 第 14 轮：`presented` 必须**先于** `onScreen` 判 —— "产品压根没把这一发交给本端"（no-replica /
        // no-mesh-geometry，产品红）与"送来了、画过了、但从没进过本端相机"（offscreen-window，夹具缺口）
        // 是两件不同的事实；以前只有 onScreen，前者被洗成后者。
        ShotsVisibilityAccounting.Reading neverPresented = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        neverPresented.shared = false;
        neverPresented.onScreen = false;
        neverPresented.presented = false;
        check("counterexample: a slot the product never presented at all is RED as no-replica, not the offscreen-window gap",
            ShotsVisibilityAccounting.Reason(neverPresented) == ShotsVisibilityAccounting.NoReplica);
        ShotsVisibilityAccounting.Reading neverPresentedMesh = Reading(ShotsVisibilityAccounting.MeshCarrier);
        neverPresentedMesh.meshVertices = 0;
        neverPresentedMesh.shared = false;
        neverPresentedMesh.onScreen = false;
        neverPresentedMesh.presented = false;
        check("counterexample: a beam whose geometry never arrived at all is RED as no-mesh-geometry, not the offscreen-window gap",
            ShotsVisibilityAccounting.Reason(neverPresentedMesh) == ShotsVisibilityAccounting.NoMeshGeometry);
        ShotsVisibilityAccounting.Reading presentedOffscreen = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        presentedOffscreen.shared = false;
        presentedOffscreen.onScreen = false;
        presentedOffscreen.presented = true;
        check("control: a replica that was drawn but never entered the view is still the offscreen-window gap",
            ShotsVisibilityAccounting.Reason(presentedOffscreen) == ShotsVisibilityAccounting.OffscreenWindow);
        ShotsVisibilityAccounting.Reading offscreen = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        offscreen.shared = false;
        offscreen.onScreen = false;
        offscreen.presented = true;
        check("counterexample: a receiver window that never saw the replica inside the view reports offscreen-window, not a product reason",
            ShotsVisibilityAccounting.Reason(offscreen) == ShotsVisibilityAccounting.OffscreenWindow
            && !ShotsVisibilityAccounting.Visible(offscreen));
        ShotsVisibilityAccounting.Reading onScreenMissing = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        onScreenMissing.shared = false;
        onScreenMissing.onScreen = true;
        check("control: the same missing replica inside the view stays a product-side no-replica",
            ShotsVisibilityAccounting.Reason(onScreenMissing) == ShotsVisibilityAccounting.NoReplica);
        ShotsVisibilityAccounting.Reading shooterOffscreen = Reading(ShotsVisibilityAccounting.SpriteCarrier);
        shooterOffscreen.presentationJudged = false;
        shooterOffscreen.shared = false;
        shooterOffscreen.moving = false;
        shooterOffscreen.onScreen = false;
        check("control: the shooter-side reading is not affected by the receiver window's view state",
            ShotsVisibilityAccounting.Visible(shooterOffscreen));
        check("control: the offscreen gap is its own fixture reading, never a product reason",
            ShotsVisibilityAccounting.OffscreenWindow != ShotsVisibilityAccounting.NoCapability
            && ShotsVisibilityAccounting.OffscreenWindow != ShotsVisibilityAccounting.None
            && ShotsVisibilityAccounting.OffscreenWindow != ShotsVisibilityAccounting.NoReplica);

        // ---- a class that was never staged is a declared gap, not a silent pass ----
        check("control: an unstaged weapon class has its own reading (no-capability), never GREEN",
            ShotsVisibilityAccounting.NoCapability != ShotsVisibilityAccounting.None
            && ShotsVisibilityAccounting.Verdict(null) == "RED(" + ShotsVisibilityAccounting.NotFired + ")"
            && !ShotsVisibilityAccounting.Visible(null));
    }

    // A sprite-carried shot that every measurement agrees on: native projectile created, owned by
    // the shooter, template resolved, framed on 0x77, drawn by a receiver, moving, and lit.
    private static ShotsVisibilityAccounting.Reading Reading(string carrier)
    {
        ShotsVisibilityAccounting.Reading reading = new ShotsVisibilityAccounting.Reading();
        reading.carrier = carrier;
        reading.fired = true;
        reading.chargeRequired = false;
        reading.chargeFull = true;
        reading.ownerIsShooter = true;
        reading.beamProjectile = carrier == ShotsVisibilityAccounting.MeshCarrier;
        reading.spriteReady = true;
        reading.templateResolved = true;
        reading.captured = carrier == ShotsVisibilityAccounting.SpriteCarrier;
        reading.shared = true;
        reading.moving = true;
        reading.litPixels = 12;
        reading.changedPixels = 0;
        reading.meshVertices = 0;
        // 第 19 轮：默认读数必须是"**测到了**"的（>=2x2 且 >=8px 的框、类复现体的采样跨度够判动窗口），
        // 否则 `MeasuredPixels` 会把每条用例都变成 `unmeasured-pixels`，规则自检失去意义。
        reading.rectWidth = 8;
        reading.rectHeight = 8;
        reading.moveTarget = "class";
        reading.classSampleSpanMs = 500f;
        return reading;
    }
}
