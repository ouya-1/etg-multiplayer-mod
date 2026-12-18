// g138 (issue #33): the empty arena for the single-instance native entry
// (etg-test-lab/fixtures/projectile-instances/bashellisk-side-wave.json), so the entry stops scanning the
// naturally generated entry room for a lane (g117/g121: 2916 bounded candidates, 50 real physics
// scans, best 7.5/12.37 units against a required 11.9166565, 0 bullets fired).
//
// Boundaries this file keeps, and the ones it does not claim:
//   * separate helper, not the R1 factory: `TestDungeonFactory.BuildRoom` documents the
//     `PrototypeDungeonRoom` field contract, but the factory also carries `TestDungeonAssets` +
//     `rooms.manifest.json`, `TestRoomManifest`, `TestFlowTopology` and the 14-room layouts; the
//     probe build freezes an explicit source list (`etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1`). This file
//     repeats the minimal prototype/flow construction with the same field contract and nothing else.
//   * the product (src/) and the shared native generator/builder are never modified, and no native
//     asset is mutated: the native flow is only read for its room tables and its native EXIT room,
//     and the arena's own flow goes through the generator's public `AssignFlow`.
//   * no shortcut to "pass": no teleport into the room, no collision/damage/seal change, no client
//     branch and no forced readiness. The party reaches the arena as the floor's generated start
//     room, and a scene/resource failure still fails the run.
//   * NOT verified here: that the native generator accepts a two-node floor of this shape and that
//     the client resolves the prototype from its own memory. Only the two-peer native run can show
//     that; the offline checks below only pin the plan, the wiring time and the ownership contract.
//
// Timing: the prototype exists and the hook is installed in probe `Awake()` (before any floor
// generation); the flow is assigned from the `LoopDungeonGenerator(Dungeon,int)` ctor postfix
// (before the builder, and therefore before the product's layout capture/replay); the product
// layout then carries the arena by GUID+name+size on both ends.
// Measurement timing (g143/g146): the native cleanup runs after the floor is assembled and nulls
// `area.prototypeRoom`, so the arena's identity is captured read-only at that exact moment and the
// later measurement only proves that the same room/area/room-list/entrance is still there. See the
// g143/g146 block above `#if !ETGM_ARENA_PLAN_ONLY` for the measured IL this relies on.
// Ownership: every Unity object this file allocates is registered in `owned` the moment it is
// created (so a later failure cannot lose it), is destroyed only by `Uninstall()`, and `Uninstall`
// detaches only this helper's own Harmony owner and is idempotent (called from
// `RealPlayProbe.Finish`). Native assets are never destroyed.
// The plan half is plain managed code so etg-test-lab/offline/Gameplay/test_projectile_instance_arena.ps1 can compile this
// real source with `-define:ETGM_ARENA_PLAN_ONLY` and run tests/ProjectileInstanceArenaTests.cs.
#if !ETGM_ARENA_PLAN_ONLY
using Dungeonator;
using HarmonyLib;
using System.IO;
using UnityEngine;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

public static class ProjectileInstanceArenaPlan
{
    // The one admitted instance (etg-test-lab/fixtures/projectile-instances/bashellisk-side-wave.json). Any other
    // instance id is refused, never silently served by this arena.
    public const string InstanceId = "bashellisk-side-wave";
    // g168: the same frozen empty arena also serves the red shotgun spread (issue #36, parent #23).
    // Both entries need the same property: a deterministic, decoration-free room both peers generate
    // identically, so the same volley can be compared head to head. The geometry is shared and the
    // g138 identity is unchanged; only the admitted id set grows, and every other id is still
    // refused (see Admitted/MatchesInstance).
    public const string RedShotgunInstanceId = "red-shotgun-spread";
    public const string BulletKingInstanceId = "bulletking-homing-ring-projectile";
    public const string BulletKingPatternInstanceId = "bulletking-homing-ring-pattern";
    public const string CrazySpinInstanceId = "bulletking-crazy-spin-pattern";
    public const string ChancebulonMouthInstanceId = "chancebulon-mouth";
    public const string ChancebulonRingInstanceId = "chancebulon-ring";
    // g198 (#37): the vanilla boomerang return is the sixth entry that needs this arena: the real
    // projectile's own return requires the thrower to be reachable, so both peers must measure in
    // the same peer-identical, decoration-free room.  It is admitted as a named instance exactly
    // like the others and every other id is still refused.
    public const string BoomerangInstanceId = "boomerang-return";
    // g200 (#40): the vanilla InputGuidedProjectile is the seventh entry that needs this arena: the
    // original weapon's own dumbfire->input-guided turn is steered by the shooter's live aim, so both
    // peers have to measure in the same peer-identical, decoration-free room with a long straight
    // lane.  It is admitted as a named instance exactly like the others and every other id is still
    // refused.
    public const string InputGuidedInstanceId = "input-guided-owner-aim";
    // g199 (#41): the vanilla RobotechProjectile lock/counter-curve entry is the seventh entry that
    // needs this arena: the original lock search really walks the room's active enemies and the
    // measured reverse bend needs a lane long enough for the target to sit beyond
    // `counterCurveMaxDistance`, so both peers must measure in the same peer-identical,
    // decoration-free room. It is admitted as a named instance exactly like the others and every
    // other id is still refused.
    public const string RobotechInstanceId = "robotech-lock-countercurve";
    // g199 (#43): the vanilla grenade height/gravity/landing bounce is the seventh entry that needs
    // this arena: its plane reach has to clear the real airtime of two landing bounces, so both peers
    // must measure in the same peer-identical, decoration-free room.  It is admitted as a named
    // instance exactly like the others and every other id is still refused.
    public const string GrenadeInstanceId = "grenade-height-bounce";
    public const string InstantRoomInstanceId = "instant-room-damage";
    public const string TachyonInstanceId = "tachyon-endpoint-reverse";
    public const string InstantSingleInstanceId = "instant-single-target";
    public const string RaidenBeamInstanceId = "raiden-multitarget-beam";
    public const string BlackHoleInstanceId = "black-hole-base-field";
    public const string TrailZoneInstanceId = "trail-zone-delayed-hit";
    // #53/#54/#55/#56: the four WizardPurpleHomingShots1 roles need the same peer-identical empty
    // room as the other named instances: the original volley is randomized and re-seeded, so both
    // peers must measure in identical geometry for the per-ID comparison to mean anything. Each role
    // is its own instance id and every other id is still refused.
    public const string PurpleWizardKnightInstanceId = "purple-wizard-knight";
    public const string PurpleWizardMageInstanceId = "purple-wizard-mage-emitter";
    public const string PurpleWizardBardInstanceId = "purple-wizard-bard-bounce";
    public const string PurpleWizardRogueInstanceId = "purple-wizard-rogue-teleport";
    // #64/#65: the DraGun NegativeSpace1 wall is randomized too -- the original draws its ten
    // safe-circle centres from UnityEngine.Random -- so the per-ID spawn/slot/geometry comparison
    // only means anything when both peers measure in the identical peer-identical empty room. The
    // bullet entry and the pattern entry are separate instance ids with separate verdicts, exactly
    // like the four wizard roles, and every other id is still refused.
    public const string DraGunWiggleInstanceId = "dragun-negative-wiggle";
    public const string DraGunPatternInstanceId = "dragun-negative-space-pattern";
    // #69: the concurrent wall/wave pattern is measured in the same peer-identical empty arena.
    public const string DemonWallSpewInstanceId = "demonwall-spew-wall";
    // #73: ProjectileTrapController builds its bullet straight from its own ProjectileModule; it is
    // measured in the same peer-identical empty room so the lane, muzzle and bullet share one view.
    public const string ProjectileTrapInstanceId = "projectiletrap-aimed-volley";
    // #70: the recursive short-lived node chain, measured in the same peer-identical empty room
    // because its nodes travel across the whole room.
    public const string HelicopterLightningInstanceId = "helicopter-lightning-chain";
    // #72: the CircleBurstChallengeModifier's warn-then-close electric chain ring entry.
    public const string CircleBurstChallengeInstanceId = "circleburst-challenge-links";
    public const string CoalPartsPoseInstanceId = "coal-parts-pose";
    // #205: the Mouser death-shard entry needs the same peer-identical empty room so both peers
    // observe the same shard cluster geometry and the same generated entrance.
    public const string MouserPartsDeathInstanceId = "mouser-parts-death";
    // #71: the original Meduzi StoneEyesBehavior expanding wave, measured in the same peer-identical
    // empty room because the ring has to reach the measured player at a fixed distance.
    public const string MeduziStoneEyesInstanceId = "meduzi-stone-eyes-wave";
    // #207: the SnakeGuy vfx child-phase entry needs the same peer-identical decoration-free room:
    // the child clip/frame/latency rows only join when both peers measure the same arena geometry.
    public const string SnakeGuyPartsPoseInstanceId = "snake-guy-parts-pose";
    // #193: the DynamiteGuy sub-object phase entry (same single-instance arena path).
    public const string DynamitePartsPoseInstanceId = "dynamite-parts-pose";
    // #81: the Blobulord entrance/death driver needs the same peer-identical, decoration-free room.
    // Its own recorded trigger (BossIntroBlobulordInstance.cs:1092) is entered through the intro
    // doer's public TriggerSequence *because* this arena is an entrance room with no boss trigger
    // zone, and its own Validate/IsGeneratedEntrance gate fails the run with FAIL_ARENA without it.
    public const string BossIntroBlobulordInstanceId = "bossintro-blobulord";
    // #78: the Old King presentation entry measures in the same peer-identical, decoration-free room as
    // the rest of the single-instance family; a different tile layout on either peer would crop the
    // entrance/fight/death differently, so the comparison would measure geometry instead of the product.
    public const string BossPresentationOldKingInstanceId = "boss-presentation-old-king";
    // #82: the Beholster entrance/charge/laser/tentacle/death driver needs the same peer-identical,
    // decoration-free arena room.
    public const string BossPresentationBeholsterInstanceId = "boss-presentation-beholster-normal";
    // #83: the glitch beholster pair entry measures in the same peer-identical room; the ticket's
    // room-name predicate is applied by the driver on both peers per case, so no new layout is wired.
    public const string BossIntroGlitchBeholsterInstanceId = "bossintro-glitchbeholster";
    // #84: the Gorgun/Meduzi presentation entry measures in the same peer-identical decoration-free room.
    public const string BossPresentationGorgunInstanceId = "boss-presentation-gorgun-normal";
    // #89: the High Priest presentation entry (independent head/amulet sub-objects and the Mergo black room).
    public const string BossPresentationHighpriestInstanceId = "boss-presentation-highpriest";
    // #91: the Wallmonger presentation entry measures in the same peer-identical decoration-free room.
    public const string BossPresentationWallmongerInstanceId = "boss-presentation-wallmonger";
    // #87: the Mine Flayer presentation entry measures in the same peer-identical decoration-free room.
    public const string BossPresentationMineflayerInstanceId = "boss-presentation-mineflayer";
    // #88: the Treadnaught presentation entry measures in the same peer-identical decoration-free room;
    // its entrance is the original's explicit TriggerSequence because this arena is an entrance room.
    public const string BossPresentationTreadnaughtInstanceId = "boss-presentation-treadnaught";
    // #93: Advanced Dragun (baby merge / gold body swap / independent death) measures in the same
    // frozen peer-identical room; the advanced body spawns mid-fight at the room's centre.
    public const string BossPresentationAdvancedDragunInstanceId = "boss-presentation-advanced-dragun";
    // #90: the Kill Pillars four-statue presentation entry needs the same peer-identical empty room, because the
    // four living counts are read from the same frozen geometry on both peers.
    public const string BossPresentationKillpillarsInstanceId = "boss-presentation-killpillars";
    // #85: the Ammoconda/Bashellisk presentation entry stages head + body segments at the frozen room's centre.
    public const string BossPresentationAmmocondaInstanceId = "boss-presentation-ammoconda";
    // #94: the Resourceful Rat phase-one presentation (intro dialogue / burrow death / metal-gear-rat room
    // transition) is staged in the same frozen peer-identical room; the rat dummy and the metal gear rat are
    // placed at the room's centre, so no layout change is requested and only the admission set grows.
    public const string BossPresentationRatInstanceId = "boss-presentation-rat";
    // #79: the Trigger Twins pair is spawned at the frozen default room's centre and both bodies must be
    // cropped identically on both peers; the layout itself is unchanged.
    public const string BossPresentationTwinsInstanceId = "boss-presentation-twins";
    // #77: the Bullet King presentation entry (throne / toadie / death lights).
    public const string BossPresentationBulletKingInstanceId = "boss-presentation-bulletking";
    // #80: the Gatling Gull entrance/fight/death/crow-outro sequence is staged at the frozen default
    // room's centre; the shared empty layout is what both peers compare, and no layout change is requested.
    public const string BossIntroGullInstanceId = "bossintro-gull";
    // #86: Cannonbalrog presentation entry (intro/main/trail smoke, Mergo black room, independent eyes).
    public const string BossPresentationCannonbalrogInstanceId = "boss-presentation-cannonbalrog";
    // #92: High Dragun presentation entry (entrance, combat head/limbs, near-death crackton, crack death).
    public const string BossPresentationDragunInstanceId = "boss-presentation-dragun";
    // #51/#66/#67: these three wrappers request the arena the same way the entries above do; their
    // ids were simply never added to the admission list, so a launch was refused before any probe
    // work started ("The deterministic fixture arena is admitted only for instance ...").
    public const string ShotgrubGrubInstanceId = "shotgrub-grub-wiggle";
    // #312: the replica-hit regression uses the same peer-identical empty room. The host spawns
    // one real enemy bank projectile aimed at the client's fixed position; the client observes whether
    // the replicated projectile damages its local player. This is an observation fixture, not a
    // product arm: no product file or collision/damage setting is changed.
    public const string ReplicaHitInstanceId = "replica-hit-regression";

