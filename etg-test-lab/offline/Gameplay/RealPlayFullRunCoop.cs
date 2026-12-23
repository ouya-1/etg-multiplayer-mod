using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private sealed class FullRunRescueEvidence
    {
        internal string id, scene, status = "PENDING", detail = "awaiting natural combat downing";
        internal int world, target, rescuer, death, downBosses;
        internal float progress;
        internal bool clearBeforeRescue, committed, recovered, bossHit;
    }
    private sealed class FullRunShareEvidence
    {
        internal string id, status = "PENDING", detail = "awaiting private pedestal";
        internal int world, net, item, sender, recipient;
        internal bool shared, claimed, retired, senderUnchanged;
    }
    private readonly List<FullRunRescueEvidence> fullRunRescues = new List<FullRunRescueEvidence>();
    private readonly List<FullRunShareEvidence> fullRunShares = new List<FullRunShareEvidence>();
    private readonly HashSet<string> fullRunCoopRooms = new HashSet<string>();
    private bool fullRunCoopActive, fullRunCoopAllowFire, fullRunShareInput;
    private int fullRunShareFrame, fullRunCoopBossHits;
    private HealthHaver fullRunRescueShield;
    private string fullRunRescueShieldCase;
    private readonly Dictionary<string, int> fullRunShareObservations = new Dictionary<string, int>();
    private static readonly string[] FullRunRescueCases = {
        "f1-host-postboss", "f2-host-incombat", "f2-client-incombat", "f3-client-postboss" };
    private static readonly string[] FullRunShareCases = { "f1-host-to-client", "f1-client-to-host" };

    private static Guid FullRunParticipant(int slot)
    {
        return new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("D12", CultureInfo.InvariantCulture));
    }
    private static string FullRunRescueScene(string id)
    {
        return id == "f1-host-postboss" ? "tt_castle" : id == "f3-client-postboss" ? "tt_mines" : "tt5";
    }
    private bool FullRunCoopRoomPending(RoomHandler room)
    {
        return FullRunRouteName == "Mainline" && roles.Length == 2 && fullRunStage != null && room != null
            && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
            && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS
            && (fullRunStage.scene == "tt_castle" || fullRunStage.scene == "tt5" || fullRunStage.scene == "tt_mines")
            && !fullRunCoopRooms.Contains(fullRunStage.scene);
    }
    private bool HoldFullRunCoopFire()
    {
        return fullRunCoopActive ? !fullRunCoopAllowFire
            : combatPlayer != null && FullRunCoopRoomPending(combatPlayer.CurrentRoom);
    }
    private void RequireFullRunCoop(bool value, string message)
    {
        if (!value) Check(false, message);
    }
    private object FullRunLife(int slot)
    {
        object life = Field<IDictionary>("coopLives")[slot];
        RequireFullRunCoop(life != null && Member<Guid>(life, "identity") == FullRunParticipant(slot),
            "FULLRUN rescue participant identity slot=" + slot);
        return life;
    }
    private Vector2 FullRunExposureGoal(RoomHandler room)
    {
        AIActor nearest = null;
        Vector2 here = combatPlayer.CenterPosition;
        foreach (AIActor actor in CombatEnemies(room))
        {
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss
                || actor.healthHaver.IsDead || actor.specRigidbody == null) continue;
            if (nearest == null || Vector2.Distance(here, actor.specRigidbody.UnitCenter)
                < Vector2.Distance(here, nearest.specRigidbody.UnitCenter)) nearest = actor;
        }
        return CombatRoomGoal(room, nearest != null ? nearest.specRigidbody.UnitCenter : room.area.UnitCenter);
    }
    private void PrepareFullRunDowning(int slot, int target, string id)
    {
        if (slot != target) return;
        HealthHaver health = combatPlayer.healthHaver;
        float before = health.GetCurrentHealth(), armor = health.Armor;
        RequireFullRunCoop(!health.IsDead && !float.IsNaN(before) && !float.IsInfinity(before) && before >= 0f,
            "FULLRUN downing preparation requires a living player");
        // User-authorized preparation only. The boss must still cause the actual downing.
        if (before > 1f) health.ForceSetCurrentHealth(1f);
        Check(health.GetCurrentHealth() == Math.Min(before, 1f) && health.Armor == armor && !health.IsDead,
            "FULLRUN downing preparation only lowers designated player to at most one health");
        Log("FULLRUN-COOP preparation case=" + id + " slot=" + slot + " hpBefore=" + before
            + " hpAfter=" + health.GetCurrentHealth() + " armor=" + armor);
    }
    private void RestoreFullRunRescuedHealth(int slot, FullRunRescueEvidence row)
    {
        if (slot != row.target) return;
        HealthHaver health = combatPlayer.healthHaver;
        float before = health.GetCurrentHealth(), armor = health.Armor;
        RequireFullRunCoop(row.committed && row.recovered && row.death > 0
            && !Field<bool>("localDowned") && Field<byte>("localLifePhase") == 0
            && !health.IsDead && !health.PreventAllDamage && !combatPlayer.IsInputOverridden
            && before > 0f && !float.IsInfinity(before),
            "FULLRUN health restoration requires completed native rescue and recovered controls");
        // User-authorized test preparation, after native revival has already been verified.
        health.ForceSetCurrentHealth(100f);
        Check(health.GetCurrentHealth() == 100f && health.Armor == armor
            && !health.IsDead && !health.PreventAllDamage,
            "FULLRUN rescued target restored to 100 health without armor or damage changes");
        Log("FULLRUN-COOP restored-health case=" + row.id + " slot=" + slot
            + " world=" + row.world + " death=" + row.death + " hpBefore=" + before
            + " hpAfter=" + health.GetCurrentHealth() + " armor=" + armor);
    }
    private void BeginFullRunRescueShield(int slot, int rescuer, string id)
    {
        if (slot != rescuer) return;
        HealthHaver health = combatPlayer.healthHaver;
        RequireFullRunCoop(fullRunRescueShield == null && !health.IsDead
            && !Field<bool>("localDowned") && !health.PreventAllDamage && health.GetCurrentHealth() > 0f,
            "FULLRUN temporary shield requires a living unprotected rescuer");
        // Retain the exact native health component so cleanup also handles player replacement.
        fullRunRescueShield = health;
        fullRunRescueShieldCase = id;
        health.PreventAllDamage = true;
        Log("FULLRUN-COOP rescue-shield enabled case=" + id + " slot=" + slot
            + " hp=" + health.GetCurrentHealth() + " armor=" + health.Armor);
    }
    private void EndFullRunRescueShield(string reason)
    {
        HealthHaver health = fullRunRescueShield;
        if (health == null) { fullRunRescueShield = null; return; }
        health.PreventAllDamage = false;
        fullRunRescueShield = null;
        Log("FULLRUN-COOP rescue-shield disabled case=" + fullRunRescueShieldCase
            + " reason=" + reason + " hp=" + health.GetCurrentHealth() + " armor=" + health.Armor);
    }
    private int FullRunLiveBosses(RoomHandler room)
    {
        List<AIActor> actors = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (actors == null) return 0;
        HashSet<AIActor> seen = new HashSet<AIActor>();
        int count = 0;
        // IsGone describes attack availability, not death (for example Meduzi's submerged phase).
        foreach (AIActor actor in actors)
        {
            if (actor == null || actor.ParentRoom != room || !seen.Add(actor) || actor.healthHaver == null
                || !actor.healthHaver.IsBoss || actor.healthHaver.IsDead || actor.CompanionOwner != null
                || actor.GetComponent<CompanionController>() != null) continue;
            float health = actor.healthHaver.GetCurrentHealth();
            if (health > 0f && !float.IsInfinity(health)) count++;
        }
        return count;
    }
    private void CheckFullRunCoopWorld(DungeonData data, RoomHandler room, int world)
    {
        GameManager gm = GameManager.Instance;
        RequireFullRunCoop(gm != null && gm.Dungeon != null && ReferenceEquals(gm.Dungeon.data, data) && !gm.IsLoadingLevel
            && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == world
            && combatPlayer == gm.PrimaryPlayer && combatPlayer.CurrentRoom == room
            && FullRunPositionInRoom(combatPlayer, data, room) && !Field<bool>("settlementPending")
            && !Field<bool>("settlementFinalized"), "FULLRUN rescue stays in original native boss room and world");
    }
    private void StopFullRunCoopInput()
    {
        CombatTrigger(false);
        if (combatPlayer != null) { combatPlayer.usingForcedInput = true; combatPlayer.forcedInput = Vector2.zero; }
        if (fullRunActions != null && fullRunBindings.ContainsKey(fullRunActions.InteractAction))
            fullRunBindings[fullRunActions.InteractAction].value = 0f;
    }
    private static bool FullRunRescuePassed(FullRunRescueEvidence row)
    {
        bool post = row.id == "f1-host-postboss" || row.id == "f3-client-postboss";
        return Array.IndexOf(FullRunRescueCases, row.id) >= 0 && row.scene == FullRunRescueScene(row.id)
            && row.world > 0 && row.target == (row.id == "f1-host-postboss" || row.id == "f2-host-incombat" ? 0 : 1)
            && row.rescuer == 1 - row.target && row.death > 0 && row.downBosses > 0
            && !float.IsNaN(row.progress) && !float.IsInfinity(row.progress) && row.progress > 0f
            && row.committed && row.recovered && (post ? row.clearBeforeRescue : !row.clearBeforeRescue && row.bossHit);
    }
    private static bool FullRunSharePassed(FullRunShareEvidence row)
    {
        return Array.IndexOf(FullRunShareCases, row.id) >= 0 && row.world == 1 && row.net > 0 && row.item >= 0
            && row.sender == (row.id == "f1-host-to-client" ? 0 : 1) && row.recipient == 1 - row.sender
            && row.shared && row.claimed && row.retired && row.senderUnchanged;
    }
    private void WriteFullRunCoop()
    {
        List<string> rows = new List<string> {
            "role\tcase\tworld\tscene\ttarget\trescuer\tdeath\tprogress\tdownBosses\tclearBeforeRescue\tcommitted\trecovered\tbossHit\tstatus\tdetail" };
        foreach (FullRunRescueEvidence r in fullRunRescues)
            rows.Add(role + "\t" + r.id + "\t" + r.world + "\t" + r.scene + "\t" + r.target + "\t" + r.rescuer
                + "\t" + r.death + "\t" + r.progress.ToString("R", CultureInfo.InvariantCulture) + "\t" + r.downBosses
                + "\t" + r.clearBeforeRescue + "\t" + r.committed + "\t" + r.recovered + "\t" + r.bossHit
                + "\t" + r.status + "\t" + FullRunEvidenceCell(r.detail));
        File.WriteAllLines(Path.Combine(output, "coop-rescue.tsv"), rows.ToArray());
        rows = new List<string> { "role\tcase\tworld\tnet\titem\tsender\trecipient\tshared\tclaimed\tretired\tsenderUnchanged\tstatus\tdetail" };
        foreach (FullRunShareEvidence r in fullRunShares)
            rows.Add(role + "\t" + r.id + "\t" + r.world + "\t" + r.net + "\t" + r.item + "\t" + r.sender + "\t" + r.recipient
                + "\t" + r.shared + "\t" + r.claimed + "\t" + r.retired + "\t" + r.senderUnchanged
                + "\t" + r.status + "\t" + FullRunEvidenceCell(r.detail));
        File.WriteAllLines(Path.Combine(output, "coop-sharing.tsv"), rows.ToArray());
    }
    private bool FinishFullRunCoop(out bool complete)
    {
        EndFullRunRescueShield("finish");
        StopFullRunCoopInput(); fullRunShareInput = false;
        bool passed = true;
        HashSet<string> seen = new HashSet<string>();
        foreach (FullRunRescueEvidence r in fullRunRescues)
        {
            if (!seen.Add(r.id) || r.status == "PENDING" || (r.status == "PASS" && !FullRunRescuePassed(r)))
            { r.status = "FAIL"; r.detail = "incomplete or invalid rescue evidence"; }
            passed &= r.status == "PASS" || r.status == "UNCOVERED";
        }
        foreach (string id in FullRunRescueCases)
            if (!seen.Contains(id)) fullRunRescues.Add(new FullRunRescueEvidence {
                id = id, scene = FullRunRescueScene(id), status = "UNCOVERED",
                detail = FullRunRouteName == "Mainline" ? "two-peer boss scenario not reached"
                    : "scripted downing is Mainline-only; preserve the native route conditions" });
        seen.Clear();
        foreach (FullRunShareEvidence r in fullRunShares)
        {
            if (!seen.Add(r.id) || r.status == "PENDING" || (r.status == "PASS" && !FullRunSharePassed(r)))
            { r.status = "FAIL"; r.detail = "incomplete or invalid sharing evidence"; }
            passed &= r.status == "PASS" || r.status == "UNCOVERED";
        }
        foreach (string id in FullRunShareCases)
            if (!seen.Contains(id)) fullRunShares.Add(new FullRunShareEvidence {
                id = id, status = "UNCOVERED", detail = "two-peer natural floor-one pedestal not reached" });
        complete = passed;
        foreach (FullRunRescueEvidence r in fullRunRescues) complete &= r.status == "PASS";
        foreach (FullRunShareEvidence r in fullRunShares) complete &= r.status == "PASS";
        WriteFullRunCoop();
        return passed;
    }
    private IEnumerator RunFullRunCoopRoom(RoomHandler room, int world)
    {
        fullRunCoopActive = true; fullRunCoopAllowFire = false;
        StopFullRunCoopInput();
        try
        {
            yield return Barrier("coop-enter-w" + world);
            if (fullRunStage.scene == "tt_castle") yield return RunFullRunRescue(room, world, "f1-host-postboss", 0, true);
            else if (fullRunStage.scene == "tt_mines") yield return RunFullRunRescue(room, world, "f3-client-postboss", 1, true);
            else
            {
                yield return RunFullRunRescue(room, world, "f2-host-incombat", 0, false);
                yield return RunFullRunRescue(room, world, "f2-client-incombat", 1, false);
            }
            fullRunCoopRooms.Add(fullRunStage.scene);
        }
        finally
        {
            EndFullRunRescueShield("room-finally");
            StopFullRunCoopInput(); fullRunCoopActive = false; fullRunCoopAllowFire = false;
        }
    }
    private IEnumerator RunFullRunRescue(RoomHandler room, int world, string id, int target, bool postBoss)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int slot = role == "A" ? 0 : Field<byte>("mySlot"), rescuer = 1 - target;
        FullRunRescueEvidence row = new FullRunRescueEvidence {
            id = id, scene = fullRunStage.scene, world = world, target = target, rescuer = rescuer };
        fullRunRescues.Add(row); WriteFullRunCoop();
        fullRunCoopAllowFire = false; StopFullRunCoopInput();
        int before = Member<int>(FullRunLife(target), "deaths");
        int rescuerDeaths = Member<int>(FullRunLife(rescuer), "deaths");
        CheckFullRunCoopWorld(data, room, world);
        RequireFullRunCoop(FullRunLiveBosses(room) > 0, "FULLRUN preparation requires live native boss");
        foreach (AIActor actor in room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
        {
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
            var policies = actor.behaviorSpeculator == null ? null : actor.behaviorSpeculator.TargetBehaviors;
            Log("FULLRUN-COOP target-policy boss=" + actor.name + " count=" + (policies == null ? -1 : policies.Count));
            if (policies != null)
                foreach (var policy in policies)
                {
                    TargetPlayerBehavior playerPolicy = policy as TargetPlayerBehavior;
                    Log("FULLRUN-COOP target-policy type=" + (policy == null ? "null" : policy.GetType().Name)
                        + " permanence=" + (playerPolicy == null ? "unknown" : playerPolicy.ObjectPermanence.ToString()));
                }
        }
        PrepareFullRunDowning(slot, target, id);
        float hpBefore = combatPlayer.healthHaver.GetCurrentHealth();
        float until = Time.realtimeSinceStartup + 420f, traceAt = 0f;
        float exposureGoalAt = 0f;
        Vector2 exposureGoal = combatPlayer.CenterPosition;
        // After preparation, only native combat damage can down the designated player.
        while (!Member<bool>(FullRunLife(target), "downed"))
        {
            CheckFullRunCoopWorld(data, room, world);
            RequireFullRunCoop(FullRunLiveBosses(room) > 0, "FULLRUN boss stays alive until planned downing " + id);
            RequireFullRunCoop(!Member<bool>(FullRunLife(rescuer), "downed")
                && Member<int>(FullRunLife(rescuer), "deaths") == rescuerDeaths, "FULLRUN designated rescuer stays alive");
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Natural boss damage did not down target " + id);
            if (slot == target)
            {
                StopFullRunCoopInput();
                if (!Field<bool>("localDowned"))
                {
                    RequireFullRunCoop(!combatPlayer.healthHaver.PreventAllDamage, "FULLRUN natural exposure has native damage enabled");
                    if (Time.realtimeSinceStartup >= exposureGoalAt)
                    {
                        exposureGoalAt = Time.realtimeSinceStartup + .5f;
                        exposureGoal = FullRunExposureGoal(room);
                    }
                    CombatMoveTo(exposureGoal);
                }
            }
            else CombatTick("coop-exposure-survivor", room.area.UnitCenter);
            if (Time.realtimeSinceStartup >= traceAt)
            {
                traceAt = Time.realtimeSinceStartup + 2f;
                Log("FULLRUN-COOP exposure case=" + id + " hp=" + combatPlayer.healthHaver.GetCurrentHealth()
                    + " targetDeath=" + Member<int>(FullRunLife(target), "deaths") + " enemyShots=" + combatEnemyShots);
            }
            yield return null;
        }
        row.death = Member<int>(FullRunLife(target), "deaths");
        row.downBosses = FullRunLiveBosses(room);
        Check(row.death == before + 1 && row.downBosses > 0, "FULLRUN exactly one natural boss downing " + id);
        if (slot == target) Check(Field<bool>("localDowned") && hpBefore > combatPlayer.healthHaver.GetCurrentHealth(),
            "FULLRUN local target actually lost health and entered downed state");
        StopFullRunCoopInput();
        CaptureProbeScreenshot(Path.Combine(output, id + "-down.png"));
        row.detail = "natural downing observed"; WriteFullRunCoop();
        yield return Barrier(id + "-down");
        if (postBoss)
        {
            fullRunCoopAllowFire = slot == rescuer;
            until = Time.realtimeSinceStartup + 240f;
            float clearSince = -1f;
            while (true)
            {
                CheckFullRunCoopWorld(data, room, world);
                RequireFullRunCoop(Member<bool>(FullRunLife(target), "downed")
                    && Member<int>(FullRunLife(target), "deaths") == row.death, "FULLRUN target remains down until native clear");
                if (slot == rescuer) CombatTick("coop-survivor-finishes-boss", room.area.UnitCenter);
                else StopFullRunCoopInput();
                bool clear = CombatEnemies(room).Count == 0 && !room.IsSealed && !GameManager.IsBossIntro
                    && (slot == target || !combatPlayer.IsInputOverridden);
                if (!clear) clearSince = -1f;
                else if (clearSince < 0f) clearSince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - clearSince >= 2f) break;
                if (Time.realtimeSinceStartup > until) throw new TimeoutException("Survivor could not clear boss " + id);
                yield return null;
            }
            row.clearBeforeRescue = true;
            StopFullRunCoopInput();
            yield return Barrier(id + "-native-clear");
        }
        fullRunCoopAllowFire = false; StopFullRunCoopInput();
        until = Time.realtimeSinceStartup + 150f;
        bool rescueCaptured = false;
        try
        {
            CheckFullRunCoopWorld(data, room, world);
            BeginFullRunRescueShield(slot, rescuer, id);
            while (!row.committed)
            {
                CheckFullRunCoopWorld(data, room, world);
                object life = FullRunLife(target);
                RequireFullRunCoop(Member<int>(life, "deaths") == row.death
                    && !Member<bool>(FullRunLife(rescuer), "downed")
                    && Member<int>(FullRunLife(rescuer), "deaths") == rescuerDeaths, "FULLRUN rescue death generation stable");
                if (!postBoss) RequireFullRunCoop(FullRunLiveBosses(room) > 0, "FULLRUN rescue completes during live boss combat");
                if (Member<int>(life, "rescuer") == rescuer)
                    row.progress = Math.Max(row.progress, Member<float>(life, "progress"));
                if (!rescueCaptured && Member<bool>(life, "downed") && Member<float>(life, "progress") >= .5f)
                {
                    CaptureProbeScreenshot(Path.Combine(output, id + "-rescuing.png"));
                    Log("FULLRUN-COOP rescue-frame case=" + id + " slot=" + slot
                        + " progress=" + Member<float>(life, "progress"));
                    rescueCaptured = true;
                }
                row.committed = !Member<bool>(life, "downed") && Member<int>(life, "revivedDeaths") == row.death
                    && Member<int>(life, "reviveFloor") == world;
                if (row.committed) break;
                if (Time.realtimeSinceStartup > until) throw new TimeoutException("Native hold-interact rescue " + id);
                if (slot == rescuer)
                {
                    RequireFullRunCoop(!combatPlayer.healthHaver.IsDead && !Field<bool>("localDowned")
                        && fullRunRescueShield == combatPlayer.healthHaver && combatPlayer.healthHaver.PreventAllDamage,
                        "FULLRUN only designated rescuer has the temporary test shield");
                    object[] args = { target, Vector2.zero };
                    bool placed = (bool)AccessTools.Method(mod.GetType(), "TryCoopPosition").Invoke(mod, args);
                    if (placed && Vector2.Distance(combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox), (Vector2)args[1]) <= 2f)
                    {
                        StopFullRunCoopInput();
                        fullRunBindings[fullRunActions.InteractAction].value = 1f;
                    }
                    else
                    {
                        StopFullRunCoopInput();
                        if (placed) CombatMoveTo(CombatRoomGoal(room, (Vector2)args[1]));
                    }
                }
                else StopFullRunCoopInput();
                yield return null;
            }
        }
        finally { EndFullRunRescueShield(row.committed ? "committed" : "aborted"); }
        StopFullRunCoopInput();
        Check(row.progress > 0f, "FULLRUN native rescue progress observed for designated rescuer");
        row.detail = "native hold-interact progress and same-world revival commit"; WriteFullRunCoop();
        until = Time.realtimeSinceStartup + 30f;
        while (Field<bool>("localDowned") || combatPlayer.healthHaver.IsDead
            || combatPlayer.healthHaver.PreventAllDamage || combatPlayer.IsInputOverridden || Field<byte>("localLifePhase") != 0)
        {
            CheckFullRunCoopWorld(data, room, world);
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Native recovery controls " + id);
            yield return null;
        }
        CheckFullRunCoopWorld(data, room, world);
        row.recovered = true;
        RestoreFullRunRescuedHealth(slot, row);
        yield return Barrier(id + "-recovered");
        if (!postBoss)
        {
            int hits = fullRunCoopBossHits;
            fullRunCoopAllowFire = slot == target;
            until = Time.realtimeSinceStartup + 45f;
            while (!File.Exists(Path.Combine(root, id + "-boss-hit.ok")))
            {
                CheckFullRunCoopWorld(data, room, world);
                RequireFullRunCoop(FullRunLiveBosses(room) > 0, "FULLRUN revived player hits a still-live boss");
                CombatTick("coop-resumed-boss-combat", room.area.UnitCenter);
                if (slot == target && fullRunCoopBossHits > hits)
                {
                    File.WriteAllText(Path.Combine(root, id + "-boss-hit.ok"), role + "\t" + world + "\t" + row.death);
                    break;
                }
                if (Time.realtimeSinceStartup > until) throw new TimeoutException("Revived player did not hit live boss " + id);
                yield return null;
            }
            string hit = File.ReadAllText(Path.Combine(root, id + "-boss-hit.ok"));
            Check(hit == (target == 0 ? "A" : "B") + "\t" + world + "\t" + row.death, "FULLRUN resumed shot evidence identity");
            row.bossHit = true;
        }
        fullRunCoopAllowFire = false; StopFullRunCoopInput();
        CaptureProbeScreenshot(Path.Combine(output, id + "-recovered.png"));
        Check(FullRunRescuePassed(row), "FULLRUN complete rescue scenario evidence " + id);
        row.status = "PASS"; row.detail = postBoss ? "down through native clear; native rescue; controls restored"
            : "native damage; live-boss rescue; controls restored; revived player hit living boss";
        WriteFullRunCoop();
        yield return Barrier(id + "-complete");
    }

    public static bool ReadFullRunShareInput(bool pressedThisFrame, ref bool __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.FullRunMode || !p.fullRunShareInput) return true;
        __result = !pressedThisFrame || Time.frameCount == p.fullRunShareFrame;
        if (pressedThisFrame)
            p.RecordFullRunShareEvent("key-sample", -1, p.role == "A" ? 0 : p.Field<byte>("mySlot"),
                "pressed=" + __result + " scheduledFrame=" + p.fullRunShareFrame);
        return false;
    }
    private void RecordFullRunShareEvent(string stage, int net, int slot, string detail)
    {
        if (!FullRunMode || roles.Length != 2 || mod == null) return;
        try
        {
            string key = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") + ":" + stage + ":" + net;
            int count;
            if (!fullRunShareObservations.TryGetValue(key, out count) && fullRunShareObservations.Count >= 64) return;
            if (count >= 4) return;
            fullRunShareObservations[key] = count + 1;
            string state;
            try { state = FullRunShareState(net, slot); }
            catch (Exception error) { state = "state=unknown error=" + error.GetType().Name; }
            Log("FULLRUN-SHARE stage=" + stage + " net=" + net + " slot=" + slot
                + " frame=" + Time.frameCount + " " + detail + " " + state);
        }
        catch (Exception) { } // Diagnostics must not change input, transport or native exceptions.
    }
    private string FullRunShareState(int net, int slot)
    {
        object entry = Field<IDictionary>("netPickupsById")[net];
        object nearest = AccessTools.Method(mod.GetType(), "NearestPrivatePickup").Invoke(mod, null);
        object[] args = { slot, Vector2.zero };
        bool positioned = (bool)AccessTools.Method(mod.GetType(), "TryCoopPosition").Invoke(mod, args);
        Vector2 position = (Vector2)args[1];
        string state = "world=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + " canShare=" + AccessTools.Method(mod.GetType(), "CanUsePickupSharing").Invoke(mod, null)
            + " nearest=" + (nearest == null ? "none" : Member<int>(nearest, "netId").ToString())
            + " positioned=" + positioned + " position=" + position.ToString("F4")
            + " player=" + (combatPlayer == null ? "none" : combatPlayer.CenterPosition.ToString("F4"));
        if (entry == null) return state + " entry=none";
        Vector2 ground = Member<Vector2>(entry, "position");
        return state + " owner=" + Member<Guid>(entry, "owner") + " ground=" + ground.ToString("F4")
            + " distanceSq=" + (position - ground).sqrMagnitude.ToString("R", CultureInfo.InvariantCulture)
            + " inReach=" + AccessTools.Method(mod.GetType(), "PickupShareInReach").Invoke(mod, new object[] { slot, entry })
            + " claimed=" + Member<bool>(entry, "claimed") + " pendingClaim=" + Member<bool>(entry, "pendingClaim")
            + " pendingShare=" + Member<bool>(entry, "pendingShare");
    }
    public static void ObserveFullRunShareTick()
    {
        RealPlayProbe p = instance;
        if (p != null && p.fullRunShareInput)
            p.RecordFullRunShareEvent("tick", -1, p.role == "A" ? 0 : p.Field<byte>("mySlot"),
                "scheduledFrame=" + p.fullRunShareFrame);
    }
    public static void ObserveFullRunShareRequest(int __0, bool __result)
    {
        RealPlayProbe p = instance;
        if (p != null)
            p.RecordFullRunShareEvent("request", __0, p.role == "A" ? 0 : p.Field<byte>("mySlot"),
                "acceptedLocally=" + __result);
    }
    public static void ObserveFullRunShareSend(object __0)
    {
        RealPlayProbe p = instance;
        if (p == null || __0 == null) return;
        try
        {
            p.RecordFullRunShareEvent("send", Member<int>(__0, "netId"), p.role == "A" ? 0 : p.Field<byte>("mySlot"),
                "transportCalled=True");
        }
        catch (Exception) { }
    }
    public static void ObserveFullRunShareReceive(byte[] __0)
    {
        RealPlayProbe p = instance;
        // This fixture only observes two-peer cases, so the remote sender is slot one.
        if (p != null && p.role == "A" && __0 != null && __0.Length >= 12)
            p.RecordFullRunShareEvent("authority-receive", BitConverter.ToInt32(__0, 8), 1, "beforeDecision=True");
    }
    public static void ObserveFullRunShareResult(byte[] __0)
    {
        RealPlayProbe p = instance;
        if (p != null && __0 != null && __0.Length >= 13)
            p.RecordFullRunShareEvent("result", BitConverter.ToInt32(__0, 8), p.Field<byte>("mySlot"),
                "acceptedByte=" + __0[12]);
    }
    private static bool FullRunSharePositionReady(bool selected, bool positioned, Vector2 position, Vector2 ground)
    {
        float distance = Vector2.Distance(position, ground);
        return selected && positioned && distance <= 2f;
    }
    private Vector2 FullRunShareWalkGoal(RoomHandler room, Vector2 ground, Vector2 hitboxOffset)
    {
        Vector2 best = Vector2.zero;
        float closest = float.MaxValue;
        bool found = false;
        // Native floor goals are quantized. Reserve the final walking tolerance
        // inside the fixture's two-unit margin before committing to a stand.
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
            {
                Vector2 point = CombatRoomGoal(room, ground + new Vector2(x, y) - hitboxOffset);
                float distance = Vector2.Distance(point + hitboxOffset, ground);
                if (!(distance <= 1.8f)) continue;
                if (distance < closest) { found = true; closest = distance; best = point; }
            }
        if (!found) throw new InvalidOperationException("No reachable inner sharing stand");
        return best;
    }
    private bool TryFullRunShareSender(int net, int sender, Vector2 ground, out Vector2 position)
    {
        object[] args = { sender, Vector2.zero };
        bool positioned = (bool)AccessTools.Method(mod.GetType(), "TryCoopPosition").Invoke(mod, args);
        position = (Vector2)args[1];
        int slot = role == "A" ? 0 : Field<byte>("mySlot");
        bool selected = slot != sender;
        if (slot == sender)
        {
            object nearest = AccessTools.Method(mod.GetType(), "NearestPrivatePickup").Invoke(mod, null);
            selected = nearest != null && Member<int>(nearest, "netId") == net;
        }
        return FullRunSharePositionReady(selected, positioned, position, ground);
    }
    private IEnumerator SettleFullRunShareSender(RoomHandler room, DungeonData data, int world,
        int net, int sender, Vector2 ground, string id)
    {
        int slot = role == "A" ? 0 : Field<byte>("mySlot");
        Vector2 goal = Vector2.zero, anchor = Vector2.zero;
        bool goalSelected = false;
        float until = Time.realtimeSinceStartup + 45f, stableSince = -1f;
        while (true)
        {
            CheckFullRunPedestalWorld(data, room, world);
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Sharing sender did not settle " + id);
            Vector2 position;
            if (TryFullRunShareSender(net, sender, ground, out position))
            {
                StopFullRunCoopInput();
                if (stableSince < 0f || Vector2.Distance(position, anchor) > .05f)
                { stableSince = Time.realtimeSinceStartup; anchor = position; }
                if (Time.realtimeSinceStartup - stableSince >= .5f) yield break;
            }
            else
            {
                stableSince = -1f;
                if (slot == sender)
                {
                    if (!goalSelected)
                    {
                        Vector2 offset = combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                            - combatPlayer.CenterPosition;
                        goal = FullRunShareWalkGoal(room, ground, offset);
                        goalSelected = true;
                        Log("FULLRUN-SHARE stand case=" + id + " goal=" + goal + " hitboxOffset=" + offset);
                    }
                    CombatTrigger(false); CombatMoveTo(goal, .2f);
                }
                else StopFullRunCoopInput();
            }
            yield return null;
        }
    }
    private static bool FullRunArrivalShareSite(DungeonData data, RoomHandler room, Bounds bounds)
    {
        Vector3 min = bounds.min, max = bounds.max;
        if (float.IsNaN(min.x) || float.IsNaN(min.y) || float.IsNaN(max.x) || float.IsNaN(max.y)
            || float.IsInfinity(min.x) || float.IsInfinity(min.y)
            || float.IsInfinity(max.x) || float.IsInfinity(max.y)
            || max.x <= min.x || max.y <= min.y || max.x - min.x > 8f || max.y - min.y > 8f) return false;
        for (int x = Mathf.FloorToInt(min.x - 1.5f); x <= Mathf.CeilToInt(max.x + 1.5f); x++)
            for (int y = Mathf.FloorToInt(min.y - 1.5f); y <= Mathf.CeilToInt(max.y + 1.5f); y++)
                if (!data.CheckInBoundsAndValid(x, y) || data[x, y].type != CellType.FLOOR
                    || data[x, y].isOccupied || data.isTopWall(x, y) || data[x, y].parentRoom != room) return false;
        return true;
    }
    private IEnumerator RunFullRunArrivalSharing()
    {
        Check(fullRunShares.Count == 0 && fullRunStage.scene == "tt_castle",
            "FULLRUN arrival sharing runs once before first-floor exploration");
        if (!fullRunArrivalChecked)
        {
            yield return FullRunLeaveArrivalElevator(Time.realtimeSinceStartup + 45f);
            fullRunArrivalChecked = true;
        }
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler room = combatPlayer.CurrentRoom;
        CheckFullRunPedestalWorld(data, room, 1);
        string manifest = Path.Combine(root, "arrival-sharing-sources.tsv");
        if (role == "A")
        {
            byte variant = 0;
            RewardPedestal prefab = null;
            for (int i = 1; i <= byte.MaxValue && prefab == null; i++)
            {
                prefab = (RewardPedestal)AccessTools.Method(mod.GetType(), "PedestalPrefab")
                    .Invoke(mod, new object[] { (byte)i });
                if (prefab != null) variant = (byte)i;
            }
            Check(prefab != null, "FULLRUN arrival sharing authored display prefab");
            Vector2 arrival = combatPlayer.CenterPosition;
            List<Vector2> candidates = new List<Vector2>(fullRunFloorCells[room]);
            candidates.Sort(delegate(Vector2 a, Vector2 b) {
                return (a - arrival).sqrMagnitude.CompareTo((b - arrival).sqrMagnitude);
            });
            List<Vector2> sites = new List<Vector2>();
            foreach (Vector2 candidate in candidates)
            {
                float distance = Vector2.Distance(candidate, arrival);
                if (distance < 3f || distance > 14f
                    || sites.Exists(delegate(Vector2 p) { return Vector2.Distance(p, candidate) < 6f; })) continue;
                object[] args = { prefab, candidate, new Bounds() };
                if (!(bool)AccessTools.Method(mod.GetType(), "PedestalPlacementBounds").Invoke(null, args)
                    || !FullRunArrivalShareSite(data, room, (Bounds)args[2])) continue;
                sites.Add(candidate);
                if (sites.Count == 2) break;
            }
            Check(sites.Count == 2, "FULLRUN arrival sharing two clear native-floor sites beside elevator");
            List<string> lines = new List<string>();
            int[] items = { 15, 38 };
            for (int sender = 0; sender < 2; sender++)
            {
                Guid owner = FullRunParticipant(sender);
                PickupObject item = PickupObjectDatabase.GetById(items[sender]);
                Check(owner != Guid.Empty && item is Gun, "FULLRUN arrival sharing equipment and owner");
                object state = AccessTools.Method(mod.GetType(), "CapturePickupState").Invoke(null, new object[] { item });
                Check(state != null, "FULLRUN arrival sharing native equipment state");
                int net = Field<int>("nextPickupNetId");
                Check(net > 0 && net < int.MaxValue && !Field<IDictionary>("netPickupsById").Contains(net),
                    "FULLRUN arrival sharing fresh authority identity");
                AccessTools.Field(mod.GetType(), "nextPickupNetId").SetValue(mod, net + 1);
                // Authorized setup only. Sharing and acquisition below use the ordinary input/transaction paths.
                object entry = AccessTools.Method(mod.GetType(), "CreatePedestalPickup").Invoke(mod,
                    new object[] { net, state, sites[sender], owner, variant, null });
                Check(entry != null, "FULLRUN arrival sharing generated private equipment");
                AccessTools.Method(mod.GetType(), "PublishPickupDefinition").Invoke(mod, new object[] { entry });
                lines.Add(net + "\t" + items[sender] + "\t" + variant + "\t" + owner.ToString("D")
                    + "\t" + sites[sender].x.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + sites[sender].y.ToString("R", CultureInfo.InvariantCulture) + "\t1");
                Log("FULLRUN-SHARE setup origin=arrival-elevator sender=" + sender + " net=" + net
                    + " item=" + items[sender] + " position=" + sites[sender]);
            }
            File.WriteAllLines(manifest, lines.ToArray());
        }
        yield return Barrier("arrival-sharing-sources");
        List<FullRunPedestalEvidence> sources = new List<FullRunPedestalEvidence>();
        foreach (string line in File.ReadAllLines(manifest)) sources.Add(ReadFullRunPedestal(line, 1));
        Check(sources.Count == 2 && sources[0].netId != sources[1].netId
            && sources[0].owner == FullRunParticipant(0) && sources[1].owner == FullRunParticipant(1),
            "FULLRUN arrival sharing exact two authority sources");
        try { yield return RunFullRunPedestalSharing(room, 1, sources); }
        finally { fullRunShareInput = false; StopFullRunCoopInput(); }
        yield return Barrier("arrival-sharing-complete");
    }
    private IEnumerator RunFullRunPedestalSharing(RoomHandler room, int world, List<FullRunPedestalEvidence> all)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int slot = role == "A" ? 0 : Field<byte>("mySlot");
        FullRunPedestalEvidence[] sources = {
            all.Find(delegate(FullRunPedestalEvidence p) { return p.owner == FullRunParticipant(0); }),
            all.Find(delegate(FullRunPedestalEvidence p) { return p.owner == FullRunParticipant(1); }) };
        for (int sender = 0; sender <= 1; sender++)
        {
            int recipient = 1 - sender;
            FullRunPedestalEvidence reward = sources[sender];
            FullRunShareEvidence row = new FullRunShareEvidence { id = FullRunShareCases[sender],
                world = world, sender = sender, recipient = recipient };
            fullRunShares.Add(row); WriteFullRunCoop();
            if (reward == null)
            {
                row.status = "UNCOVERED"; row.detail = "no generated arrival sharing source for sender"; WriteFullRunCoop();
                continue;
            }
            row.net = reward.netId; row.item = reward.item;
            HashSet<int> before = FullRunInventoryInstances();
            if (slot == sender)
            {
                yield return Wait("FULLRUN private sharing pedestal", delegate {
                    CheckFullRunPedestalWorld(data, room, world);
                    object entry = FullRunPedestalEntry(reward);
                    return entry != null && FullRunPedestalDisplay(Member<RewardPedestal>(entry, "pedestal"), reward.item, room);
                }, 20f);
            }
            yield return SettleFullRunShareSender(room, data, world, reward.netId, sender, reward.position, row.id);
            yield return Barrier(row.id + "-sender-settled");
            if (slot == sender)
            {
                StopFullRunCoopInput();
                try
                {
                    fullRunShareFrame = Time.frameCount + 1; fullRunShareInput = true;
                    while (Time.frameCount <= fullRunShareFrame) yield return null;
                }
                finally { fullRunShareInput = false; }
            }
            reward.shared = true;
            reward.owner = FullRunParticipant(recipient);
            RewardPedestal view = null;
            yield return Wait("FULLRUN public sharing definition and display " + row.id, delegate {
                CheckFullRunPedestalWorld(data, room, world);
                object entry = FullRunPedestalEntry(reward);
                view = entry == null ? null : Member<RewardPedestal>(entry, "pedestal");
                return FullRunPedestalDisplay(view, reward.item, room);
            }, 20f);
            row.shared = true;
            CaptureProbeScreenshot(Path.Combine(output, row.id + "-public.png"));
            WriteFullRunCoop();
            fullRunObservePedestalClaims = true;
            try
            {
                yield return Barrier(row.id + "-public");
                if (slot == recipient)
                {
                    yield return AcquireFullRunPedestal(room, data, world, reward);
                }
                yield return Barrier(row.id + "-claimed");
                float stableUntil = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < stableUntil)
                {
                    CheckFullRunPedestalWorld(data, room, world);
                    object outcome = FullRunPedestalOutcome(reward.netId);
                    Check(outcome != null && Member<Guid>(outcome, "winner") == FullRunParticipant(recipient)
                        && Member<byte>(outcome, "slot") == recipient, "FULLRUN shared reward winner is recipient");
                    Check(FullRunPedestalEntry(reward) == null && FullRunPedestalRetired(view, room),
                        "FULLRUN shared display retires on both peers");
                    if (slot == sender) Check(before.SetEquals(FullRunInventoryInstances()), "FULLRUN sharing sender inventory unchanged");
                    yield return null;
                }
            }
            finally { ClearFullRunPedestalObservation(); }
            yield return Barrier(row.id + "-sender-unchanged");
            row.claimed = row.retired = row.senderUnchanged = true;
            Check(FullRunSharePassed(row), "FULLRUN complete bidirectional pedestal sharing evidence");
            row.status = "PASS"; row.detail = "generated arrival-elevator equipment; share input; public display on both; recipient receipt; sender unchanged; both retired";
            WriteFullRunCoop();
        }
    }
}
