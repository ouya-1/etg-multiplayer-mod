// g193 (issue #23): teammate-straight -- the ordinary-player-gun projectile case.
//
// What this entry is for
//   #23 still had no repeatable local sample of a *player's* bullets.  The #24-#29 cases author an
//   enemy bullet script, the single-instance entries replay one frozen attack; neither drives the
//   player's own gun.  This entry adds exactly that: both peers take turns firing their own real
//   starting gun through the player's own input path (`PlayerController.forceFire` /
//   `forceFireDown` / `forceFireUp` plus `forceAimPoint`, the same pulse pattern
//   etg-test-lab/offline/Gameplay/RealPlayCombat.cs already drives), and each peer observes the other peer's replicated
//   bullets.  It authors no bullet, no wave schedule and no trajectory model of its own.
//
// Boundaries (what this file does *not* claim)
//   * The identities published here are the product's own.  The local channel is
//     `localPlayerShots` (keyed by the real Projectile, its id is the shot's own wire id) and the
//     remote channel is `teammateShots` (keyed by the product's own (slot,id) key, so that id is
//     read straight from the key).  Both maps are only read.  The existing motion trace
//     (etg-test-lab/offline/Gameplay/RealPlayProjectileMotion.cs) already samples the same two maps and is not touched.
//   * `-etgm-projectile-count` is the number of fire *pulses* this case schedules, never a bullet
//     count.  The pulses, the bullets really produced and the bullets really observed are
//     published separately in teammate-case.json, so a request can never be read as a firing.
//   * Admission: the assigned character's real gun must be a basic-bullet gun.  A charged or beam
//     module cannot be fired by a short press/release pulse at all, so it is refused loudly here
//     instead of producing a green zero-sample.
//   * Offline, this file proves only its own rules and receipt round-trip (see
//     etg-test-lab/offline/Gameplay/test_teammate_projectile_case_options.ps1).  That the engine really fires, replicates,
//     collides and retires these bullets is a native two-peer observation only, run through
//     etg-test-lab/offline/Gameplay/test_projectile_case.ps1 -Case teammate-straight -Mode Native by the main coordinator.
// The rules/receipt half is plain managed code with no game types, so the offline regression
// compiles this real source with `-define:ETGM_TEAMMATE_CASE_RULES_ONLY` and executes it.
#if !ETGM_TEAMMATE_CASE_RULES_ONLY
using Dungeonator;
using HarmonyLib;
using System.Collections;
using System.Reflection;
using UnityEngine;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// The case's own schedule and verdict, in one place, with no game types so the offline
// regression executes this exact code instead of restating it.
public static class TeammateProjectileCasePlan
{
    // The one case id this entry is selected by (etg-test-lab/fixtures/projectile-cases.json).  The arena plan
    // carries the same literal for its own gate, and the offline regression asserts the two agree
    // instead of trusting either one.
    public const string CaseId = "teammate-straight";
    // #247：同一驱动同时承载 hybrid-player-linear（0x77 创建/稀疏/续算用例）。两 case 的输入脉冲、
    // 交替轮次与回执合同相同；只有产品侧 0x77 cadence 不同（不新增开关）。
    public static readonly string[] CaseIds = { "teammate-straight", "hybrid-player-linear" };
    public static bool IsCase(string caseId)
    {
        for (int i = 0; i < CaseIds.Length; i++) if (CaseIds[i] == caseId) return true;
        return false;
    }
    // A turn shorter than this cannot hold a press/release pulse and the settle after it.
    public const float MinimumTurnSeconds = 0.6f;
    // The real input pulse: how long the fire button is held before it is released.
    public const float PulseSeconds = 0.12f;
    // How long the peers may keep waiting for the world to retire the last bullet after the last
    // turn.  A bullet that never retires ends the case as an honest non-drain, never as a silent
    // pass and never as a hang.
    public const float DrainGraceSeconds = 25f;
    // How long the observing peer waits for the other peer's real receipt file.  A peer that never
    // publishes one ends the case as an honest interruption instead of finishing on its own idea.
    public const float ReceiptSeconds = 60f;

    // Both peers fire: the turns alternate, so a peer is the shooter on every other turn and the
    // observer on the rest.  Turn 0 belongs to role A, so the schedule is the same on both ends
    // and does not depend on which peer reached the case first.
    public static string ShooterForTurn(int turn)
    {
        if (turn < 0) throw new ArgumentOutOfRangeException("turn");
        return turn % 2 == 0 ? "A" : "B";
    }

    // The pulses each role really gets from the requested total.  The request is split, never
    // duplicated: the two roles' pulses always add up to the requested count.
    public static int PulsesForRole(int count, string role)
    {
        if (count < 0) throw new ArgumentOutOfRangeException("count");
        if (role != "A" && role != "B") throw new ArgumentException("Unknown teammate case role: " + role);
        return role == "A" ? (count + 1) / 2 : count / 2;
    }

    // One wall-clock turn: the requested seconds are the whole turn budget, and a turn never
    // becomes shorter than one real pulse plus its settle.
    public static float TurnSeconds(int count, int seconds)
    {
        if (count < 1) throw new ArgumentOutOfRangeException("count");
        float perTurn = (float)seconds / count;
        return perTurn < MinimumTurnSeconds ? MinimumTurnSeconds : perTurn;
    }

    // The case's verdict, in one place: a run that fired nothing, or a run whose peer never saw
    // the other peer's bullets, is a failure and never a green zero-sample.
    public static bool Accepts(int fired, int observed)
    {
        return fired > 0 && observed > 0;
    }

    // #259 (A5): the shooter-turn verdict is a pure function, compiled and executed by the offline
    // rules regression. A zero-bullet turn is a failure only when the gun was never observed as
    // unable to fire during that turn: an observed reload/empty-clip window is not a product miss.
    public const string TurnClassFired = "fired";
    public const string TurnClassNotReadyReload = "not-ready-reload";
    public const string TurnClassNotReadyClip = "not-ready-clip";
    public const string TurnClassEmpty = "empty";
    // A turn the peer merely observes is not a shooter turn at all: it never belongs to empty/not-ready.
    public const string TurnClassObserver = "observer";
    public static string ShooterTurnClass(bool produced, bool sawReloading, bool sawEmptyClip)
    {
        if (produced) return TurnClassFired;
        if (sawReloading) return TurnClassNotReadyReload;
        if (sawEmptyClip) return TurnClassNotReadyClip;
        return TurnClassEmpty;
    }
    public static bool ShooterTurnFails(string turnClass)
    {
        return turnClass == TurnClassEmpty;
    }
    public static string NotReadyReason(string turnClass)
    {
        if (turnClass == TurnClassNotReadyReload) return "reload-window";
        if (turnClass == TurnClassNotReadyClip) return "clip-empty";
        return "";
    }