    // #49: the vanilla LeadMaidenSustain1 / SpikeBullet wall-stop-and-re-aim entry needs the same
    // peer-identical, decoration-free room as the others: both peers must measure the same three waves
    // of twelve against the same real walls for the per-ID comparison to mean anything. It measures in
    // the DEFAULT layout -- its bullets fly at Speed 10 and stop dead on their first tile contact, so no
    // longer lane is required, and no other entry's geometry moves.
    public const string LeadMaidenInstanceId = "leadmaiden-wall-reaim";
    // #238: one GunNut_Chain switching to its original GunNutSpin1 chain attack needs the same
    // peer-identical, decoration-free room: the client's replicated chain balls and the attack's frame
    // cost are only comparable when both peers measure the same deterministic geometry.
    public const string ChainGunnerInstanceId = "chaingunner-chain-spin";
    // P1 live-like extension of #238: two staggered GunNut_Chain actors plus a moving client measure
    // in the same peer-identical, decoration-free room; only the admitted id set grows, every other
    // id and the admission logic are unchanged.
    public const string ChainGunnerLiveInstanceId = "chaingunner-chain-spin-live";
    public const string BlueShotgunInstanceId = "blue-shotgun-staggered-waves";
    public const string DragunRocketBurstInstanceId = "dragun-rocket1-burst";
    public const string DragunRocketShrapnelInstanceId = "dragun-rocket1-shrapnel";

    // #60: the original TankTreaderAreaDenial1 hugeBullet needs the same peer-identical, decoration-free
    // room. Its parent decelerates in place over 180 ticks and its final rings are 36 bullets each, so the
    // default 40x30 layout is large enough: no layout change is needed and Default is used, exactly like
    // the other entries whose own excursion fits it.
    public const string TankTreaderInstanceId = "tanktreader-area-denial-emitter";
    // #57: the GatlingGullBigShot1 parent and the 32-bullet ring its own OnBulletDestruction fires. The
    // ring is fired from wherever the parent really died and is aimed at the live player, so both peers
    // must measure in the same peer-identical empty room for the per-id comparison to mean anything. It
    // is admitted as a named instance exactly like the others and every other id is still refused.
    public const string GatlingGullBigShotInstanceId = "gatlinggull-bigshot-death-ring";
    // #59: MineFlayerMineSeeking1 fires 9 (or 12 at <=50% health) mines that fly 60 ticks to points on
    // a 14-unit circle around the room centre, and each landing spawns a real enemy. The ticket's own
    // closing condition needs the mines' whole flight and their landings, so both peers must measure in
    // the same peer-identical, decoration-free room: the launches are randomized (Random.Range(-60,60))
    // and the per-id comparison only means anything in identical geometry. The default 40x30 room's own
    // usable half-diagonal is 23.333333 units and the flight is 14, so Default already contains it.
    public const string MineFlayerInstanceId = "mineflayer-seeking-mine-convert";
    // #68: MetalGearRatLaserBullets1 is the original laser-tip bullet the multi-beam attack fires at
    // the real end of a real AIBeamShooter beam. The beams are aimed at the live player and the tip
    // spawns follow them, so the per-ID comparison only means anything when both peers measure the
    // identical peer-identical empty room; the whole-room camera keeps the beam run inside one view.
    public const string MetalGearRatLaserInstanceId = "metalgearrat-laser-hold";
    // g190: the #25 heavy-pressure projectile case (etg-test-lab/fixtures/projectile-cases.json id "enemy-ring") is
    // the third entry that needs this arena: its authored ring has to be measured in a peer-identical,
    // decoration-free room exactly like the two single-instance entries. The id is admitted as a
    // *case* and never as an instance -- MatchesInstance still refuses "enemy-ring" -- so the case
    // entry cannot impersonate the named instances, and no instance id passes in the case slot.
    public const string HeavyPressureCaseId = "enemy-ring";
    // g193 (#23): the teammate-straight case (etg-test-lab/fixtures/projectile-cases.json id "teammate-straight")
    // is the fourth entry that needs this arena, and the second one admitted as a *case*: it fires
    // the two peers' own player guns, so both ends have to measure in the same peer-identical,
    // decoration-free room.  Like the heavy-pressure case its id is admitted as a case and never as
    // an instance -- MatchesInstance still refuses "teammate-straight" -- so neither case entry can
    // impersonate the named instances, and no instance id passes in the case slot.
    public const string TeammateStraightCaseId = "teammate-straight";
    // Explicit launch surface: the arena is off unless the runner sets this for an admitted entry.
    public const string RequestArgument = "-etgm-projectile-arena";
    public const string RequestedValue = "true";

    // Frozen arena geometry. 1 cell = 1 world unit (`CellArea.UnitBottomLeft/UnitTopRight`); the
    // measured original requirement is `instanceDryExcursion + InstanceSafetyMargin`
    // (11.4166565 + 0.5 = 11.9166565 units in g117/g121) and `CenterLaneClearance()` below is the
    // exact bound the fixture's own `InstanceBoundsClearance` formula gives for this size.
    // These are `static readonly`, not `const`, so the self-check below stays a real runtime check
    // instead of a branch the compiler folds away.
    //
    // These are the **default** layout's own geometry (`Layout.Key = "default"`): the room every
    // already-admitted instance has measured in since g138. Nothing here moved, so the published
    // identity (name, guid prefix, room id, 23.333333 diagonal clearance, `IdentityLine()`) is
    // byte for byte the one the earlier rounds froze.
    public const string RoomName = "T00ARENA33";
    public static readonly int RoomWidth = 40;
    public static readonly int RoomHeight = 30;
    // A native room never defines a 1-cell exit (`TestDungeonFactory` measured this), so the arena
    // uses the same 2-cell south exit the R1 hand-built rooms use: one connection for the single
    // flow child (the native EXIT room) that makes the native generator finish the floor.
    // The exit shape (one 2-cell south exit at y=0) is shared by every layout; only the two x cells
    // are per layout, because they have to stay inside that layout's own width.
    public static readonly int ExitCount = 1;
    public static readonly int ExitCellCount = 2;
    public static readonly int ExitCellY = 0;
    public static readonly int ExitCellX0 = 19;
    public static readonly int ExitCellX1 = 20;
    // Mirrors `RealPlayProbe.InstanceWallInset` / `InstanceMaximumScanDistance`: the fixture's
    // clearance scan stops `WallInset` inside the room rectangle and is clamped to 40 units.
    public static readonly float WallInset = 1f;
    public static readonly float MaximumScanDistance = 40f;
    // The arena must keep a real margin over the measured requirement instead of just matching it.
    public static readonly float RequiredClearanceFloor = 12f;

    private const string GuidPrefix = "etgm-arena33-g138-";
    private const string IdentityNamespace = "etgm-arena33";

    // -----------------------------------------------------------------------------------------
    // The long-lane layout (#42 tachyon, #43 grenade). Their originals really travel: the tachyon
    // endpoint distance the driver has to clear is 32 units and the grenade plane reach over two
    // landing bounces is 28.8328152, while the default 40x30 room's whole usable long axis from the
    // centre is 19. This is a **bigger room, not a weaker predicate**: no instance's
    // `requiredClearance` moves, the clearance gate stays, and the lane search still refuses a
    // short lane. `LongLaneRequiredClearanceFloor` is what this layout exists to provide and
    // `Validate()` fails the run if the room does not really provide it.
    public const string LongLaneKey = "lane80";
    public const string LongLaneRoomName = "T00ARENA80";
    public static readonly int LongLaneWidth = 80;
    public static readonly int LongLaneHeight = 40;
    // Expressed relative to the width, so the two exit cells stay centred and inside the room
    // instead of being two literals that only happen to fit one size.
    public static readonly int LongLaneExitCellX0 = LongLaneWidth / 2 - 1;
    public static readonly int LongLaneExitCellX1 = LongLaneWidth / 2;
    // 32 is the #42 tachyon endpoint distance measured for this entry; #43's measured 28.8328152
    // clears the same floor, so one long layout serves both without lowering either requirement.
    public static readonly float LongLaneRequiredClearanceFloor = 32f;
    private const string LongLaneGuidPrefix = "etgm-arena80-g200-";
    private const string LongLaneIdentityNamespace = "etgm-arena80";

    // -----------------------------------------------------------------------------------------
    // The tall-lane layout (#64 DraGun negative-space wiggle + pattern). Those two entries' bullets
    // fly at Direction -90 (straight down) at Speed 6 = 0.1 units per tick, and the ticket's own
    // closing condition requires the bullet's 360-tick Vanish to be observed, i.e. 36 units of
    // straight travel. The script's source sits at room centre y - 9 and its spawn line is 18 units
    // above that, i.e. room centre y + 9, so the drop to the room's own floor is
    // roomHeight/2 + 9 - WallInset (1), the same inset the fixture's own clearance scan uses:
    //   default 40x30 -> 15 + 9 - 1 = 23 units -> 230 ticks (measured longestNativeLifetimeTicks=235.0,
    //   fullLifetimeShots=0: the default room's own wall stopped every bullet before tick 360; the
    //   few ticks over the bound are the bullet's own radius before the collision resolves).
    // 40x64 -> 32 + 9 - 1 = 40 units -> 400 ticks, which clears 360 with margin. WIDTH is deliberately
    // left at the default 40: the script hard-codes HalfRoomWidth = 17f
    // (decompiled/DraGunNegativeSpace1.cs:78), so room width does not change the pattern, and the
    // exit cells stay at the same centred x as the default layout.
    // This is a **bigger room, not a weaker predicate**: no instance's `requiredClearance` moves and
    // no criterion is relaxed.
    public const string TallLaneKey = "laneT64";
    public const string TallLaneRoomName = "T00ARENAT64";
    public static readonly int TallLaneWidth = 40;
    public static readonly int TallLaneHeight = 64;
    // Same exit x cells as the default layout, because the width is the same.
    public static readonly int TallLaneExitCellX0 = TallLaneWidth / 2 - 1;
    public static readonly int TallLaneExitCellX1 = TallLaneWidth / 2;
    // The default layout's own floor; this layout exists to give LENGTH, not to lower any bar.
    public static readonly float TallLaneRequiredClearanceFloor = 12f;
    private const string TallLaneGuidPrefix = "etgm-arenaT64-g201-";
    private const string TallLaneIdentityNamespace = "etgm-arenaT64";

