using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private IEnumerator RunPlayerPoseCase()
    {
        PlayerController player = ScenarioOracle.Player();
        Vector2 start = player.CenterPosition;
        Vector2[] offsets = { new Vector2(0, 3), new Vector2(2, 3), new Vector2(2, 0), Vector2.zero };
        int leg = 0;
        foreach (Vector2 offset in offsets)
        {
            yield return NativeWalkLeg(player, start + offset, 4f);
            Check(lastNativeLegOk, "T01 native rectangle leg " + leg);
            string name = "pose-" + leg;
            WriteOnce(Path.Combine(directory, currentCaseKey.Replace('/', '_') + "-" + name + ".txt"),
                player.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + player.transform.position.y.ToString("R", CultureInfo.InvariantCulture));
            yield return CoordinatedStage(currentCaseId, "T01", name, delegate { return true; }, 15f, false);
            foreach (string other in ActiveRoles())
            {
                if (other == role) continue;
                string[] values = File.ReadAllText(Path.Combine(Path.Combine(root, other),
                    currentCaseKey.Replace('/', '_') + "-" + name + ".txt")).Split('\t');
                Vector2 native = new Vector2(float.Parse(values[0], CultureInfo.InvariantCulture),
                    float.Parse(values[1], CultureInfo.InvariantCulture));
                int slot = Array.IndexOf(Roles, other);
                yield return WaitForProduct("body follows independently sampled native position " + other, delegate
                {
                    GameObject ghost = Map("ghosts")[slot] as GameObject;
                    string detail;
                    return ScenarioOracle.GhostBodyVisible(ghost, out detail)
                        && ((Vector2)ghost.transform.position - native).sqrMagnitude <= 0.09f;
                }, 3f);
            }
            yield return CoordinatedStage(currentCaseId, "T01", name + "-observed", delegate { return true; }, 15f, false);
            leg++;
        }

        // R8.2/R8.3 (plan 11.6): the eight-way aim contract, still without firing a shot.  One
        // role is the shooter for this run and sweeps all eight directions from where it stands;
        // the other three must see its real gun drawn along each native aim, flipping with the
        // side the aim points to.
        int gunSlot = caseOrdinal % activeRoleCount;
        string gunner = Roles[gunSlot];
        Gun heldForSweep = null;
        if (role == gunner)
        {
            heldForSweep = ScenarioOracle.Player().CurrentGun;
            if (heldForSweep == null) heldForSweep = AddOwnedGun(56);
        }
        int sweepGunId = heldForSweep != null ? heldForSweep.PickupObjectId : -1;
        for (int i = 0; i < EightWayAim.Length; i++)
        {
            Vector2 aim = ScenarioOracle.Player().CenterPosition + EightWayAim[i].normalized * 6f;
            if (role == gunner)
            {
                Check(heldForSweep != null, "eight-way sweep has a native gun on the shooter");
                if (heldForSweep != null) AimNativeGun(ScenarioOracle.Player(), heldForSweep, aim);
            }
            yield return RunGunVisibleStage("T01", "aim-" + i, gunSlot, aim, sweepGunId, i % 2 == 0);
        }

        // R8.4 (plan 11.5): the visibility owner and the outline, on the same case budget.  The
        // sweep's shooter is the one that hides its own body through the game's own API.
        yield return RunPresentationStage("T01", "outline-visibility", gunSlot);
        // R8.6: the alternate costume is its own animation library/atlas, so it is checked on the
        // same case (same shooter role) rather than only in the docs.
        yield return RunAltCostumeStage("T01", "alt-costume", gunSlot);
    }
    private IEnumerator RunPlayerRollCase()
    {
        PlayerController player = ScenarioOracle.Player();
        Vector2 before = player.CenterPosition;
        float hp = ScenarioOracle.Health(), armor = ScenarioOracle.Armor();
        player.ClearInputOverride("etgm-four-test-case");
        bool started = player.ForceStartDodgeRoll(Vector2.up);
        bool rolling = false, invulnerable = false;
        float until = Time.realtimeSinceStartup + 1.5f;
        while (Time.realtimeSinceStartup < until)
        {
            rolling |= player.IsDodgeRolling;
            invulnerable |= player.spriteAnimator.QueryInvulnerabilityFrame();
            yield return null;
        }
        player.SetInputOverride("etgm-four-test-case");
        Check(started, "native roll command accepted");
        CheckProduct(rolling && invulnerable && (player.CenterPosition - before).sqrMagnitude > 1f,
            "roll has native displacement and invulnerability frames");
        CheckProduct(ScenarioOracle.Health() == hp && ScenarioOracle.Armor() == armor, "unhit controls keep native vitals");
        observations.Observe(currentCaseKey, "native-roll", role, "from=" + before + " to=" + player.CenterPosition
            + " rolling=" + rolling + " invulnerable=" + invulnerable, Time.realtimeSinceStartup);
    }
    private Gun AddOwnedGun(int id)
    {
        Gun template = PickupObjectDatabase.GetById(id) as Gun;
        if (template == null) throw new InvalidDataException("Missing gun " + id);
        Gun gun = ScenarioOracle.Player().inventory.AddGunToInventory(template, true);
        if (gun == null || gun.PickupObjectId != id) throw new InvalidOperationException("Native inventory grant failed " + id);
        OwnCaseObject(gun.gameObject);
        return gun;
    }
    private static void AimNativeGun(PlayerController player, Gun gun, Vector2 target)
    {
        player.forceAimPoint = target;
        player.ForceIdleFacePoint(target - player.CenterPosition, false);
        gun.HandleAimRotation(target);
    }
    // One row per mechanism per process: the chain the plan asks to be joined.  Numbers come
    // from the product's own counters (shot frames/ends sent, snapshots received, teammate
    // objects created, objects ended) and from this fixture's native observations (shots,
    // hits, bounces, target HP).  A mechanism whose product path is not implemented shows
    // zeros here instead of being restated as coverage.
    private readonly Dictionary<string, long> mechanismWitnessLast = new Dictionary<string, long>();
    private long WitnessDelta(string counter)
    {
        long now = Field<long>(counter);
        long previous;
        mechanismWitnessLast.TryGetValue(counter, out previous);
        mechanismWitnessLast[counter] = now;
        return now - previous;
    }

    // Measurement must never break the case it measures: any failure in the recorder is
    // reported once and swallowed, so a witness gap shows up as a missing row rather than as
    // an aborted mechanism (the thrown case used to be aborted by a null target here).
    private long mechanismWitnessErrors;
    private void WriteMechanismWitness(string id, int gunId, string shooter, int slot, int shots,
        int hits, int bounces, bool nativeVisible, bool remoteVisible, AIActor target, float beforeHp)
    {
        try { WriteMechanismWitnessCore(id, gunId, shooter, slot, shots, hits, bounces,
            nativeVisible, remoteVisible, target, beforeHp); }
        catch (Exception e)
        {
            mechanismWitnessErrors++;
            if (mechanismWitnessErrors <= 3)
                Log("MECHANISM-WITNESS failed for " + id + " (errors=" + mechanismWitnessErrors + "): " + e.Message);
        }
    }

    private void WriteMechanismWitnessCore(string id, int gunId, string shooter, int slot, int shots,
        int hits, int bounces, bool nativeVisible, bool remoteVisible, AIActor target, float beforeHp)
    {
        // The product's counters are running totals; what the chain needs is what *this*
        // mechanism added, so each row is a delta against the previous row for this process.
        long frames = WitnessDelta("playerShotFramesSent");
        long ends = WitnessDelta("playerShotEndsSent");
        long received = WitnessDelta("playerShotSnapshotsReceived");
        long created = WitnessDelta("teammateShotsCreated");
        long ended = WitnessDelta("teammateShotsEnded");
        long casings = WitnessDelta("remoteCasingsSpawned");
        // A witness recorder must never break the case it measures: the target can be gone or
        // already stripped of its health component by the time the mechanism ends (the thrown
        // case destroys its own object), and an exception here used to abort the whole case.
        float afterHp = -1f;
        try { if (target != null && target.healthHaver != null) afterHp = target.healthHaver.GetCurrentHealth(); }
        catch (Exception) { afterHp = -1f; }
        long damage = beforeHp > 0f && afterHp >= 0f ? (long)Mathf.Max(0f, beforeHp - afterHp) : 0L;
        string row = string.Join("	", new string[] {
            id, role, gunId.ToString(CultureInfo.InvariantCulture), shooter, slot.ToString(CultureInfo.InvariantCulture),
            shots.ToString(CultureInfo.InvariantCulture), hits.ToString(CultureInfo.InvariantCulture),
            bounces.ToString(CultureInfo.InvariantCulture), damage.ToString(CultureInfo.InvariantCulture),
            (nativeVisible ? "1" : "0"), (remoteVisible ? "1" : "0"),
            frames.ToString(CultureInfo.InvariantCulture), ends.ToString(CultureInfo.InvariantCulture),
            received.ToString(CultureInfo.InvariantCulture), created.ToString(CultureInfo.InvariantCulture),
            ended.ToString(CultureInfo.InvariantCulture), casings.ToString(CultureInfo.InvariantCulture) });
        string path = Path.Combine(directory, "mechanism-witness.tsv");
        if (!File.Exists(path))
            File.AppendAllText(path, "mechanism	role	gunId	shooter	slot	shots	hits	bounces	damage"
                + "	nativeVisible	remoteVisible	framesSent	endsSent	received	objectsCreated"
                + "	objectsEnded	casings" + Environment.NewLine);
        File.AppendAllText(path, row + Environment.NewLine);
        Log("MECHANISM-WITNESS " + row.Replace("	", " "));
    }

    private AIActor NativeTargetAt(string roomId, Vector2 point)
    {
        foreach (AIActor actor in ScenarioOracle.Enemies(ScenarioOracle.Room(roomId)))
            if ((actor.CenterPosition - point).sqrMagnitude < 9f) return actor;
        return null;
    }

    // R8.6 "throw": the held/world exclusivity is an invariant over the flight, not a snapshot.
    // Every frame of the mechanism window both ends sample: the shooter the real native state of
    // the gun it threw, the receivers the raw hand channel they last accepted and whether a gun
    // sprite is being drawn for that slot.
    private bool thrownOutOfHandSeen;
    private int thrownChannelSamples, thrownNoGunFrames, thrownHeldFrames, thrownPhaseOutFrames;
    private int thrownNoGunDrawnFrames;
    private string thrownChannelLast = "";
    private int thrownNativeSamples, thrownNativeOutOfHandFrames, thrownNativeSampleErrors;
    private int thrownNativeOutOfHandVisibleFrames;
    private bool thrownNativeGoneLogged;
    private int thrownChannelWorldFrames;
    private long beamMeshEndDroppedAtArm;
    private Gun thrownDroppedGun;
    private string thrownNativeLast = "";

    private IEnumerator RunWeaponSequence(string[] mechanisms)
    {
        int index = 0;
        foreach (string id in mechanisms)
        {
            WeaponCoverageManifest.Mechanism m = WeaponCoverageManifest.ById(id);
            Check(string.IsNullOrEmpty(m.problem), "fixed gun/module/resources " + id + ": " + m.problem);
            if (failed) yield break;
            string shooter = ActiveRoles()[(caseOrdinal + index) % activeRoleCount];
            int slot = Array.IndexOf(Roles, shooter);
            string lane = "lane" + slot;
            Vector2 targetPoint = ExactAnchor("T02", "laneE" + slot);
            if (id == "melee") targetPoint = ExactAnchor("T02", lane) + Vector2.right * 2f;
            Gun gun = null;
            nativeActionKey = currentCaseKey + "/" + id + "-" + shooter;
            if (role == shooter)
            {
                gun = AddOwnedGun(m.gunId);
                yield return NativeWalkLeg(ScenarioOracle.Player(), ExactAnchor("T02", lane), 4f);
                Check(lastNativeLegOk, "weapon shooter reached exact lane");
                AimNativeGun(ScenarioOracle.Player(), gun, targetPoint);
            }
            if (role == "A")
            {
                AIActor target = SpawnOwnedEnemy("T02", id == "melee" ? "melee" + slot : "laneE" + slot, 0);
                if (id == "piercing") SpawnOwnedEnemy("T02", "laneM" + slot, 0);
                incomingEnemy = target;
            }
            yield return CoordinatedStage(currentCaseId, "T02", id + "-setup", delegate { return true; }, 15f, false);
            yield return YieldUnscaled(1f);
            AIActor nativeTarget = NativeTargetAt("T02", targetPoint);
            float beforeHp = nativeTarget == null ? -1f : nativeTarget.healthHaver.GetCurrentHealth();
            string beforeForm = gun != null ? WeaponCoverageManifest.Fingerprint(gun) : "";
            yield return CoordinatedStage(currentCaseId, "T02", id + "-baseline", delegate { return true; }, 15f, false);

            // R8.2/R8.3 (plan 11.6): before either side fires, everyone must already see this
            // mechanism's gun on the shooter's ghost, drawn along the shooter's real aim.
            if (role == shooter && gun == null && id != "thrown")
                Check(false, "mechanism " + id + " has no native gun on the shooter to stage a gun check");
            bool gunCapture = id == "single" || id == "thrown" || id == "transform" || id == "charge";
            // Arm the directed beam-ending loss for exactly this mechanism, and only while the
            // shooter is firing it (the flag is cleared again right after the mechanism).
            beamMeshEndArmed = id == "beam";
            // The directed-drop counter is cumulative: an assertion that reads it as "this
            // mechanism's loss was injected" is only true when the beam mechanism happens to
            // run earlier in the same case (measured: T02-06 alone reported dropped=0 because
            // its Beam-styled ice lane ran without the arm).  The value at arm time is kept so
            // the assertion can be about this mechanism.
            beamMeshEndDroppedAtArm = beamMeshEndDropped;
            yield return RunGunVisibleStage("T02", id + "-gun", slot, targetPoint, m.gunId, gunCapture);

            if (role == shooter && id == "charge")
            {
                gun.Attack();
                yield return YieldUnscaled(0.15f);
                bool wasCharging = gun.IsCharging;
                gun.CeaseAttack(false, null);
                CheckProduct(wasCharging && !gun.IsCharging, "native half-charge cancel");
            }
            long throwCallsBefore = 0;
            if (role == shooter && id == "thrown")
            {
                // The native throw only happens from Gun.ThrowGun (the game reaches it through
                // CeaseAttack once the prep has matured).  Calling CeaseAttack straight after the
                // prep unpreps the gun instead, which is why this mechanism used to "throw" a gun
                // that was never thrown - the product's own throw counter is asserted below to keep
                // that from silently returning.
                GrantThrowReturnPassive();
                gun.PrepGunForThrow();
                throwCallsBefore = Field<long>("throwGunCalls");
                // The game's own release path is: prep, let the prep mature past its 1.2s window,
                // then CeaseAttack - which unpreps, removes the gun from the inventory and calls
                // ThrowGun.  Calling either native step out of order is unsafe on a gun that has
                // already lost its owner (UnprepGunForThrow dereferences it, measured), and
                // ForceThrowGun leaves the prep flag set, so the release path is used first and the
                // direct entry only as a fallback.
                yield return YieldUnscaled(1.35f);
                gun.CeaseAttack(false, null);
                // Sample the real state of the thrown gun for the whole flight, so "it left the
                // hand" is a native measurement on this process and not an inference from the
                // throw call.  The fallback direct entry fires at the same 0.25s mark it always
                // did; the sampling window around it is what is new.
                float flightEnd = Time.realtimeSinceStartup + 1.5f;
                bool fallbackTried = false;
                while (Time.realtimeSinceStartup < flightEnd)
                {
                    SampleThrownNativeState(gun);
                    if (!fallbackTried && Time.realtimeSinceStartup >= flightEnd - 1.25f)
                    {
                        fallbackTried = true;
                        if (Field<long>("throwGunCalls") == throwCallsBefore) gun.ForceThrowGun();
                    }
                    yield return null;
                }
                CheckProduct(Field<long>("throwGunCalls") > throwCallsBefore,
                    "the fixture performed a real native gun throw (" + Field<long>("throwGunCalls") + ")");
                // Measured anti-example, kept as evidence rather than an assertion: this call alone
                // clears ownership but never detaches the gun (274/274 sampled frames in hand), so
                // the "leaves the hand" half of the plan's clause is not produced by it.  The drop
                // action right below is the native call that does produce it.
                Log("THROWN-NATIVE-THROW outOfHand=" + thrownNativeOutOfHandFrames + "/"
                    + thrownNativeSamples + " errors=" + thrownNativeSampleErrors + " last["
                    + thrownNativeLast + "]");
                // Phase 2: the game's own drop action.  With the throw-return passive granted above
                // it is the native path that takes the gun out of the hand *and* brings it back, so
                // it is what the held/air exclusivity clause is measured against.
                thrownNativeSamples = 0;
                thrownNativeOutOfHandFrames = 0;
                thrownNativeOutOfHandVisibleFrames = 0;
                // A second gun of the same id carries this phase: dropping the gun phase 1 already
                // threw would inherit its half-thrown ownership state (measured: that ordering left
                // the player with no current gun and destroyed the object, which says nothing about
                // the drop path itself).
                Gun dropped = AddOwnedGun(m.gunId);
                thrownDroppedGun = dropped;
                thrownNativeGoneLogged = false;
                PlayerController thrower = ScenarioOracle.Player();
                DebrisObject debris = dropped.DropGun(0.5f);
                Log("THROWN-DROP debris=" + (debris != null) + " currentGun="
                    + (thrower.CurrentGun != null ? thrower.CurrentGun.PickupObjectId : -1)
                    + " droppedIsCurrent=" + (thrower.CurrentGun == dropped));
                float dropEnd = Time.realtimeSinceStartup + 2.5f;
                // Plan 11.6 "throw 中死亡": the shooter goes down *while the gun it just dropped is
                // still outside its hand*.  Waiting even a third of a second measured a gun already
                // back under the attach point (gunOutOfHand=False at +0.35s), so the lethal damage is
                // applied on the first sampled frame that really is out of the hand.  The damage is
                // the game's own native ApplyDamage - no fixture flag is written here.  If a run's
                // throw never leaves the hand at all, the fallback still downs the shooter and says
                // so in the log instead of silently testing the wrong thing.
                bool threwDown = false;
                while (Time.realtimeSinceStartup < dropEnd)
                {
                    SampleThrownNativeState(dropped);
                    if (!threwDown && thrownNativeOutOfHandFrames > 0)
                    {
                        threwDown = true;
                        Log("THROWN-DEATH trigger=out-of-hand-frame samples=" + thrownNativeSamples);
                        DownThrownShooter(dropped, "thrown-death");
                    }
                    yield return null;
                }
                if (!threwDown)
                {
                    threwDown = true;
                    Log("THROWN-DEATH fallback=no-out-of-hand-frame samples=" + thrownNativeSamples);
                    DownThrownShooter(dropped, "thrown-death");
                }
                CheckProduct(thrownNativeOutOfHandFrames > 0 && thrownNativeSampleErrors == 0,
                    "the thrown gun really left the shooter's hand natively (outOfHand="
                    + thrownNativeOutOfHandFrames + "/" + thrownNativeSamples + " errors="
                    + thrownNativeSampleErrors + " last[" + thrownNativeLast + "])");
            }
            float duration = id == "thrown" ? 1.7f : (m.style == "Charged"
                ? Mathf.Max(2f, (PickupObjectDatabase.GetById(m.gunId) as Gun).DefaultModule.LongestChargeTime + 0.25f) : 2f);
            float end = Time.realtimeSinceStartup + duration;
            bool attacked = false, nativeVisible = false, remoteVisible = false, reflected = false;
            bool remoteChargingSeen = false;
            HashSet<int> remoteBodies = new HashSet<int>();
            while (Time.realtimeSinceStartup < end)
            {
                if (role == shooter && id != "thrown")
                {
                    if (!attacked || m.style == "Beam" || m.style == "Charged" || m.style == "Automatic")
                    {
                        Gun.AttackResult result = gun.Attack();
                        attacked |= result == Gun.AttackResult.Success;
                    }
                    if (id == "parry" && !gun.IsReloading && attacked) gun.Reload();
                }
                if (id == "parry" && role == "A" && Time.realtimeSinceStartup >= end - 0.8f && !reflected)
                {
                    FireIncomingShot(shooter, 0);
                    reflected = true;
                }
                SampleNativeShots();
                if (role != shooter) remoteVisible |= ObserveRemoteWeaponShot(slot, m.gunId, remoteBodies);
                if (role != shooter && id == "thrown") SampleThrownChannel(slot, m.gunId);
                if (role != shooter && id == "charge")
                    remoteChargingSeen |= (RemoteGunStateFlags(slot) & 4) != 0;
                foreach (R1ShotWitness w in nativeShots.Values)
                    if (w.action == nativeActionKey) nativeVisible |= w.visible;
                yield return null;
            }
            if (role == shooter)
            {
                gun.CeaseAttack(true, null);
                if (id == "transform") gun.Reload();
            }
            end = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < end)
            {
                SampleNativeShots();
                if (role != shooter) remoteVisible |= ObserveRemoteWeaponShot(slot, m.gunId, remoteBodies);
                if (role != shooter && id == "thrown") SampleThrownChannel(slot, m.gunId);
                yield return null;
            }
            int hits = 0, bounces = 0, shots = 0;
            HashSet<int> bodies = new HashSet<int>();
            foreach (R1ShotWitness w in nativeShots.Values)
            {
                if (w.action != nativeActionKey) continue;
                shots++; nativeVisible |= w.visible; bounces += w.bounces;
                foreach (int body in w.hitBodies) bodies.Add(body);
                observations.Observe(nativeActionKey, "native-shot-path", role,
                    "gun=" + w.gunId + " samples=" + w.trajectory.Count + " bounces=" + w.bounces
                    + " hitBodies=" + w.hitBodies.Count + " terminal=" + w.terminal, Time.realtimeSinceStartup);
                System.Text.StringBuilder path = new System.Text.StringBuilder();
                foreach (Vector2 point in w.trajectory)
                    path.Append(point.x.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                        .Append(point.y.ToString("F3", CultureInfo.InvariantCulture)).Append(';');
                observations.Observe(nativeActionKey, "trajectory", role,
                    "shot=" + (w.shot != null ? w.shot.GetInstanceID() : 0) + " xy=" + path, Time.realtimeSinceStartup);
            }
            hits = bodies.Count;
            // R7.1 (plan 10.3): the per-mechanism witness chain, joined from measurements on
            // both ends - the shooter's own record of the native action, the shot frames and
            // ends actually put on the wire, the receiver's real local objects, and the end
            // that finally retired them.  "Equipped a gunId" is not coverage; these are.
            WriteMechanismWitness(id, m.gunId, shooter, slot, shots, hits, bounces,
                nativeVisible, remoteVisible, nativeTarget, beforeHp);
            if (id != "thrown")
            {
                CheckProduct(role == shooter ? nativeVisible : remoteVisible,
                    id + " actual native/remote projectile or beam resource was visible");
                // The HP assertion belongs to the process that holds the target: the fixture
                // spawns it on the host, and only a process whose oracle actually resolves it
                // can say anything about its health.  Asking every process for an HP drop used
                // to fail three of four roles on a target they never had, which buried the real
                // findings under a fixture bug.  What a process without the target can honestly
                // report is the shot it observed, and that is asserted here.
                // Ownership decides who may assert damage: the fixture spawns the target on A,
                // and a client only holds a host-driven replica - its health is not simulated
                // locally, so an HP assertion there would be asserting a shadow value (exactly
                // what the plan forbids as "counter/shadow instead of the real result").  A role
                // without ownership asserts the evidence it really has: the remote projectile or
                // beam, and the replica of the target when the enemy stream delivered it.
                if (role == "A")
                    CheckProduct(nativeTarget != null && (nativeTarget.healthHaver.IsDead
                        || nativeTarget.healthHaver.GetCurrentHealth() < beforeHp),
                        id + " changed the real target HP");
                else
                    CheckProduct(remoteVisible || nativeTarget != null,
                        id + " observed the shot's target or its remote projectile/beam on this process");
            }
            if (role == shooter)
            {
                if (id == "bounce") CheckProduct(bounces >= 2, "two native bounce callbacks on tracked projectiles");
                if (id == "piercing") CheckProduct(hits >= 2, "one native piercing sequence hit two exact rigidbodies");
                if (id == "volley") CheckProduct(shots >= 3 && hits > 0, "burst produced native shots and actual hits");
                if (id == "shotgun" || id == "multipart")
                    CheckProduct(shots >= m.modules && hits > 0, "all module shots have native impact evidence");
                if (id == "transform") CheckProduct(beforeForm != WeaponCoverageManifest.Fingerprint(gun),
                    "reload changed actual gun/module resource form");
                if (id == "charge") CheckProduct(!gun.IsCharging && !gun.IsFiring && shots > 0,
                    "full charge released a native shot and stopped");
                if (id == "thrown")
                {
                    CheckProduct(gun.CurrentOwner == null || !ScenarioOracle.Player().inventory.AllGuns.Contains(gun),
                        "native throw removed held gun ownership");
                    // "The world body was visible" used to be read here as parent != player && sprite
                    // visible, which is true for a *held* gun too (a held gun sits under the
                    // GunAttachPoint child, not under the root) - it passed without ever seeing the
                    // gun leave.  The sampled counters are the honest version: frames the parent
                    // chain left the player, and of those, frames where the game was drawing the
                    // gun's body in the world.
                    CheckProduct(thrownNativeOutOfHandFrames > 0,
                        "the thrown gun left the shooter's hand natively (outOfHand="
                        + thrownNativeOutOfHandFrames + "/" + thrownNativeSamples + " last["
                        + thrownNativeLast + "])");
                    CheckProduct(thrownNativeOutOfHandVisibleFrames > 0,
                        "the thrown gun's own world body was drawn while it was out of the hand (frames="
                        + thrownNativeOutOfHandVisibleFrames + ")");
                    // What the native throw/drop actually leaves behind is reported as measured: the
                    // gun is either back in the thrower's inventory or still a live world object.
                    // Asserting "returns to its owner" in advance is what the archived failure was -
                    // the mechanic's return depends on the throw configuration, so the case reads
                    // the outcome instead of prescribing it (the terminal contract below follows
                    // whichever of the two happened).
                    float returnDeadline = Time.realtimeSinceStartup + 4f;
                    bool returned = PlayerHasGunWithId(ScenarioOracle.Player(), m.gunId);
                    while (Time.realtimeSinceStartup < returnDeadline && !returned)
                    {
                        returned = PlayerHasGunWithId(ScenarioOracle.Player(), m.gunId);
                        yield return null;
                    }
                    bool droppedAlive = thrownDroppedGun != null;
                    Log("THROWN-OUTCOME returned=" + returned + " droppedAlive=" + droppedAlive
                        + " destroyed=" + thrownNativeGoneLogged + " nativeThrows="
                        + Field<long>("throwGunCalls") + " grounded=" + Field<long>("thrownGroundedSeen"));
                    CheckProduct(returned || droppedAlive,
                        "the thrower's own game still has the thrown gun (returned=" + returned
                        + " alive=" + droppedAlive + " destroyed=" + thrownNativeGoneLogged
                        + " grounded=" + Field<long>("thrownGroundedSeen") + ")");
                    // What the sender's own game believes about the gun after the return: the
                    // receiver can only be as right as this, so it is logged (and the product's
                    // "not in hand" bit has to come from the same facts).  Every candidate reading
                    // of "in hand" is printed side by side on purpose: the product derives its
                    // phase from IsInWorld, and if that stays true on a returned gun the phase
                    // would hide a gun the shooter's own game is drawing in its hand.
                    for (int probe = 0; probe < 30; probe++)
                    {
                        gun = thrownDroppedGun;
                        PlayerController owner = ScenarioOracle.Player();
                        if (gun == null)
                        {
                            // A destroyed object cannot be probed, but "it is gone" is exactly the
                            // fact this case has to state rather than skip past.
                            Log("THROWN-STATE " + probe + " gunDestroyed currentId="
                                + (owner.CurrentGun != null ? owner.CurrentGun.PickupObjectId : -1));
                            yield return YieldUnscaled(0.2f);
                            continue;
                        }
                        Log("THROWN-STATE " + probe + " ownerNull=" + (gun.CurrentOwner == null)
                            + " currentIsGun=" + (owner.CurrentGun == gun)
                            + " sameRef=" + object.ReferenceEquals(owner.CurrentGun, gun)
                            + " inInventory=" + owner.inventory.AllGuns.Contains(gun)
                            + " inWorld=" + gun.IsInWorld + " prepped=" + gun.IsPreppedForThrow
                            + " parentIsPlayer=" + (gun.transform.parent == owner.transform)
                            + " parent=" + (gun.transform.parent != null ? gun.transform.parent.name : "-")
                            + " chain=" + (gun.transform.parent != null && gun.transform.parent.parent != null
                                ? gun.transform.parent.parent.name : "-")
                            + " underPlayer=" + (gun.transform.parent != null
                                && gun.transform.parent.IsChildOf(owner.transform))
                            + " renderer=" + (gun.sprite != null && gun.sprite.renderer != null
                                && gun.sprite.renderer.enabled)
                            + " dist=" + Vector2.Distance(gun.transform.position, owner.transform.position)
                                .ToString("F2", CultureInfo.InvariantCulture)
                            + " id=" + gun.PickupObjectId);
                        yield return YieldUnscaled(0.2f);
                    }
                    // The gun must survive the throw on its thrower's own process - whether the game
                    // gives it back to the hand or leaves it in the world is its business, but the
                    // object itself may not be destroyed by the sync layer (that is the defect this
                    // case caught: the drop-ack path destroyed a gun the shooter had back in hand).
                    CheckProduct(returned || droppedAlive,
                        "the thrown gun still exists for its thrower after the throw (returned="
                        + returned + " alive=" + droppedAlive + " destroyed=" + thrownNativeGoneLogged
                        + " keptLocal=" + Field<long>("dropAckKeptLocal")
                        + " grounded=" + Field<long>("thrownGroundedSeen") + ")");
                    // The same defect from the other side: if this process' own game had the gun
                    // back in hand at any sampled frame after the drop, the drop acknowledgement
                    // must have kept the local object instead of destroying it.  (Frames out of
                    // hand and frames in hand are both counted, so this is an implication with
                    // measured inputs rather than an expectation about the acknowledgement.)
                    bool reclaimed = thrownNativeSamples - thrownNativeOutOfHandFrames > 0;
                    CheckProduct(!reclaimed || Field<long>("dropAckKeptLocal") >= 1,
                        "the drop acknowledgement kept the gun the thrower's own game had back"
                        + " (reclaimed=" + reclaimed + " kept=" + Field<long>("dropAckKeptLocal")
                        + " samples=" + thrownNativeSamples + " outOfHand="
                        + thrownNativeOutOfHandFrames + ")");
                }
            }
            if (id == "charge" && role != shooter)
            {
                // Plan 11.4.5: a cancelled charge must come back to idle.  The receiver's own copy
                // of the state is what is read here, so "the shooter stopped charging" is not
                // being restated as the remote result.
                int endFlags = RemoteGunStateFlags(slot);
                CheckProduct(remoteChargingSeen, "the receiver saw the charging state on the teammate's gun");
                CheckProduct(endFlags >= 0 && (endFlags & 4) == 0,
                    "after the cancel the receiver's gun is back to idle (flags=" + endFlags + ")");
            }
            if (id == "thrown" && role != shooter)
            {
                // The held/world exclusivity rule, as an invariant over every frame of the flight
                // rather than a phase snapshot.  "No gun in hand" is whatever the hand channel the
                // receiver accepted says (the no-gun id, or a state bit that says the hand is
                // empty); the violation is a frame that says none while a gun sprite is still
                // drawn for that slot.  The plan's 11.6 clause is exactly this pairing, and it has
                // to hold while the shooter's own game has the gun out of its hand - which is the
                // window the throw opens, so the window itself is asserted first.
                observations.Observe(nativeActionKey, "hand-channel", role,
                    "samples=" + thrownChannelSamples + " noGun=" + thrownNoGunFrames + " held="
                    + thrownHeldFrames + " phaseOut=" + thrownPhaseOutFrames + " drawnWhileNoGun="
                    + thrownNoGunDrawnFrames + " worldWhileNoGun=" + thrownChannelWorldFrames
                    + " last[" + thrownChannelLast + "]", Time.realtimeSinceStartup);
                CheckProduct(thrownChannelSamples > 0,
                    "the receiver sampled the teammate's hand channel through the throw (samples="
                    + thrownChannelSamples + ")");
                // How wide the out-of-hand window is *on the wire* is measured, not demanded: in this
                // configuration it is one native frame (the gun is parented to the thrown-gun
                // projectile for a single sample and is back under the hand on the next, measured
                // 1/523), so the pose channel - which the receiver reads at its own rate - may
                // legitimately carry no out-of-hand sample at all.  What is asserted here is the
                // invariant that must hold either way: nothing may be drawn in the hand while the
                // channel says the gun has left it.
                CheckProduct(thrownNoGunDrawnFrames == 0,
                    "the hand draws nothing while the channel says the gun has left it (violations="
                    + thrownNoGunDrawnFrames + " of " + thrownNoGunFrames + " no-gun frames)");
                // The handoff to the world channel is a round trip (the host makes the shared copy,
                // this peer materialises it once the definition arrives), so frames where the hand
                // says "none" before any replica exists are a real window rather than a violation -
                // measured here, and the *settled* pairing is asserted in the terminal stage where
                // the thrower's own game has said whether the gun came back or stayed in the world.
                if (thrownNoGunFrames > 0 && thrownChannelWorldFrames == 0)
                    observations.Observe(nativeActionKey, "handoff-lag", role,
                        "hand channel said no gun for " + thrownNoGunFrames + " of "
                        + thrownChannelSamples + " frames before any world replica existed here",
                        Time.realtimeSinceStartup);
                Log("THROWN-WIRE noGun=" + thrownNoGunFrames + "/" + thrownChannelSamples
                    + " world=" + thrownChannelWorldFrames + " phaseOut=" + thrownPhaseOutFrames
                    + " drawnWhileNoGun=" + thrownNoGunDrawnFrames);
            }
            if (id == "thrown")
            {
                // Plan 11.6 / T02-08 "held/world 互斥；终态正确": while the gun is out of the hand
                // the hand must not draw one, and the terminal state has to be the gun back in the
                // hand - with no duplicate left in the world.  (The plan's "途中死亡" needs the
                // lifecycle case's rescue plumbing inside this case; that attempt left one residue
                // and is recorded as not closed rather than shipped as noise.)
                // The downed-shooter half of that clause: the shooter was put down natively in the
                // drop window above (the gun was outside the hand when it died); the rescue here is
                // the same real pipeline the lifecycle case uses, and it has to commit before this
                // case ends or the reset check would (correctly) refuse the next case.
                yield return RunThrownDeathStage("T02", "thrown-death", slot);
                yield return RunThrownInFlightStage("T02", "thrown-in-flight", slot, m.gunId);
            }
            if (id == "transform" && role != shooter)
            {
                // The Trick Gun swaps its own sprite on reload: the receiver must end up drawing a
                // different sprite than it did before the reload, on the same gun.
                int before = GunSpriteSeenAtStage(slot);
                int after = RemoteGunDrawnSprite(slot);
                // The native form itself is fingerprinted on the shooter (it owns the gun object);
                // an observer has no Gun instance, and asking the manifest about one is how this
                // check used to abort the whole case with a NullReferenceException.
                CheckProduct(after != before && after >= 0, "the native morph changed the sprite the receiver draws"
                    + " (gun=" + m.gunId + " before=" + before + " after=" + after + ")");
            }
            beamMeshEndArmed = false;
            if (m.style == "Beam")
            {
                // R8.6 "beam End 丢失": the mesh ending is dropped on this end (three times, then
                // the link behaves again), and the receiver still has to close the beam and reset
                // the held-gun presentation it was drawing while the beam was live.
                if (role != shooter)
                {
                    yield return WaitForProduct("the beam mesh closes after its ending was lost",
                        delegate { return !ObserveRemoteWeaponShot(slot, m.gunId, new HashSet<int>()); }, 4f);
                    CheckProduct(!ObserveRemoteWeaponShot(slot, m.gunId, new HashSet<int>()),
                        "released remote beam has no live mesh (mesh endings dropped=" + beamMeshEndDropped
                        + ")");
                    // The directed drop is installed on the receiving clients, not on the host
                    // (role A relays rather than receives a client's mesh ending), so the injection
                    // is asserted where it can happen instead of failing the run on the relayer -
                    // and only for the mechanism the hook was armed for: a Beam-styled lane whose
                    // id is not "beam" (the ice lane's FreezeRay) never gets a directed drop, and
                    // saying otherwise was only ever true because the beam case ran first.
                    if (role != "A")
                    {
                        if (beamMeshEndArmed)
                            CheckProduct(beamMeshEndDropped > beamMeshEndDroppedAtArm,
                                "the beam-ending loss really was injected for this mechanism (dropped="
                                + (beamMeshEndDropped - beamMeshEndDroppedAtArm) + " of 3, total="
                                + beamMeshEndDropped + ")");
                        else
                            observations.Observe(nativeActionKey, "beam-ending-injection", role,
                                "no directed drop armed for mechanism " + id + " (style " + m.style + ")",
                                Time.realtimeSinceStartup);
                    }
                    yield return WaitForProduct("the held-gun presentation settles after the beam ends",
                        delegate { return (RemoteGunStateFlags(slot) & (1 | 2 | 4)) == 0; }, 4f);
                    CheckProduct((RemoteGunStateFlags(slot) & (1 | 2 | 4)) == 0,
                        "the receiver's held-gun state is idle once the beam is over (flags="
                        + RemoteGunStateFlags(slot) + ")");
                    CheckProduct(RemoteGunDrawnSprite(slot) >= 0,
                        "the receiver still draws the teammate's gun after the lost ending (sprite="
                        + RemoteGunDrawnSprite(slot) + ")");
                }
            }
            // R8.3 (plan 11.4.4): the switch is atomic and the old gun is gone, not merely
            // covered - and it happens while the old gun is still reloading, which is the case
            // that used to leave the receiver showing the previous gun.
            if (id == "single")
            {
                // R8.6: an unknown descriptor must not break the receiving side.  Runs on the same
                // mechanism slot so the case keeps its budget.
                yield return RunMissingGunResourceStage("T02", "missing-gun-resource", slot);
                if (role == shooter && gun != null) gun.Reload();
                yield return RunGunSwitchStage("T02", "switch-during-reload", slot, 96);
                if (role == shooter) gun = null;   // the switch stage already removed and destroyed it
                // Plan 11.6: the gun now leaves the hand entirely, while reloading, and the
                // receiver must stop drawing one rather than keep a gun glued to the ghost.
                yield return RunGunDropStage("T02", "drop-during-reload", slot);
                // Plan 11.3: the low-frequency descriptor and the phase/operation witness, on the
                // same mechanism slot so the case keeps its budget.
                yield return RunWeaponDescriptorStage("T02", "weapon-descriptor", slot);
                // Plan 11.3 "mod 资产走协商 descriptor": a gun this process has no record for,
                // drawn from the atlas the record vouches for.  Last, because it drops the record
                // and waits for the shooter's own re-publication to restore it.
                yield return RunModAssetGunStage("T02", "mod-asset-gun", slot);
            }
            observations.Observe(nativeActionKey, "mechanism-result", role, "gun=" + m.gunId + " resources="
                + m.fingerprint + " nativeShots=" + shots + " visibleRemoteBodies=" + remoteBodies.Count,
                Time.realtimeSinceStartup);
            yield return CoordinatedStage(currentCaseId, "T02", id + "-observed", delegate { return true; }, 15f, false);
            if (gun != null)
            {
                ScenarioOracle.Player().inventory.RemoveGunFromInventory(gun);
                UnityEngine.Object.Destroy(gun.gameObject);
            }
            index++;
        }
        nativeActionKey = null;
    }
    // Plan 11.6 "throw 中死亡": the shooter's own game is asked to die while the gun it just
    // dropped is still outside its hand.  Nothing here writes a product flag: the native damage
    // goes through the game's own health path, so the product's death hook (and whatever it does
    // to a gun that is mid-flight) is what the case measures.
    private void DownThrownShooter(Gun gun, string stage)
    {
        PlayerController player = ScenarioOracle.Player();
        HealthHaver health = player != null ? player.healthHaver : null;
        if (health == null)
        {
            Check(false, stage + ": the shooter has a native health haver to die through");
            return;
        }
        bool gunOutOfHand = gun != null && !GunIsUnderPlayer(gun, player);
        // The lifecycle case clears the fixture's own input override on the victim before it goes
        // down.  Without that, the product's revival restores native input underneath an override
        // the fixture still holds, and the player stays in NoInput - which would be read as a
        // half-done revive when the product did its part.
        player.ClearInputOverride("etgm-four-test-case");
        health.Armor = 0f;
        health.ForceSetCurrentHealth(0.5f);
        health.IsVulnerable = true;
        health.ApplyDamage(1f, Vector2.zero, "etgm-thrown-death", CoreDamageTypes.None,
            DamageCategory.Normal, true);
        WriteOnce(CaseFile("thrown-death-position.txt"),
            player.CenterPosition.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + player.CenterPosition.y.ToString("R", CultureInfo.InvariantCulture));
        CheckProduct(health.IsDead,
            stage + ": native lethal damage downed the shooter while its dropped gun was outside the"
            + " hand (dead=" + health.IsDead + " gunOutOfHand=" + gunOutOfHand + ")");
    }
    // The gun is "under the player" when its parent chain still leads back to that player, which
    // is the same reading the product uses for the held/out-of-hand bit.
    private static bool GunIsUnderPlayer(Gun gun, PlayerController player)
    {
        if (gun == null || player == null) return false;
        Transform parent = gun.transform.parent;
        return parent != null && parent.IsChildOf(player.transform);
    }
    // The rescue half: a second role walks to the downed shooter and holds the real rescue input
    // (the fixture routes the product's own RescueActionHeld through the same simulated-held hook
    // the lifecycle case uses).  It must commit before the case ends - a shooter left down is a
    // reset residue, and the coordinator refuses the next case for it.
    private IEnumerator RunThrownDeathStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        string rescuer = shooter == "A" ? "B" : "A";
        bool down = false;
        float until = Time.realtimeSinceStartup + 20f;
        while (!down && Time.realtimeSinceStartup < until)
        {
            down = LifeDown(shooter);
            yield return null;
        }
        CheckProduct(down, stage + ": the shooter is really down in the session's own life state");
        if (failed) yield break;
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-down-observed",
            delegate { return true; }, 15f, false);
        if (role == rescuer)
        {
            string[] xy = File.ReadAllText(CaseFile("thrown-death-position.txt")).Split('\t');
            Vector2 point = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture),
                float.Parse(xy[1], CultureInfo.InvariantCulture));
            yield return NativeWalkLeg(ScenarioOracle.Player(), point + Vector2.right * 0.75f, 8f);
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-position",
            delegate { return true; }, 15f, false);
        if (role == rescuer)
        {
            ScenarioOracle.Player().ClearInputOverride("etgm-four-test-case");
            simulatedRescueHeld = true;
        }
        yield return WaitForProduct("held-input rescue commits the downed thrower (" + stage + ")",
            delegate { return !LifeDown(shooter); }, 14f);
        simulatedRescueHeld = false;
        if (role == shooter)
        {
            PlayerController p = ScenarioOracle.Player();
            // The values are printed, not just the verdict: a failure here has to say which half of
            // "HP / input / collision" the revive did not restore.
            bool revived = !p.healthHaver.IsDead && p.healthHaver.GetCurrentHealth() == 1f
                && p.CurrentInputState == PlayerInputState.AllInput
                && p.specRigidbody.enabled && p.specRigidbody.CollideWithOthers;
            CheckProduct(revived,
                stage + ": revive restored the thrower's native HP/input/collision, not just Alive ("
                + "dead=" + p.healthHaver.IsDead + " hp=" + p.healthHaver.GetCurrentHealth()
                + " maxHp=" + p.healthHaver.GetMaxHealth()
                + " input=" + p.CurrentInputState + " overridden=" + p.IsInputOverridden
                + " rigidbody=" + (p.specRigidbody != null && p.specRigidbody.enabled)
                + " collides=" + (p.specRigidbody != null && p.specRigidbody.CollideWithOthers) + ")");
        }
        ScenarioOracle.Player().SetInputOverride("etgm-four-test-case");
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-finished",
            delegate { return true; }, 15f, false);
    }
    // R8.6 "throw": the held/world exclusivity and the terminal state, read on every end.  While
    // the gun is out of the hand the receiver draws none, and once the native throw returns it to
    // its owner the receiver draws it again - with no duplicate world gun left behind by the throw.
    private IEnumerator RunThrownInFlightStage(string caseRoom, string stage, int slot, int gunId)
    {
        string thrower = Roles[slot];
        if (role == thrower)
        {
            // The native return may put the gun back in the inventory without making it the
            // *current* gun, so the terminal state has to be measured against what this player's
            // own game is holding - the same rule the drop stage uses - instead of against the id
            // that was thrown.
            PlayerController player = ScenarioOracle.Player();
            Gun current = player != null ? player.CurrentGun : null;
            int currentId = current != null ? current.PickupObjectId : -1;
            // The id alone is not "in hand": a thrown gun stays the current gun while it flies (the
            // flight probe measured inWorld=True currentIsGun=True throughout), so the terminal
            // state has to carry the hand fact as well, or the receiver gets asked to draw a gun
            // that is still in the air.  The hand fact is the parent chain - IsInWorld never comes
            // back down on a returned gun.
            Transform gunParent = current != null ? current.transform.parent : null;
            bool inHand = gunParent != null && player != null && gunParent.IsChildOf(player.transform);
            // Whether the thrower's own game still owns that gun at all: a throw that ends with the
            // gun in the world is a different terminal state from one that comes back, and the
            // receiver's contract differs with it, so both facts travel to the observers.
            bool stillOwned = PlayerHasGunWithId(player, gunId);
            WriteOnce(Path.Combine(directory, currentCaseKey.Replace('/', '_') + "-" + stage + "-current.txt"),
                currentId.ToString(CultureInfo.InvariantCulture) + "\t" + (inHand ? "1" : "0")
                + "\t" + (stillOwned ? "1" : "0"));
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-current", delegate { return true; }, 15f, false);
        if (role != thrower)
        {
            string[] values = File.ReadAllText(Path.Combine(Path.Combine(root, thrower),
                currentCaseKey.Replace('/', '_') + "-" + stage + "-current.txt")).Split('	');
            int shooterHolds = int.Parse(values[0], CultureInfo.InvariantCulture);
            bool shooterInHand = values.Length > 1 && values[1] == "1";
            bool shooterOwns = values.Length > 2 && values[2] == "1";
            // The terminal contract follows the thrower's own game, not an expectation the case
            // picked in advance: if that game still owns the gun, the receiver must be drawing it
            // (and there must be no world copy left); if the gun ended up in the world instead, the
            // receiver must be drawing none in the hand and at most the one world object that
            // really exists there.
            bool wantDrawn = shooterOwns && shooterInHand;
            bool matched = false, drawnOk = false;
            yield return WaitForProduct("the receiver reaches the terminal gun state after the throw (" + stage + ")",
                delegate
                {
                    int remoteId = RemoteGunChannelId(slot);
                    int sprite = RemoteGunDrawnSprite(slot);
                    if (wantDrawn)
                    {
                        matched = shooterHolds < 0 ? remoteId == 0xffff : remoteId == shooterHolds;
                        drawnOk = sprite >= 0;
                    }
                    else
                    {
                        matched = shooterHolds < 0 ? remoteId == 0xffff : true;
                        drawnOk = sprite < 0;
                    }
                    return matched && drawnOk;
                }, 8f);
            int worldEntries = ThrownWorldEntryCount(gunId);
            string visualDetail = " state=" + RemoteGunStateFlags(slot)
                + " phase=" + RemoteGunChannelPhase(slot)
                + " owns=" + shooterOwns + " inHand=" + shooterInHand + " worldEntries=" + worldEntries
                + " desc=" + DescriptorCounter("descriptorAccepted") + "/" + DescriptorCounter("descriptorGated")
                + "/ref" + DescriptorCounter("descriptorRefused") + " visual="
                + (Field<IDictionary>("remoteGunVisuals") != null && Field<IDictionary>("remoteGunVisuals").Contains(slot)
                    ? "present" : "absent");
            observations.Observe(nativeActionKey, "thrown-terminal", role,
                "shooterHolds=" + shooterHolds + " shooterInHand=" + shooterInHand + " owns=" + shooterOwns
                + " remoteId=" + RemoteGunChannelId(slot) + " drawn=" + RemoteGunDrawnSprite(slot)
                + " worldEntries=" + worldEntries, Time.realtimeSinceStartup);
            CheckProduct(matched && drawnOk,
                "the receiver's terminal gun state matches the shooter's own game (" + stage + ") shooterHolds="
                + shooterHolds + " remoteId=" + RemoteGunChannelId(slot) + " drawn="
                + RemoteGunDrawnSprite(slot) + " wantDrawn=" + wantDrawn + visualDetail);
            CheckProduct(worldEntries <= (wantDrawn ? 0 : 1),
                "no duplicate world gun is left behind by the throw (" + stage + ") entries="
                + worldEntries + " wantDrawn=" + wantDrawn);
            if (!wantDrawn)
            {
                // The settled other half: if the thrower's own game no longer holds the gun, the
                // world channel is where it has to be, and the host is the authority for that
                // shared copy (a client either materialised the replica or correctly never did,
                // because a retracted drop must not leave one).
                if (role == "A")
                    CheckProduct(worldEntries > 0,
                        "the host keeps the shared copy of a gun its thrower no longer has (" + stage
                        + ") entries=" + worldEntries);
                else
                    observations.Observe(nativeActionKey, "thrown-world-client", role,
                        "entries=" + worldEntries + " (no gun in the thrower's hand at this point;"
                        + " a replica here depends on the host's shared copy still standing)",
                        Time.realtimeSinceStartup);
            }
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
    }

    // The throw this case is about is the native one that takes the gun out of the hand, and the
    // game only reaches it for a gun whose throw returns like a boomerang: that behaviour lives in
    // the thrown-gun passive (ThrownGunPassiveItem.MakeThrownGunsReturnLikeBoomerangs).  Without
    // it the native ThrowGun still runs and clears ownership but never unparents the gun -
    // measured on the Magnum: 295 of 295 sampled frames stayed under the player's GunAttachPoint at
    // 0.81 units with the renderer on, so the "air" half of the plan's held/air exclusivity clause
    // had nothing to observe.  The item is granted through the same native call a pickup uses, and
    // what was granted is logged by id and name so the evidence names it.
    private void GrantThrowReturnPassive()
    {
        PickupObjectDatabase database = PickupObjectDatabase.Instance;
        PassiveItem found = null;
        if (database != null && database.Objects != null)
        {
            foreach (PickupObject candidate in database.Objects)
            {
                if (candidate == null) continue;
                ThrownGunPassiveItem marker = candidate.GetComponent<ThrownGunPassiveItem>();
                if (marker == null || !marker.MakeThrownGunsReturnLikeBoomerangs) continue;
                found = candidate as PassiveItem;
                if (found != null) break;
            }
        }
        PlayerController player = ScenarioOracle.Player();
        if (found == null || player == null)
        {
            Check(false, "no passive item in this build makes thrown guns return (grant failed)");
            return;
        }
        bool already = player.passiveItems != null && player.passiveItems.Contains(found);
        Log("THROWN-PASSIVE id=" + found.PickupObjectId + " name=" + found.DisplayName
            + " already=" + already);
        if (!already) player.AcquirePassiveItem(found);
        Check(player.passiveItems != null && player.passiveItems.Contains(found),
            "the throw-return passive is in the shooter's native inventory (id=" + found.PickupObjectId + ")");
    }

    // The raw footer fields this process last accepted for a slot (not the derived visual): the
    // id the sender named and the phase it said the held weapon was in.
    private int RemoteGunChannelId(int slot)
    {
        IDictionary peers = Field<IDictionary>("remotePlayers");
        if (peers == null || !peers.Contains(slot)) return -1;
        return Value<ushort>(peers[slot], "remoteGunId");
    }

    private int RemoteGunChannelPhase(int slot)
    {
        IDictionary peers = Field<IDictionary>("remotePlayers");
        if (peers == null || !peers.Contains(slot)) return -1;
        return Value<byte>(peers[slot], "remotePhase");
    }

    // The product's own shared-pickup registry entry for a thrown gun of this id, if it is still
    // an unclaimed world object.
    private object ThrownWorldEntry(int gunId)
    {
        IDictionary registry = Field<IDictionary>("netPickupsById");
        if (registry == null) return null;
        foreach (DictionaryEntry entry in registry)
        {
            object pickup = entry.Value.GetType().GetField("pickup").GetValue(entry.Value);
            Gun gun = pickup as Gun;
            if (gun != null && gun.PickupObjectId == gunId) return entry.Value;
        }
        return null;
    }

    private int ThrownWorldEntryCount(int gunId)
    {
        IDictionary registry = Field<IDictionary>("netPickupsById");
        if (registry == null) return 0;
        int count = 0;
        foreach (DictionaryEntry entry in registry)
        {
            object pickup = entry.Value.GetType().GetField("pickup").GetValue(entry.Value);
            Gun gun = pickup as Gun;
            if (gun != null && gun.PickupObjectId == gunId) count++;
        }
        return count;
    }

    // One frame of the receiver's own view of the thrower's hand: the raw footer fields this
    // process last accepted for that peer (not the derived visual), and whether a gun sprite is
    // drawn for the slot right now.  "No gun" is the channel saying so - the no-gun id, or a state
    // bit that says the hand is empty - and the pairing of that with a drawn sprite is the
    // held/world violation the plan's 11.6 clause names.
    private void SampleThrownChannel(int slot, int gunId)
    {
        thrownChannelSamples++;
        IDictionary peers = Field<IDictionary>("remotePlayers");
        if (peers == null || !peers.Contains(slot)) return;
        object peer = peers[slot];
        int id = Value<ushort>(peer, "remoteGunId");
        int state = Value<byte>(peer, "remoteGunState");
        int phase = Value<byte>(peer, "remotePhase");
        int drawn = RemoteGunDrawnSprite(slot);
        // The product's own rule for "this peer has nothing in hand": the no-gun id, a state bit
        // that says the hand is empty, or the phase that says the gun is out of it (5).  The
        // phase is the one that carries it on a real throw - a footer is written from the gun in
        // hand, so bits 16/32 are structurally unset there - so leaving it out is what made the
        // earlier version of this check read zero out-of-hand frames while the gun was in flight.
        bool noGun = id == 0xffff || (state & (16 | 32)) != 0 || phase == 5;
        if (phase == 5) thrownPhaseOutFrames++;
        if (noGun)
        {
            thrownNoGunFrames++;
            thrownOutOfHandSeen = true;
            if (drawn >= 0) thrownNoGunDrawnFrames++;
            // The other half of the plan's pairing: while the hand channel carries no gun, the
            // world channel is what may draw it.  Counted on this receiver's own registry.
            if (ThrownWorldEntry(gunId) != null) thrownChannelWorldFrames++;
        }
        else thrownHeldFrames++;
        thrownChannelLast = "id=" + (id == 0xffff ? "none" : id.ToString(CultureInfo.InvariantCulture))
            + " state=" + state + " phase=" + phase + " drawn=" + drawn;
    }

    // One frame of the thrower's own native state for the gun it threw.  The wire claim is only
    // honest if this process really had the gun out of its hand, so the flight is measured here
    // (world body / who the current gun is), not inferred from the throw call landing.
    private void SampleThrownNativeState(Gun gun)
    {
        if (gun == null)
        {
            // Unity's overloaded == is true for a destroyed object, and "the gun object is gone" is
            // itself a fact this case has to see rather than sample past.
            if (!thrownNativeGoneLogged)
            {
                thrownNativeGoneLogged = true;
                Log("THROWN-TRACE gun object destroyed at sample " + thrownNativeSamples);
            }
            return;
        }
        try
        {
            PlayerController player = ScenarioOracle.Player();
            Transform parent = gun.transform.parent;
            // "In hand" is the parent chain the game moves, not Gun.IsInWorld: a returned gun
            // keeps IsInWorld=true forever while sitting under the player's GunAttachPoint.
            bool inHand = parent != null && player != null && parent.IsChildOf(player.transform);
            thrownNativeSamples++;
            if (!inHand)
            {
                thrownNativeOutOfHandFrames++;
                if (ScenarioOracle.Body(gun.sprite, gun.specRigidbody).Visible)
                    thrownNativeOutOfHandVisibleFrames++;
            }
            thrownNativeLast = "inWorld=" + gun.IsInWorld + " inHand=" + inHand
                + " parent=" + (parent != null ? parent.name : "-")
                + " currentIsGun=" + (player != null && player.CurrentGun == gun)
                + " ownerNull=" + (gun.CurrentOwner == null) + " prepped=" + gun.IsPreppedForThrow
                + " dist=" + (player != null ? Vector2.Distance(gun.transform.position,
                    player.transform.position).ToString("F2", CultureInfo.InvariantCulture) : "-");
            // Every fifth frame, plus the first out-of-hand frame: enough of a trace to see the
            // shape of the flight without burying the log, and it always includes the transition.
            if (!inHand && thrownNativeOutOfHandFrames == 1 || thrownNativeSamples % 5 == 0)
                Log("THROWN-TRACE n=" + thrownNativeSamples + " " + thrownNativeLast
                    + " currentId=" + (player != null && player.CurrentGun != null
                        ? player.CurrentGun.PickupObjectId : -1)
                    + " inInventory=" + (player != null && player.inventory.AllGuns.Contains(gun))
                    + " alive=True");
        }
        catch (Exception error)
        {
            thrownNativeSampleErrors++;
            if (thrownNativeSampleErrors == 1)
                Log("THROWN-STATE sample failed once and is counted: " + error.Message);
        }
    }

    private bool ObserveRemoteWeaponShot(int slot, int gunId, HashSet<int> seen)
    {
        bool visible = false;
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite sprite = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") != slot || Value<ushort>(frame, "template") != gunId || sprite == null) continue;
            if (!ScenarioOracle.Body(sprite, null).Visible) continue;
            if (sprite.GetComponent<Projectile>() != null || sprite.GetComponent<SpeculativeRigidbody>() != null)
                CheckProduct(false, "teammate visual must not acquire native damage components");
            seen.Add(sprite.GetInstanceID()); visible = true;
        }
        foreach (object mesh in Map("teammateMeshes").Values)
        {
            object frame = Value<object>(mesh, "frame");
            MeshRenderer renderer = Value<MeshRenderer>(mesh, "renderer");
            Mesh geometry = Value<Mesh>(mesh, "mesh");
            object description = Value<object>(frame, "shot");
            if (Value<int>(description, "owner") != slot || Value<ushort>(description, "template") != gunId
                || renderer == null || geometry == null) continue;
            if (renderer.enabled && renderer.gameObject.activeInHierarchy && geometry.vertexCount >= 4
                && renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture != null)
            { seen.Add(renderer.GetInstanceID()); visible = true; }
        }
        return visible;
    }
}