    // The ids of `expected` that `seen` also carries, in `expected` order.  Both sides publish the
    // product's own ids as decimal text, so this is an identity comparison and never a count
    // comparison.  Each comparison is between one sender's ids and the ids that same sender
    // produced on the other peer, so the two lists can be compared directly.
    public static string[] Matched(string[] expected, string[] seen)
    {
        HashSet<string> present = TeammateProjectileCasePlan.IdSet(seen);
        List<string> result = new List<string>();
        if (expected != null)
            foreach (string id in expected)
                if (id != null && present.Contains(id)) result.Add(id);
        return result.ToArray();
    }

    // The ids of `expected` that `seen` never carried.  Published, never hidden: a peer that
    // missed one datagram of the other peer's bullets still reports which bullet it missed.
    public static string[] Missing(string[] expected, string[] seen)
    {
        HashSet<string> present = TeammateProjectileCasePlan.IdSet(seen);
        List<string> result = new List<string>();
        if (expected != null)
            foreach (string id in expected)
                if (id != null && !present.Contains(id)) result.Add(id);
        return result.ToArray();
    }

    private static HashSet<string> IdSet(string[] ids)
    {
        HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
        if (ids != null) foreach (string id in ids) if (id != null) set.Add(id);
        return set;
    }

    public static string Describe(string caseId, string role, int pulses, int seconds)
    {
        return "case=" + caseId + " role=" + role
            + " pulses=" + pulses.ToString(CultureInfo.InvariantCulture)
            + " seconds=" + seconds.ToString(CultureInfo.InvariantCulture)
            + " turnSeconds=" + TurnSeconds(pulses, seconds).ToString("F3", CultureInfo.InvariantCulture)
            + " pulsesA=" + PulsesForRole(pulses, "A").ToString(CultureInfo.InvariantCulture)
            + " pulsesB=" + PulsesForRole(pulses, "B").ToString(CultureInfo.InvariantCulture);
    }

    public static string Join(IList<string> ids)
    {
        if (ids == null || ids.Count == 0) return string.Empty;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(ids[i]);
        }
        return text.ToString();
    }
}

// The case's cross-peer receipt: the numbers each peer's own run established and the ids it
// really fired and really saw, written to the shared run directory under the peer's own role
// name, exactly like the existing load-complete exchange.  It is transport only: it never
// decides the verdict and never invents a number.  A missing or malformed file is reported as a
// failure instead of being read as an absent peer.
public static class TeammateCaseReceipt
{
    public sealed class Fields
    {
        public string role;
        public int pulses, localFired, localEnded, observedRemote, remoteEnded;
        public bool drainObserved;
        public string[] firedIds, observedIds;

        public Fields()
        {
            firedIds = new string[0];
            observedIds = new string[0];
        }
    }

    public static string PathFor(string root, string role)
    {
        if (String.IsNullOrEmpty(root)) throw new ArgumentNullException("root");
        if (String.IsNullOrEmpty(role)) throw new ArgumentException("A receipt is named by its peer role.");
        return Path.Combine(root, role + "-teammate-case-receipt.txt");
    }