    // -----------------------------------------------------------------------------------------
    // One arena layout. Every piece of geometry lives on the layout object, so the room the fixture
    // builds, the identity both peers derive, the clearance the self-check reads and the exit cells
    // are all the *same* layout's numbers instead of four places that have to agree by hand. The
    // default layout is constructed from the literals above and reproduces them exactly, which is
    // what keeps the g138 identity byte for byte.
    public sealed class Layout
    {
        public readonly string Key;
        public readonly string RoomName;
        public readonly int Width;
        public readonly int Height;
        public readonly int ExitCellX0;
        public readonly int ExitCellX1;
        // The clearance this layout exists to provide, and the axis it is read along.
        // `LongAxisMetric == false` (the default layout) is read on the centre diagonal exactly as
        // the arena has always been; `true` (the long-lane layout) is read along the room's longer
        // dimension, because that is the lane the entries it serves really throw down. Neither
        // metric is the instances' own `requiredClearance`: those stay untouched in their drivers.
        public readonly float ClearanceFloor;
        public readonly bool LongAxisMetric;
        private readonly string guidPrefix;
        private readonly string identityNamespace;

        public Layout(string key, string roomName, int width, int height, int exitCellX0, int exitCellX1,
            float clearanceFloor, bool longAxisMetric, string guidPrefix, string identityNamespace)
        {
            Key = key;
            RoomName = roomName;
            Width = width;
            Height = height;
            ExitCellX0 = exitCellX0;
            ExitCellX1 = exitCellX1;
            ClearanceFloor = clearanceFloor;
            LongAxisMetric = longAxisMetric;
            this.guidPrefix = guidPrefix;
            this.identityNamespace = identityNamespace;
        }

        public string GuidText()
        {
            return guidPrefix + Hash64(identityNamespace + "/guid/" + RoomName + "/" + Width + "x" + Height)
                .ToString("x16", CultureInfo.InvariantCulture);
        }

        public int RoomId()
        {
            return 1900000000 + (int)(Hash64(identityNamespace + "/roomid/" + RoomName) % 900000UL);
        }

        public int CellCount()
        {
            return Width * Height;
        }

        // Every cell of the arena is plain open floor: no pit, no wall, no decoration override. The
        // exits are the only special cells, and they are floor cells on the room border.
        public bool CellIsFloor(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public bool IsExitCell(int x, int y)
        {
            return y == ExitCellY && (x == ExitCellX0 || x == ExitCellX1);
        }

        public int FloorCellCount()
        {
            int cells = 0;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    if (CellIsFloor(x, y)) cells++;
            return cells;
        }

        // Same bound the fixture's `InstanceBoundsClearance` computes from the room centre along the
        // room diagonal: the four inset rectangle edges are `WallInset` inside the room rectangle, and
        // the lane stops at the nearest one. For 40x30 with inset 1 the y edges are nearer than the x
        // edges (min(19/0.8, 14/0.6) = 23.333333), so a half-diagonal-minus-inset shortcut would be
        // wrong; this method walks the four directions exactly like the fixture does.
        public float CenterLaneClearance()
        {
            double length = Math.Sqrt((double)Width * Width + (double)Height * Height);
            double ax = Width / length, ay = Height / length;
            double x = 0.5 * Width, y = 0.5 * Height;
            double minX = WallInset, maxX = Width - WallInset, minY = WallInset, maxY = Height - WallInset;
            double distance = double.MaxValue;
            if (ax > 0.000001) distance = Math.Min(distance, (maxX - x) / ax);
            if (ax < -0.000001) distance = Math.Min(distance, (minX - x) / ax);
            if (ay > 0.000001) distance = Math.Min(distance, (maxY - y) / ay);
            if (ay < -0.000001) distance = Math.Min(distance, (minY - y) / ay);
            return (float)Math.Min(distance, MaximumScanDistance);
        }

        // The straight-lane clearances from the room centre along the room's longer dimension (both
        // directions) and along its shorter one, on the same inset rectangle and the same clamp the
        // fixture's own scan uses. A layout that exists to give a long outbound lane has to report
        // its opposite direction too, so a short return lane cannot hide behind a long outbound one.
        public float LongAxisClearancePositive() { return AxisClearance(true, true); }
        public float LongAxisClearanceNegative() { return AxisClearance(true, false); }
        public float ShortAxisClearance() { return AxisClearance(false, true); }

        private float AxisClearance(bool longAxis, bool positive)
        {
            bool xIsLong = Width >= Height;
            bool useX = longAxis == xIsLong;
            double centerX = 0.5 * Width, centerY = 0.5 * Height;
            double distance = useX
                ? (positive ? (Width - WallInset - centerX) : (centerX - WallInset))
                : (positive ? (Height - WallInset - centerY) : (centerY - WallInset));
            return (float)Math.Min(distance, MaximumScanDistance);
        }

        public string IdentityLine()
        {
            string line = "name=" + RoomName + " guid=" + GuidText() + " roomId=" + RoomId().ToString(CultureInfo.InvariantCulture)
                + " size=" + Width.ToString(CultureInfo.InvariantCulture) + "x" + Height.ToString(CultureInfo.InvariantCulture)
                + " category=ENTRANCE exits=" + ExitCount.ToString(CultureInfo.InvariantCulture) + "x" + ExitCellCount.ToString(CultureInfo.InvariantCulture)
                + " cells=" + FloorCellCount().ToString(CultureInfo.InvariantCulture)
                + " clearance=" + CenterLaneClearance().ToString("F3", CultureInfo.InvariantCulture)
                + " decorations=none";
            // Only the long-lane layouts publish the straight lanes, so the default layout's line
            // stays byte for byte the frozen g138 one while a long layout still reports both numbers.
            if (!LongAxisMetric) return line;
            return line + " laneLong=" + LongAxisClearancePositive().ToString("F3", CultureInfo.InvariantCulture)
                + "/" + LongAxisClearanceNegative().ToString("F3", CultureInfo.InvariantCulture)
                + " laneShort=" + ShortAxisClearance().ToString("F3", CultureInfo.InvariantCulture);
        }

        // Structural self-check of this layout. Runs on both ends before the arena is enabled and
        // again in the offline contract entry, so a wrong size/exit/gate can never be "fixed" by a
        // silent fallback to the natural room, and a layout can never serve an entry in a room that
        // does not really give it the lane it was added for.
        public bool Validate(out string failure)
        {
            failure = null;
            if (Width <= 0 || Height <= 0) { failure = "arena size " + Width + "x" + Height; return false; }
            if (ExitCellY != 0 || ExitCellX0 < 0 || ExitCellX1 != ExitCellX0 + 1 || ExitCellX1 >= Width)
            { failure = "arena exit cells " + ExitCellX0 + "," + ExitCellX1 + "," + ExitCellY; return false; }
            int cells = 0;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (!CellIsFloor(x, y)) { failure = "arena cell " + x + "," + y + " is not open floor"; return false; }
                    cells++;
                }
            if (cells != CellCount()) { failure = "arena cell count " + cells + " != " + CellCount(); return false; }
            if (LongAxisMetric)
            {
                float positive = LongAxisClearancePositive(), negative = LongAxisClearanceNegative();
                if (positive < ClearanceFloor || negative < ClearanceFloor)
                {
                    failure = "arena long-lane clearance " + positive.ToString("F3", CultureInfo.InvariantCulture)
                        + "/" + negative.ToString("F3", CultureInfo.InvariantCulture) + " < "
                        + ClearanceFloor.ToString("F3", CultureInfo.InvariantCulture);
                    return false;
                }
            }
            else if (CenterLaneClearance() < ClearanceFloor)
            { failure = "arena lane clearance " + CenterLaneClearance().ToString("F3", CultureInfo.InvariantCulture); return false; }
            if (!MatchesInstance(InstanceId) || !MatchesCase(HeavyPressureCaseId)
                || !MatchesCase(TeammateStraightCaseId))
            { failure = "arena entry binding " + InstanceId + "/" + HeavyPressureCaseId + "/" + TeammateStraightCaseId; return false; }
            if (GuidText().Length < guidPrefix.Length + 16) { failure = "arena guid " + GuidText(); return false; }
            if (RoomId() <= 0) { failure = "arena room id " + RoomId(); return false; }
            return true;
        }
    }

    // The room every instance admitted before this change has measured in, built from the literals
    // above so its guid prefix, room id, 23.333333 diagonal clearance and identity line are the
    // frozen g138 ones rather than a restatement of them.
    public static readonly Layout Default = new Layout("default", RoomName, RoomWidth, RoomHeight,
        ExitCellX0, ExitCellX1, RequiredClearanceFloor, false, GuidPrefix, IdentityNamespace);

    // The long-lane room. Nothing admits it yet: switching an entry onto it is the separate wiring
    // step, and until then `LayoutFor` returns `Default` for every admitted id.
    public static readonly Layout LongLane = new Layout(LongLaneKey, LongLaneRoomName, LongLaneWidth,
        LongLaneHeight, LongLaneExitCellX0, LongLaneExitCellX1, LongLaneRequiredClearanceFloor, true,
        LongLaneGuidPrefix, LongLaneIdentityNamespace);

    // The tall-lane room (#64). It exists to give the DraGun negative-space bullets their measured
    // 360-tick straight downward flight; its own clearance floor is the default layout's, because
    // this layout adds height, not a lower bar.
    public static readonly Layout TallLane = new Layout(TallLaneKey, TallLaneRoomName, TallLaneWidth,
        TallLaneHeight, TallLaneExitCellX0, TallLaneExitCellX1, TallLaneRequiredClearanceFloor, true,
        TallLaneGuidPrefix, TallLaneIdentityNamespace);

    // The admission list *is* the layout decision: every admitted id carries the layout its entry
    // measures in, so `MatchesInstance`, `LayoutFor` and the room the fixture really builds cannot
    // disagree, and no id can silently inherit another entry's geometry.
    private sealed class Admission
    {
        public readonly string Id;
        public readonly Layout Layout;
        public Admission(string id, Layout layout) { Id = id; Layout = layout; }
    }

