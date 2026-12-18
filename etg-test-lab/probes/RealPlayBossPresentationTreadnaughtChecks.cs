// #88: per-frame observation, the ticket's own check groups and the receipt writer for the
// Treadnaught presentation entry. The main driver (mode, discovery, spawn tables, cycle coroutine)
// lives in tests/RealPlayBossPresentationTreadnaught.cs; this file only samples what that driver
// drives/reads and turns it into bounded evidence. No src change, no prefab/asset mutation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // ---------------------------------------------------------------- per-frame observer
    private void ObserveBossPresentationTreadnaughtFrame()
    {
        if (!bossPresentationTreadnaughtRunning) return;
        if (bossPresentationTreadnaughtFrameDeltas.Count < BossPresentationTreadnaughtFrameDeltaCap)
            bossPresentationTreadnaughtFrameDeltas.Add(Time.unscaledDeltaTime);
        else bossPresentationTreadnaughtFrameDeltasDropped++;
        BossPresentationTreadnaughtCycleState state = bossPresentationTreadnaughtC;
        if (state == null) return;
        try
        {
            if (string.Equals(role, "A", StringComparison.Ordinal)) BossPresentationTreadnaughtObserveAuthority(state);
            else BossPresentationTreadnaughtObserveReplica(state);
        }
        catch (Exception error)
        {
            if (bossPresentationTreadnaughtProblem == null)
                bossPresentationTreadnaughtProblem = "frame observation threw: " + error;
        }
    }

    private void BossPresentationTreadnaughtObserveAuthority(BossPresentationTreadnaughtCycleState state)
    {
        if (state.actor == null) return;
        if (string.Equals(state.stage, "intro", StringComparison.Ordinal)
            || string.Equals(state.stage, "fight", StringComparison.Ordinal))
            BossPresentationTreadnaughtSampleClips(state);
        if (string.Equals(state.stage, "intro", StringComparison.Ordinal)) BossPresentationTreadnaughtSampleIntro(state);
        else if (string.Equals(state.stage, "fight", StringComparison.Ordinal)) BossPresentationTreadnaughtSampleFight(state);
        else if (string.Equals(state.stage, "death", StringComparison.Ordinal)) BossPresentationTreadnaughtSampleDeath(state);
    }

    // ---------------------------------------------------------------- A: shared clip sampling
    private void BossPresentationTreadnaughtSampleClips(BossPresentationTreadnaughtCycleState state)
    {
        string hatchClip = BossPresentationTreadnaughtClip(state.hatch);
        if (!string.Equals(hatchClip, state.lastHatchClip, StringComparison.Ordinal))
        {
            if (state.hatchClips.Count < BossPresentationTreadnaughtClipRowsCap)
                state.hatchClips.Add(ChancebulonObject("frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - state.startedSeconds,
                    "clip", hatchClip, "stage", state.stage));
            else state.hatchRowsDropped++;
            state.lastHatchClip = hatchClip;
            if (string.Equals(hatchClip, "hatch_intro", StringComparison.Ordinal)) state.hatchIntroSeen = true;
            if (string.Equals(hatchClip, "hatch_closed", StringComparison.Ordinal)) state.hatchClosedSeen = true;
            if (string.Equals(hatchClip, "hatch_open", StringComparison.Ordinal)) state.hatchOpenSeen = true;
        }
        string guyClip = BossPresentationTreadnaughtClip(state.guy);
        if (!string.Equals(guyClip, state.lastGuyClip, StringComparison.Ordinal))
        {
            if (state.guyClips.Count < BossPresentationTreadnaughtClipRowsCap)
                state.guyClips.Add(ChancebulonObject("frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - state.startedSeconds,
                    "clip", guyClip, "stage", state.stage));
            else state.guyRowsDropped++;
            state.lastGuyClip = guyClip;
            if (string.Equals(guyClip, "intro", StringComparison.Ordinal)) state.guyIntroSeen = true;
            if (string.Equals(guyClip, "guy_in_gun", StringComparison.Ordinal)) state.guyInGunSeen = true;
            if (guyClip.StartsWith("guy_fire", StringComparison.Ordinal)) state.guyFireSeen = true;
        }
        bool visible = false;
        try
        {
            visible = state.guy != null && state.guy.gameObject != null && state.guy.gameObject.activeInHierarchy
                && state.guy.sprite != null && state.guy.sprite.renderer != null && state.guy.sprite.renderer.enabled;
        }
        catch (Exception) { }
        if (visible) state.guyVisibleFrames++;
    }

    // ---------------------------------------------------------------- A: intro
    private void BossPresentationTreadnaughtSampleIntro(BossPresentationTreadnaughtCycleState state)
    {
        int phase = BossPresentationTreadnaughtReadGenericPhase();
        if (BossPresentationTreadnaughtReadIsBossIntro()) state.isBossIntroSeen = true;
        if (phase >= 0)
        {
            if (phase > 5) state.unknownPhases++;
            if (!state.phasesSeen.Contains(phase))
            {
                state.phasesSeen.Add(phase);
                if (state.phases.Count < 32)
                    state.phases.Add(ChancebulonObject("phase", phase, "frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - state.startedSeconds));
            }
        }
        if (state.intro != null && state.intro.mainGun != null && !state.intro.mainGun.enabled)
            state.mainGunDisabledInIntro = true;
        if (state.introCompleted && state.intro != null && state.intro.mainGun != null && state.intro.mainGun.enabled)
            state.mainGunEnabledAfter = true;
        BossPresentationTreadnaughtSampleExhausts(state, "intro");
    }

    // ---------------------------------------------------------------- A: fight
    private void BossPresentationTreadnaughtSampleFight(BossPresentationTreadnaughtCycleState state)
    {
        for (int i = 0; i < state.turretStates.Count; i++)
        {
            BossPresentationTreadnaughtTurret turret = state.turretStates[i];
            if (turret.controller == null) continue;
            try
            {
                string aimMode = "-";
                try { aimMode = Convert.ToString(turret.controller.aimMode, CultureInfo.InvariantCulture); }
                catch (Exception) { aimMode = "?"; }
                float? overrideAngle = null;
                try { overrideAngle = turret.controller.OverrideAngle; }
                catch (Exception) { }
                float facing = float.NaN;
                if (turret.controller.aiAnimator != null) facing = turret.controller.aiAnimator.FacingDirection;
                float angle = turret.controller.transform.eulerAngles.z;
                int spriteId = -1;
                bool flipX = false;
                if (turret.sprite != null)
                {
                    angle = turret.sprite.transform.eulerAngles.z;
                    spriteId = turret.sprite.spriteId;
                    flipX = turret.sprite.FlipX;
                }
                if (overrideAngle.HasValue) { turret.overrideFrames++; turret.overrideSeen = true; }
                if (string.Equals(aimMode, "Away", StringComparison.Ordinal)) turret.awayFrames++;
                if (string.Equals(aimMode, "AtPlayer", StringComparison.Ordinal)) turret.atPlayerFrames++;
                if (!float.IsNaN(facing))
                {
                    if (!float.IsNaN(turret.lastFacing) && Mathf.Abs(Mathf.DeltaAngle(turret.lastFacing, facing)) > 0.5f)
                        turret.facingChanges++;
                    turret.lastFacing = facing;
                }
                if (!float.IsNaN(turret.lastAngle))
                {
                    float delta = Mathf.Abs(Mathf.DeltaAngle(turret.lastAngle, angle));
                    turret.travel += delta;
                    if (delta > 0.5f) { turret.angleChanges++; turret.angleSeen = true; }
                }
                turret.lastAngle = angle;
                if (turret.lastSpriteId >= 0 && turret.lastSpriteId != spriteId) turret.spriteIdChanges++;
                turret.lastSpriteId = spriteId;
                if (turret.rows.Count < BossPresentationTreadnaughtTurretRowsCap)
                    turret.rows.Add(ChancebulonObject("frame", Time.frameCount,
                        "aimMode", aimMode, "override", overrideAngle.HasValue ? (object)overrideAngle.Value : null,
                        "facing", float.IsNaN(facing) ? (object)null : facing,
                        "angle", angle, "spriteId", spriteId, "flipX", flipX));
                else turret.rowsDropped++;
            }
            catch (Exception error)
            {
                if (bossPresentationTreadnaughtProblem == null)
                    bossPresentationTreadnaughtProblem = "turret sample threw: " + error;
            }
        }
        if (!state.popObserved)
        {
            bool popped = state.hatchOpenSeen;
            try
            {
                if (state.controller != null) popped = popped || Member<bool>(state.controller, "m_hasPoppedHatch");
            }
            catch (Exception) { }
            if (popped)
            {
                state.popObserved = true;
                state.popFrame = Time.frameCount;
                Log("TREADNAUGHT-POP observed frame=" + state.popFrame + " hatchOpen=" + state.hatchOpenSeen);
            }
        }
        if (state.popObserved && state.flyerScanFrames < 4) BossPresentationTreadnaughtScanFlyer(state);
        BossPresentationTreadnaughtSampleExhausts(state, "fight");
    }

    private void BossPresentationTreadnaughtScanFlyer(BossPresentationTreadnaughtCycleState state)
    {
        if (state.controller == null || state.controller.hatchPopObject == null) return;
        state.flyerScanFrames++;
        string prefix = state.controller.hatchPopObject.name;
        tk2dSprite[] sprites = UnityEngine.Object.FindObjectsOfType<tk2dSprite>();
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dSprite sprite = sprites[i];
            if (sprite == null || sprite.gameObject == null) continue;
            if (sprite.gameObject.name.IndexOf(prefix, StringComparison.Ordinal) < 0) continue;
            if (sprite.transform.parent != null) continue;
            state.flyerSeen = true;
            if (state.flyerRows.Count < BossPresentationTreadnaughtScanRowsCap)
                state.flyerRows.Add(ChancebulonObject("frame", Time.frameCount,
                    "name", sprite.gameObject.name, "x", sprite.transform.position.x, "y", sprite.transform.position.y,
                    "scale", sprite.transform.localScale.y, "height", sprite.HeightOffGround));
        }
    }

    // ---------------------------------------------------------------- A: exhaust
    private void BossPresentationTreadnaughtSampleExhausts(BossPresentationTreadnaughtCycleState state, string stage)
    {
        int counter = -1;
        try { if (state.controller != null) counter = Member<int>(state.controller, "m_exhaustFrameCount"); }
        catch (Exception) { }
        for (int i = 0; i < state.exhausts.Count; i++)
        {
            BossPresentationTreadnaughtExhaust exhaust = state.exhausts[i];
            if (exhaust.system == null) continue;
            try
            {
                bool emission = exhaust.system.emission.enabled;
                Renderer renderer = exhaust.system.GetComponent<Renderer>();
                bool rendererOn = renderer != null && renderer.enabled;
                int particles = exhaust.system.particleCount;
                if (particles > exhaust.maxParticles) exhaust.maxParticles = particles;
                if (emission) exhaust.onFrames++; else exhaust.offFrames++;
                if (!exhaust.hasLastEmission || exhaust.lastEmission != emission)
                {
                    if (exhaust.transitions.Count < BossPresentationTreadnaughtExhaustRowsCap)
                        exhaust.transitions.Add(ChancebulonObject("frame", Time.frameCount, "stage", stage,
                            "emission", emission, "renderer", rendererOn, "particles", particles, "counter", counter));
                    else exhaust.transitionsDropped++;
                    exhaust.lastEmission = emission;
                    exhaust.hasLastEmission = true;
                }
                if (string.Equals(stage, "intro", StringComparison.Ordinal) && !rendererOn)
                    state.exhaustIntroRendererOff = true;
                if (state.introCompleted && rendererOn) state.exhaustCleanupRendererOn = true;
                if (string.Equals(stage, "fight", StringComparison.Ordinal) && counter >= 0)
                {
                    // decompiled/TankTreaderController.cs:75-89: while the base flag is true the
                    // original only turns emission on once its own frame counter reaches 5 (the
                    // pre-increment comparison makes that the sixth frame); while the base flag is
                    // false it writes the counter back to 0 and emission stays off. So the observable
                    // invariant after Update is emission == (counter >= 6).
                    bool expected = counter >= 6;
                    if (emission != expected) exhaust.mismatch++;
                }
            }
            catch (Exception error)
            {
                if (bossPresentationTreadnaughtProblem == null)
                    bossPresentationTreadnaughtProblem = "exhaust sample threw: " + error;
            }
        }
    }

    // ---------------------------------------------------------------- A: death
    private void BossPresentationTreadnaughtSampleDeath(BossPresentationTreadnaughtCycleState state)
    {
        try
        {
            if (state.actor != null && state.actor.healthHaver != null && state.actor.healthHaver.IsDead)
            {
                if (state.deathFrame < 0) state.deathFrame = Time.frameCount;
            }
            if (state.actor == null && state.actorDestroyedFrame < 0) state.actorDestroyedFrame = Time.frameCount;
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- B: replica
    private void BossPresentationTreadnaughtObserveReplica(BossPresentationTreadnaughtCycleState state)
    {
        AIActor replica = BossPresentationTreadnaughtFindReplicaActor();
        if (replica == null)
        {
            if (state.replicaSeen && string.Equals(state.stage, "death", StringComparison.Ordinal))
            {
                state.replicaRetired = true;
                if (state.replicaDeathFrame < 0) state.replicaDeathFrame = Time.frameCount;
            }
            return;
        }
        if (!state.replicaSeen)
        {
            state.replicaSeen = true;
            state.replicaFirstFrame = Time.frameCount;
            Log("TREADNAUGHT-REPLICA seen frame=" + state.replicaFirstFrame + " guid=" + replica.EnemyGuid);
        }
        state.replicaLastFrame = Time.frameCount;
        state.replicaSamples++;
        try
        {
            if (replica.sprite != null && replica.sprite.renderer != null && replica.sprite.renderer.enabled)
                state.replicaOnScreen++;
        }
        catch (Exception) { }
        if (state.actor == null)
        {
            state.actor = replica;
            state.generic = replica.GetComponent<GenericIntroDoer>();
            state.intro = replica.GetComponent<TankTreaderIntroDoer>();
            state.controller = replica.GetComponent<TankTreaderController>();
            state.death = replica.GetComponent<TankTreaderDeathController>();
            state.guy = state.controller == null ? null : state.controller.guy;
            state.hatch = state.controller == null ? null : state.controller.hatch;
            bossPresentationTreadnaughtReplica = replica;
            bossPresentationTreadnaughtReplicaController = state.controller;
            bossPresentationTreadnaughtReplicaDeath = state.death;
            BossPresentationTreadnaughtRebuildSpawnTables(state.death, state.controller);
        }
        BossPresentationTreadnaughtResolveReplicaParts(state);
        if ((Time.frameCount & 1) == 0) BossPresentationTreadnaughtSampleReplicaParts(state);
        BossPresentationTreadnaughtSampleReplicaExhausts(state);
        state.replicaDeathShowStarts = (int)Math.Max(0L, Field<long>("bossDeathShows") - state.deathShowStartsAtBegin);
    }

    private AIActor BossPresentationTreadnaughtFindReplicaActor()
    {
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return null; }
        if (states == null) return null;
        AIActor family = null;
        string familyName = null;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            // The product's mirrored replica keeps the original component family; the EnemyGuid is used
            // only as the fast path, never as the sole identity (src/EtgMultiplayerMod.cs:2360 renames
            // the replica to EtgmEnemy_<key>, and the mirror is what this driver reads).
            if (string.Equals(actor.EnemyGuid, BossPresentationTreadnaughtGuid, StringComparison.Ordinal))
                return actor;
            if (actor.GetComponent<TankTreaderController>() == null
                || actor.GetComponent<TankTreaderDeathController>() == null) continue;
            string name = actor.gameObject != null ? actor.gameObject.name : "";
            if (family == null || string.CompareOrdinal(name, familyName) < 0)
            {
                family = actor;
                familyName = name;
            }
        }
        return family;
    }

    private void BossPresentationTreadnaughtResolveReplicaParts(BossPresentationTreadnaughtCycleState state)
    {
        if (state.replicaPartsResolved || state.actor == null) return;
        IDictionary children;
        try { children = Field<IDictionary>("bossChildren"); }
        catch (Exception) { return; }
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (!ReferenceEquals(actor, state.actor)) continue;
            try { state.replicaPartsValid = Member<bool>(entry.Value, "valid"); }
            catch (Exception) { }
            IDictionary parts = null;
            try { parts = Member<IDictionary>(entry.Value, "parts"); }
            catch (Exception) { return; }
            if (parts == null) return;
            state.replicaPartCount = parts.Count;
            state.partKinds.Clear();
            state.partLastAngles.Clear();
            state.partLastSpriteIds.Clear();
            state.replicaPartPaths.Clear();
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                string path = "-";
                try { path = Member<string>(part, "path"); }
                catch (Exception) { }
                tk2dBaseSprite source = null;
                try { source = Member<object>(part, "source") as tk2dBaseSprite; }
                catch (Exception) { }
                string kind = BossPresentationTreadnaughtClassifyPart(state, source);
                state.partKinds[path] = kind;
                if (state.replicaPartPaths.Count < 64) state.replicaPartPaths.Add(path + kind);
            }
            state.replicaPartsResolved = true;
            Log("TREADNAUGHT-REPLICA parts=" + state.replicaPartCount + " valid=" + state.replicaPartsValid
                + " paths=" + state.replicaPartPaths.Count);
            return;
        }
    }

    private string BossPresentationTreadnaughtClassifyPart(BossPresentationTreadnaughtCycleState state, tk2dBaseSprite source)
    {
        if (source == null) return "other";
        if (state.controller != null)
        {
            if (state.controller.guy != null && ReferenceEquals(source, state.controller.guy.sprite)) return "guy";
            if (state.controller.hatch != null && ReferenceEquals(source, state.controller.hatch.sprite)) return "hatch";
        }
        Transform node = source.transform;
        while (node != null && state.actor != null && node != state.actor.transform)
        {
            if (node.GetComponent<TankTreaderMiniTurretController>() != null) return "turret";
            node = node.parent;
        }
        return "other";
    }

    private void BossPresentationTreadnaughtSampleReplicaParts(BossPresentationTreadnaughtCycleState state)
    {
        if (!state.replicaPartsResolved || state.actor == null) return;
        IDictionary children;
        try { children = Field<IDictionary>("bossChildren"); }
        catch (Exception) { return; }
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (!ReferenceEquals(actor, state.actor)) continue;
            IDictionary parts = null;
            try { parts = Member<IDictionary>(entry.Value, "parts"); }
            catch (Exception) { return; }
            if (parts == null) return;
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                string path = "-";
                try { path = Member<string>(part, "path"); }
                catch (Exception) { }
                tk2dSprite sprite = null;
                try { sprite = Member<object>(part, "sprite") as tk2dSprite; }
                catch (Exception) { }
                if (sprite == null) continue;
                string kind = state.partKinds.ContainsKey(path) ? state.partKinds[path] : "other";
                float angle = sprite.transform.eulerAngles.z;
                int spriteId = sprite.spriteId;
                bool changed = false;
                float lastAngle;
                if (state.partLastAngles.TryGetValue(path, out lastAngle))
                {
                    float delta = Mathf.Abs(Mathf.DeltaAngle(lastAngle, angle));
                    if (delta > 0.5f)
                    {
                        changed = true;
                        state.replicaAngleChanges++;
                        if (string.Equals(kind, "turret", StringComparison.Ordinal)) state.replicaTurretChanges++;
                        else if (string.Equals(kind, "other", StringComparison.Ordinal)) state.replicaOtherChanges++;
                    }
                    if (string.Equals(kind, "turret", StringComparison.Ordinal)) state.replicaTurretTravel += delta;
                }
                state.partLastAngles[path] = angle;
                int lastSpriteId;
                if (state.partLastSpriteIds.TryGetValue(path, out lastSpriteId))
                {
                    if (lastSpriteId != spriteId)
                    {
                        changed = true;
                        state.replicaSpriteIdChanges++;
                        if (string.Equals(kind, "guy", StringComparison.Ordinal)) state.replicaGuyChanges++;
                        else if (string.Equals(kind, "hatch", StringComparison.Ordinal)) state.replicaHatchChanges++;
                        else if (string.Equals(kind, "turret", StringComparison.Ordinal)) state.replicaTurretChanges++;
                        else state.replicaOtherChanges++;
                        if (string.Equals(kind, "hatch", StringComparison.Ordinal))
                        {
                            if (state.replicaHatchFirstSpriteId < 0) state.replicaHatchFirstSpriteId = lastSpriteId;
                            state.replicaHatchLastSpriteId = spriteId;
                        }
                        if (string.Equals(kind, "guy", StringComparison.Ordinal))
                        {
                            if (state.replicaGuyFirstSpriteId < 0) state.replicaGuyFirstSpriteId = lastSpriteId;
                            state.replicaGuyLastSpriteId = spriteId;
                        }
                    }
                }
                else if (string.Equals(kind, "hatch", StringComparison.Ordinal)) state.replicaHatchFirstSpriteId = spriteId;
                else if (string.Equals(kind, "guy", StringComparison.Ordinal)) state.replicaGuyFirstSpriteId = spriteId;
                state.partLastSpriteIds[path] = spriteId;
                if (!changed) continue;
                if (state.replicaPoseRows.Count >= BossPresentationTreadnaughtReplicaRowsCap)
                {
                    state.replicaPoseRowsDropped++;
                    continue;
                }
                state.replicaPoseRows.Add(ChancebulonObject("frame", Time.frameCount, "path", path, "kind", kind,
                    "angle", angle, "spriteId", spriteId));
            }
            return;
        }
    }

    private void BossPresentationTreadnaughtSampleReplicaExhausts(BossPresentationTreadnaughtCycleState state)
    {
        if (state.actor == null) return;
        if (state.exhausts.Count == 0) BossPresentationTreadnaughtBuildExhausts(state);
        for (int i = 0; i < state.exhausts.Count; i++)
        {
            BossPresentationTreadnaughtExhaust exhaust = state.exhausts[i];
            if (exhaust.system == null) continue;
            try
            {
                bool emission = exhaust.system.emission.enabled;
                if (emission) state.replicaExhaustOnFrames++; else state.replicaExhaustOffFrames++;
                if (!exhaust.hasLastEmission || exhaust.lastEmission != emission)
                {
                    if (exhaust.transitions.Count < BossPresentationTreadnaughtExhaustRowsCap)
                        exhaust.transitions.Add(ChancebulonObject("frame", Time.frameCount, "stage", state.stage,
                            "emission", emission, "renderer", exhaust.system.GetComponent<Renderer>() != null
                                && exhaust.system.GetComponent<Renderer>().enabled,
                            "particles", exhaust.system.particleCount));
                    else exhaust.transitionsDropped++;
                    exhaust.lastEmission = emission;
                    exhaust.hasLastEmission = true;
                }
            }
            catch (Exception) { }
        }
    }

    // ---------------------------------------------------------------- checks entry
    private IEnumerator BossPresentationTreadnaughtChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.CurrentRoom == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player/room is available for the Treadnaught presentation entry");
            yield break;
        }
        string problem = null;
        List<string> cases = null;
        try
        {
            projectileInstanceIssue = BossPresentationTreadnaughtIssue;
            Application.targetFrameRate = BossPresentationTreadnaughtInt(Arg("-etgm-projectile-fps"), 60);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Treadnaught fixture arena is not established: " + problem);
            }
            else if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
            }
            else
            {
                instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
                instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
                instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
                RequestFixtureHealth();
                bossPresentationTreadnaughtPlayer = player;
                bossPresentationTreadnaughtRoom = room;
                bossPresentationTreadnaughtRunning = true;
                bossPresentationTreadnaughtWindowSeconds = Arg("-etgm-projectile-seconds");
                Vector2 center = room.area.UnitCenter;
                bossPresentationTreadnaughtBossPoint = center + new Vector2(0f, 2f);
                Vector2 playerPoint = center + new Vector2(
                    role == "A" ? BossPresentationTreadnaughtStandoff : -BossPresentationTreadnaughtStandoff, -6f);
                player.WarpToPoint(playerPoint, false, true);
                if (!DiscoverBossPresentationTreadnaught(out problem))
                {
                    Log("TREADNAUGHT-DISCOVERY failed: " + problem);
                    BossPresentationTreadnaughtHarnessFailure(problem);
                }
                else
                {
                    Log("TREADNAUGHT-DISCOVERY entry=" + bossPresentationTreadnaughtEntry
                        + " prefab=" + bossPresentationTreadnaughtPrefabName
                        + " guid=" + bossPresentationTreadnaughtEnemyGuid + " scanned=" + bossPresentationTreadnaughtScanned
                        + " matches=" + bossPresentationTreadnaughtMatches);
                    cases = BossPresentationTreadnaughtCaseList();
                    bossPresentationTreadnaughtRepeats = BossPresentationTreadnaughtRepeatCount();
                }
            }
        }
        catch (Exception error)
        {
            if (bossPresentationTreadnaughtProblem == null) bossPresentationTreadnaughtProblem = "checks setup threw: " + error;
            bossPresentationTreadnaughtHarnessFailed = true;
        }
        if (cases == null || bossPresentationTreadnaughtHarnessFailed)
        {
            bossPresentationTreadnaughtRunning = false;
            BossPresentationTreadnaughtFinish();
            yield break;
        }
        try
        {
            for (int caseIndex = 0; caseIndex < cases.Count; caseIndex++)
            {
                bossPresentationTreadnaughtCaseIndex = caseIndex;
                bossPresentationTreadnaughtCaseName = "boss-presentation/" + cases[caseIndex];
                Log("TREADNAUGHT-CASE " + bossPresentationTreadnaughtCaseName + " repeats=" + bossPresentationTreadnaughtRepeats);
                for (int cycle = 1; cycle <= bossPresentationTreadnaughtRepeats; cycle++)
                {
                    yield return BossPresentationTreadnaughtCycle(cycle);
                    if (bossPresentationTreadnaughtHarnessFailed) break;
                }
                if (bossPresentationTreadnaughtHarnessFailed) break;
            }
        }
        finally
        {
            bossPresentationTreadnaughtRunning = false;
            BossPresentationTreadnaughtFinish();
        }
    }

    private void BossPresentationTreadnaughtHarnessFailure(string problem)
    {
        bossPresentationTreadnaughtHarnessFailed = true;
        bossPresentationTreadnaughtStatus = "FAIL_HARNESS";
        bossPresentationTreadnaughtProblem = problem;
    }

    // ---------------------------------------------------------------- per-cycle evaluation
    private void BossPresentationTreadnaughtEvaluateCycle(BossPresentationTreadnaughtCycleState state)
    {
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            bool bound = state.actorSpawned && state.generic != null && state.intro != null
                && state.controller != null && state.death != null && state.turrets.Count >= 4 && state.exhausts.Count >= 1;
            BossPresentationTreadnaughtCheck(state, "objectExists", "family", bound,
                "generic=" + (state.generic != null) + " specific=" + (state.intro != null)
                + " controller=" + (state.controller != null) + " death=" + (state.death != null)
                + " turrets=" + state.turrets.Count + " exhausts=" + state.exhausts.Count, "the original Treadnaught component family is bound and spawned");
            BossPresentationTreadnaughtCheck(state, "objectExists", "guid",
                string.Equals(bossPresentationTreadnaughtEnemyGuid, BossPresentationTreadnaughtGuid, StringComparison.Ordinal),
                bossPresentationTreadnaughtEnemyGuid, BossPresentationTreadnaughtGuid);
            BossPresentationTreadnaughtCheck(state, "objectExists", "arena", instanceArenaIdentityOk && instanceArenaEntrance,
                instanceArenaIdentity + " hash=" + instanceArenaLayoutHash, "the fixture arena is the generated entrance room");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "intro",
                state.introCompleted && state.isBossIntroSeen && state.phasesSeen.Contains(0) && state.phasesSeen.Contains(1)
                && state.phasesSeen.Contains(2) && state.phasesSeen.Contains(3) && state.phasesSeen.Contains(4) && state.phasesSeen.Contains(5),
                "trigger=" + state.triggerExplicit + " phases=" + state.phasesSeen.Count + " unknown=" + state.unknownPhases
                + " completed=" + state.introCompleted + " begin=" + state.introBeginFrame + " end=" + state.introEndFrame,
                "the original GenericIntroDoer walked phases 0..5 and finished");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "hatch-intro",
                state.hatchIntroSeen && state.hatchClosedSeen,
                "hatchIntro=" + state.hatchIntroSeen + " hatchClosed=" + state.hatchClosedSeen
                + " clips=" + state.hatchClips.Count, "hatch_intro then hatch_closed are played by the original intro");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "guy-intro",
                state.guyIntroSeen && state.guyVisibleFrames > 0,
                "guyIntro=" + state.guyIntroSeen + " visibleFrames=" + state.guyVisibleFrames
                + " mainGunDisabled=" + state.mainGunDisabledInIntro + " mainGunEnabledAfter=" + state.mainGunEnabledAfter,
                "the driver (guy) appears and plays the original intro clip");
            bool turretWired = state.turretStates.Count >= 4;
            bool turretMoved = false;
            float travel = 0f;
            int turretSpriteChanges = 0, turretFacingChanges = 0, turretAway = 0, turretAtPlayer = 0, turretOverride = 0;
            for (int i = 0; i < state.turretStates.Count; i++)
            {
                BossPresentationTreadnaughtTurret turret = state.turretStates[i];
                if (turret.controller == null) { turretWired = false; continue; }
                if (turret.rows.Count == 0) continue;
                travel += turret.travel;
                turretSpriteChanges += turret.spriteIdChanges;
                turretFacingChanges += turret.facingChanges;
                turretAway += turret.awayFrames;
                turretAtPlayer += turret.atPlayerFrames;
                turretOverride += turret.overrideFrames;
                // One original Update cycle is the evidence that the prefab's own turret controller is
                // alive: it either published an OverrideAngle (only TankTreaderController.Update does that,
                // decompiled/TankTreaderController.cs:42-63), rotated, or advanced a directional frame.
                if (turret.overrideSeen || turret.travel > 0.5f || turret.spriteIdChanges > 0 || turret.facingChanges > 0)
                    turretMoved = true;
            }
            BossPresentationTreadnaughtCheck(state, "screenVisible", "turrets",
                turretWired && turretMoved,
                "turrets=" + state.turretStates.Count + " travel=" + travel.ToString("F1", CultureInfo.InvariantCulture)
                + " spriteChanges=" + turretSpriteChanges + " facingChanges=" + turretFacingChanges
                + " awayFrames=" + turretAway + " atPlayerFrames=" + turretAtPlayer + " overrideFrames=" + turretOverride,
                "the four original mini turrets are wired and their aim/rotation changes");
            if (state.popObserved)
            {
                BossPresentationTreadnaughtCheck(state, "screenVisible", "pop-hatch",
                    state.hatchOpenSeen && state.popVfxSpawns > 0 && state.flyerSeen,
                    "popFrame=" + state.popFrame + " hatchOpen=" + state.hatchOpenSeen
                    + " popVfx=" + state.popVfxSpawns + " flyer=" + state.flyerSeen + " flyerRows=" + state.flyerRows.Count,
                    "PopHatch ran: hatch_open, its pop VFX and the flying hatch sprite");
            }
            else BossPresentationTreadnaughtUnobserved(state, "screenVisible", "pop-hatch",
                "UNCOVERED(fixture:pop-hatch-not-driven) no main-gun shot/latch happened inside the window; drive="
                + state.drive + " attackBehaviors=" + state.attackBehaviors);
            bool exhaustOk = state.exhausts.Count >= 1;
            int mismatch = 0, independent = 0, withSprite = 0;
            for (int i = 0; i < state.exhausts.Count; i++)
            {
                BossPresentationTreadnaughtExhaust exhaust = state.exhausts[i];
                if (exhaust.independentOfTurretParts) independent++;
                if (exhaust.hasSprite) withSprite++;
                mismatch += exhaust.mismatch;
            }
            BossPresentationTreadnaughtCheck(state, "screenVisible", "exhaust-independent",
                exhaustOk && independent == state.exhausts.Count,
                "systems=" + state.exhausts.Count + " independent=" + independent + " withSprite=" + withSprite
                + " names=" + string.Join(",", state.exhausts.ConvertAll<string>(
                    delegate(BossPresentationTreadnaughtExhaust e) { return e.name; }).ToArray()),
                "the exhaust is its own ParticleSystem group, not a turret child sprite");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "exhaust-timeline",
                state.exhaustIntroRendererOff && state.exhaustCleanupRendererOn && mismatch == 0,
                "introRendererOff=" + state.exhaustIntroRendererOff + " cleanupRendererOn=" + state.exhaustCleanupRendererOn
                + " mismatch=" + mismatch, "the exhaust is switched off in the intro and restored by OnCleanup");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "death",
                state.deathViaHealthHaver && state.actorDestroyedFrame >= 0
                && state.explosionSpawns >= state.configuredExplosions && state.configuredExplosions > 0
                && state.bigExplosionSpawns >= state.configuredBigExplosions && state.configuredBigExplosions > 0
                && state.debrisSpawns >= state.configuredDebris && state.configuredDebris > 0
                && (!state.launcherPresent || (state.launcherCalls > 0 && state.launcherDebrisSpawns > 0)),
                "explosions=" + state.explosionSpawns + "/" + state.configuredExplosions
                + " bigExplosions=" + state.bigExplosionSpawns + "/" + state.configuredBigExplosions
                + " debris=" + state.debrisSpawns + "/" + state.configuredDebris
                + " launcherCalls=" + state.launcherCalls + " launcherDebris=" + state.launcherDebrisSpawns
                + " destroyedFrame=" + state.actorDestroyedFrame,
                "the original death coroutine spawned the configured explosions, big explosions and debris and retired the actor");
            BossPresentationTreadnaughtCheck(state, "peersSync", "authority-sequence",
                state.introCompleted && state.popObserved && state.deathViaHealthHaver && state.actorDestroyedFrame >= 0,
                "intro=" + state.introCompleted + " pop=" + state.popObserved + " death=" + state.deathViaHealthHaver,
                "the authority published the whole intro -> fight -> death sequence");
        }
        else
        {
            BossPresentationTreadnaughtCheck(state, "objectExists", "replica",
                state.replicaSeen && state.replicaOnScreen > 0,
                "seen=" + state.replicaSeen + " samples=" + state.replicaSamples + " onScreen=" + state.replicaOnScreen,
                "the product replica actor exists and is rendered on the client");
            BossPresentationTreadnaughtCheck(state, "objectExists", "replica-parts",
                state.replicaPartsResolved && state.replicaPartCount >= 4 && state.replicaPartsValid,
                "resolved=" + state.replicaPartsResolved + " parts=" + state.replicaPartCount
                + " valid=" + state.replicaPartsValid, "the product's own 0xAD part map is built for this replica");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "client-turrets",
                state.replicaTurretChanges > 0 || state.replicaTurretTravel > 2f,
                "changes=" + state.replicaTurretChanges + " travel=" + state.replicaTurretTravel.ToString("F1", CultureInfo.InvariantCulture),
                "the client's replica turret parts follow the authority aim/rotation");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "client-guy",
                state.replicaGuyChanges > 0,
                "changes=" + state.replicaGuyChanges + " first=" + state.replicaGuyFirstSpriteId + " last=" + state.replicaGuyLastSpriteId,
                "the client's replica driver (guy) sprite follows the authority frames");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "client-hatch",
                state.replicaHatchChanges > 0,
                "changes=" + state.replicaHatchChanges + " first=" + state.replicaHatchFirstSpriteId + " last=" + state.replicaHatchLastSpriteId,
                "the client's replica hatch sprite follows the authority frames (including hatch_open)");
            BossPresentationTreadnaughtCheck(state, "screenVisible", "client-exhaust-observed",
                state.exhausts.Count >= 1,
                "systems=" + state.exhausts.Count + " on=" + state.replicaExhaustOnFrames + " off=" + state.replicaExhaustOffFrames,
                "the client's own replica ParticleSystems were observed (their state is published, not assumed synced)");
            // The private bossDeathShows counter reads back as 0 even on the host, so the product's own
            // witness line ("boss death show started via ...", EtgMultiplayerBossDeath.cs:115-117) is the
            // primary evidence; the counter is kept only as a secondary reading.
            BossPresentationTreadnaughtCheck(state, "peersSync", "replica-death",
                (state.replicaDeathShowStarts > 0 || state.deathShowLogLines > 0)
                && (state.explosionSpawns > 0 || state.bigExplosionSpawns > 0)
                && state.replicaRetired,
                "deathShows=" + state.replicaDeathShowStarts + " deathShowLogLines=" + state.deathShowLogLines
                + " explosions=" + state.explosionSpawns
                + " bigExplosions=" + state.bigExplosionSpawns + " debris=" + state.debrisSpawns
                + " launcherDebris=" + state.launcherDebrisSpawns + " retired=" + state.replicaRetired
                + " deathFrame=" + state.replicaDeathFrame,
                "the client replayed the manual death show (witness log line or counter) and retired the replica");
        }
        float p95 = ProjectileCasePercentile(bossPresentationTreadnaughtFrameDeltas, .95f) * 1000f;
        BossPresentationTreadnaughtCheck(state, "performance", "frames",
            bossPresentationTreadnaughtFrameDeltas.Count >= 100 && !float.IsNaN(p95),
            "frames=" + bossPresentationTreadnaughtFrameDeltas.Count + " p95=" + p95.ToString("F2", CultureInfo.InvariantCulture),
            "the window captured a usable frame series");
        for (int i = 0; i < state.checks.Count; i++)
            if (!Convert.ToBoolean(state.checks[i]["passed"])) state.productFailed = true;
    }

    private void BossPresentationTreadnaughtCheck(BossPresentationTreadnaughtCycleState state, string group,
        string name, bool passed, string observed, string expected)
    {
        if (state.checks.Count >= 256) { state.checkRowsDropped++; return; }
        state.checks.Add(ChancebulonObject("cycle", state.cycle, "group", group, "name", name,
            "passed", passed, "observed", observed ?? "-", "expected", expected ?? "-"));
        if (!passed) Log("TREADNAUGHT-CHECK false cycle=" + state.cycle + " group=" + group + " name=" + name
            + " observed=" + observed);
    }

    private void BossPresentationTreadnaughtUnobserved(BossPresentationTreadnaughtCycleState state, string group,
        string name, string why)
    {
        state.unobserved.Add("cycle=" + state.cycle + " " + group + " | " + name + " | " + why);
        Log("TREADNAUGHT-UNOBSERVED cycle=" + state.cycle + " group=" + group + " name=" + name + " why=" + why);
    }

    // ---------------------------------------------------------------- evidence
    private Dictionary<string, object> BossPresentationTreadnaughtCycleEvidence(BossPresentationTreadnaughtCycleState state)
    {
        List<Dictionary<string, object>> turrets = new List<Dictionary<string, object>>();
        float travel = 0f;
        int spriteChanges = 0, facingChanges = 0, away = 0, atPlayer = 0, overrideFrames = 0;
        for (int i = 0; i < state.turretStates.Count; i++)
        {
            BossPresentationTreadnaughtTurret turret = state.turretStates[i];
            travel += turret.travel;
            spriteChanges += turret.spriteIdChanges;
            facingChanges += turret.facingChanges;
            away += turret.awayFrames;
            atPlayer += turret.atPlayerFrames;
            overrideFrames += turret.overrideFrames;
            turrets.Add(ChancebulonObject("index", turret.index, "aimAwayFrames", turret.awayFrames,
                "aimAtPlayerFrames", turret.atPlayerFrames, "overrideFrames", turret.overrideFrames,
                "angleChanges", turret.angleChanges, "spriteIdChanges", turret.spriteIdChanges,
                "facingChanges", turret.facingChanges, "travel", turret.travel, "rows", turret.rows,
                "rowsDropped", turret.rowsDropped));
        }
        List<Dictionary<string, object>> exhausts = new List<Dictionary<string, object>>();
        for (int i = 0; i < state.exhausts.Count; i++)
        {
            BossPresentationTreadnaughtExhaust exhaust = state.exhausts[i];
            exhausts.Add(ChancebulonObject("index", exhaust.index, "name", exhaust.name, "path", exhaust.path,
                "parent", exhaust.parentName, "independentOfTurretParts", exhaust.independentOfTurretParts,
                "hasSprite", exhaust.hasSprite, "onFrames", exhaust.onFrames, "offFrames", exhaust.offFrames,
                "mismatch", exhaust.mismatch, "maxParticles", exhaust.maxParticles,
                "prefabNames", exhaust.prefabNames, "transitions", exhaust.transitions,
                "transitionsDropped", exhaust.transitionsDropped));
        }
        Dictionary<string, object> entry = ChancebulonObject("trigger", "explicit-TriggerSequence",
            "triggerExplicit", state.triggerExplicit, "triggerFrame", state.triggerFrame, "triggerSeconds", state.triggerSeconds,
            "introBeginFrame", state.introBeginFrame, "introEndFrame", state.introEndFrame,
            "introCompleted", state.introCompleted, "isBossIntroSeen", state.isBossIntroSeen,
            "phases", state.phases, "phasesSeen", state.phasesSeen.Count, "unknownPhases", state.unknownPhases,
            "hatchClips", state.hatchClips, "guyClips", state.guyClips, "guyVisibleFrames", state.guyVisibleFrames,
            "mainGunDisabledInIntro", state.mainGunDisabledInIntro, "mainGunEnabledAfter", state.mainGunEnabledAfter,
            "exhaustIntroRendererOff", state.exhaustIntroRendererOff,
            "exhaustCleanupRendererOn", state.exhaustCleanupRendererOn,
            "hatchIntroSeen", state.hatchIntroSeen, "hatchClosedSeen", state.hatchClosedSeen,
            "hatchOpenSeen", state.hatchOpenSeen, "guyIntroSeen", state.guyIntroSeen,
            "guyInGunSeen", state.guyInGunSeen, "guyFireSeen", state.guyFireSeen);
        Dictionary<string, object> guy = ChancebulonObject("clips", state.guyClips, "visibleFrames", state.guyVisibleFrames,
            "introSeen", state.guyIntroSeen, "inGunSeen", state.guyInGunSeen, "fireSeen", state.guyFireSeen);
        Dictionary<string, object> hatch = ChancebulonObject("clips", state.hatchClips, "introSeen", state.hatchIntroSeen,
            "closedSeen", state.hatchClosedSeen, "openSeen", state.hatchOpenSeen, "popped", state.popObserved,
            "popFrame", state.popFrame, "popVfxSpawns", state.popVfxSpawns, "popVfxRows", state.popVfxRows,
            "flyerSeen", state.flyerSeen, "flyerScanFrames", state.flyerScanFrames, "flyerRows", state.flyerRows);
        Dictionary<string, object> death = ChancebulonObject("viaHealthHaver", state.deathViaHealthHaver,
            "deathFrame", state.deathFrame, "deathSeconds", state.deathShowSeconds,
            "configuredExplosions", state.configuredExplosions, "configuredBigExplosions", state.configuredBigExplosions,
            "configuredDebris", state.configuredDebris, "explosionSpawns", state.explosionSpawns,
            "bigExplosionSpawns", state.bigExplosionSpawns, "debrisSpawns", state.debrisSpawns,
            "launcherPresent", state.launcherPresent, "launcherCalls", state.launcherCalls,
            "launcherDebrisSpawns", state.launcherDebrisSpawns, "otherSpawns", state.otherSpawns,
            "actorDestroyedFrame", state.actorDestroyedFrame, "rows", state.deathRows, "rowsDropped", state.deathRowsDropped);
        Dictionary<string, object> replica = ChancebulonObject("seen", state.replicaSeen,
            "firstFrame", state.replicaFirstFrame, "lastFrame", state.replicaLastFrame,
            "samples", state.replicaSamples, "onScreen", state.replicaOnScreen, "retired", state.replicaRetired,
            "deathShowStarts", state.replicaDeathShowStarts,
            "deathShowLogLines", state.deathShowLogLines, "deathShowLogLast", state.deathShowLogLast,
            "deathFrame", state.replicaDeathFrame,
            "deathExplosions", state.explosionSpawns, "deathBigExplosions", state.bigExplosionSpawns,
            "deathDebris", state.debrisSpawns, "deathLauncherDebris", state.launcherDebrisSpawns,
            "exhaustOnFrames", state.replicaExhaustOnFrames, "exhaustOffFrames", state.replicaExhaustOffFrames,
            "exhaustTransitions", new List<Dictionary<string, object>>(
                state.exhausts.Count > 0 ? state.exhausts[0].transitions : new List<Dictionary<string, object>>()));
        Dictionary<string, object> children = ChancebulonObject("resolved", state.replicaPartsResolved,
            "partCount", state.replicaPartCount, "valid", state.replicaPartsValid,
            "partPaths", state.replicaPartPaths, "angleChanges", state.replicaAngleChanges,
            "spriteIdChanges", state.replicaSpriteIdChanges, "turretChanges", state.replicaTurretChanges,
            "turretTravel", state.replicaTurretTravel, "guyChanges", state.replicaGuyChanges,
            "hatchChanges", state.replicaHatchChanges, "otherChanges", state.replicaOtherChanges,
            "hatchFirstSpriteId", state.replicaHatchFirstSpriteId, "hatchLastSpriteId", state.replicaHatchLastSpriteId,
            "guyFirstSpriteId", state.replicaGuyFirstSpriteId, "guyLastSpriteId", state.replicaGuyLastSpriteId,
            "poseRows", state.replicaPoseRows, "poseRowsDropped", state.replicaPoseRowsDropped);
        List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
        bool allPassed = true;
        for (int g = 0; g < bossPresentationTreadnaughtGroupsOrder.Count; g++)
        {
            string group = bossPresentationTreadnaughtGroupsOrder[g];
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            bool passed = true;
            for (int i = 0; i < state.checks.Count; i++)
            {
                Dictionary<string, object> row = state.checks[i];
                if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                rows.Add(row);
                if (!Convert.ToBoolean(row["passed"])) passed = false;
            }
            bool blocked = false;
            for (int i = 0; i < state.unobserved.Count; i++)
                if (state.unobserved[i].IndexOf(" " + group + " |", StringComparison.Ordinal) >= 0) blocked = true;
            if (rows.Count == 0) passed = false;
            if (blocked) passed = false;
            if (!passed) allPassed = false;
            groups.Add(ChancebulonObject("group", group, "passed", passed, "checks", rows, "unobserved", blocked));
        }
        bool cyclePassed = allPassed && state.unobserved.Count == 0 && !state.productFailed;
        return ChancebulonObject("cycle", state.cycle, "case", bossPresentationTreadnaughtCaseName, "role", role,
            "passed", cyclePassed, "drive", state.drive, "pumpedType", state.pumpedType,
            "pumpedUpdates", state.pumpedUpdates, "attackBehaviors", state.attackBehaviors,
            "entry", entry, "turrets", turrets, "turretTravel", travel, "turretSpriteIdChanges", spriteChanges,
            "turretFacingChanges", facingChanges, "turretAwayFrames", away, "turretAtPlayerFrames", atPlayer,
            "turretOverrideFrames", overrideFrames, "exhaustSource", state.exhaustSource,
            "guy", guy, "hatch", hatch, "exhausts", exhausts,
            "death", death, "replica", replica, "children", children,
            "checks", state.checks, "conclusions", groups, "checkRowsDropped", state.checkRowsDropped,
            "unobservedItems", state.unobserved, "productFailed", state.productFailed);
    }

    private void BossPresentationTreadnaughtFinish()
    {
        bossPresentationTreadnaughtWitnessArmed = false;
        bool anyUnobserved = false, anyProductFailed = false;
        for (int i = 0; i < bossPresentationTreadnaughtCycles.Count; i++)
        {
            Dictionary<string, object> cycle = bossPresentationTreadnaughtCycles[i];
            List<string> items = (List<string>)cycle["unobservedItems"];
            if (items.Count > 0) anyUnobserved = true;
            if (Convert.ToBoolean(cycle["productFailed"])) anyProductFailed = true;
        }
        // #88: an empty list is never a silent pass. A launch that produced no cycle at all is an
        // explicit INVALID(fixture:empty-list), independent of who failed.
        if (bossPresentationTreadnaughtCycles.Count == 0)
        {
            bossPresentationTreadnaughtStatus = "INVALID";
            bossPresentationTreadnaughtProblem = "INVALID(fixture:empty-list) the launch produced zero case cycles"
                + (string.IsNullOrEmpty(bossPresentationTreadnaughtProblem) ? "" : "; " + bossPresentationTreadnaughtProblem);
        }
        else if (bossPresentationTreadnaughtHarnessFailed) bossPresentationTreadnaughtStatus = "FAIL_HARNESS";
        else if (anyUnobserved) bossPresentationTreadnaughtStatus = "INCOMPLETE";
        else if (anyProductFailed) bossPresentationTreadnaughtStatus = "FAIL_PRODUCT";
        else bossPresentationTreadnaughtStatus = "PASS";
        WriteBossPresentationTreadnaughtEvidence();
    }

    private void WriteBossPresentationTreadnaughtEvidence()
    {
        if (bossPresentationTreadnaughtWriting) return;
        bossPresentationTreadnaughtWriting = true;
        try
        {
            float p50 = ProjectileCasePercentile(bossPresentationTreadnaughtFrameDeltas, .5f) * 1000f;
            float p95 = ProjectileCasePercentile(bossPresentationTreadnaughtFrameDeltas, .95f) * 1000f;
            float p99 = ProjectileCasePercentile(bossPresentationTreadnaughtFrameDeltas, .99f) * 1000f;
            float maximum = 0f;
            int over50 = 0, over100 = 0;
            for (int i = 0; i < bossPresentationTreadnaughtFrameDeltas.Count; i++)
            {
                float ms = bossPresentationTreadnaughtFrameDeltas[i] * 1000f;
                if (ms > maximum) maximum = ms;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
            }
            Dictionary<string, object> deathShowWitness = ChancebulonObject(
                "logTotal", bossPresentationTreadnaughtDeathShowLogTotal,
                "logLast", bossPresentationTreadnaughtDeathShowLogLastLine,
                "logLines", new List<string>(bossPresentationTreadnaughtDeathShowLogLines),
                "counterReading", Field<long>("bossDeathShows"),
                "witnessNote", "primary witness is the product log line 'boss death show started via ...' right after bossDeathShows++ (src/EtgMultiplayerBossDeath.cs:115-117); the private counter reads back as 0 even on the host");
            Dictionary<string, object> binding = ChancebulonObject("enemyGuid", bossPresentationTreadnaughtEnemyGuid,
                "entry", bossPresentationTreadnaughtEntry, "prefab", bossPresentationTreadnaughtPrefabName,
                "discovery", bossPresentationTreadnaughtDiscoverySource,
                "guidMatchesProduct", string.Equals(bossPresentationTreadnaughtEnemyGuid, BossPresentationTreadnaughtGuid, StringComparison.Ordinal),
                "scanned", bossPresentationTreadnaughtScanned, "matches", bossPresentationTreadnaughtMatches,
                "databaseCount", bossPresentationTreadnaughtDatabaseCount,
                "guidInDatabase", bossPresentationTreadnaughtGuidInDatabase,
                "floorIndex", bossPresentationTreadnaughtFloorIndex,
                "floorTileset", bossPresentationTreadnaughtFloorTileset,
                "resourcesScanned", bossPresentationTreadnaughtResourcesScanned,
                "resourcesMatches", bossPresentationTreadnaughtResourcesMatches,
                "candidatesWithoutTurrets", bossPresentationTreadnaughtCandidatesWithoutTurrets,
                "candidatesWithoutExhaust", bossPresentationTreadnaughtCandidatesWithoutExhaust,
                "candidatesWithoutGuyOrHatch", bossPresentationTreadnaughtCandidatesWithoutGuyOrHatch,
                "scanRowsDropped", bossPresentationTreadnaughtRejectRowsDropped,
                "rejectNoPrefab", bossPresentationTreadnaughtRejectNoPrefab,
                "rejectNoIntro", bossPresentationTreadnaughtRejectNoIntro,
                "rejectNoSpecific", bossPresentationTreadnaughtRejectNoSpecific,
                "rejectNoController", bossPresentationTreadnaughtRejectNoController,
                "rejectNoDeath", bossPresentationTreadnaughtRejectNoDeath,
                "rejectNoTurrets", bossPresentationTreadnaughtRejectNoTurrets,
                "rejectNoExhaust", bossPresentationTreadnaughtRejectNoExhaust,
                "rejectNoHealth", bossPresentationTreadnaughtRejectNoHealth,
                "rejectNotBoss", bossPresentationTreadnaughtRejectNotBoss,
                "rejectDuplicate", bossPresentationTreadnaughtRejectDuplicate,
                "scan", bossPresentationTreadnaughtScan);
            List<string> uncovered = new List<string>(bossPresentationTreadnaughtUncovered);
            for (int c = 0; c < bossPresentationTreadnaughtCycles.Count; c++)
            {
                List<string> cycleUnobserved = (List<string>)bossPresentationTreadnaughtCycles[c]["unobservedItems"];
                for (int i = 0; i < cycleUnobserved.Count; i++)
                    if (cycleUnobserved[i].IndexOf("fixture:pop-hatch-not-driven", StringComparison.Ordinal) >= 0
                        && !uncovered.Contains("UNCOVERED(fixture:pop-hatch-not-driven)"))
                        uncovered.Add("UNCOVERED(fixture:pop-hatch-not-driven): the driven/pumped fight window never "
                            + "produced the main-gun shot that latches guy_in_gun, so PopHatchCR was never reached; "
                            + "recorded per cycle in unobservedItems and never counted as a pass");
            }
            uncovered.Add("UNCOVERED(product-gap:client-boss-intro-gull-only): the full client-side intro show (card, input lock, camera, intro-only sub-object replay) is only replayed for Gatling Gull (src/EtgMultiplayerBosses.cs:193-236/:588/:791); the Treadnaught client only receives the 0x70 phase and the 0xAD frames");
            uncovered.Add("UNCOVERED(product-gap:treadnaught-exhaust-client): the 0xAD channel only carries tk2d child sprites (src/EtgMultiplayerBossChildren.cs:216-241, src/EtgMultiplayerBossChildrenWire.cs:31-33); the exhaust is an independent ParticleSystem group (decompiled/TankTreaderController.cs:25/:34/:66-89) with no particle channel to the client");
            uncovered.Add("UNCOVERED(product-gap:treadnaught-pophatch-flyer-client): hatch_open sprite frames are mirrored through spriteId, but PopHatchCR's flying hatch clone and hatchPopVfx have no channel (decompiled/TankTreaderController.cs:107-122; VFXPool.cs:61-64; VFXComplex.cs:60-80/:198)");
            uncovered.Add("UNCOVERED(out-of-scope:issue60-resident-bullets): the resident huge-bullet / semicircle / double-ring attacks belong to #60 and are not judged here");
            uncovered.Add("UNCOVERED(out-of-scope:lighting-audio): boss-specific lighting/screen shake and audio events are outside this fixture (four authored-audio callsites are not a global capture)");
            List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            for (int g = 0; g < bossPresentationTreadnaughtGroupsOrder.Count; g++)
            {
                string group = bossPresentationTreadnaughtGroupsOrder[g];
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                bool passed = true;
                for (int c = 0; c < bossPresentationTreadnaughtCycles.Count; c++)
                {
                    List<Dictionary<string, object>> cycleChecks = (List<Dictionary<string, object>>)bossPresentationTreadnaughtCycles[c]["checks"];
                    for (int i = 0; i < cycleChecks.Count; i++)
                    {
                        Dictionary<string, object> row = cycleChecks[i];
                        checks.Add(row);
                        if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                        rows.Add(row);
                        if (!Convert.ToBoolean(row["passed"])) passed = false;
                    }
                }
                bool blocked = false;
                for (int c = 0; c < bossPresentationTreadnaughtCycles.Count; c++)
                {
                    List<string> items = (List<string>)bossPresentationTreadnaughtCycles[c]["unobservedItems"];
                    for (int i = 0; i < items.Count; i++)
                        if (items[i].IndexOf(" " + group + " |", StringComparison.Ordinal) >= 0) blocked = true;
                }
                if (rows.Count == 0) passed = false;
                if (blocked) passed = false;
                groups.Add(ChancebulonObject("group", group, "passed", passed, "checks", rows, "unobserved", blocked));
            }
            List<string> unobservedAll = new List<string>();
            for (int c = 0; c < bossPresentationTreadnaughtCycles.Count; c++)
            {
                List<string> items = (List<string>)bossPresentationTreadnaughtCycles[c]["unobservedItems"];
                for (int i = 0; i < items.Count; i++) unobservedAll.Add(items[i]);
            }
            bool harness = bossPresentationTreadnaughtHarnessFailed || string.Equals(bossPresentationTreadnaughtStatus, "FAIL_HARNESS", StringComparison.Ordinal);
            bool passedOverall = string.Equals(bossPresentationTreadnaughtStatus, "PASS", StringComparison.Ordinal) && !harness;
            Dictionary<string, object> performance = ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99,
                "maximumMs", maximum, "framesOver50", over50, "framesOver100", over100,
                "frames", bossPresentationTreadnaughtFrameDeltas.Count, "framesDropped", bossPresentationTreadnaughtFrameDeltasDropped);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BossPresentationTreadnaughtIssue,
                "case", BossPresentationTreadnaughtCaseId, "instanceId", BossPresentationTreadnaughtInstanceId,
                "role", role, "measurement", Arg("-etgm-projectile-observation"),
                "windowSeconds", bossPresentationTreadnaughtWindowSeconds,
                "repeats", bossPresentationTreadnaughtRepeats,
                "validated", true, "passed", passedOverall, "harnessFailed", harness,
                "cycleWrites", bossPresentationTreadnaughtCycles.Count, "cycleReads", -1,
                "fieldWrites", 0, "fieldReads", -1,
                "cycleCountDefinition", "cycleWrites = cycle objects serialized into this receipt; cycleReads = entries in the persisted cycles[] list after parsing the written file back",
                "fieldReadsDefinition", "fieldWrites = top-level receipt fields at write time; fieldReads = top-level fields parsed back from the persisted file",
                "status", bossPresentationTreadnaughtStatus, "problem", bossPresentationTreadnaughtProblem,
                "binding", binding, "deathShowWitness", deathShowWitness, "cycles", bossPresentationTreadnaughtCycles,
                "checks", checks, "conclusions", groups, "performance", performance,
                "unobservedItems", unobservedAll,
                "uncoveredItems", uncovered,
                "productGapCandidates", new List<string> { "product-gap:treadnaught-exhaust-client", "product-gap:treadnaught-pophatch-flyer-client" },
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash,
                "fixtureHealth", InstanceFixtureHealth, "fixtureHealthEntry", "RequestFixtureHealth",
                "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "Fixture-only observation of the original Treadnaught presentation: no prefab/asset change, no collision/damage/VFX removal, no synthetic bullet or child object, no formal plugin deployment. Client-side exhaust, flying hatch/pop VFX and the full client intro show are published as UNCOVERED product gaps, never folded into a pass.");
            string receiptPath = Path.Combine(output, "projectile-instance.json");
            int fieldWrites = evidence.Count;
            evidence["fieldWrites"] = fieldWrites;
            BossPresentationTreadnaughtWriteReceipt(receiptPath, evidence);
            int cycleReads, fieldReads;
            BossPresentationTreadnaughtReadReceipt(receiptPath, out cycleReads, out fieldReads);
            evidence["cycleReads"] = cycleReads;
            evidence["fieldReads"] = fieldReads;
            bool roundTrip = cycleReads == bossPresentationTreadnaughtCycles.Count
                && fieldReads == fieldWrites
                && !(bossPresentationTreadnaughtCycles.Count > 0 && cycleReads == 0);
            if (!roundTrip)
            {
                evidence["status"] = "INVALID";
                evidence["passed"] = false;
                evidence["issueClosureEligible"] = false;
                evidence["problem"] = "INVALID(fixture:receipt-roundtrip:wrote=" + bossPresentationTreadnaughtCycles.Count
                    + ",read=" + cycleReads + " fieldsWrote=" + fieldWrites + ",fieldsRead=" + fieldReads + ")";
            }
            BossPresentationTreadnaughtWriteReceipt(receiptPath, evidence);
            int verifyCycles, verifyFields;
            BossPresentationTreadnaughtReadReceipt(receiptPath, out verifyCycles, out verifyFields);
            if (verifyCycles != cycleReads || verifyFields != fieldReads)
                throw new InvalidDataException("Treadnaught receipt round-trip is not stable: cycles " + cycleReads
                    + "/" + verifyCycles + " fields " + fieldReads + "/" + verifyFields);
            Log("TREADNAUGHT-PRESENTATION evidence role=" + role + " status=" + bossPresentationTreadnaughtStatus
                + " passed=" + passedOverall + " cycles=" + bossPresentationTreadnaughtCycles.Count);
        }
        catch (Exception error)
        {
            Log("TREADNAUGHT-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            bossPresentationTreadnaughtWriting = false;
        }
    }

    // #88: receipts are written by the managed FullSerializer, never by UnityEngine.JsonUtility (which
    // drops List<T> in both directions). The round-trip gate is structural and same-source on both sides:
    // cycleWrites = cycle objects serialized from memory; cycleReads = entries of the persisted cycles[]
    // list after fsJsonParser re-parses the written file; fieldWrites/fieldReads = top-level field count
    // before the write vs after the parse. No text/key-occurrence counting is used anywhere.
    private static void BossPresentationTreadnaughtWriteReceipt(string path, Dictionary<string, object> evidence)
    {
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Treadnaught presentation evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(path, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static void BossPresentationTreadnaughtReadReceipt(string path, out int cycleCount, out int fieldCount)
    {
        cycleCount = -1;
        fieldCount = -1;
        fsData root = fsJsonParser.Parse(File.ReadAllText(path));
        if (root == null || !root.IsDictionary) return;
        fieldCount = root.AsDictionary.Count;
        fsData cycles;
        if (!root.AsDictionary.TryGetValue("cycles", out cycles) || cycles == null || !cycles.IsList) return;
        cycleCount = cycles.AsList.Count;
    }
}