    public static string Format(Fields fields)
    {
        if (fields == null) throw new ArgumentNullException("fields");
        StringBuilder text = new StringBuilder();
        text.Append("role=").Append(fields.role).Append('\n')
            .Append("pulses=").Append(fields.pulses.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("localFired=").Append(fields.localFired.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("localEnded=").Append(fields.localEnded.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("observedRemote=").Append(fields.observedRemote.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("remoteEnded=").Append(fields.remoteEnded.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("drainObserved=").Append(fields.drainObserved ? "1" : "0").Append('\n')
            .Append("firedIds=").Append(Join(fields.firedIds)).Append('\n')
            .Append("observedIds=").Append(Join(fields.observedIds)).Append('\n');
        return text.ToString();
    }

    // Reads one peer's real receipt back.  A file that names another role, or carries a malformed
    // number or flag, is refused instead of being silently accepted.
    public static bool Parse(string text, string role, out Fields fields, out string failure)
    {
        fields = null;
        failure = null;
        if (String.IsNullOrEmpty(text)) { failure = "receipt text for " + role + " is empty"; return false; }
        Dictionary<string, string> read = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in text.Split('\n'))
        {
            int at = line.IndexOf('=');
            if (at <= 0) continue;
            read[line.Substring(0, at).Trim()] = line.Substring(at + 1).Trim();
        }
        string readRole;
        if (!read.TryGetValue("role", out readRole) || readRole != role)
        { failure = "receipt file for " + role + " names a different role"; return false; }
        Fields parsed = new Fields();
        parsed.role = readRole;
        if (!Number(read, "pulses", out parsed.pulses, ref failure)
            || !Number(read, "localFired", out parsed.localFired, ref failure)
            || !Number(read, "localEnded", out parsed.localEnded, ref failure)
            || !Number(read, "observedRemote", out parsed.observedRemote, ref failure)
            || !Number(read, "remoteEnded", out parsed.remoteEnded, ref failure)
            || !Flag(read, "drainObserved", out parsed.drainObserved, ref failure)) return false;
        parsed.firedIds = Ids(read, "firedIds", ref failure);
        parsed.observedIds = Ids(read, "observedIds", ref failure);
        if (failure != null) return false;
        fields = parsed;
        return true;
    }

    public static void Write(string root, Fields fields)
    {
        if (fields == null) throw new ArgumentNullException("fields");
        File.WriteAllText(PathFor(root, fields.role), Format(fields));
    }

    public static bool TryRead(string root, string role, out Fields fields, out string failure)
    {
        fields = null;
        failure = null;
        string path;
        try { path = PathFor(root, role); }
        catch (Exception error) { failure = error.Message; return false; }
        if (!File.Exists(path)) { failure = "no receipt file for " + role; return false; }
        try { return Parse(File.ReadAllText(path), role, out fields, out failure); }
        catch (Exception error)
        {
            failure = "receipt file for " + role + " could not be read: " + error.Message;
            return false;
        }
    }

    private static string Join(string[] ids)
    {
        if (ids == null || ids.Length == 0) return string.Empty;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(ids[i]);
        }
        return text.ToString();
    }

    private static string[] Ids(Dictionary<string, string> read, string name, ref string failure)
    {
        string value;
        if (!read.TryGetValue(name, out value)) { failure = "receipt has no " + name; return new string[0]; }
        if (value.Length == 0) return new string[0];
        return value.Split(',');
    }

    private static bool Number(Dictionary<string, string> read, string name, out int value, ref string failure)
    {
        value = 0;
        string text;
        if (!read.TryGetValue(name, out text)) { failure = "receipt has no " + name; return false; }
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        { failure = "receipt " + name + " is not a number: " + text; return false; }
        return true;
    }

    private static bool Flag(Dictionary<string, string> read, string name, out bool value, ref string failure)
    {
        value = false;
        string text;
        if (!read.TryGetValue(name, out text)) { failure = "receipt has no " + name; return false; }
        if (text != "0" && text != "1") { failure = "receipt " + name + " is not a flag: " + text; return false; }
        value = text == "1";
        return true;
    }
}

#if !ETGM_TEAMMATE_CASE_RULES_ONLY
public sealed partial class RealPlayProbe
{
    private const string TeammateCaseHarmonyOwner = "com.local.etg.realplay.teammatecase";
    private const int TeammateCaseFrameRowCap = 20000;
    // The shared projectile-case.json is written by the one real writer every case uses, so the
    // wrapper can read the venue back the same way for every entry.  Its default boundary text
    // describes the authored-wave cases, so this entry supplies its own instead of publishing a
    // boundary that is not the one this run had.
    private const string TeammateCaseBoundary =
        "g193 (#23) teammate-straight / #247 hybrid-player-linear: a two-peer native sample of the ordinary player gun. The real "
        + "local player fires its own real gun through the player's own forceFire/forceFireDown/forceFireUp "
        + "and forceAimPoint input path, on a fixed alternating turn schedule both peers compute "
        + "identically, and each peer observes the other peer's replicated bullets. This entry authors no "
        + "bullet and runs no wave schedule, so the shared record's authored-wave columns (wave*, "
        + "scriptTicks*, sourceCreated, orderCount, peakConcurrent*, load*) stay empty by construction and "
        + "the world channel (hostProjectiles/remoteProjectiles) carries no bullet of this case: the "
        + "requestedCount of the shared record is the number of fire PULSES this run scheduled, never a "
        + "bullet count. The bullets really produced and the bullets really observed, per peer and per "
        + "turn, are the identity records in teammate-case.json, read from the product's own "
        + "localPlayerShots/teammateShots maps; the frameMs/percentile columns of the shared record remain "
        + "LateUpdate-to-LateUpdate probe sample intervals, as published. Sub-claims this case does make, "
        + "and fails on: every shooter turn really produced at least one player bullet, each peer's own "
        + "channels really carried the other peer's bullets, at least one of the other peer's own bullet "
        + "ids really arrived here, and every bullet this case produced really left the world within the "
        + "bounded drain window. Not claimed: that any trajectory, array spacing or frame budget passed, "
        + "and not a performance acceptance.";

    private PlayerController teammateCasePlayer;
    private Gun teammateCaseGun;
    private Vector2 teammateCaseAim;
    private bool teammateCaseActive, teammateCaseTrigger, teammateCaseInputRestored;
    private IDictionary teammateCaseLocalMap, teammateCaseRemoteMap;
    private readonly Dictionary<Projectile, string> teammateCaseLocalIdByProjectile =
        new Dictionary<Projectile, string>();
    private readonly List<string> teammateCaseLocalIds = new List<string>();
    private readonly List<string> teammateCaseRemoteIds = new List<string>();
    private readonly HashSet<string> teammateCaseLocalCurrent = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> teammateCaseRemoteCurrent = new HashSet<string>(StringComparer.Ordinal);
    private List<List<string>> teammateCaseTurnLocal, teammateCaseTurnRemote;
    private List<int> teammateCaseTurnLocalCount, teammateCaseTurnRemoteCount;
    private List<TeammateCaseTurnEvidence> teammateCaseTurns;
    private List<string> teammateCaseFrameRows;
    private int teammateCasePulses, teammateCaseLocalPulses, teammateCaseCurrentTurn = -1;
    private int teammateCaseRequestedSeconds, teammateCaseFrameRowDrops;
    private int teammateCaseEmptyShooterTurns;
    private float teammateCaseTurnSeconds, teammateCaseTurnStart;
    private bool teammateCaseDrainObserved;
    private bool teammateCasePeerPresent;
    private string teammateCasePeerFailure;
    private TeammateCaseReceipt.Fields teammateCasePeer;
    private FieldInfo teammateCaseShotFrame, teammateCaseFrameId;
    // #259 (A1/F5): per-frame readiness of the real gun, sampled only inside a turn's own window.
    private FieldInfo teammateCaseGunReloadingField, teammateCaseGunClipField;
    private PropertyInfo teammateCaseGunReloadingProperty, teammateCaseGunClipProperty;
    private bool teammateCaseTurnSawReloading, teammateCaseTurnSawEmptyClip, teammateCaseTelemetryMissing;
    private int teammateCaseTurnMinClip;
    private int teammateCaseTurnUnresolvedSamples, teammateCaseUnresolvedIdSamples;
    private int teammateCaseNotReadyShooterTurns;
    private int teammateCaseUnresolvedInEmptyTurns;
    private readonly List<string> teammateCaseNotReadyReasons = new List<string>();

    // One turn's own counts.  JsonUtility serializes this class as written, so the per-turn
    // identity lists stay strings and are never re-derived from a total.
    [Serializable]
    private sealed class TeammateCaseTurnEvidence
    {
        public int turn, localCreated, remoteCreated;
        public string shooter, localIds, remoteIds;
        public float seconds;
        public bool sawReloading;
        public int minClip, unresolvedSamples;
        public string turnClass;
    }

    // The teammate case's own record.  The shared projectile-case.json is the wrapper-compatible
    // summary every case writes; this file carries what only this entry produces: the real gun, the
    // pulses, and the identities the two peers really produced and really saw, per turn.
    [Serializable]
    private sealed class TeammateCaseEvidence
    {
        public int schema = 1, issue, requestedPulses, requestedSeconds, turns;
        public string caseId, role, status, boundary, gun, gunStyle;
        public int gunId, localPulses, remotePulses;
        public float gunCooldown, turnSeconds, observedSeconds;
        public bool arenaRequested, arenaValidated, drainObserved, inputRestored, collisionAndDamageUnmodified;
        public string arenaIdentity, arenaProblem, roomName;
        public int localFired, localEnded, localStillAlive, remoteObserved, remoteEnded, remoteStillAlive;
        public int emptyShooterTurns, frameRows, frameRowDrops;
        public string[] localIds, observedIds, endedIds, aliveIds;
        public bool peerReceiptPresent;
        public string peerReceiptFailure;
        public int peerPulses, peerLocalFired, peerObservedRemote, peerLocalEnded, peerRemoteEnded;
        public string[] peerFiredIds, peerObservedIds, matchedIds, unobservedIds, peerUnobservedIds;
        public int notReadyShooterTurns, unresolvedIdSamples;
        public string[] notReadyReasons;
        public TeammateCaseTurnEvidence[] turnRows;
    }

    private bool TeammateProjectileCaseMode
    {
        get { return TeammateProjectileCasePlan.IsCase(projectileCaseName); }
    }

    // The press/release pulse is only consumed while this case drives the real player gun: the
    // postfix clears the two edge flags the frame's own Update has already read, exactly like the
    // combat driver's own pulse (etg-test-lab/offline/Gameplay/RealPlayCombat.cs ConsumeCombatPulse), so a latched
    // "just pressed" flag can never fire the gun on a later frame.  Installed only for this case.
    private void InstallTeammateProjectileCaseProbe()
    {
        if (!TeammateProjectileCaseMode) return;
        Harmony pulse = new Harmony(TeammateCaseHarmonyOwner);
        pulse.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ConsumeTeammatePulse"));
        Log("TEAMMATE-CASE pulse observer installed owner=" + TeammateCaseHarmonyOwner);
    }

    public static void ConsumeTeammatePulse(PlayerController __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.teammateCaseActive || __instance != probe.teammateCasePlayer) return;
        __instance.forceFireDown = false;
        __instance.forceFireUp = false;
    }

    private void SetTeammateTrigger(bool held)
    {
        if (teammateCasePlayer == null) return;
        teammateCaseTrigger = held;
        // g193 (#23): the aim this case computed is the player's own aim input, so it goes through
        // the same real input members the fire pulse uses; ReleaseTeammateInput still clears it.
        teammateCasePlayer.forceAimPoint = teammateCaseAim;
        teammateCasePlayer.forceFire = held;
        teammateCasePlayer.forceFireDown = held;
        teammateCasePlayer.forceFireUp = !held;
    }

    // The input this case borrowed is given back here, and only what it borrowed: the borrowed
    // fire flags and the aim override.  Nothing of the player's own input state is rewritten.
    private void ReleaseTeammateInput()
    {
        teammateCaseActive = false;
        teammateCaseTrigger = false;
        if (teammateCasePlayer == null) return;
        teammateCasePlayer.forceFire = teammateCasePlayer.forceFireDown = teammateCasePlayer.forceFireUp = false;
        teammateCasePlayer.forceAimPoint = null;
    }

    // One frame of both player channels, read from the product's own maps.  The local channel is
    // keyed by the real Projectile, so the shot's own wire id is resolved through the shot record;
    // the remote channel is keyed by the product's own (slot,id) key, so that id is read straight
    // from the key.  A shot that has left its map has really ended, which is what makes the ending
    // record an observation instead of a bookkeeping guess.
    private void SampleTeammateCaseFrame()
    {
        teammateCaseLocalCurrent.Clear();
        teammateCaseRemoteCurrent.Clear();
        if (teammateCaseLocalMap != null)
        {
            foreach (DictionaryEntry entry in teammateCaseLocalMap)
            {
                Projectile projectile = entry.Key as Projectile;
                if (projectile == null || entry.Value == null) continue;
                string id = TeammateCaseLocalId(entry.Value);
                if (id == null)
                {
                    // A3 (#259): an unresolved identity is counted and attributed to the current turn,
                    // never silently dropped.
                    teammateCaseUnresolvedIdSamples++;
                    teammateCaseTurnUnresolvedSamples++;
                    continue;
                }
                teammateCaseLocalCurrent.Add(id);
                string previous;
                if (teammateCaseLocalIdByProjectile.TryGetValue(projectile, out previous) && previous == id) continue;
                teammateCaseLocalIdByProjectile[projectile] = id;
                teammateCaseLocalIds.Add(id);
                CountTeammateCaseShot(id, true);
            }
        }
        if (teammateCaseRemoteMap != null)
        {
            foreach (DictionaryEntry entry in teammateCaseRemoteMap)
            {
                ulong key;
                try { key = Convert.ToUInt64(entry.Key, CultureInfo.InvariantCulture); }
                catch (Exception) { continue; }
                string id = (key & 0xFFFFFFFFUL).ToString(CultureInfo.InvariantCulture);
                teammateCaseRemoteCurrent.Add(id);
                if (teammateCaseRemoteIds.Contains(id)) continue;
                teammateCaseRemoteIds.Add(id);
                CountTeammateCaseShot(id, false);
            }
        }
        ObserveTeammateCaseGun();
        RecordTeammateCaseFrameRow();
    }

    // #259 (A1/F5): the readiness sampler. Gun.IsReloading / Gun.ClipShotsRemaining are read from
    // the live gun every frame inside the turn's own pulse handover window; a reflection failure is
    // a named harness failure and never defaults to ready or not-ready.
    private void ObserveTeammateCaseGun()
    {
        if (teammateCaseGun == null || teammateCaseTelemetryMissing) return;
        try
        {
            Type gunType = teammateCaseGun.GetType();
            if (teammateCaseGunReloadingProperty == null && teammateCaseGunReloadingField == null)
            {
                teammateCaseGunReloadingProperty = AccessTools.Property(gunType, "IsReloading");
                if (teammateCaseGunReloadingProperty == null)
                    teammateCaseGunReloadingField = AccessTools.Field(gunType, "IsReloading");
            }
            if (teammateCaseGunClipProperty == null && teammateCaseGunClipField == null)
            {
                teammateCaseGunClipProperty = AccessTools.Property(gunType, "ClipShotsRemaining");
                if (teammateCaseGunClipProperty == null)
                    teammateCaseGunClipField = AccessTools.Field(gunType, "ClipShotsRemaining");
            }
            bool reloadingMember = teammateCaseGunReloadingProperty != null || teammateCaseGunReloadingField != null;
            bool clipMember = teammateCaseGunClipProperty != null || teammateCaseGunClipField != null;
            if (!reloadingMember || !clipMember)
            {
                teammateCaseTelemetryMissing = true;
                Log("HARNESS_FAIL TURN-TELEMETRY-MISSING gun=" + (teammateCaseGun == null ? "" : teammateCaseGun.name)
                    + " IsReloading=" + (reloadingMember ? 1 : 0)
                    + " ClipShotsRemaining=" + (clipMember ? 1 : 0));
                return;
            }
            object reloadingRaw = teammateCaseGunReloadingProperty != null
                ? teammateCaseGunReloadingProperty.GetValue(teammateCaseGun, null)
                : teammateCaseGunReloadingField.GetValue(teammateCaseGun);
            object clipRaw = teammateCaseGunClipProperty != null
                ? teammateCaseGunClipProperty.GetValue(teammateCaseGun, null)
                : teammateCaseGunClipField.GetValue(teammateCaseGun);
            bool reloading = reloadingRaw is bool && (bool)reloadingRaw;
            int clip = clipRaw == null ? int.MaxValue : Convert.ToInt32(clipRaw, CultureInfo.InvariantCulture);
            if (reloading) teammateCaseTurnSawReloading = true;
            if (clip <= 0) teammateCaseTurnSawEmptyClip = true;
            if (clip < teammateCaseTurnMinClip) teammateCaseTurnMinClip = clip;
        }
        catch (Exception)
        {
            teammateCaseTelemetryMissing = true;
            Log("HARNESS_FAIL TURN-TELEMETRY-MISSING gun=" + (teammateCaseGun == null ? "" : teammateCaseGun.name) + " exception reading readiness");
        }
    }
    private void CountTeammateCaseShot(string id, bool local)
    {
        if (teammateCaseCurrentTurn < 0 || teammateCaseTurnLocalCount == null
            || teammateCaseCurrentTurn >= teammateCaseTurnLocalCount.Count) return;
        if (local)
        {
            teammateCaseTurnLocalCount[teammateCaseCurrentTurn]++;
            teammateCaseTurnLocal[teammateCaseCurrentTurn].Add(id);
        }
        else
        {
            teammateCaseTurnRemoteCount[teammateCaseCurrentTurn]++;
            teammateCaseTurnRemote[teammateCaseCurrentTurn].Add(id);
        }
    }

    // The id the product itself gave this local shot.  Resolved through the shot record's own
    // frame, the same member the existing motion trace reads; a type that does not declare it
    // fails loudly instead of silently dropping an identity.
    private string TeammateCaseLocalId(object shot)
    {
        if (shot == null) return null;
        if (teammateCaseShotFrame == null)
            teammateCaseShotFrame = TeammateCaseField(shot.GetType(), "frame");
        object frame = teammateCaseShotFrame.GetValue(shot);
        if (frame == null) return null;
        if (teammateCaseFrameId == null)
            teammateCaseFrameId = TeammateCaseField(frame.GetType(), "id");
        return ((uint)teammateCaseFrameId.GetValue(frame)).ToString(CultureInfo.InvariantCulture);
    }

    private static FieldInfo TeammateCaseField(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field;
    }

    private void RecordTeammateCaseFrameRow()
    {
        if (teammateCaseFrameRows == null) return;
        if (teammateCaseFrameRows.Count >= TeammateCaseFrameRowCap) { teammateCaseFrameRowDrops++; return; }
        teammateCaseFrameRows.Add(Time.realtimeSinceStartup.ToString("F4", CultureInfo.InvariantCulture)
            + "\t" + projectileCasePhase
            + "\t" + Time.frameCount
            + "\t" + teammateCaseLocalCurrent.Count
            + "\t" + teammateCaseRemoteCurrent.Count
            + "\t" + teammateCaseLocalIds.Count
            + "\t" + teammateCaseRemoteIds.Count);
    }

    // #259: the per-turn rows are also published as plain text, because JsonUtility silently dropped
    // the turnRows array field; one row per turn is always auditable.
    private void WriteTeammateCaseTurnRows()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "teammate-case-turns.tsv")))
        {
            writer.WriteLine("turn	shooter	bullets	remoteCreated	sawReloading	minClip	unresolved	class	seconds");
            if (teammateCaseTurns == null) return;
            foreach (TeammateCaseTurnEvidence row in teammateCaseTurns)
            {
                writer.WriteLine(row.turn.ToString(CultureInfo.InvariantCulture) + "\t" + row.shooter
                    + "\t" + row.localCreated.ToString(CultureInfo.InvariantCulture)
                    + "\t" + row.remoteCreated.ToString(CultureInfo.InvariantCulture)
                    + "\t" + (row.sawReloading ? 1 : 0)
                    + "\t" + row.minClip.ToString(CultureInfo.InvariantCulture)
                    + "\t" + row.unresolvedSamples.ToString(CultureInfo.InvariantCulture)
                    + "\t" + row.turnClass
                    + "\t" + row.seconds.ToString("F4", CultureInfo.InvariantCulture));
            }
        }
    }
    private int TeammateCaseTurnRowCount()
    {
        string path = Path.Combine(output, "teammate-case-turns.tsv");
        return File.Exists(path) ? Math.Max(0, File.ReadAllLines(path).Length - 1) : 0;
    }
    private void WriteTeammateCaseFrames()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "teammate-case-frames.tsv")))
        {
            // localShots/teammateShots are the live counts at that frame; localSeen/teammateSeen are
            // the running totals this run has really seen, so a shot that ended mid-case stays
            // visible as an identity even after its map entry is gone.
            writer.WriteLine("seconds\tphase\tframe\tlocalShots\tteammateShots\tlocalSeen\tteammateSeen");
            if (teammateCaseFrameRows == null) return;
            foreach (string row in teammateCaseFrameRows) writer.WriteLine(row);
        }
    }

    private void WriteTeammateCaseEvidence(string status, int issue)
    {
        string[] ended = TeammateProjectileCasePlan.Missing(teammateCaseLocalIds.ToArray(),
            new List<string>(teammateCaseLocalCurrent).ToArray());
        TeammateCaseEvidence evidence = new TeammateCaseEvidence {
            caseId = projectileCaseName, role = role, status = status, issue = issue,
            boundary = TeammateCaseBoundary,
            gun = teammateCaseGun == null ? null : teammateCaseGun.name,
            gunId = teammateCaseGun == null ? -1 : teammateCaseGun.PickupObjectId,
            gunStyle = teammateCaseGun == null || teammateCaseGun.DefaultModule == null ? null
                : teammateCaseGun.DefaultModule.shootStyle.ToString(),
            gunCooldown = teammateCaseGun == null || teammateCaseGun.DefaultModule == null ? 0f
                : teammateCaseGun.DefaultModule.cooldownTime,
            requestedPulses = teammateCasePulses, requestedSeconds = teammateCaseRequestedSeconds,
            turns = teammateCaseTurns == null ? 0 : teammateCaseTurns.Count,
            localPulses = teammateCaseLocalPulses,
            remotePulses = teammateCasePulses - teammateCaseLocalPulses,
            turnSeconds = teammateCaseTurnSeconds,
            observedSeconds = projectileCaseStarted == 0f ? 0f : Time.realtimeSinceStartup - projectileCaseStarted,
            arenaRequested = caseArenaRequested, arenaValidated = caseArenaValidated,
            arenaIdentity = caseArenaIdentity, arenaProblem = caseArenaProblem, roomName = caseArenaRoomName,
            drainObserved = teammateCaseDrainObserved, inputRestored = teammateCaseInputRestored,
            collisionAndDamageUnmodified = true,
            localFired = teammateCaseLocalIds.Count,
            localEnded = ended.Length,
            localStillAlive = teammateCaseLocalCurrent.Count,
            remoteObserved = teammateCaseRemoteIds.Count,
            remoteEnded = teammateCaseRemoteIds.Count - teammateCaseRemoteCurrent.Count,
            remoteStillAlive = teammateCaseRemoteCurrent.Count,
            emptyShooterTurns = teammateCaseEmptyShooterTurns,
            notReadyShooterTurns = teammateCaseNotReadyShooterTurns,
            notReadyReasons = teammateCaseNotReadyReasons.ToArray(),
            unresolvedIdSamples = teammateCaseUnresolvedIdSamples,
            frameRows = teammateCaseFrameRows == null ? 0 : teammateCaseFrameRows.Count,
            frameRowDrops = teammateCaseFrameRowDrops,
            localIds = teammateCaseLocalIds.ToArray(),
            observedIds = teammateCaseRemoteIds.ToArray(),
            endedIds = ended,
            aliveIds = new List<string>(teammateCaseLocalCurrent).ToArray(),
            peerReceiptPresent = teammateCasePeerPresent,
            peerReceiptFailure = teammateCasePeerFailure,
            peerPulses = teammateCasePeer == null ? 0 : teammateCasePeer.pulses,
            peerLocalFired = teammateCasePeer == null ? 0 : teammateCasePeer.localFired,
            peerObservedRemote = teammateCasePeer == null ? 0 : teammateCasePeer.observedRemote,
            peerLocalEnded = teammateCasePeer == null ? 0 : teammateCasePeer.localEnded,
            peerRemoteEnded = teammateCasePeer == null ? 0 : teammateCasePeer.remoteEnded,
            peerFiredIds = teammateCasePeer == null ? new string[0] : teammateCasePeer.firedIds,
            peerObservedIds = teammateCasePeer == null ? new string[0] : teammateCasePeer.observedIds,
            matchedIds = TeammateProjectileCasePlan.Matched(teammateCasePeer == null ? new string[0] : teammateCasePeer.firedIds,
                teammateCaseRemoteIds.ToArray()),
            unobservedIds = TeammateProjectileCasePlan.Missing(teammateCasePeer == null ? new string[0] : teammateCasePeer.firedIds,
                teammateCaseRemoteIds.ToArray()),
            peerUnobservedIds = TeammateProjectileCasePlan.Missing(teammateCaseLocalIds.ToArray(),
                teammateCasePeer == null ? new string[0] : teammateCasePeer.observedIds),
            turnRows = teammateCaseTurns == null ? new TeammateCaseTurnEvidence[0] : teammateCaseTurns.ToArray()
        };
        File.WriteAllText(Path.Combine(output, "teammate-case.json"), JsonUtility.ToJson(evidence, true));
        WriteTeammateCaseTurnRows();
    }

    // The case driver.  The real native gun, the player's own input path and the product's own
    // two shot maps are the whole measurement; nothing here authors a bullet or a position.
    private IEnumerator TeammateProjectileCaseChecks()
    {
        string name = projectileCaseName;
        int count = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
        // The wave mode is read and validated, so a launch that asks for a mode this entry cannot
        // run is refused here instead of being published as the mode that ran.
        waveMode = ProjectileCaseWavePlan.ParseMode(Arg("-etgm-projectile-wave-mode"));
        // This entry has no authored wave schedule at all, so the deterministic overlap mode is not
        // something it can run. A script-overlap request is refused loudly: accepting it and writing
        // it into the shared record would let an overlap request read as an overlap observation of a
        // schedule that never existed.
        Check(waveMode == ProjectileCaseWavePlan.ModeLegacy,
            projectileCaseName + " has no wave schedule; the requested wave mode must be " + ProjectileCaseWavePlan.ModeLegacy
            + ", got " + waveMode);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        caseArenaRoomName = room.GetRoomName();
        // The same venue rule the other case uses: an arena request may only measure in the arena it
        // requested, and a request that was not established fails instead of quietly measuring in a
        // natural room.
        caseArenaRequested = ProjectileInstanceArena.Enabled;
        if (caseArenaRequested)
        {
            string arenaProblem;
            caseArenaValidated = ProjectileInstanceArena.Validate(room, out arenaProblem,
                out caseArenaRoomIndex, out caseArenaPrototypeIndex);
            caseArenaProblem = arenaProblem;
            caseArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            Log("TEAMMATE-CASE-ARENA room=" + caseArenaRoomName + " " + caseArenaIdentity
                + " roomIndex=" + caseArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                + " prototypeIndex=" + caseArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                + " identity=" + (caseArenaValidated ? 1 : 0)
                + (caseArenaValidated ? "" : " problem=" + caseArenaProblem));
        }
        Vector2 center = room.area.UnitCenter;
        string roomFailure;
        bool roomAccepted = ProjectileInstanceArenaPlan.CaseRoomAccepted(caseArenaRequested,
            caseArenaValidated, room.area.dimensions.x, room.area.dimensions.y, out roomFailure);
        Check(roomAccepted, "teammate case room " + room.area.dimensions.x.ToString(CultureInfo.InvariantCulture)
            + "x" + room.area.dimensions.y.ToString(CultureInfo.InvariantCulture)
            + (caseArenaRequested ? " is the requested fixture arena" : " has a clear bounded arena")
            + (roomFailure == null ? "" : ": " + roomFailure));
        Check(!player.healthHaver.PreventAllDamage, "teammate case keeps normal damage authority");
        Gun gun = player.CurrentGun;
        Check(gun != null && gun.DefaultModule != null, "teammate case local shooter has a real gun and module");
        ProjectileModule.ShootStyle style = gun.DefaultModule.shootStyle;
        // Admission for the basic gun-bullet main path: a charged gun fires on release of a full
        // charge and a beam is not a bullet at all, so neither can be sampled by a short pulse.
        // Refused loudly here rather than published as a green zero-sample.
        Check(style != ProjectileModule.ShootStyle.Charged && style != ProjectileModule.ShootStyle.Beam,
            "teammate case fires the basic gun-bullet main path: gun="
            + gun.PickupObjectId.ToString(CultureInfo.InvariantCulture) + " name=" + gun.name
            + " style=" + style.ToString() + " shots=" + gun.CurrentAmmo.ToString(CultureInfo.InvariantCulture));
        float oldMaximum = player.healthHaver.GetMaxHealth(), oldHealth = player.healthHaver.GetCurrentHealth();
        teammateCasePlayer = player;
        teammateCaseGun = gun;
        teammateCaseAim = center + new Vector2(0f, 3.5f);
        teammateCasePulses = count;
        teammateCaseRequestedSeconds = seconds;
        teammateCaseTurnSeconds = TeammateProjectileCasePlan.TurnSeconds(count, seconds);
        teammateCaseLocalPulses = TeammateProjectileCasePlan.PulsesForRole(count, role);
        teammateCaseLocalMap = Field<IDictionary>("localPlayerShots");
        teammateCaseRemoteMap = Field<IDictionary>("teammateShots");
        Check(teammateCaseLocalMap != null && teammateCaseRemoteMap != null,
            "the product really carries both player-shot channels");
        projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
        projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        teammateCaseTurns = new List<TeammateCaseTurnEvidence>(count);
        teammateCaseTurnLocal = new List<List<string>>(count);
        teammateCaseTurnRemote = new List<List<string>>(count);
        teammateCaseTurnLocalCount = new List<int>(count);
        teammateCaseTurnRemoteCount = new List<int>(count);
        for (int i = 0; i < count; i++)
        {
            teammateCaseTurnLocal.Add(new List<string>());
            teammateCaseTurnRemote.Add(new List<string>());
            teammateCaseTurnLocalCount.Add(0);
            teammateCaseTurnRemoteCount.Add(0);
        }
        teammateCaseFrameRows = new List<string>(4000);
        string peerRole = null;
        foreach (string participant in roles)
            if (participant != role) peerRole = participant;
        Check(peerRole != null, "the teammate case runs with exactly one other peer");
        try
        {
            RequestFixtureHealth();
            player.WarpToPoint(center + new Vector2(role == "A" ? -1.2f : 1.2f, -3.5f), false, true);
            // Both peers settle in the room before anything is fired, then the case's own window
            // opens through the one real phase entry point, so the interval that carries the
            // switches is published instead of dropped.
            yield return Barrier("teammate-case-ready");
            projectileCaseFrames.Clear();
            projectileCaseFrameDrops = 0;
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("teammate-case-idle");
            BeginProjectileCasePhase(2);
            teammateCaseActive = true;
            Log("TEAMMATE-CASE begin " + TeammateProjectileCasePlan.Describe(projectileCaseName, role, count, seconds)
                + " gun=" + gun.PickupObjectId.ToString(CultureInfo.InvariantCulture) + " name=" + gun.name
                + " style=" + style.ToString()
                + " health=100 normal-damage=true teammate-channel=true pulses-is-not-bullet-count=true");
            for (int turn = 0; turn < count; turn++)
            {
                string shooter = TeammateProjectileCasePlan.ShooterForTurn(turn);
                // The observation gate: a peer only enters a turn's window after both peers have
                // arrived here, so the observing side is already sampling before the first bullet
                // of that turn can exist.  This is the existing bounded rendezvous, not a new one.
                yield return Barrier("teammate-case-turn" + turn.ToString(CultureInfo.InvariantCulture));
                teammateCaseCurrentTurn = turn;
                teammateCaseTurnStart = Time.realtimeSinceStartup;
                teammateCaseTurnSawReloading = false;
                teammateCaseTurnSawEmptyClip = false;
                teammateCaseTurnMinClip = int.MaxValue;
                teammateCaseTurnUnresolvedSamples = 0;
                float until = teammateCaseTurnStart + teammateCaseTurnSeconds;
                float releaseAt = teammateCaseTurnStart + TeammateProjectileCasePlan.PulseSeconds;
                bool released = role != shooter;
                if (!released) SetTeammateTrigger(true);
                while (Time.realtimeSinceStartup < until)
                {
                    if (!released && Time.realtimeSinceStartup >= releaseAt)
                    {
                        SetTeammateTrigger(false);
                        released = true;
                    }
                    SampleTeammateCaseFrame();
                    yield return null;
                }
                if (!released) SetTeammateTrigger(false);
                SampleTeammateCaseFrame();
                int turnLocalCreated = teammateCaseTurnLocalCount[turn];
                int turnRemoteCreated = teammateCaseTurnRemoteCount[turn];
                if (role == shooter && teammateCaseTelemetryMissing)
                {
                    // F5 (#259): a reflection failure is a named harness failure; it must never be
                    // published as a defaulted ready or not-ready turn.
                    throw new InvalidOperationException("HARNESS_FAIL TURN-TELEMETRY-MISSING turn="
                        + turn.ToString(CultureInfo.InvariantCulture) + " gun=" + gun.name);
                }
                string turnClass = role == shooter
                    ? TeammateProjectileCasePlan.ShooterTurnClass(turnLocalCreated > 0,
                        teammateCaseTurnSawReloading, teammateCaseTurnSawEmptyClip)
                    : TeammateProjectileCasePlan.TurnClassObserver;
                string notReadyReason = TeammateProjectileCasePlan.NotReadyReason(turnClass);
                int turnMinClip = teammateCaseTurnMinClip == int.MaxValue ? -1 : teammateCaseTurnMinClip;
                teammateCaseTurns.Add(new TeammateCaseTurnEvidence {
                    turn = turn, shooter = shooter,
                    localCreated = turnLocalCreated,
                    remoteCreated = turnRemoteCreated,
                    localIds = TeammateProjectileCasePlan.Join(teammateCaseTurnLocal[turn]),
                    remoteIds = TeammateProjectileCasePlan.Join(teammateCaseTurnRemote[turn]),
                    seconds = Time.realtimeSinceStartup - teammateCaseTurnStart,
                    sawReloading = teammateCaseTurnSawReloading, minClip = turnMinClip,
                    unresolvedSamples = teammateCaseTurnUnresolvedSamples, turnClass = turnClass
                });
                if (role == shooter && notReadyReason != "")
                {
                    // A2 (#259): an observed reload/empty-clip window is not a product miss, but it
                    // is always recorded with its own reason.
                    teammateCaseNotReadyShooterTurns++;
                    teammateCaseNotReadyReasons.Add("turn=" + turn.ToString(CultureInfo.InvariantCulture)
                        + ":" + notReadyReason);
                }
                else if (role == shooter && TeammateProjectileCasePlan.ShooterTurnFails(turnClass))
                {
                    // The pulse really went out and produced nothing while the gun was ready: recorded
                    // per turn, so a request can never be published as a firing.
                    teammateCaseEmptyShooterTurns++;
                    teammateCaseUnresolvedInEmptyTurns += teammateCaseTurnUnresolvedSamples;
                    Log("TEAMMATE-CASE turn-without-a-bullet turn=" + turn.ToString(CultureInfo.InvariantCulture)
                        + " pulse=" + TeammateProjectileCasePlan.PulseSeconds.ToString("F3", CultureInfo.InvariantCulture)
                        + " gun=" + gun.name
                        + " unresolved=" + teammateCaseTurnUnresolvedSamples.ToString(CultureInfo.InvariantCulture));
                }
                Log("TEAMMATE-CASE turn-summary turn=" + turn.ToString(CultureInfo.InvariantCulture)
                    + " shooter=" + shooter
                    + " bullets=" + turnLocalCreated.ToString(CultureInfo.InvariantCulture)
                    + " sawReloading=" + (teammateCaseTurnSawReloading ? 1 : 0)
                    + " minClip=" + turnMinClip.ToString(CultureInfo.InvariantCulture)
                    + " unresolved=" + teammateCaseTurnUnresolvedSamples.ToString(CultureInfo.InvariantCulture)
                    + " class=" + turnClass);
            }
            // One more frame with the pulse consumer still installed: the release edge the last
            // pulse left is consumed by the engine exactly once, and only then is the borrowed
            // input given back.  Every later sample runs with the player's input already restored.
            SetTeammateTrigger(false);
            SampleTeammateCaseFrame();
            yield return null;
            ReleaseTeammateInput();
            teammateCaseInputRestored = true;
            // The drain: the world is given a bounded chance to retire every bullet this case
            // produced, and the outcome is recorded either way.  The drain window is the phase-2
            // window's own tail, so the frame distribution still describes the real load.
            float drainDeadline = Time.realtimeSinceStartup + TeammateProjectileCasePlan.DrainGraceSeconds;
            while (true)
            {
                SampleTeammateCaseFrame();
                if (teammateCaseLocalCurrent.Count == 0 && teammateCaseRemoteCurrent.Count == 0)
                {
                    teammateCaseDrainObserved = true;
                    break;
                }
                if (Time.realtimeSinceStartup >= drainDeadline) break;
                yield return null;
            }
            Log("TEAMMATE-CASE drain observed=" + teammateCaseDrainObserved
                + " local-alive=" + teammateCaseLocalCurrent.Count
                + " teammate-alive=" + teammateCaseRemoteCurrent.Count);
            // The real receipt this peer produced, written under its own role name, then the
            // existing barrier, then the other peer's own file read back.
            TeammateCaseReceipt.Fields mine = new TeammateCaseReceipt.Fields {
                role = role, pulses = teammateCaseLocalPulses, localFired = teammateCaseLocalIds.Count,
                localEnded = teammateCaseLocalIds.Count - teammateCaseLocalCurrent.Count,
                observedRemote = teammateCaseRemoteIds.Count,
                remoteEnded = teammateCaseRemoteIds.Count - teammateCaseRemoteCurrent.Count,
                drainObserved = teammateCaseDrainObserved,
                firedIds = teammateCaseLocalIds.ToArray(), observedIds = teammateCaseRemoteIds.ToArray()
            };
            TeammateCaseReceipt.Write(root, mine);
            Log("TEAMMATE-CASE receipt-written role=" + role
                + " pulses=" + mine.pulses.ToString(CultureInfo.InvariantCulture)
                + " fired=" + mine.localFired.ToString(CultureInfo.InvariantCulture)
                + " ended=" + mine.localEnded.ToString(CultureInfo.InvariantCulture)
                + " observed=" + mine.observedRemote.ToString(CultureInfo.InvariantCulture)
                + " ids=" + TeammateCaseReceipt.Format(mine).Replace('\n', ';'));
            yield return Barrier("teammate-case-receipts");
            teammateCasePeerPresent = TeammateCaseReceipt.TryRead(root, peerRole,
                out teammateCasePeer, out teammateCasePeerFailure);
            Log("TEAMMATE-CASE receipt-read role=" + peerRole + " present=" + teammateCasePeerPresent
                + (teammateCasePeerPresent ? "" : " failure=" + teammateCasePeerFailure));
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3.5f);
            SampleTeammateCaseFrame();
            WriteTeammateCaseFrames();
            bool accept = TeammateProjectileCasePlan.Accepts(teammateCaseLocalIds.Count, teammateCaseRemoteIds.Count);
            WriteTeammateCaseEvidence(accept ? "OBSERVED_PENDING_CHECKS" : "FAIL_TEAMMATE_COUNTS", issue);
            WriteProjectileCaseEvidenceForCase(accept ? "OBSERVED_PENDING_CHECKS" : "FAIL_TEAMMATE_COUNTS",
                name, count, issue, TeammateCaseBoundary);
            yield return Barrier("teammate-case-evidence");
            Check(projectileCaseFrameDrops == 0 && teammateCaseFrameRowDrops == 0,
                "the bounded case observations have no overflow: frameDrops="
                + projectileCaseFrameDrops.ToString(CultureInfo.InvariantCulture)
                + " teammateFrameDrops=" + teammateCaseFrameRowDrops.ToString(CultureInfo.InvariantCulture));
            Check(teammateCaseLocalIds.Count > 0,
                "the real player gun really fired through the player's own input path: localFired="
                + teammateCaseLocalIds.Count.ToString(CultureInfo.InvariantCulture)
                + " pulses=" + teammateCaseLocalPulses.ToString(CultureInfo.InvariantCulture)
                + " gun=" + gun.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "/" + gun.name);
            Check(teammateCaseRemoteIds.Count > 0,
                "this peer really observed the other peer's bullets: teammateShots="
                + teammateCaseRemoteIds.Count.ToString(CultureInfo.InvariantCulture));
            int turnRowCount = TeammateCaseTurnRowCount();
            Check(teammateCaseEmptyShooterTurns == 0 && turnRowCount == count,
                "every ready shooter turn really produced at least one bullet: turnsWithoutABullet="
                + teammateCaseEmptyShooterTurns.ToString(CultureInfo.InvariantCulture)
                + " notReady=" + teammateCaseNotReadyShooterTurns.ToString(CultureInfo.InvariantCulture)
                + " of " + teammateCaseLocalPulses.ToString(CultureInfo.InvariantCulture)
                + " turnRows=" + turnRowCount.ToString(CultureInfo.InvariantCulture)
                + " of " + count.ToString(CultureInfo.InvariantCulture)
                + " unresolvedInEmptyTurns=" + teammateCaseUnresolvedInEmptyTurns.ToString(CultureInfo.InvariantCulture));
            Check(teammateCaseNotReadyShooterTurns == teammateCaseNotReadyReasons.Count,
                "every not-ready shooter turn carries its own reason: reasons="
                + TeammateProjectileCasePlan.Join(teammateCaseNotReadyReasons));
            Check(teammateCaseDrainObserved,
                "every bullet this case produced really left the world within the drain window: local-alive="
                + teammateCaseLocalCurrent.Count.ToString(CultureInfo.InvariantCulture)
                + " teammate-alive=" + teammateCaseRemoteCurrent.Count.ToString(CultureInfo.InvariantCulture)
                + " localIds=" + TeammateProjectileCasePlan.Join(new List<string>(teammateCaseLocalCurrent))
                + " remoteIds=" + TeammateProjectileCasePlan.Join(new List<string>(teammateCaseRemoteCurrent)));
            Check(teammateCasePeerPresent,
                "the other peer really published its own receipt: " + teammateCasePeerFailure);
            Check(teammateCasePeerPresent && teammateCasePeer.localFired > 0 && teammateCasePeer.observedRemote > 0,
                "the other peer's own receipt reports real firing and real observation");
            string[] matched = TeammateProjectileCasePlan.Matched(teammateCasePeer.firedIds,
                teammateCaseRemoteIds.ToArray());
            int peerFiredUnobserved = teammateCasePeer.firedIds.Length - matched.Length;
            Check(matched.Length > 0,
                "ids the other peer really fired arrived here: matched=" + matched.Length.ToString(CultureInfo.InvariantCulture)
                + " of " + teammateCasePeer.firedIds.Length.ToString(CultureInfo.InvariantCulture)
                + " unobserved=" + peerFiredUnobserved.ToString(CultureInfo.InvariantCulture));
            WriteTeammateCaseEvidence("OBSERVED_REVIEW_REQUIRED", issue);
            WriteProjectileCaseEvidenceForCase("OBSERVED_REVIEW_REQUIRED", name, count, issue, TeammateCaseBoundary);
            yield return Barrier("teammate-case-complete");
        }
        finally
        {
            // Phase 0 closes the series: the next series arms its own baseline instead of spanning
            // the gap that follows this case.
            BeginProjectileCasePhase(0);
            ReleaseTeammateInput();
            WriteTeammateCaseFrames();
            if (!File.Exists(Path.Combine(output, "projectile-case.json")))
                WriteProjectileCaseEvidenceForCase("FAIL_OR_INTERRUPTED", name, count, issue, TeammateCaseBoundary);
            if (player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(oldMaximum);
                player.healthHaver.ForceSetCurrentHealth(Math.Min(oldHealth, player.healthHaver.GetCurrentHealth()));
            }
        }
    }
}
#endif