    private static readonly Admission[] Admissions = {
        new Admission(InstanceId, Default),
        new Admission(RedShotgunInstanceId, Default),
        new Admission(BulletKingInstanceId, Default),
        new Admission(BulletKingPatternInstanceId, Default),
        new Admission(CrazySpinInstanceId, Default),
        new Admission(ChancebulonMouthInstanceId, Default),
        new Admission(ChancebulonRingInstanceId, Default),
        new Admission(BoomerangInstanceId, Default),
        new Admission(InputGuidedInstanceId, Default),
        new Admission(RobotechInstanceId, Default),
        // #43: the grenade's own measured plane reach over two landing bounces is 28.8328152
        // units, which the default 40x30 room's 19-unit long axis cannot provide
        // (measured positiveClearance=4.0 in build/native43a).
        new Admission(GrenadeInstanceId, LongLane),
        new Admission(InstantRoomInstanceId, Default),
        // #42: the tachyon endpoint distance this entry must clear is 32 units; same reason as #43.
        new Admission(TachyonInstanceId, LongLane),
        new Admission(InstantSingleInstanceId, Default),
        // #46: the beam this entry measures is really 22.25 units long (90 bones at the original's
        // own 0.25 unit spacing; the run's own plan measured pathLength=21.5472679) and the
        // fixture's lane gate requires `reach + 2` = 24.25 units of clearance in **both**
        // directions. The default 40x30 room's own centre lane is 23.333 units (see
        // `CenterLaneClearance()` above), i.e. shorter than the beam itself, so there the gate can
        // never be satisfied by any angle or origin -- the measured run
        // (build/native46-motion-20261018-094226Z native/A/realplay.log:122) failed on
        // "positive=14.731 required=24.250" and no beam was ever fired. Same "bigger room, not a
        // weaker predicate" reason as #42/#43/#47/#64: no instance's own `requiredClearance` moves
        // and the clearance gate stays.
        new Admission(RaidenBeamInstanceId, LongLane),
        // #47: the black hole's own field radius requirement is 31 units, which the default
        // 40x30 room's 19-unit long axis cannot provide (measured positive=8.000 in build/native47a).
        new Admission(BlackHoleInstanceId, LongLane),
        new Admission(TrailZoneInstanceId, Default),
        new Admission(PurpleWizardKnightInstanceId, Default),
        new Admission(PurpleWizardMageInstanceId, Default),
        new Admission(PurpleWizardBardInstanceId, Default),
        new Admission(PurpleWizardRogueInstanceId, Default),
        // #64: these two entries' WiggleBullets fly at Direction -90 (straight down) at Speed 6 =
        // 0.1 units/tick, and the ticket's closing condition needs the bullet's own 360-tick Vanish,
        // i.e. 36 units of straight downward travel. The default 40x30 room's own wall stopped every
        // bullet at 235 ticks (measured longestNativeLifetimeTicks=235.0, fullLifetimeShots=0), so
        // the required lifetime was never reachable there. Same "bigger room, not a weaker
        // predicate" reason as #42/#43/#47, but on the room's HEIGHT rather than its long axis.
        new Admission(DraGunWiggleInstanceId, TallLane),
        new Admission(DraGunPatternInstanceId, TallLane),
        new Admission(BossIntroBlobulordInstanceId, Default),
        new Admission(ShotgrubGrubInstanceId, Default),

        new Admission(LeadMaidenInstanceId, Default),
        new Admission(ChainGunnerInstanceId, Default),
        new Admission(ChainGunnerLiveInstanceId, Default),
        // #52: both waves are 4-5 bullets at speed 5 fired from the room centre, so the default 40x30
        // room holds the whole two-wave pattern (the widest offset is 40 degrees at 5 units/s, i.e.
        // well inside the room's half-extents over the observed flight).
        new Admission(BlueShotgunInstanceId, Default),
        new Admission(DragunRocketBurstInstanceId, Default),
        new Admission(DragunRocketShrapnelInstanceId, Default),

        new Admission(TankTreaderInstanceId, Default),
        // #57: the ring is 32 bullets at speed 10 fired radially from wherever the parent died, and the
        // parent itself is one aimed bullet at speed 10; neither leg needs a longer lane than the
        // default room already provides, so this entry keeps the default layout.
        new Admission(GatlingGullBigShotInstanceId, Default),
        new Admission(MineFlayerInstanceId, Default),
        new Admission(MetalGearRatLaserInstanceId, Default),
        new Admission(DemonWallSpewInstanceId, Default),
        new Admission(ProjectileTrapInstanceId, Default),
        new Admission(HelicopterLightningInstanceId, Default),
        new Admission(CircleBurstChallengeInstanceId, Default),
        new Admission(CoalPartsPoseInstanceId, Default),
        new Admission(MouserPartsDeathInstanceId, Default),
        new Admission(MeduziStoneEyesInstanceId, Default),
        new Admission(SnakeGuyPartsPoseInstanceId, Default),
        new Admission(DynamitePartsPoseInstanceId, Default),
        new Admission(ReplicaHitInstanceId, Default),
        // #78: the Old King entrance/fight/death sequence is staged at the room's centre, so the frozen
        // default 40x30 peer-identical room is what this entry measures in; no layout change is requested.
        new Admission(BossPresentationOldKingInstanceId, Default),
        new Admission(BossPresentationBeholsterInstanceId, Default),
        new Admission(BossIntroGlitchBeholsterInstanceId, Default),
        new Admission(BossPresentationGorgunInstanceId, Default),
        new Admission(BossPresentationHighpriestInstanceId, Default),
        new Admission(BossPresentationWallmongerInstanceId, Default),
        new Admission(BossPresentationMineflayerInstanceId, Default),
        // #88: the Treadnaught entrance/fight/death sequence is staged at the frozen room's centre.
        new Admission(BossPresentationTreadnaughtInstanceId, Default),
        // #93: the Advanced Dragun entry stages baby merge, gold swap and advanced death at the centre.
        new Admission(BossPresentationAdvancedDragunInstanceId, Default),
        new Admission(BossPresentationKillpillarsInstanceId, Default),
        new Admission(BossPresentationAmmocondaInstanceId, Default),
        // #94: 3edd1e3 registered the runner whitelists but not this C# admission table; without this row the
        // probe's startup boundary exits 86 before any fixture work (arena requested but not admitted).
        new Admission(BossPresentationRatInstanceId, Default),
        // #79: the twins presentation entry stages both bodies at the same frozen default room centre.
        new Admission(BossPresentationTwinsInstanceId, Default),
        new Admission(BossPresentationBulletKingInstanceId, Default),
        // #80: the Gatling Gull presentation entry stages the entrance/death/outro at the same centre.
        new Admission(BossIntroGullInstanceId, Default),
        // #86: the Cannonbalrog entry measures in the same frozen peer-identical room.
        new Admission(BossPresentationCannonbalrogInstanceId, Default),
        // #92: the High Dragun entry measures in the same frozen peer-identical room.
        new Admission(BossPresentationDragunInstanceId, Default),
    };

    // The layout this launch measures in. It is a pure function of the instance id, so both peers
    // derive the same room from the same launch identity; before any selection it is the frozen
    // default, which is what the offline contract entry reads.
    private static Layout current = Default;

    public static Layout Current { get { return current; } }

    // Pure: no launch argument, no ticket number and no mutable preference decides the layout.
    public static Layout LayoutFor(string instanceId)
    {
        for (int i = 0; i < Admissions.Length; i++)
            if (string.Equals(instanceId, Admissions[i].Id, StringComparison.Ordinal)) return Admissions[i].Layout;
        return Default;
    }

    public static Layout SelectFor(string instanceId)
    {
        current = LayoutFor(instanceId);
        return current;
    }

    // FNV-1a over UTF-8: the same text gives the same identity on every peer and every build.
    public static ulong Hash64(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
        ulong hash = 14695981039346656037UL;
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 1099511628211UL;
        }
        return hash;
    }

    // Deterministic prototype identity: `DungeonLayoutCodec.PrototypeKey` is
    // GUID + "\n" + name + "\n" + Width + "x" + Height, so both ends resolving the same key is what
    // makes the client's layout replay consume the same room the host generated. Everything below
    // reads the *selected* layout (`Current`); a launch that selected nothing keeps `Default`, i.e.
    // exactly the frozen g138 identity.
    public static string GuidText()
    {
        return current.GuidText();
    }

    public static int RoomId()
    {
        return current.RoomId();
    }

    public static string CurrentRoomName() { return current.RoomName; }
    public static int CurrentWidth() { return current.Width; }
    public static int CurrentHeight() { return current.Height; }
    public static int CurrentExitCellX0() { return current.ExitCellX0; }
    public static int CurrentExitCellX1() { return current.ExitCellX1; }

    public static bool IsRequested(string value)
    {
        return string.Equals(value, RequestedValue, StringComparison.Ordinal);
    }

    public static bool MatchesInstance(string instanceId)
    {
        // The admission list above is the only thing that decides who may measure here, so the gate
        // and the layout this fixture would build for that id are read from the very same entry.
        for (int i = 0; i < Admissions.Length; i++)
            if (string.Equals(instanceId, Admissions[i].Id, StringComparison.Ordinal)) return true;
        return false;
    }

    // The instance gate is unchanged (#33/#36): the explicit argument AND the admitted instance.
    public static bool Admitted(string value, string instanceId)
    {
        return IsRequested(value) && MatchesInstance(instanceId);
    }

    // g190/g193: the two projectile cases are admitted by their own kind, each compared ordinal
    // like the instances, so neither kind's id can satisfy the other's gate and no other id is
    // admitted at all.
    public static bool MatchesCase(string caseId)
    {
        return string.Equals(caseId, HeavyPressureCaseId, StringComparison.Ordinal)
            || string.Equals(caseId, TeammateStraightCaseId, StringComparison.Ordinal);
    }

    public static bool AdmittedCase(string value, string caseId)
    {
        return IsRequested(value) && MatchesCase(caseId);
    }

    // The one gate the probe's startup boundary and the fixture's install path share: a request is
    // admitted for exactly the entries this arena was frozen for, each judged by its own kind gate.
    public static bool AdmitsRequest(string value, string instanceId, string caseId)
    {
        return Admitted(value, instanceId) || AdmittedCase(value, caseId);
    }

    // g190: the case entry's identity as this launch carries it. The instance entries' request
    // signature is frozen by the #33 contract, so the case identity cannot be threaded through that
    // call; instead the arena's own gate reads it from the same launch argument the probe read. Both
    // sides use the one key below, and the scan is pure managed code so the offline regression runs
    // it against real argument arrays instead of restating it.
    public const string CaseArgument = "-etgm-projectile-case";

    public static string CaseArgumentValue(string[] arguments)
    {
        if (arguments == null) return null;
        for (int i = 0; i + 1 < arguments.Length; i++)
            if (string.Equals(arguments[i], CaseArgument, StringComparison.Ordinal)) return arguments[i + 1];
        return null;
    }

    // The install gate as this launch really is: an admitted instance id handed over by the probe,
    // or the admitted case this launch's own arguments name. A launch that names no case falls back
    // to the instance gate alone, i.e. the #33/#36 behaviour is unchanged.
    public static bool AdmitsLaunchRequest(string value, string instanceId, string[] arguments)
    {
        return AdmitsRequest(value, instanceId, CaseArgumentValue(arguments));
    }

    // g190: the case room decision, spelled here so the live case driver and the offline regression
    // execute the same rule instead of restating it. An arena launch may only measure in the arena it
    // requested -- a case room that is not the fixture arena fails instead of quietly becoming a
    // natural-room observation. A launch without the request keeps the case's original rule.
    public static readonly int MinimumRoomDimension = 9;

    public static bool CaseRoomAccepted(bool arenaRequested, bool arenaValidated, int width, int height,
        out string failure)
    {
        failure = null;
        if (arenaRequested)
        {
            if (!arenaValidated)
            {
                failure = "fixture arena requested but not established for the case room";
                return false;
            }
            return true;
        }
        if (width < MinimumRoomDimension || height < MinimumRoomDimension)
        {
            failure = "room " + width.ToString(CultureInfo.InvariantCulture) + "x"
                + height.ToString(CultureInfo.InvariantCulture) + " is below the case's bounded arena minimum "
                + MinimumRoomDimension.ToString(CultureInfo.InvariantCulture);
            return false;
        }
        return true;
    }

    public static int CellCount()
    {
        return current.CellCount();
    }

    // Every cell of the arena is plain open floor: no pit, no wall, no decoration override. The
    // exits are the only special cells, and they are floor cells on the room border.
    public static bool CellIsFloor(int x, int y)
    {
        return current.CellIsFloor(x, y);
    }

    public static bool IsExitCell(int x, int y)
    {
        return current.IsExitCell(x, y);
    }

    public static int FloorCellCount()
    {
        return current.FloorCellCount();
    }

    // The selected layout's own diagonal clearance. For the default 40x30 with inset 1 the y edges
    // are nearer than the x edges (min(19/0.8, 14/0.6) = 23.333333), so a half-diagonal-minus-inset
    // shortcut would be wrong; the layout walks the four directions exactly like the fixture does.
    public static float CenterLaneClearance()
    {
        return current.CenterLaneClearance();
    }

    public static string IdentityLine()
    {
        return current.IdentityLine();
    }

    // Structural self-check of the selected layout. Runs on both ends before the arena is enabled and
    // again in the offline contract entry, so a wrong size/exit/gate can never be "fixed" by a
    // silent fallback to the natural room, and a long-lane entry can never be served by a room whose
    // own lane is below what that layout exists to provide.
    public static bool Validate(out string failure)
    {
        return current.Validate(out failure);
    }

    // -----------------------------------------------------------------------------------------
    // #46: how much lane a beam of a measured reach needs, and when a lane really holds it.
    //
    // The RaidenBeamController entry both *selects* its lane and *gates* the shot on this number.
    // The round that only moved the entry's admission row onto LongLane left the driver selecting
    // at a placeholder floor and then refusing the lane it had already chosen with the measured
    // 24.25 (build/native46-motion-20261018-101430Z native/A/realplay.log:113 vs :125), so both uses
    // are spelled once here and read from here. It is not a relaxation: the gate still refuses a
    // lane shorter than "reach + BeamLaneMargin", and the offline contract executes this function
    // against the run's own numbers instead of restating them.
    public const float BeamLaneMargin = 2f;

    public static float BeamLaneRequirement(float beamReach)
    {
        return beamReach + BeamLaneMargin;
    }

    // A lane holds the beam only when **both** directions really clear it: a short return lane may
    // not hide behind a long outbound one (the same rule the layout's own long-axis check uses).
    public static bool LaneHolds(float positive, float negative, float required)
    {
        return positive >= required && negative >= required;
    }
}

// ---------------------------------------------------------------------------------------------
// g143/g146: the arena's identity is a *time-dependent* fact.
//
// Measured native timing (Assembly-CSharp.dll
// C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3):
//   * `Dungeon.PostDungeonGenerationCleanup()` is a 15-byte compiler-generated iterator stub
//     (`newobj <PostDungeonGenerationCleanup>c__Iterator4` + `$this`), it does no work itself.
//   * `Dungeon+<Regenerate>c__Iterator1.MoveNext` calls `DungeonData.Apply` at IL03bd,
//     `Dungeon.PlacePlayerInRoom` at IL065c and then `Dungeon.PostDungeonGenerationCleanup` at
//     IL070c; the returned enumerator is only advanced afterwards (IL073c).
//   * `Dungeon+<PostDungeonGenerationCleanup>c__Iterator4.MoveNext` walks `data.rooms` and calls
//     `RoomHandler.PostGenerationCleanup` at IL00ca; that method sets `area.prototypeRoom` to null
//     at IL0102-IL0109.
// So the g138 measurement point (long after generation) always found the area's prototype already
// removed, and refused the room even though the floor really was T00ARENA33 on both ends. The fix
// is not to relax the identity check but to observe it at the only moment it is still live: a
// postfix on the stub, which runs after `Apply`/`PlacePlayerInRoom` and strictly before the nulling.
//
// This half is plain managed code with no Unity/game types, so the offline harness compiles the
// very same source into a normal CLR executable and runs the real capture/validation state machine
// instead of reading its wiring. The Unity half only reads live objects into an observation.
public sealed class ProjectileInstanceArenaObservation
{
    // Identity carriers, compared by reference only.
    public object Dungeon;
    public object Data;
    public object Room;
    public object Area;
    public object Prototype;
    public object Entrance;
    public object AreaLivePrototype;   // the area's prototype at observation time
    public string FloorName;

    public int RoomIndex = -1;         // the arena room's index in data.rooms
    public int PrototypeIndex = -1;    // its first-seen index in the layout prototype order

    public object[] Rooms;             // data.rooms, in order
    public object[] RoomPrototypes;    // aligned with Rooms: each room's prototype, or null
    public object[] Prototypes;        // first-seen prototype order, as DungeonLayoutCodec writes it

    // Frozen fields, read at observation time so later drift is detectable.
    public string PrototypeName;
    public string PrototypeGuid;
    public int PrototypeRoomId = int.MinValue;
    public int PrototypeWidth;
    public int PrototypeHeight;
    public int PrototypeCategory = int.MinValue;
    public string AreaName;
    public int AreaWidth;
    public int AreaHeight;
    public int AreaCategory = int.MinValue;

    // Set only when the observation itself is unusable; a snapshot with a failure is never stored.
    public string Failure;
}

// The whole decision surface of the measurement gate. It holds at most one captured identity and
// answers one question: is the room measured now still the exact object the native cleanup saw,
// with nothing about the floor changed in between? It never writes to the game.
public static class ProjectileInstanceArenaCleanupContract
{
    // Mirrors `PrototypeDungeonRoom.RoomCategory.ENTRANCE`. The fixture re-checks the live enum
    // against this before installing, so a renumbered game enum fails loudly instead of quietly
    // matching some other category.
    public const int EntranceCategory = 7;

    public const string NoCapture = "no-cleanup-capture";
    public const string Active = "cleanup-capture-active";

    private static ProjectileInstanceArenaObservation capture;

    public static string State = NoCapture;
    public static int Ignored;      // cleanups on floors the fixture flow never reached
    public static int Captures;     // cleanups that did carry the arena prototype
    public static int Superseded;   // earlier captures dropped by a later cleanup

    public static ProjectileInstanceArenaObservation Capture { get { return capture; } }

    public static MethodInfo ResolveCleanupMethod(Type dungeonType)
    {
        if (dungeonType == null) throw new ArgumentNullException("dungeonType");
        MethodInfo method = dungeonType.GetMethod("PostDungeonGenerationCleanup",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, Type.EmptyTypes, null);
        if (method == null || method.ReturnType != typeof(IEnumerator) || method.ContainsGenericParameters)
            throw new MissingMethodException(dungeonType.FullName, "IEnumerator PostDungeonGenerationCleanup()");
        return method;
    }

    // Called from the fixture at Request/Install, at Uninstall, and whenever this helper builds a
    // new flow: no upper layer may inherit a previous floor's success.
    public static void Reset()
    {
        capture = null;
        State = NoCapture;
        Ignored = 0;
        Captures = 0;
        Superseded = 0;
    }

    // An empty cleanup can be unrelated, or a repeat after native code already removed the
    // captured floor's prototypes. Only the unrelated cleanup may preserve an active capture.
    public static void IgnoreCleanup(object dungeon, object data)
    {
        ProjectileInstanceArenaObservation current = capture;
        if (current != null
            && ((dungeon != null && object.ReferenceEquals(current.Dungeon, dungeon))
                || (data != null && object.ReferenceEquals(current.Data, data))))
        {
            Superseded++;
            Invalidate("repeated-cleanup-without-prototype");
            return;
        }
        Ignored++;
    }

    // The fixture could not read the live objects at all. Stays invalid until the next Reset.
    public static void Fail(string reason)
    {
        Invalidate(reason == null ? "cleanup-observation-failed" : reason);
    }

    public static void Observe(ProjectileInstanceArenaObservation observation)
    {
        if (observation == null) { Invalidate("cleanup-observation-missing"); return; }
        // Defensive: a snapshot that names no room cannot prove anything about a room.
        if (observation.Room == null) { Invalidate("cleanup-observation-without-room"); return; }
        Captures++;
        if (observation.Failure != null) { Invalidate(observation.Failure); return; }
        if (State == NoCapture)
        {
            capture = observation;
            State = Active;
            return;
        }
        // A second cleanup that still carries the arena prototype. The earlier identity is dropped
        // explicitly and the state stays invalid, so a stale capture can never satisfy a later
        // measurement and a re-entrant cleanup cannot be mistaken for success.
        capture = null;
        Superseded++;
        Invalidate("repeated-cleanup:" + Captures.ToString(CultureInfo.InvariantCulture));
    }

    private static void Invalidate(string reason)
    {
        capture = null;
        if (State != null && State.StartsWith("invalid:", StringComparison.Ordinal)) return;
        State = "invalid:" + (reason == null ? "unspecified" : reason);
    }

    public static string Describe()
    {
        StringBuilder text = new StringBuilder();
        text.Append("state=").Append(State == null ? "<none>" : State)
            .Append(" captures=").Append(Captures.ToString(CultureInfo.InvariantCulture))
            .Append(" ignored=").Append(Ignored.ToString(CultureInfo.InvariantCulture))
            .Append(" superseded=").Append(Superseded.ToString(CultureInfo.InvariantCulture));
        ProjectileInstanceArenaObservation current = capture;
        if (current == null) return text.ToString();
        return text.Append(" floor=").Append(current.FloorName == null ? "<none>" : current.FloorName)
            .Append(" roomIndex=").Append(current.RoomIndex.ToString(CultureInfo.InvariantCulture))
            .Append(" prototypeIndex=").Append(current.PrototypeIndex.ToString(CultureInfo.InvariantCulture))
            .Append(" rooms=").Append(current.Rooms == null ? 0 : current.Rooms.Length)
            .ToString();
    }

    // Both the captured and the measured side must still carry the frozen arena identity: a wrong
    // prototype object, a renamed same-shaped fake, or a drifted area all fail here. The expected
    // geometry is read from the *selected* layout, i.e. the same room this launch is building.
    private static string FrozenIdentity(ProjectileInstanceArenaObservation observation, string side)
    {
        if (!string.Equals(observation.PrototypeName, ProjectileInstanceArenaPlan.CurrentRoomName(), StringComparison.Ordinal))
            return side + " prototype name " + (observation.PrototypeName == null ? "<none>" : observation.PrototypeName);
        if (!string.Equals(observation.PrototypeGuid, ProjectileInstanceArenaPlan.GuidText(), StringComparison.Ordinal))
            return side + " prototype guid " + (observation.PrototypeGuid == null ? "<none>" : observation.PrototypeGuid);
        if (observation.PrototypeRoomId != ProjectileInstanceArenaPlan.RoomId())
            return side + " prototype roomId " + observation.PrototypeRoomId.ToString(CultureInfo.InvariantCulture);
        if (observation.PrototypeWidth != ProjectileInstanceArenaPlan.CurrentWidth()
            || observation.PrototypeHeight != ProjectileInstanceArenaPlan.CurrentHeight())
            return side + " prototype size " + observation.PrototypeWidth.ToString(CultureInfo.InvariantCulture)
                + "x" + observation.PrototypeHeight.ToString(CultureInfo.InvariantCulture);
        if (observation.PrototypeCategory != EntranceCategory)
            return side + " prototype category " + observation.PrototypeCategory.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(observation.AreaName, ProjectileInstanceArenaPlan.CurrentRoomName(), StringComparison.Ordinal))
            return side + " area name " + (observation.AreaName == null ? "<none>" : observation.AreaName);
        if (observation.AreaWidth != ProjectileInstanceArenaPlan.CurrentWidth()
            || observation.AreaHeight != ProjectileInstanceArenaPlan.CurrentHeight())
            return side + " area size " + observation.AreaWidth.ToString(CultureInfo.InvariantCulture)
                + "x" + observation.AreaHeight.ToString(CultureInfo.InvariantCulture);
        if (observation.AreaCategory != EntranceCategory)
            return side + " area category " + observation.AreaCategory.ToString(CultureInfo.InvariantCulture);
        return null;
    }

    // The measurement gate. `live` is the current floor read the same way the capture was, and
    // `fixturePrototype` is the object this fixture built. A live `area.prototypeRoom` that the
    // native cleanup already nulled is the expected state and can never satisfy this on its own:
    // without a capture the gate fails before it looks at anything else.
    public static bool Evaluate(ProjectileInstanceArenaObservation live, object fixturePrototype,
        out string failure, out int roomIndex, out int prototypeIndex)
    {
        failure = null;
        roomIndex = -1;
        prototypeIndex = -1;
        ProjectileInstanceArenaObservation captured = capture;
        if (State != Active || captured == null) { failure = Describe(); return false; }
        if (fixturePrototype == null) { failure = "arena prototype missing"; return false; }
        if (!object.ReferenceEquals(captured.Prototype, fixturePrototype))
        { failure = "the cleanup capture belongs to a different prototype object"; return false; }
        if (!object.ReferenceEquals(captured.AreaLivePrototype, captured.Prototype))
        { failure = "the cleanup capture did not see the fixture prototype on the area itself"; return false; }
        string frozen = FrozenIdentity(captured, "captured");
        if (frozen != null) { failure = frozen; return false; }
        if (live == null) { failure = "no live dungeon observation"; return false; }
        string drifted = FrozenIdentity(live, "live");
        if (drifted != null) { failure = drifted; return false; }
        if (!object.ReferenceEquals(live.Dungeon, captured.Dungeon))
        { failure = "the dungeon instance changed since the native cleanup"; return false; }
        if (!object.ReferenceEquals(live.Data, captured.Data))
        { failure = "the generated dungeon data changed since the native cleanup"; return false; }
        if (!string.Equals(live.FloorName, captured.FloorName, StringComparison.Ordinal))
        { failure = "the floor prefab changed since the native cleanup (" + (live.FloorName == null ? "<none>" : live.FloorName)
            + " != " + (captured.FloorName == null ? "<none>" : captured.FloorName) + ")"; return false; }
        if (live.Room == null || !object.ReferenceEquals(live.Room, captured.Room))
        { failure = "the measured room is not the room the native cleanup captured"; return false; }
        if (live.Area == null || !object.ReferenceEquals(live.Area, captured.Area))
        { failure = "the measured cell area is not the area the native cleanup captured"; return false; }
        if (!object.ReferenceEquals(live.Entrance, captured.Entrance) || !object.ReferenceEquals(live.Entrance, live.Room))
        { failure = "the arena room is no longer the generated entrance"; return false; }
        if (captured.Rooms == null || live.Rooms == null || live.Rooms.Length != captured.Rooms.Length)
        { failure = "the generated room list changed since the native cleanup"; return false; }
        for (int i = 0; i < live.Rooms.Length; i++)
            if (!object.ReferenceEquals(live.Rooms[i], captured.Rooms[i]))
            { failure = "generated room " + i.ToString(CultureInfo.InvariantCulture) + " is not the room the native cleanup captured"; return false; }
        if (captured.RoomIndex < 0 || captured.RoomIndex >= captured.Rooms.Length
            || !object.ReferenceEquals(captured.Rooms[captured.RoomIndex], captured.Room))
        { failure = "the captured room index is inconsistent with the captured room list"; return false; }
        if (captured.RoomPrototypes == null || live.RoomPrototypes == null
            || live.RoomPrototypes.Length != captured.RoomPrototypes.Length)
        { failure = "the generated room prototype snapshot is incomplete"; return false; }
        for (int i = 0; i < live.RoomPrototypes.Length; i++)
            if (live.RoomPrototypes[i] != null && !object.ReferenceEquals(live.RoomPrototypes[i], captured.RoomPrototypes[i]))
            { failure = "generated room " + i.ToString(CultureInfo.InvariantCulture) + " now carries a different prototype"; return false; }
        if (captured.Prototypes == null || captured.PrototypeIndex < 0
            || captured.PrototypeIndex >= captured.Prototypes.Length
            || !object.ReferenceEquals(captured.Prototypes[captured.PrototypeIndex], captured.Prototype))
        { failure = "the captured first-seen prototype index is inconsistent"; return false; }
        if (live.AreaLivePrototype != null && !object.ReferenceEquals(live.AreaLivePrototype, captured.Prototype))
        { failure = "the measured area carries a prototype the native cleanup did not capture"; return false; }
        roomIndex = captured.RoomIndex;
        prototypeIndex = captured.PrototypeIndex;
        return true;
    }
}

#if !ETGM_ARENA_PLAN_ONLY
// The Unity half: builds the prototype, builds a fresh flow around it and owns the generator hook.
// Nothing here allocates per frame; it runs once at probe startup plus once per castle generation.
public static class ProjectileInstanceArena
{
    // Only this helper's own owner may be detached by `Uninstall`; the fixture never unpatches
    // somebody else's Harmony owner (nor the product's).
    public const string HookOwner = "com.local.etg.realplay.arena33";
    public const string FlowName = "etgm_arena33_flow";
    private const string FloorPrefabCastle = "base_castle";
    private const string FloorPrefabGungeon = "base_gungeon";

    public static bool Enabled;
    public static string LastResult = "not-requested";
    public static int Installations;

    private static Action<string> sink;
    private static Harmony hooks;
    private static PrototypeDungeonRoom prototype;
    private static DungeonFlow assignedFlow;
    // Every Unity object this helper allocates is registered here at creation time: a flow that is
    // never assigned (BuildFlow failure), a flow replaced by a later generation, and the prototype
    // all stay reachable until Uninstall destroys them.
    private static readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

    public static PrototypeDungeonRoom Prototype { get { return prototype; } }

    // `value` is the raw launch argument: anything that is not the admitted value keeps the arena
    // off (default off), and the admitted value handed over for an identity this arena was not
    // frozen for is refused here as well as at the probe's startup boundary. The request signature
    // itself is the frozen #33/#36 one; g190's heavy-pressure case and g193's teammate case are
    // admitted through the case argument this same launch carries (the probe read the identical
    // key), so an instance id can never be smuggled in as a case and a case id can never pass as
    // an instance.
    public static bool Request(string value, string instanceId, Action<string> log)
    {
        sink = log;
        // Every request starts from a clean identity: a capture from an earlier launch or floor must
        // never be inherited by this one.
        ProjectileInstanceArenaCleanupContract.Reset();
        if (!ProjectileInstanceArenaPlan.IsRequested(value))
        {
            Enabled = false;
            LastResult = "not-requested:" + (value == null ? "<none>" : value);
            return false;
        }
        string[] launchArguments = Environment.GetCommandLineArgs();
        string launchCase = ProjectileInstanceArenaPlan.CaseArgumentValue(launchArguments);
        if (!ProjectileInstanceArenaPlan.AdmitsLaunchRequest(value, instanceId, launchArguments))
        {
            // A wrong entry must fail loudly upstream; this helper must never widen the arena to
            // another entry, whichever kind the identity was passed in.
            Enabled = false;
            LastResult = "refused-entry:" + (instanceId == null ? "<none>" : instanceId)
                + "/" + (launchCase == null ? "<none>" : launchCase);
            Report("PROJECTILE-INSTANCE-ARENA refused entry instance=" + (instanceId == null ? "<none>" : instanceId)
                + " launch-case=" + (launchCase == null ? "<none>" : launchCase)
                + " admitted=" + ProjectileInstanceArenaPlan.InstanceId + ","
                + ProjectileInstanceArenaPlan.RedShotgunInstanceId + ","
                + ProjectileInstanceArenaPlan.HeavyPressureCaseId + ","
                + ProjectileInstanceArenaPlan.TeammateStraightCaseId);
            return false;
        }
        string failure;
        // The layout is chosen from the admitted identity itself, before anything is validated or
        // built, so the prototype, the identity line both peers publish and the self-check all read
        // the same room. A launch admitted as a case (no instance id) keeps the default layout.
        ProjectileInstanceArenaPlan.SelectFor(instanceId);
        if (!ProjectileInstanceArenaPlan.Validate(out failure))
        {
            Enabled = false;
            LastResult = "invalid-plan:" + failure;
            Report("PROJECTILE-INSTANCE-ARENA invalid-plan " + failure);
            return false;
        }
        Enabled = true;
        return Install();
    }

    private static bool Install()
    {
        if (hooks != null)
        {
            Installations++;
            LastResult = "already-installed";
            return true;
        }
        try
        {
            // The plain-CLR contract carries `RoomCategory.ENTRANCE` as a numeric constant, so the
            // live enum is re-checked here: a renumbered game enum must fail the install instead of
            // quietly matching some other category.
            int entranceCategory = (int)PrototypeDungeonRoom.RoomCategory.ENTRANCE;
            if (entranceCategory != ProjectileInstanceArenaCleanupContract.EntranceCategory)
                throw new InvalidDataException("PrototypeDungeonRoom.RoomCategory.ENTRANCE is "
                    + entranceCategory.ToString(CultureInfo.InvariantCulture));
            ProjectileInstanceArenaCleanupContract.Reset();
            prototype = BuildPrototype();
            hooks = new Harmony(HookOwner);
            ConstructorInfo ctor = typeof(LoopDungeonGenerator).GetConstructor(new Type[] { typeof(Dungeon), typeof(int) });
            if (ctor == null) throw new MissingMethodException("LoopDungeonGenerator(Dungeon,int)");
            hooks.Patch(ctor, null, new HarmonyMethod(typeof(ProjectileInstanceArena).GetMethod("Postfix")), null);
            // The identity capture. `PostDungeonGenerationCleanup` is the last moment the generated
            // rooms still carry their prototypes, and the hook only reads them.
            MethodInfo cleanup = ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(typeof(Dungeon));
            hooks.Patch(cleanup, null, new HarmonyMethod(typeof(ProjectileInstanceArena).GetMethod("CleanupPostfix")), null);
            Installations++;
            LastResult = "installed";
            Report("PROJECTILE-INSTANCE-ARENA installed " + ProjectileInstanceArenaPlan.IdentityLine()
                + " owner=" + HookOwner
                + " scope=" + FloorPrefabCastle + "/" + FloorPrefabGungeon + " non-foyer generation only"
                + " cleanupHook=" + cleanup.Name + "() capturesIdentityAtNativeCleanup");
            Report("PROJECTILE-INSTANCE-ARENA prototype " + DescribePrototype(prototype));
            return true;
        }
        catch (Exception error)
        {
            LastResult = "install-failed:" + error.GetType().Name + ":" + error.Message;
            Report("PROJECTILE-INSTANCE-ARENA install-failed " + error);
            Uninstall();
            Enabled = false;
            return false;
        }
    }

    // Release is called exactly once from `RealPlayProbe.Finish` after the run result is known and
    // before the probe quits; it must never throw there, so each step is reported instead. Every
    // object this fixture allocated lives in `owned` from the moment it was created, so repeated
    // generation, an overwritten `assignedFlow` and a half-built flow can never leave an orphan.
    public static void Uninstall()
    {
        string released = "prototype=" + (prototype == null ? "none" : prototype.name)
            + " flow=" + (assignedFlow == null ? "none" : assignedFlow.name)
            + " owned=" + owned.Count;
        if (hooks != null)
        {
            try { hooks.UnpatchSelf(); }
            catch (Exception error) { Report("PROJECTILE-INSTANCE-ARENA unpatch-failed " + error.GetType().Name); }
            hooks = null;
        }
        prototype = null;
        assignedFlow = null;
        // Release clears the captured identity as well: a later measurement may not inherit this
        // run's successful capture.
        ProjectileInstanceArenaCleanupContract.Reset();
        for (int i = 0; i < owned.Count; i++)
        {
            UnityEngine.Object item = owned[i];
            if (item == null) continue;
            try { UnityEngine.Object.Destroy(item); }
            catch (Exception error) { Report("PROJECTILE-INSTANCE-ARENA destroy-failed " + error.GetType().Name); }
        }
        owned.Clear();
        Enabled = false;
        if (Installations > 0) Report("PROJECTILE-INSTANCE-ARENA released owner=" + HookOwner + " " + released);
    }

    // The measurement room must be exactly the arena this fixture built, and it must be the floor's
    // generated entrance (the party's normal start position). No silent fall back to a natural room.
    //
    // The identity is not read from the live room here, because the native
    // `Dungeon.PostDungeonGenerationCleanup` iterator has already nulled `area.prototypeRoom` by the
    // time this runs. It comes from the read-only capture the cleanup hook took while it was live,
    // and this call only proves that nothing about that room, its index, its floor or its area has
    // changed since. A missing capture therefore fails even when the live room looks right.
    public static bool Validate(RoomHandler room, out string failure, out int roomIndex, out int prototypeIndex)
    {
        failure = null;
        roomIndex = -1;
        prototypeIndex = -1;
        if (!Enabled) { failure = "arena was not requested by this launch"; return false; }
        if (prototype == null) { failure = "arena prototype missing"; return false; }
        int entranceCategory = (int)PrototypeDungeonRoom.RoomCategory.ENTRANCE;
        if (entranceCategory != ProjectileInstanceArenaCleanupContract.EntranceCategory)
        {
            failure = "game entrance category " + entranceCategory.ToString(CultureInfo.InvariantCulture)
                + " != plan " + ProjectileInstanceArenaCleanupContract.EntranceCategory.ToString(CultureInfo.InvariantCulture);
            return false;
        }
        if (room == null || room.area == null) { failure = "no current room"; return false; }
        ProjectileInstanceArenaObservation live = LiveObservation(room);
        bool ok = ProjectileInstanceArenaCleanupContract.Evaluate(live, prototype, out failure, out roomIndex, out prototypeIndex);
        Report("PROJECTILE-INSTANCE-ARENA measure " + ProjectileInstanceArenaCleanupContract.Describe()
            + " livePrototype=" + (live.AreaLivePrototype == null ? "null" : "set")
            + " ok=" + (ok ? 1 : 0));
        return ok;
    }

    // Exactly the first-seen order `DungeonLayoutCodec.Prototypes` writes into the layout index.
    // Only meaningful while the prototypes are still live, i.e. at the cleanup capture.
    private static int PrototypeIndex(DungeonData data, PrototypeDungeonRoom room)
    {
        List<PrototypeDungeonRoom> seen = new List<PrototypeDungeonRoom>();
        foreach (RoomHandler candidate in data.rooms)
        {
            PrototypeDungeonRoom candidateRoom = candidate == null || candidate.area == null
                ? null : candidate.area.prototypeRoom;
            if (candidateRoom == null || seen.Contains(candidateRoom)) continue;
            if (object.ReferenceEquals(candidateRoom, room)) return seen.Count;
            seen.Add(candidateRoom);
        }
        return -1;
    }

    // -----------------------------------------------------------------------------------------
    // Read-only observation of the live floor. Every method below only reads game state; nothing
    // here writes a prototype back, resumes a coroutine, or reorders native generation.
    private static void FillPrototype(ProjectileInstanceArenaObservation observation)
    {
        observation.Prototype = prototype;
        observation.PrototypeName = prototype.name;
        observation.PrototypeGuid = prototype.GUID;
        observation.PrototypeRoomId = prototype.RoomId;
        observation.PrototypeWidth = prototype.Width;
        observation.PrototypeHeight = prototype.Height;
        observation.PrototypeCategory = (int)prototype.category;
    }

    // The generated room list, in order, with each room's prototype as it stands right now. After
    // the native cleanup every entry here is null, and that is exactly the expected state; what
    // matters is that no entry has been replaced by a *different* object.
    private static void FillRoomList(ProjectileInstanceArenaObservation observation, DungeonData data)
    {
        List<RoomHandler> rooms = data.rooms;
        observation.Rooms = new object[rooms.Count];
        observation.RoomPrototypes = new object[rooms.Count];
        List<object> order = new List<object>();
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomHandler candidate = rooms[i];
            PrototypeDungeonRoom live = candidate == null || candidate.area == null
                ? null : candidate.area.prototypeRoom;
            observation.Rooms[i] = candidate;
            observation.RoomPrototypes[i] = live;
            if (live == null) continue;
            bool seen = false;
            for (int j = 0; j < order.Count; j++)
                if (object.ReferenceEquals(order[j], live)) { seen = true; break; }
            if (!seen) order.Add(live);
        }
        observation.Prototypes = order.ToArray();
        observation.Entrance = data.Entrance;
    }

    private static void FillArea(ProjectileInstanceArenaObservation observation, RoomHandler room)
    {
        if (room == null || room.area == null) return;
        observation.Room = room;
        observation.Area = room.area;
        observation.AreaLivePrototype = room.area.prototypeRoom;
        observation.AreaName = room.area.PrototypeRoomName;
        observation.AreaWidth = room.area.dimensions.x;
        observation.AreaHeight = room.area.dimensions.y;
        observation.AreaCategory = (int)room.area.PrototypeRoomCategory;
    }

    // The live side of the comparison: the same fields, read at measurement time. The prototype
    // index is deliberately left as captured, because the native cleanup has already removed the
    // references the first-seen order is computed from.
    private static ProjectileInstanceArenaObservation LiveObservation(RoomHandler room)
    {
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        DungeonData data = dungeon == null ? null : dungeon.data;
        ProjectileInstanceArenaObservation observation = new ProjectileInstanceArenaObservation();
        observation.Dungeon = dungeon;
        observation.FloorName = dungeon == null ? null : dungeon.name;
        observation.Data = data;
        FillPrototype(observation);
        if (data == null || data.rooms == null)
        {
            observation.Rooms = new object[0];
            observation.RoomPrototypes = new object[0];
            observation.Prototypes = new object[0];
        }
        else
        {
            FillRoomList(observation, data);
        }
        FillArea(observation, room);
        observation.RoomIndex = data == null || data.rooms == null || room == null ? -1 : data.rooms.IndexOf(room);
        observation.Entrance = data == null ? null : data.Entrance;
        return observation;
    }

    // The exact native timing this fixture depends on. `Dungeon.PostDungeonGenerationCleanup()` is
    // a compiler-generated iterator stub: it runs after `DungeonData.Apply` and
    // `Dungeon.PlacePlayerInRoom`, it does no work itself, and the enumerator it returns is only
    // advanced afterwards. It is that later advancement which walks `data.rooms` and calls
    // `RoomHandler.PostGenerationCleanup`, whose IL0102-IL0109 nulls `area.prototypeRoom`. A
    // postfix on the stub therefore still sees the live identity, and it only reads.
    public static void CleanupPostfix(Dungeon __instance)
    {
        if (!Enabled || prototype == null) return;
        CaptureAtCleanup(__instance);
    }

    // Never throws into native generation, and never lets a half-read observation look like a
    // successful one: an exception invalidates the capture instead of leaving the previous state.
    private static void CaptureAtCleanup(Dungeon dungeon)
    {
        try
        {
            DungeonData data = dungeon == null ? null : dungeon.data;
            if (data == null || data.rooms == null)
            {
                ProjectileInstanceArenaCleanupContract.IgnoreCleanup(dungeon, data);
                return;
            }
            ProjectileInstanceArenaObservation observation = new ProjectileInstanceArenaObservation();
            observation.Dungeon = dungeon;
            observation.FloorName = dungeon.name;
            observation.Data = data;
            FillPrototype(observation);
            FillRoomList(observation, data);
            int matches = 0, index = -1;
            for (int i = 0; i < observation.Rooms.Length; i++)
            {
                if (!object.ReferenceEquals(observation.RoomPrototypes[i], prototype)) continue;
                matches++;
                if (index < 0) index = i;
            }
            // A repeated cleanup of the captured floor has no prototypes left. Pass its actual
            // identity so it cannot be mistaken for an unrelated floor.
            if (matches == 0)
            {
                ProjectileInstanceArenaCleanupContract.IgnoreCleanup(dungeon, data);
                return;
            }
            FillArea(observation, (RoomHandler)observation.Rooms[index]);
            observation.RoomIndex = index;
            observation.PrototypeIndex = PrototypeIndex(data, prototype);
            if (!object.ReferenceEquals(observation.AreaLivePrototype, prototype))
                observation.Failure = "the arena room does not carry the fixture prototype at the native cleanup";
            else if (matches > 1)
                observation.Failure = "the arena prototype is bound to " + matches.ToString(CultureInfo.InvariantCulture)
                    + " generated rooms at the native cleanup";
            else if (!object.ReferenceEquals(observation.Entrance, observation.Room))
                observation.Failure = "the arena room is not the generated entrance at the native cleanup";
            else if (observation.PrototypeIndex < 0)
                observation.Failure = "the arena prototype is not in the layout prototype index at the native cleanup";
            ProjectileInstanceArenaCleanupContract.Observe(observation);
            Report("PROJECTILE-INSTANCE-ARENA cleanup-captured " + ProjectileInstanceArenaCleanupContract.Describe()
                + (observation.Failure == null ? "" : " failure=" + observation.Failure));
        }
        catch (Exception error)
        {
            ProjectileInstanceArenaCleanupContract.Fail("cleanup-capture-exception:" + error.GetType().Name);
            Report("PROJECTILE-INSTANCE-ARENA cleanup-capture-failed " + error);
        }
    }

    public static bool IsGeneratedEntrance(RoomHandler room)
    {
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        return data != null && room != null && object.ReferenceEquals(data.Entrance, room);
    }

    // Counts the generated floor's real cells inside the arena rectangle: recorded proof of "open
    // floor" for the room the native assembler produced (the prototype's own cells are all floor by
    // construction). Geometry stays guarded by the fixture's own native clearance pre-checks.
    public static void CountGeneratedCells(RoomHandler room, out int openCells, out int totalCells)
    {
        openCells = 0;
        totalCells = 0;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        if (data == null || room == null || room.area == null) return;
        IntVector2 origin = room.area.basePosition;
        for (int x = origin.x; x < origin.x + room.area.dimensions.x; x++)
            for (int y = origin.y; y < origin.y + room.area.dimensions.y; y++)
            {
                totalCells++;
                if (x < 0 || y < 0 || x >= data.Width || y >= data.Height) continue;
                CellData cell = data.cellData[x][y];
                if (cell != null && cell.type == CellType.FLOOR) openCells++;
            }
    }

    public static string DescribePrototype(PrototypeDungeonRoom room)
    {
        if (room == null) return "<none>";
        int floor = 0, cells = 0;
        PrototypeDungeonRoomCellData[] data = room.FullCellData;
        if (data != null)
            foreach (PrototypeDungeonRoomCellData cell in data)
            {
                cells++;
                if (cell != null && cell.state == CellType.FLOOR) floor++;
            }
        int exits = room.exitData == null || room.exitData.exits == null ? 0 : room.exitData.exits.Count;
        return room.name + " guid=" + (room.GUID == null ? "none" : room.GUID) + " roomId="
            + room.RoomId.ToString(CultureInfo.InvariantCulture) + " " + room.Width + "x" + room.Height
            + " category=" + room.category + " floorCells=" + floor + "/" + cells + " exits=" + exits
            + " floorDecoration=" + (room.allowFloorDecoration ? "on" : "off")
            + " wallDecoration=" + (room.allowWallDecoration ? "on" : "off");
    }

    // Same field contract `TestDungeonFactory.BuildRoom` documents (a hand-built prototype has no
    // serialized asset behind it, so every reference field the native builder touches is
    // initialised here), reduced to what an empty, decoration-free entrance room needs.
    private static PrototypeDungeonRoom BuildPrototype()
    {
        PrototypeDungeonRoom room = ScriptableObject.CreateInstance<PrototypeDungeonRoom>();
        // Registered before any throw-prone step so a half-built prototype cannot be orphaned.
        owned.Add(room);
        // The whole geometry comes from the layout this launch selected, so the room that is really
        // built, the identity both peers publish and the self-check are one set of numbers.
        ProjectileInstanceArenaPlan.Layout layout = ProjectileInstanceArenaPlan.Current;
        room.name = layout.RoomName;
        room.GUID = layout.GuidText();
        room.category = PrototypeDungeonRoom.RoomCategory.ENTRANCE;
        room.Width = layout.Width;
        room.Height = layout.Height;
        room.RoomId = layout.RoomId();
        // The arena exists to be empty: no floor/wall decoration is allowed to appear in it.
        room.allowFloorDecoration = false;
        room.allowWallDecoration = false;
        room.pits = new List<PrototypeRoomPitEntry>();
        room.placedObjects = new List<PrototypePlacedObjectData>();
        room.placedObjectPositions = new List<Vector2>();
        room.eventTriggerAreas = new List<PrototypeEventTriggerArea>();
        room.prerequisites = new List<DungeonPrerequisite>();
        room.excludedOtherRooms = new List<PrototypeDungeonRoom>();
        room.injectionFlags = new RuntimeInjectionFlags();
        room.additionalObjectLayers = new List<PrototypeRoomObjectLayer>();
        room.paths = new List<SerializedPath>();
        room.rectangularFeatures = new List<PrototypeRectangularFeature>();
        PrototypeDungeonRoomCellData[] cells = new PrototypeDungeonRoomCellData[layout.CellCount()];
        for (int y = 0; y < room.Height; y++)
            for (int x = 0; x < room.Width; x++)
            {
                if (!layout.CellIsFloor(x, y))
                    throw new InvalidOperationException("arena cell " + x + "," + y + " is not open floor");
                PrototypeDungeonRoomCellData cell = new PrototypeDungeonRoomCellData(string.Empty, CellType.FLOOR);
                cell.appearance = new PrototypeDungeonRoomCellAppearance
                {
                    OverrideFloorType = CellVisualData.CellFloorType.Stone
                };
                cells[y * room.Width + x] = cell;
            }
        room.FullCellData = cells;
        room.exitData = new PrototypeRoomExitData { exits = new List<PrototypeRoomExit>() };
        for (int i = 0; i < ProjectileInstanceArenaPlan.ExitCellCount; i++)
        {
            // `AddExitPosition` takes the room-space floor cell that touches the border and derives
            // the outward exit direction itself. The two x cells are the selected layout's own, so a
            // wider room keeps its exit inside the border instead of at a default-room literal.
            int x = layout.ExitCellX0 + i;
            if (!layout.IsExitCell(x, ProjectileInstanceArenaPlan.ExitCellY))
                throw new InvalidOperationException("arena exit cell " + x + "," + ProjectileInstanceArenaPlan.ExitCellY + " is not declared");
            room.exitData.AddExitPosition(x, ProjectileInstanceArenaPlan.ExitCellY, room);
        }
        // No room events: nothing seals the arena (no enemies, no combat), so the party can stand
        // and be observed without any door/uncollision trick.
        room.roomEvents = new List<RoomEventDefinition>();
        // Native precalculation reseeds the global Unity RNG and shuffles the cell list. The fixture
        // must not perturb the game's random stream, so the state is restored around it.
        UnityEngine.Random.State random = UnityEngine.Random.state;
        try { room.UpdatePrecalculatedData(); }
        finally { UnityEngine.Random.state = random; }
        if (room.exitData.exits.Count != ProjectileInstanceArenaPlan.ExitCount)
            throw new InvalidOperationException("arena exits " + room.exitData.exits.Count
                + " != " + ProjectileInstanceArenaPlan.ExitCount);
        return room;
    }

    // Assigned from the generator's own constructor postfix, i.e. before the builder runs and long
    // before the product captures (host) or replays (client) the floor layout.
    public static void Postfix(LoopDungeonGenerator __instance, Dungeon __0)
    {
        if (!Enabled || __instance == null || prototype == null) return;
        GameManager gm = GameManager.Instance;
        if (__0 == null || __0.name.IndexOf("foyer", StringComparison.OrdinalIgnoreCase) >= 0
            || (gm != null && GameManager.IsReturningToFoyerWithPlayer))
        {
            LastResult = "skipped-foyer";
            return;
        }
        if (__0.name.IndexOf(FloorPrefabCastle, StringComparison.OrdinalIgnoreCase) < 0
            && __0.name.IndexOf(FloorPrefabGungeon, StringComparison.OrdinalIgnoreCase) < 0)
        {
            LastResult = "skipped-prefab:" + __0.name;
            return;
        }
        try
        {
            DungeonFlow native = __0.PatternSettings == null || __0.PatternSettings.flows == null
                ? null : (__0.PatternSettings.flows.Count > 0 ? __0.PatternSettings.flows[0] : null);
            if (native == null) { LastResult = "invalid:no-native-flow"; Report("PROJECTILE-INSTANCE-ARENA invalid:no-native-flow"); return; }
            // A rebuilt flow means a new generation is starting: the previous floor's captured
            // identity is dropped here, so no upper layer's success can be carried into this one.
            ProjectileInstanceArenaCleanupContract.Reset();
            DungeonFlow flow = BuildFlow(native);
            assignedFlow = flow;
            __instance.AssignFlow(flow);
            LastResult = "assigned";
            Report("PROJECTILE-INSTANCE-ARENA flow-assigned prefab=" + __0.name + " flow=" + flow.name
                + " nodes=" + (flow.AllNodes == null ? 0 : flow.AllNodes.Count)
                + " entrance=" + DescribePrototype(prototype)
                + " exitRoom=" + DescribePrototype(ExitRoomOf(flow)));
        }
        catch (Exception error)
        {
            LastResult = "invalid-exception:" + error.GetType().Name;
            Report("PROJECTILE-INSTANCE-ARENA flow-assign-failed " + error);
        }
    }

    private static PrototypeDungeonRoom ExitRoomOf(DungeonFlow flow)
    {
        if (flow == null || flow.AllNodes == null) return null;
        foreach (DungeonFlowNode node in flow.AllNodes)
            if (node != null && node.overrideExactRoom != null
                && node.overrideExactRoom.category == PrototypeDungeonRoom.RoomCategory.EXIT)
                return node.overrideExactRoom;
        return null;
    }

    // The smallest flow the native generator accepts: the arena as the entrance/start room and the
    // game's own EXIT room as its single child (a floor whose flow never reaches a real EXIT room
    // never finishes generating). Room tables come from the native flow this build already loaded;
    // the native assets themselves are only read.
    private static DungeonFlow BuildFlow(DungeonFlow native)
    {
        DungeonFlow flow = ScriptableObject.CreateInstance<DungeonFlow>();
        // Registered here, i.e. before the native EXIT room is resolved and before the node work, so
        // a flow built for a generation that then fails is still owned and destroyed by Uninstall.
        owned.Add(flow);
        flow.name = FlowName;
        flow.subtypeRestrictions = new List<DungeonFlowSubtypeRestriction>();
        flow.flowInjectionData = new List<ProceduralFlowModifierData>();
        flow.sharedInjectionData = new List<SharedInjectionData>();
        flow.fallbackRoomTable = native.fallbackRoomTable;
        flow.evolvedRoomTable = native.evolvedRoomTable != null ? native.evolvedRoomTable : native.fallbackRoomTable;
        flow.phantomRoomTable = native.phantomRoomTable != null ? native.phantomRoomTable : native.fallbackRoomTable;
        flow.Initialize();
        PrototypeDungeonRoom exitRoom = ResolveExitRoom(flow, native);
        if (exitRoom == null) throw new InvalidDataException("native EXIT room asset is unavailable");
        DungeonFlowNode entrance = Node(flow, prototype);
        entrance.roomCategory = PrototypeDungeonRoom.RoomCategory.ENTRANCE;
        flow.AddNodeToFlow(entrance, null);
        flow.FirstNode = entrance;
        DungeonFlowNode exit = Node(flow, exitRoom);
        exit.roomCategory = exitRoom.category;
        flow.AddNodeToFlow(exit, entrance);
        DeclareChildren(entrance, 1);
        DeclareChildren(exit, 0);
        return flow;
    }

    private static DungeonFlowNode Node(DungeonFlow flow, PrototypeDungeonRoom room)
    {
        DungeonFlowNode node = new DungeonFlowNode(flow) { overrideExactRoom = room };
        byte[] identity = System.Security.Cryptography.SHA256.Create()
            .ComputeHash(Encoding.UTF8.GetBytes(FlowName + "/" + room.name));
        byte[] guid = new byte[16];
        Array.Copy(identity, guid, guid.Length);
        node.guidAsString = new Guid(guid).ToString();
        node.roomCategory = room.category;
        return node;
    }

    // The flow builder only builds as many children as `maxChildrenToBuild` allows; a leaf must
    // declare none or the builder keeps trying to attach a room to it.
    private static void DeclareChildren(DungeonFlowNode node, int childCount)
    {
        node.minChildrenToBuild = childCount;
        node.maxChildrenToBuild = childCount;
    }

    // The native EXIT room is resolved exactly like the R1 factory resolves it: a real asset of this
    // build, never invented by the fixture.
    private static PrototypeDungeonRoom ResolveExitRoom(DungeonFlow flow, DungeonFlow native)
    {
        PrototypeDungeonRoom best = ResolveNativeRoom("exit_room", "basic");
        if (best == null) best = ResolveNativeRoom("exit_room");
        if (best == null) best = FindCategoryRoom(native, PrototypeDungeonRoom.RoomCategory.EXIT);
        if (best == null) best = FindCategoryRoom(flow, PrototypeDungeonRoom.RoomCategory.EXIT);
        return best;
    }

    private static PrototypeDungeonRoom ResolveNativeRoom(params string[] nameFragments)
    {
        PrototypeDungeonRoom best = null;
        PrototypeDungeonRoom[] loaded = Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>();
        foreach (PrototypeDungeonRoom room in loaded)
        {
            if (room == null || string.IsNullOrEmpty(room.name) || room.category != PrototypeDungeonRoom.RoomCategory.EXIT) continue;
            string lower = room.name.ToLowerInvariant();
            bool match = true;
            foreach (string fragment in nameFragments)
                if (lower.IndexOf(fragment, StringComparison.Ordinal) < 0) match = false;
            if (!match) continue;
            if (best == null || room.name.Length < best.name.Length) best = room;
        }
        return best;
    }

    private static PrototypeDungeonRoom FindCategoryRoom(DungeonFlow flow, PrototypeDungeonRoom.RoomCategory category)
    {
        if (flow == null || flow.AllNodes == null) return null;
        foreach (DungeonFlowNode node in flow.AllNodes)
            if (node != null && node.overrideExactRoom != null && node.overrideExactRoom.category == category)
                return node.overrideExactRoom;
        return null;
    }

    // One bounded line per reported transition; the probe's log is the only sink.
    private static void Report(string line)
    {
        Action<string> target = sink;
        if (target != null) target(line);
    }
}
#endif
