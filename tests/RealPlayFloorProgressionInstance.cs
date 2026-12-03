// U6 floor progression: a per-floor 1..5 native fixture for the floor-transition work.
//
// What this entry does (and deliberately does not do):
//   * The only floor changes it drives are the game's own objects. Floor 1 is entered through the
//     foyer door (FoyerGungeonDoor.OnTriggered -> HandleLoading -> DelayedLoadNextLevel,
//     decompiled/FoyerGungeonDoor.cs:28-53,78-129). Every later floor is reached by defeating that
//     floor's native boss, walking through the boss room's native connection to data.Exit, and
//     boarding the native ElevatorDepartureController in the exit room
//     (decompiled/ElevatorDepartureController.cs:416-472 -> 494-513 -> 287-341 -> 333). If a floor
//     carries an ExitController instead of an elevator, its native collision path is used
//     (decompiled/ExitController.cs:39-47). Neither GameManager.LoadNextLevel, WarpToPoint for a
//     floor change, nor a write to hostFloorCounter/myFloor is used as a shortcut.
//   * The fixture does not claim that the real path is complete when it is not. A floor whose
//     elevator/door cannot be reached fails at that floor, with both peers' values in the receipt;
//     it never skips the floor and continues upward.
//   * Per floor it records each peer's floorCounter, foyer, nativeFloorReady and the moment it
//     entered the floor; the two FLOOR-FINGERPRINT layout= values; the DUNGEON-LAYOUT sha= and
//     localBuilder values; both FLOOR-TIMING load-end lines (host and client), with the client's
//     descriptorToLoadStartMs and startup=[timerMs,snapshotWaitMs,prepareMs] split out; and the
//     host-ready -> client-ready delta on the shared wall clock.
//   * The product log lines are read from the product's own auto-flushed etgm_logs/etgm_pid<pid>.log
//     file while the game runs; they are the observed values, not values reconstructed from the
//     fixture's counters. The two peers exchange their own local observations through the shared
//     run root so each receipt carries both ends of a floor.
//   * The combat input is the existing native combat driver (CombatTick/WalkCombatRoom/CombatRoute).
//     The fixture raises the health window (fixtureHealthMaximum) and adds the verified native
//     Mask_Gun prefab once on floor 1 (fixtureGunId/fixtureGunName); it does not enable god mode or
//     disable damage/collision.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool FloorProgressionMode { get { return Arg("-etgm-floor-progression") == "true"; } }
    // Test-only direct boss entry (ETGM_DIRECT_BOSS=1): warp to the product's meeting point and let
    // the assembly board both peers. The host can commit before the fixture samples "inside the
    // meeting circle", so that one observation is relaxed; phase/landing/boarding/intro are still
    // required by BossAssemblyHandshake.
    private bool DirectBossMode { get { return Environment.GetEnvironmentVariable("ETGM_DIRECT_BOSS") == "1"; } }

    private int FloorProgressionRequestedFloors
    {
        get
        {
            int value;
            if (!int.TryParse(Arg("-etgm-progression-floors") ?? "5", NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value)) return 5;
            return value < 1 ? 1 : (value > 6 ? 6 : value);
        }
    }

    private float FloorProgressionSeconds
    {
        get
        {
            float value;
            if (!float.TryParse(Arg("-etgm-progression-seconds") ?? "300", NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)) return 300f;
            if (value < 30f) return 30f;
            if (value > 900f) return 900f;
            return value;
        }
    }

    [Serializable]
    private sealed class ProgressionPeerSnapshot
    {
        public int schema = 1;
        public string role = "";
        public int floor;
        public int floorCounter;
        public bool foyer;
        public bool nativeFloorReady;
        public string loadingObservedUtc = "";
        public string readyUtc = "";
        public string fingerprint = "";
        public string fingerprints = "";
        public string fingerprintLine = "";
        public string dungeonSha = "";
        public string dungeonShas = "";
        public string localBuilder = "";
        public string dungeonLine = "";
        public string hostTimingLine = "";
        public string clientTimingLine = "";
        public string hostPeerReadyLine = "";
        public string clientReadySentLine = "";
        public int transitionLines;
        public string transitionTerminalLine = "";
    }

    [Serializable]
    private sealed class ProgressionFloorEvidence
    {
        public int floor;
        public string role = "";
        public int floorCounter;
        public bool foyer;
        public bool nativeFloorReady;
        public string loadingObservedUtc = "";
        public string readyUtc = "";
        public string fingerprint = "";
        public string fingerprints = "";
        public string fingerprintLine = "";
        public string dungeonSha = "";
        public string dungeonShas = "";
        public string localBuilder = "";
        public string dungeonLine = "";
        public string timingHostLine = "";
        public string timingClientLine = "";
        public string timingHostFields = "";
        public string timingClientFields = "";
        public string descriptorToLoadStartMs = "";
        public string startupTimerMs = "";
        public string startupSnapshotWaitMs = "";
        public string startupPrepareMs = "";
        public string hostPeerReadyLine = "";
        public string clientReadySentLine = "";
        public int transitionLines;
        public string transitionTerminalLine = "";
        public string peerRole = "";
        public int peerFloorCounter = -1;
        public bool peerFoyer;
        public bool peerNativeFloorReady;
        public string peerReadyUtc = "";
        public string peerFingerprint = "";
        public string peerFingerprints = "";
        public string peerDungeonSha = "";
        public string peerDungeonShas = "";
        public bool dungeonShaAgree;
        public string peerLocalBuilder = "";
        public string peerTimingHostLine = "";
        public string peerTimingClientLine = "";
        public string peerDescriptorToLoadStartMs = "";
        public string hostReadyToClientReadyMs = "";
        public string criteria = "";
        public string failure = "";
        public bool passed;
    }

    [Serializable]
    private sealed class ProgressionDeparture
    {
        public int floor;
        public string kind = "";
        public string objectName = "";
        public string startedUtc = "";
        public string counterAfter = "";
    }

    // The boss-door assembly the multiplayer product requires before a FLOOR_BOSS room admits
    // anyone. Every value here is observed from the product's own ledger or from native state; the
    // fixture never warps a bot, never writes a gate and never opens the door itself.
    [Serializable]
    private sealed class ProgressionBossAssembly
    {
        public int floor;
        public string role = "";
        public bool passed;
        public string criteria = "";
        public string failure = "";
        public bool gateFound;
        public int phase = -1;
        public int present;
        public int required;
        public int acknowledgements;
        public long token;
        public int slot = -1;
        public bool client;
        public string radius = "";
        public string meeting = "";
        public string closestMeeting = "";
        public string landing = "";
        // Which cell of gate.landing was read ("slot=0"/"slot=1"), and why it could not be read when
        // it could not. Never empty: an unreadable cell is published as a reason, not as silence.
        public int landingSlot = -1;
        public string landingRead = "";
        public string distanceToLanding = "";
        public string distanceToLandingReason = "";
        // Client staging while the host's own slot is not counted yet ("none"/"hold"/"released-*").
        public string staging = "none";
        public string stagedMs = "0";
        public bool insideMeetingCircle;
        public bool roomEntered;
        public bool boarded;
        public bool introObserved;
        public bool bypassed;
        public long introsStarted;
        public long boardingsApplied;
        public string waitedMs = "";
        // The same observation published by the other end, read back from its own snapshot file so one
        // receipt carries both ends' counters instead of a single process's local counter.
        public string peerRole = "";
        public string peerRecord = "missing";
        public string peerSlot = "";
        public bool peerPassed;
        public int peerPhase = -1;
        public int peerPresent;
        public int peerRequired;
        public int peerAcknowledgements;
        public string peerClosestMeeting = "";
        public string peerLanding = "";
        public string peerDistanceToLanding = "";
        public string peerDistanceToLandingReason = "";
        public string peerStaging = "";
        public long peerIntrosStarted = -1;
        public long peerBoardingsApplied = -1;
        public string peerWaitedMs = "";
        public string peerFailure = "";
    }

    // One end's own boss-assembly observation, exchanged through the shared run root. It exists so a
    // receipt can report the other end's boardingsApplied/introsStarted/distance as well; every value
    // is the peer's own observation, never reconstructed here.
    [Serializable]
    private sealed class ProgressionAssemblyPeer
    {
        public int schema = 1;
        public string role = "";
        public int floor;
        public int slot = -1;
        public bool client;
        public bool passed;
        public int phase = -1;
        public int present;
        public int required;
        public int acknowledgements;
        public string closestMeeting = "";
        public string landing = "";
        public string distanceToLanding = "";
        public string distanceToLandingReason = "";
        public string staging = "";
        public long introsStarted = -1;
        public long boardingsApplied = -1;
        public string waitedMs = "";
        public string failure = "";
    }

    [Serializable]
    private sealed class ProgressionReceipt
    {
        public int schema = 1;
        public string mode = "floor-progression";
        public string role = "";
        public int floorsRequested;
        public int seconds;
        public string startedUtc = "";
        public string completedUtc = "";
        public string status = "INCOMPLETE";
        public int failedFloor;
        public string failure = "";
        public string stage = "";
        // #245: flat attribution fields. JsonUtility silently drops arrays of private nested classes
        // (test_floor_progression_native.ps1:153-159), so every new field stays a primitive/string and
        // the existing nested per-floor evidence keeps its shape.
        public string failureKind = "";
        public string failurePhase = "";
        public string failureRoom = "";
        public string failureTarget = "";
        public string failureGoal = "";
        public string failureNearest = "";
        public string failureNext = "";
        public string failureDoor = "";
        public bool failureSealed;
        public int failureElapsedMs;
        public int failureDeadlineSeconds;
        public string failureLine = "";
        public string failureLastPosition = "";
        public string failureSignals = "";
        public long layoutMismatches;
        public float fixtureHealthMaximum;
        public int fixtureGunId;
        public string fixtureGunName = "";
        public int combatShots;
        public int combatHits;
        public double combatMoved;
        public int combatBossesSeen;
        public int combatFloors;
        public int combatTransitions;
        public bool nativeUnityExecution = true;
        public bool directFloorLoads;
        public bool fixtureWarps;
        public ProgressionFloorEvidence[] floors = new ProgressionFloorEvidence[0];
        public ProgressionDeparture[] departures = new ProgressionDeparture[0];
        public ProgressionBossAssembly[] assemblies = new ProgressionBossAssembly[0];
    }

    [Serializable]
    private sealed class ProgressionFailure
    {
        public string role = "";
        public int floor;
        public string reason = "";
        public string detail = "";
        public string utc = "";
    }

    private readonly List<ProgressionFloorEvidence> progressionFloors =
        new List<ProgressionFloorEvidence>();
    private readonly List<ProgressionDeparture> progressionDepartures =
        new List<ProgressionDeparture>();
    private readonly List<ProgressionBossAssembly> progressionAssemblies =
        new List<ProgressionBossAssembly>();
    private readonly List<string> progressionProductLines = new List<string>();
    private string progressionStartedUtc = "";
    private string progressionStatus = "INCOMPLETE";
    private string progressionStage = "startup";
    private string progressionFailureReason = "";
    private string progressionFailureDetail = "";
    private string progressionFloorLoadingObservedUtc = "";
    private string progressionFloorReadyUtc = "";
    private int progressionCurrentFloor;
    private int progressionFailureFloor;
    private int progressionFixtureGunId;
    private string progressionFixtureGunName = "";
    // #245: last leg's failure attribution, published as flat receipt fields from the finally block.
    private float progressionLegStarted = -1f;
    private string progressionFailureKind = "";
    private string progressionFailurePhase = "";
    private string progressionFailureRoom = "";
    private string progressionFailureTarget = "";
    private string progressionFailureGoal = "";
    private string progressionFailureNearest = "";
    private string progressionFailureNext = "";
    private string progressionFailureDoor = "";
    private bool progressionFailureSealed;
    private int progressionFailureElapsedMs;
    private int progressionFailureDeadlineSeconds;
    private string progressionFailureLine = "";
    private string progressionFailureLastPosition = "";
    private string progressionFailureSignals = "";

    private string FloorProgressionLogPath()
    {
        try
        {
            string pluginDirectory = Path.Combine(Paths.PluginPath, "etgm_logs");
            string pluginPath = Path.Combine(pluginDirectory,
                "etgm_pid" + System.Diagnostics.Process.GetCurrentProcess().Id + ".log");
            if (File.Exists(pluginPath)) return pluginPath;
        }
        catch (Exception) { }
        string fallbackDirectory = Path.Combine(
            Path.Combine(Path.Combine(output, "BepInEx"), "plugins"), "etgm_logs");
        string fallbackPath = Path.Combine(fallbackDirectory,
            "etgm_pid" + System.Diagnostics.Process.GetCurrentProcess().Id + ".log");
        if (File.Exists(fallbackPath)) return fallbackPath;
        // LogBoth also writes through BepInEx; the reader keeps only FLOOR-/DUNGEON-/NET lines,
        // so the shared BepInEx log is a usable fallback when the per-pid file is unavailable.
        string bepInExLog = Path.Combine(Path.Combine(output, "BepInEx"), "LogOutput.log");
        if (File.Exists(bepInExLog)) return bepInExLog;
        return fallbackPath;
    }

    private void ReadFloorProgressionProductLog()
    {
        // Rebuild from the start on every pass. A persistent StreamReader can keep returning null
        // after its first EOF while the game appends more lines, which would silently lose the
        // host/client load-end line on slower or degraded-network floors.
        try
        {
            string path = FloorProgressionLogPath();
            if (!File.Exists(path)) return;
            List<string> fresh = new List<string>();
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.IndexOf("FLOOR-", StringComparison.Ordinal) >= 0
                        || line.IndexOf("DUNGEON-LAYOUT", StringComparison.Ordinal) >= 0
                        || line.IndexOf("NET-EMULATION", StringComparison.Ordinal) >= 0)
                        fresh.Add(line);
                }
            }
            progressionProductLines.Clear();
            progressionProductLines.AddRange(fresh);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void CloseFloorProgressionProductLog()
    {
        // No persistent reader is held; the next pass reopens the product log.
    }

    private string FloorProgressionPeerRole()
    {
        foreach (string candidate in roles)
            if (candidate != role) return candidate;
        return "";
    }

    private string FloorProgressionCounter()
    {
        return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            .ToString(CultureInfo.InvariantCulture);
    }

    private void WriteFloorProgressionFailureMarker(int floor, string reason, string detail)
    {
        try
        {
            ProgressionFailure failure = new ProgressionFailure();
            failure.role = role;
            failure.floor = floor;
            failure.reason = reason;
            failure.detail = detail;
            failure.utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string path = Path.Combine(root, "floor-progression-failure.json");
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.Read))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(failure));
        }
        catch (IOException) { }
        catch (Exception) { }
    }

    private void CheckFloorProgressionPeerFailure()
    {
        if (progressionFailureFloor > 0) return;
        string path = Path.Combine(root, "floor-progression-failure.json");
        if (!File.Exists(path)) return;
        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            ProgressionFailure failure = JsonUtility.FromJson<ProgressionFailure>(text);
            if (failure == null || failure.floor <= 0 || string.IsNullOrEmpty(failure.reason))
                return;
            progressionFailureFloor = failure.floor;
            progressionFailureReason = "peer-" + failure.reason;
            progressionFailureDetail = "peer " + failure.role + " floor " + failure.floor + ": "
                + failure.detail;
            throw new InvalidOperationException("peer reported floor failure: " + text);
        }
        catch (InvalidOperationException) { throw; }
        catch (IOException) { }
        catch (Exception) { }
    }

    private void FailFloorProgression(int floor, string reason, string detail)
    {
        progressionFailureFloor = floor;
        progressionFailureReason = reason;
        progressionFailureDetail = detail;
        WriteFloorProgressionFailureMarker(floor, reason, detail);
        Log("PROGRESSION-FAIL floor=" + floor + " reason=" + reason + " detail=" + detail);
        throw new InvalidOperationException("floor " + floor + " " + reason + ": " + detail);
    }

    // ---------------------------------------------------------------- #245 walk-failure attribution
    // Three TimeoutExceptions from the shared walk name their own room in the message
    // (tests/RealPlayCombat.cs:2150 room deadline, :1735/:1819 fallback exhausted, :2218 no clear).
    // Only those prefixes are annotated; every other TimeoutException keeps its old path and is
    // rethrown by the pump unchanged (momus R3). This block stays Unity-free except the two methods
    // that touch Time.realtimeSinceStartup/output, so the offline harness can compile it.
    private static string ProgressionWalkKind(string message)
    {
        if (string.IsNullOrEmpty(message)) return "";
        if (message.StartsWith("Combat native room walk ", StringComparison.Ordinal))
            return "walk-room-deadline";
        if (message.StartsWith("Combat walk fallback exhausted ", StringComparison.Ordinal))
            return "walk-fallback-exhausted";
        if (message.StartsWith("Combat room did not clear ", StringComparison.Ordinal))
            return "room-clear-timeout";
        return "";
    }

    // Reads one key out of a COMBAT-WALK-* line. Values can contain spaces inside parentheses
    // (goal=(84.5, 174.5)), so a value ends at the next " key=" token instead of the first space.
    private static string ProgressionValue(string line, string key)
    {
        if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(key)) return "";
        string token = key + "=";
        int at = line.IndexOf(token, StringComparison.Ordinal);
        while (at > 0 && line[at - 1] != ' ' && line[at - 1] != '[' && line[at - 1] != '('
            && line[at - 1] != ',' && line[at - 1] != '\t')
            at = line.IndexOf(token, at + 1, StringComparison.Ordinal);
        if (at < 0) return "";
        int start = at + token.Length;
        int end = start;
        while (end < line.Length && line[end] != '\r' && line[end] != '\n')
        {
            if (line[end] == ' ' && ProgressionKeyAt(line, end + 1)) break;
            end++;
        }
        return line.Substring(start, end - start).Trim();
    }

    private static bool ProgressionKeyAt(string line, int at)
    {
        int end = at;
        while (end < line.Length && ((line[end] >= 'a' && line[end] <= 'z')
            || (line[end] >= 'A' && line[end] <= 'Z') || (line[end] >= '0' && line[end] <= '9')
            || line[end] == '_')) end++;
        return end > at && end < line.Length && line[end] == '=';
    }

    // Bounded tail read of this peer's realplay.log while the tracer still holds it open: the
    // StreamWriter was created with the default Read share, so FileShare.ReadWrite is what makes the
    // read compatible, and trace.AutoFlush (tests/RealPlayProbe.cs:181-182) means COMBAT-WALK-FAILED
    // is already on disk when the walk throws.
    private static string ProgressionReadLogTail(string path, int maxBytes)
    {
        if (string.IsNullOrEmpty(path) || maxBytes <= 0) return "";
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite))
        {
            long length = stream.Length;
            long start = length > maxBytes ? length - maxBytes : 0L;
            int size = (int)(length - start);
            stream.Seek(start, SeekOrigin.Begin);
            byte[] buffer = new byte[size];
            int read = 0;
            while (read < size)
            {
                int got = stream.Read(buffer, read, size - read);
                if (got <= 0) break;
                read += got;
            }
            return Encoding.UTF8.GetString(buffer, 0, read);
        }
    }

    private static string ProgressionLastLogLine(string text, string marker)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(marker)) return "";
        string found = "";
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].IndexOf(marker, StringComparison.Ordinal) >= 0)
                found = lines[i].Trim('\r', ' ', '\t');
        return found;
    }

    // The probe's top-level driver (:1162-1184) pushes a returned IEnumerator and pops completed ones,
    // so a grandchild walk failure never unwinds through this fixture. This helper repeats that stack
    // discipline; only TimeoutException is intercepted (callback) and then rethrown with its original
    // stack. Everything else bubbles out unchanged (momus constraints 1+2, R3).
    private static bool ProgressionPumpStep(Stack<IEnumerator> stack,
        Action<TimeoutException> onTimeout, out object next)
    {
        next = null;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            bool moved;
            try { moved = top.MoveNext(); }
            catch (TimeoutException timeout)
            {
                if (onTimeout != null) onTimeout(timeout);
                throw;
            }
            if (!moved) { stack.Pop(); continue; }
            object current = top.Current;
            IEnumerator nested = current as IEnumerator;
            if (nested != null) { stack.Push(nested); continue; }
            next = current;
            return true;
        }
        return false;
    }

    // Thin iterator around ProgressionPumpStep: the stack work and the catch live in the non-iterator
    // helper so the offline harness executes the same source without Unity (momus A3).
    private IEnumerator PumpProgression(IEnumerator root, string phase, int floor)
    {
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(root);
        while (true)
        {
            object next;
            bool hasNext = ProgressionPumpStep(stack,
                delegate(TimeoutException error) { AnnotateProgressionWalkTimeout(floor, phase, error); },
                out next);
            if (!hasNext) yield break;
            yield return next;
        }
    }

    private static string ProgressionLastPosition(string stallLine, string warpLine)
    {
        foreach (string line in new string[] { stallLine, warpLine })
        {
            if (string.IsNullOrEmpty(line)) continue;
            string value = ProgressionValue(line, "stop");
            if (value.Length == 0) value = ProgressionValue(line, "bestAt");
            if (value.Length == 0) value = ProgressionValue(line, "from");
            if (value.Length == 0) value = ProgressionValue(line, "to");
            if (value.Length > 0) return value;
        }
        return "";
    }

    // Reads the walk line back from this peer's own log, fills the flat receipt fields and turns the
    // TimeoutException into the fixture's own failure marker (FailFloorProgression throws, so the
    // exception is never swallowed). A missing/unreadable log leaves unavailable:* in the fields.
    private void AnnotateProgressionWalkTimeout(int floor, string phase, TimeoutException error)
    {
        string kind = ProgressionWalkKind(error == null ? "" : error.Message);
        if (kind.Length == 0) return;
        string read = "";
        bool readFailed = false;
        try { read = ProgressionReadLogTail(Path.Combine(output, "realplay.log"), 262144); }
        catch (Exception) { readFailed = true; read = ""; }
        string walkLine = ProgressionLastLogLine(read, "COMBAT-WALK-FAILED");
        string fallbackLine = ProgressionLastLogLine(read, "COMBAT-WALK-FALLBACK level=3");
        string stallLine = ProgressionLastLogLine(read, "COMBAT-WALK-STALL");
        string warpLine = ProgressionLastLogLine(read, "COMBAT-WALK-WARP");
        string detailLine = !string.IsNullOrEmpty(walkLine) ? walkLine
            : (!string.IsNullOrEmpty(fallbackLine) ? fallbackLine : "");
        if (string.IsNullOrEmpty(detailLine) && error != null) detailLine = error.Message;
        progressionFailureKind = kind;
        progressionFailurePhase = phase;
        progressionFailureRoom = ProgressionValue(detailLine, "room");
        // A room walk / room-clear message names the room after its prefix; a fallback message
        // carries room= itself. Without this fallback a log read failure (or a prefix-only message)
        // would publish an empty failureRoom for the after arm.
        string roomSource = "log";
        if (progressionFailureRoom.Length == 0 && error != null)
        {
            string message = error.Message ?? "";
            string messageRoom = "";
            if (message.StartsWith("Combat native room walk ", StringComparison.Ordinal))
                messageRoom = message.Substring("Combat native room walk ".Length).Trim();
            else if (message.StartsWith("Combat room did not clear ", StringComparison.Ordinal))
                messageRoom = message.Substring("Combat room did not clear ".Length).Trim();
            else if (message.StartsWith("Combat walk fallback exhausted ", StringComparison.Ordinal))
                messageRoom = ProgressionValue(message, "room");
            if (messageRoom.Length > 0) { progressionFailureRoom = messageRoom; roomSource = "message"; }
        }
        if (progressionFailureRoom.Length == 0) roomSource = "none";
        progressionFailureTarget = ProgressionValue(detailLine, "target");
        progressionFailureGoal = ProgressionValue(detailLine, "goal");
        progressionFailureNearest = ProgressionValue(detailLine, "nearest");
        progressionFailureNext = ProgressionValue(detailLine, "next");
        progressionFailureDoor = ProgressionValue(detailLine, "door");
        bool sealedValue;
        progressionFailureSealed = bool.TryParse(ProgressionValue(detailLine, "sealed"), out sealedValue)
            && sealedValue;
        progressionFailureElapsedMs = progressionLegStarted > 0f
            ? (int)((Time.realtimeSinceStartup - progressionLegStarted) * 1000f) : 0;
        progressionFailureDeadlineSeconds = kind == "walk-room-deadline" ? 75 : 0;
        progressionFailureLine = string.IsNullOrEmpty(detailLine)
            ? (readFailed ? "unavailable:log-read" : "unavailable:no-walk-line") : detailLine;
        progressionFailureLastPosition = ProgressionLastPosition(stallLine, warpLine);
        progressionFailureSignals = !string.IsNullOrEmpty(stallLine) ? stallLine
            : (!string.IsNullOrEmpty(warpLine) ? warpLine : "unavailable:none");
        string detail = "kind=" + kind + " phase=" + phase
            + " room=" + progressionFailureRoom + " roomSource=" + roomSource
            + " target=" + progressionFailureTarget
            + " elapsedMs=" + progressionFailureElapsedMs.ToString(CultureInfo.InvariantCulture)
            + " deadlineSeconds=" + progressionFailureDeadlineSeconds.ToString(CultureInfo.InvariantCulture)
            + " line=" + progressionFailureLine;
        FailFloorProgression(floor, kind == "room-clear-timeout" ? "room-clear-timeout" : "walk-timeout",
            detail);
    }

    private IEnumerator WaitFloorProgressionReady(int floor)
    {
        float started = Time.realtimeSinceStartup;
        float until = started + FloorProgressionSeconds;
        float nextProgress = started + 15f;
        progressionFloorLoadingObservedUtc = "";
        bool loadingSeen = false;
        while (true)
        {
            CheckFloorProgressionPeerFailure();
            GameManager gm = GameManager.Instance;
            if (gm != null && Field<long>("layoutMismatches") != 0)
                FailFloorProgression(floor, "layout-mismatch",
                    "layoutMismatches=" + Field<long>("layoutMismatches"));
            if (!loadingSeen && gm != null && gm.IsLoadingLevel)
            {
                loadingSeen = true;
                progressionFloorLoadingObservedUtc = DateTime.UtcNow.ToString("o",
                    CultureInfo.InvariantCulture);
            }
            bool ready = gm != null && Field<bool>("sessionStarted")
                && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor
                && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null
                && gm.Dungeon != null && gm.Dungeon.data != null
                && gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsInputOverridden
                && !gm.PrimaryPlayer.IsFalling
                && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                && (role == "A" ? Field<int>("hostGenAuthorityFloor") == floor
                    : Field<int>("lastFollowedFloor") == floor);
            if (ready) break;
            float now = Time.realtimeSinceStartup;
            if (now >= until)
                FailFloorProgression(floor, "readiness-timeout",
                    "after " + (now - started).ToString("0.0", CultureInfo.InvariantCulture)
                    + "s " + FloorWaitDetail(floor));
            if (now >= nextProgress)
            {
                nextProgress = now + 15f;
                Log("WAIT-PROGRESS floor=" + floor + " role=" + role + " elapsed="
                    + (now - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + FloorWaitDetail(floor));
            }
            yield return null;
        }
        progressionFloorReadyUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        Log("PROGRESSION-ENTER floor=" + floor + " role=" + role + " readyUtc="
            + progressionFloorReadyUtc + " loadingObservedUtc="
            + (string.IsNullOrEmpty(progressionFloorLoadingObservedUtc) ? "none"
                : progressionFloorLoadingObservedUtc) + " floorCounter=" + FloorProgressionCounter()
            + " foyer=" + GameManager.Instance.IsFoyer + " nativeFloorReady="
            + Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor"))));
    }

    private IEnumerator WaitFloorProgressionEvidence(int floor)
    {
        float until = Time.realtimeSinceStartup + Math.Min(60f, FloorProgressionSeconds);
        float next = 0f;
        string timingRole = role == "A" ? "host" : "client";
        while (true)
        {
            CheckFloorProgressionPeerFailure();
            ReadFloorProgressionProductLog();
            string[] fingerprints = FloorProgressionLog.FingerprintLines(progressionProductLines,
                timingRole, floor);
            string[] dungeonLines = FloorProgressionLog.DungeonLines(progressionProductLines,
                role == "A", floor);
            string timing = FloorProgressionLog.TimingLine(progressionProductLines, timingRole,
                "load-end", floor);
            if (fingerprints.Length > 0 && dungeonLines.Length > 0
                && !string.IsNullOrEmpty(timing)) break;
            float now = Time.realtimeSinceStartup;
            if (now >= until)
            {
                Log("PROGRESSION-EVIDENCE-MISSING floor=" + floor + " role=" + role
                    + " fingerprints=" + fingerprints.Length + " dungeon=" + dungeonLines.Length
                    + " timing=" + (!string.IsNullOrEmpty(timing)));
                break;
            }
            if (now >= next)
            {
                next = now + 2f;
                Log("PROGRESSION-EVIDENCE-WAIT floor=" + floor + " role=" + role
                    + " fingerprints=" + fingerprints.Length + " dungeon=" + dungeonLines.Length
                    + " timing=" + (!string.IsNullOrEmpty(timing)));
            }
            yield return null;
        }
    }

    private ProgressionPeerSnapshot BuildFloorProgressionSnapshot(int floor)
    {
        ReadFloorProgressionProductLog();
        ProgressionPeerSnapshot snapshot = new ProgressionPeerSnapshot();
        snapshot.role = role;
        snapshot.floor = floor;
        GameManager gm = GameManager.Instance;
        snapshot.floorCounter = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
        snapshot.foyer = gm != null && gm.IsFoyer;
        snapshot.nativeFloorReady = Convert.ToBoolean(
            Call("NativeFloorReady", Field<object>("currentFloorDescriptor")));
        snapshot.loadingObservedUtc = progressionFloorLoadingObservedUtc;
        snapshot.readyUtc = progressionFloorReadyUtc;
        string end = role == "A" ? "host" : "client";
        string[] fingerprintLines = FloorProgressionLog.FingerprintLines(
            progressionProductLines, end, floor);
        List<string> fingerprintValues = new List<string>();
        foreach (string line in fingerprintLines)
            fingerprintValues.Add(FloorProgressionLog.Field(line, "layout"));
        snapshot.fingerprints = FloorProgressionLog.JoinDistinct(fingerprintValues.ToArray());
        string[] distinctFingerprints = FloorProgressionLog.SplitDistinct(snapshot.fingerprints);
        snapshot.fingerprint = distinctFingerprints.Length > 0 ? distinctFingerprints[0] : "";
        snapshot.fingerprintLine = fingerprintLines.Length > 0
            ? fingerprintLines[fingerprintLines.Length - 1] : "";
        string[] dungeonLines = FloorProgressionLog.DungeonLines(
            progressionProductLines, role == "A", floor);
        List<string> dungeonValues = new List<string>();
        foreach (string line in dungeonLines)
            dungeonValues.Add(FloorProgressionLog.Field(line, "sha"));
        snapshot.dungeonShas = FloorProgressionLog.JoinDistinct(dungeonValues.ToArray());
        string[] distinctDungeon = FloorProgressionLog.SplitDistinct(snapshot.dungeonShas);
        snapshot.dungeonSha = distinctDungeon.Length > 0 ? distinctDungeon[0] : "";
        snapshot.dungeonLine = dungeonLines.Length > 0
            ? dungeonLines[dungeonLines.Length - 1] : "";
        string builder = dungeonLines.Length > 0
            ? FloorProgressionLog.Field(dungeonLines[dungeonLines.Length - 1], "localBuilder") : "";
        snapshot.localBuilder = string.IsNullOrEmpty(builder) ? "none" : builder;
        snapshot.hostTimingLine = role == "A"
            ? FloorProgressionLog.TimingLine(progressionProductLines, "host", "load-end", floor) : "";
        snapshot.clientTimingLine = role == "B"
            ? FloorProgressionLog.TimingLine(progressionProductLines, "client", "load-end", floor) : "";
        snapshot.hostPeerReadyLine = role == "A"
            ? FloorProgressionLog.TimingLine(progressionProductLines, "host", "peer-ready", floor) : "";
        snapshot.clientReadySentLine = role == "B"
            ? FloorProgressionLog.TimingLine(progressionProductLines, "client", "ready-sent", floor) : "";
        string[] transitions = FloorProgressionLog.TransitionLines(progressionProductLines, floor);
        snapshot.transitionLines = transitions.Length;
        for (int i = transitions.Length - 1; i >= 0; i--)
        {
            string terminal = FloorProgressionLog.Field(transitions[i], "terminal");
            if (terminal == "True" || terminal == "true")
            {
                snapshot.transitionTerminalLine = transitions[i];
                break;
            }
        }
        return snapshot;
    }

    private IEnumerator WaitFloorProgressionFiles(int floor, string label, float seconds)
    {
        string ours = role + "-" + label + ".ok";
        string peers = FloorProgressionPeerRole() + "-" + label + ".ok";
        float until = Time.realtimeSinceStartup + seconds;
        while (true)
        {
            CheckFloorProgressionPeerFailure();
            if (File.Exists(Path.Combine(root, ours)) && File.Exists(Path.Combine(root, peers)))
                break;
            if (Time.realtimeSinceStartup >= until)
                FailFloorProgression(floor, "barrier-timeout", "barrier=" + label + " missing="
                    + (!File.Exists(Path.Combine(root, ours)) ? ours + "," : "")
                    + (!File.Exists(Path.Combine(root, peers)) ? peers : ""));
            yield return null;
        }
    }

    private IEnumerator ExchangeFloorProgression(int floor)
    {
        ProgressionPeerSnapshot local = BuildFloorProgressionSnapshot(floor);
        string peerRole = FloorProgressionPeerRole();
        string localPath = Path.Combine(root, role + "-progression-floor" + floor + ".json");
        string peerPath = Path.Combine(root, peerRole + "-progression-floor" + floor + ".json");
        File.WriteAllText(localPath, JsonUtility.ToJson(local), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(root, role + "-progression-floor" + floor + ".ok"), "ready",
            new UTF8Encoding(false));
        yield return WaitFloorProgressionFiles(floor, "progression-floor" + floor,
            Math.Max(150f, FloorProgressionSeconds));
        ProgressionPeerSnapshot peer = null;
        try
        {
            peer = JsonUtility.FromJson<ProgressionPeerSnapshot>(
                File.ReadAllText(peerPath, Encoding.UTF8));
        }
        catch (Exception error)
        {
            FailFloorProgression(floor, "peer-snapshot-unreadable", error.GetType().Name + ": "
                + error.Message);
        }
        if (peer == null || peer.floor != floor || peer.role != peerRole)
            FailFloorProgression(floor, "peer-snapshot-invalid", "peer=" + peerPath);
        ProgressionFloorEvidence evidence = JudgeFloorProgression(floor, local, peer);
        progressionFloors.Add(evidence);
        WriteFloorProgressionReceipt();
        Log("PROGRESSION-FLOOR floor=" + floor + " role=" + role + " passed=" + evidence.passed
            + " A.floorCounter=" + (role == "A" ? local.floorCounter : peer.floorCounter)
            + " B.floorCounter=" + (role == "B" ? local.floorCounter : peer.floorCounter)
            + " fingerprint=" + evidence.fingerprint + " peerFingerprint=" + evidence.peerFingerprint
            + " sha=" + evidence.dungeonSha + " peerSha=" + evidence.peerDungeonSha
            + " hostReadyToClientReadyMs=" + evidence.hostReadyToClientReadyMs);
        if (!evidence.passed)
            FailFloorProgression(floor, "criteria", evidence.failure);
    }

    private ProgressionFloorEvidence JudgeFloorProgression(int floor,
        ProgressionPeerSnapshot local, ProgressionPeerSnapshot peer)
    {
        ProgressionPeerSnapshot host = role == "A" ? local : peer;
        ProgressionPeerSnapshot client = role == "B" ? local : peer;
        ProgressionFloorEvidence evidence = new ProgressionFloorEvidence();
        evidence.floor = floor;
        evidence.role = role;
        evidence.floorCounter = local.floorCounter;
        evidence.foyer = local.foyer;
        evidence.nativeFloorReady = local.nativeFloorReady;
        evidence.loadingObservedUtc = local.loadingObservedUtc;
        evidence.readyUtc = local.readyUtc;
        evidence.fingerprint = local.fingerprint;
        evidence.fingerprints = local.fingerprints;
        evidence.fingerprintLine = local.fingerprintLine;
        evidence.dungeonSha = local.dungeonSha;
        evidence.dungeonShas = local.dungeonShas;
        evidence.localBuilder = local.localBuilder;
        evidence.dungeonLine = local.dungeonLine;
        evidence.timingHostLine = host.hostTimingLine;
        evidence.timingClientLine = client.clientTimingLine;
        evidence.timingHostFields = FloorProgressionLog.TimingFields(host.hostTimingLine);
        evidence.timingClientFields = FloorProgressionLog.TimingFields(client.clientTimingLine);
        evidence.descriptorToLoadStartMs =
            FloorProgressionLog.Field(evidence.timingClientLine, "descriptorToLoadStartMs");
        evidence.startupTimerMs = FloorProgressionLog.StartupValue(evidence.timingClientLine, "timerMs");
        evidence.startupSnapshotWaitMs = FloorProgressionLog.StartupValue(
            evidence.timingClientLine, "snapshotWaitMs");
        evidence.startupPrepareMs = FloorProgressionLog.StartupValue(
            evidence.timingClientLine, "prepareMs");
        evidence.hostPeerReadyLine = host.hostPeerReadyLine;
        evidence.clientReadySentLine = client.clientReadySentLine;
        evidence.transitionLines = local.transitionLines;
        evidence.transitionTerminalLine = local.transitionTerminalLine;
        evidence.peerRole = peer.role;
        evidence.peerFloorCounter = peer.floorCounter;
        evidence.peerFoyer = peer.foyer;
        evidence.peerNativeFloorReady = peer.nativeFloorReady;
        evidence.peerReadyUtc = peer.readyUtc;
        evidence.peerFingerprint = peer.fingerprint;
        evidence.peerFingerprints = peer.fingerprints;
        evidence.peerDungeonSha = peer.dungeonSha;
        evidence.peerDungeonShas = peer.dungeonShas;
        evidence.peerLocalBuilder = peer.localBuilder;
        evidence.peerTimingHostLine = peer.hostTimingLine;
        evidence.peerTimingClientLine = peer.clientTimingLine;
        evidence.peerDescriptorToLoadStartMs =
            FloorProgressionLog.Field(peer.clientTimingLine, "descriptorToLoadStartMs");

        bool arrived = host.floorCounter == floor && host.nativeFloorReady
            && client.floorCounter == floor && client.nativeFloorReady;
        string[] hostFingerprints = FloorProgressionLog.SplitDistinct(host.fingerprints);
        string[] clientFingerprints = FloorProgressionLog.SplitDistinct(client.fingerprints);
        bool fingerprintsMatch = hostFingerprints.Length == 1 && clientFingerprints.Length == 1
            && hostFingerprints[0] == clientFingerprints[0];
        string[] hostDungeon = FloorProgressionLog.SplitDistinct(host.dungeonShas);
        string[] clientDungeon = FloorProgressionLog.SplitDistinct(client.dungeonShas);
        bool dungeonMatch = hostDungeon.Length == 1 && clientDungeon.Length == 1
            && hostDungeon[0] == clientDungeon[0];
        evidence.dungeonShaAgree = dungeonMatch;
        string timingMissing;
        bool timingComplete = FloorProgressionLog.TimingComplete(evidence.timingHostLine,
            evidence.timingClientLine, out timingMissing);
        evidence.hostReadyToClientReadyMs = FloorProgressionLog.DeltaMs(host.readyUtc,
            client.readyUtc);
        bool deltaRecorded = !string.IsNullOrEmpty(evidence.hostReadyToClientReadyMs);
        evidence.passed = arrived && fingerprintsMatch && timingComplete && deltaRecorded;
        evidence.criteria = "arrived=" + arrived + " fingerprints=" + fingerprintsMatch
            + " dungeonSha=" + dungeonMatch + " timing=" + timingComplete
            + " readyDelta=" + deltaRecorded;
        if (!evidence.passed)
        {
            string reasons = "";
            if (!arrived) reasons += "both-ends-floor; ";
            if (!fingerprintsMatch) reasons += "fingerprints; ";
            if (!timingComplete) reasons += "timing-fields(" + timingMissing + "); ";
            if (!deltaRecorded) reasons += "ready-delta; ";
            evidence.failure = reasons + "A{floorCounter=" + host.floorCounter
                + ",foyer=" + host.foyer + ",nativeFloorReady=" + host.nativeFloorReady
                + ",readyUtc=" + host.readyUtc + ",fingerprints=" + host.fingerprints
                + ",dungeonShas=" + host.dungeonShas + ",timingHost="
                + (string.IsNullOrEmpty(host.hostTimingLine) ? "missing" : "present")
                + "} B{floorCounter=" + client.floorCounter
                + ",foyer=" + client.foyer + ",nativeFloorReady=" + client.nativeFloorReady
                + ",readyUtc=" + client.readyUtc + ",fingerprints=" + client.fingerprints
                + ",dungeonShas=" + client.dungeonShas + ",timingClient="
                + (string.IsNullOrEmpty(client.clientTimingLine) ? "missing" : "present")
                + "}";
        }
        return evidence;
    }

    private string BossAssemblyPeerPath(int floor, string who)
    {
        return Path.Combine(root, who + "-boss-assembly-"
            + floor.ToString(CultureInfo.InvariantCulture) + ".json");
    }

    // Publish this end's own observation for the peer's receipt. Written after every assembly attempt,
    // pass or fail, so the failing end can still show both sides.
    private void WriteBossAssemblyPeerObservation(ProgressionBossAssembly record)
    {
        if (record == null) return;
        try
        {
            ProgressionAssemblyPeer peer = new ProgressionAssemblyPeer();
            peer.role = role;
            peer.floor = record.floor;
            peer.slot = record.slot;
            peer.client = record.client;
            peer.passed = record.passed;
            peer.phase = record.phase;
            peer.present = record.present;
            peer.required = record.required;
            peer.acknowledgements = record.acknowledgements;
            peer.closestMeeting = record.closestMeeting;
            peer.landing = record.landing;
            peer.distanceToLanding = record.distanceToLanding;
            peer.distanceToLandingReason = record.distanceToLandingReason;
            peer.staging = record.staging;
            peer.introsStarted = record.introsStarted;
            peer.boardingsApplied = record.boardingsApplied;
            peer.waitedMs = record.waitedMs;
            peer.failure = record.failure;
            File.WriteAllText(BossAssemblyPeerPath(record.floor, role),
                JsonUtility.ToJson(peer), new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Log("PROGRESSION-ASSEMBLY-PEER-WRITE-ERROR floor=" + record.floor + " role=" + role
                + " error=" + error.GetType().Name + ":" + error.Message);
        }
    }

    // Read the other end's observation back into this end's row. Missing or unreadable files are
    // published as such (peerRecord), never as a plausible-looking zero.
    private void ReadBossAssemblyPeerObservation(ProgressionBossAssembly row)
    {
        if (row == null) return;
        string peerRole = FloorProgressionPeerRole();
        row.peerRole = peerRole;
        if (string.IsNullOrEmpty(peerRole)) { row.peerRecord = "no-peer-role"; return; }
        string path = BossAssemblyPeerPath(row.floor, peerRole);
        if (!File.Exists(path)) { row.peerRecord = "missing"; return; }
        ProgressionAssemblyPeer peer = null;
        try { peer = JsonUtility.FromJson<ProgressionAssemblyPeer>(File.ReadAllText(path, Encoding.UTF8)); }
        catch (Exception error)
        {
            row.peerRecord = "unreadable:" + error.GetType().Name;
            return;
        }
        if (peer == null || peer.floor != row.floor || peer.role != peerRole)
        {
            row.peerRecord = "floor-or-role-mismatch";
            return;
        }
        row.peerRecord = "present";
        row.peerSlot = peer.slot.ToString(CultureInfo.InvariantCulture);
        row.peerPassed = peer.passed;
        row.peerPhase = peer.phase;
        row.peerPresent = peer.present;
        row.peerRequired = peer.required;
        row.peerAcknowledgements = peer.acknowledgements;
        row.peerClosestMeeting = peer.closestMeeting;
        row.peerLanding = peer.landing;
        row.peerDistanceToLanding = peer.distanceToLanding;
        row.peerDistanceToLandingReason = peer.distanceToLandingReason;
        row.peerStaging = peer.staging;
        row.peerIntrosStarted = peer.introsStarted;
        row.peerBoardingsApplied = peer.boardingsApplied;
        row.peerWaitedMs = peer.waitedMs;
        row.peerFailure = peer.failure;
    }

    private void WriteFloorProgressionReceipt()
    {
        if (string.IsNullOrEmpty(output)) return;
        try
        {
            string completedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            ProgressionReceipt receipt = new ProgressionReceipt();
            receipt.role = role;
            receipt.floorsRequested = FloorProgressionRequestedFloors;
            receipt.seconds = (int)FloorProgressionSeconds;
            receipt.startedUtc = progressionStartedUtc;
            receipt.completedUtc = completedUtc;
            receipt.status = progressionStatus;
            receipt.failedFloor = progressionFailureFloor;
            receipt.failure = progressionFailureReason
                + (string.IsNullOrEmpty(progressionFailureDetail) ? ""
                    : ": " + progressionFailureDetail);
            receipt.stage = progressionStage;
            // #245: flat attribution written from the same finally block as the rest of the receipt.
            receipt.failureKind = progressionFailureKind;
            receipt.failurePhase = progressionFailurePhase;
            receipt.failureRoom = progressionFailureRoom;
            receipt.failureTarget = progressionFailureTarget;
            receipt.failureGoal = progressionFailureGoal;
            receipt.failureNearest = progressionFailureNearest;
            receipt.failureNext = progressionFailureNext;
            receipt.failureDoor = progressionFailureDoor;
            receipt.failureSealed = progressionFailureSealed;
            receipt.failureElapsedMs = progressionFailureElapsedMs;
            receipt.failureDeadlineSeconds = progressionFailureDeadlineSeconds;
            receipt.failureLine = progressionFailureLine;
            receipt.failureLastPosition = progressionFailureLastPosition;
            receipt.failureSignals = progressionFailureSignals;
            try { receipt.layoutMismatches = Field<long>("layoutMismatches"); }
            catch (Exception) { receipt.layoutMismatches = -1; }
            receipt.fixtureHealthMaximum = InstanceFixtureHealth;
            receipt.fixtureGunId = progressionFixtureGunId;
            receipt.fixtureGunName = progressionFixtureGunName;
            receipt.combatShots = combatShots;
            receipt.combatHits = combatHits;
            receipt.combatMoved = combatMoved;
            receipt.combatBossesSeen = combatBossSeen.Count;
            receipt.combatFloors = combatFloors;
            receipt.combatTransitions = combatTransitions;
            receipt.directFloorLoads = false;
            receipt.fixtureWarps = false;
            receipt.floors = progressionFloors.ToArray();
            receipt.departures = progressionDepartures.ToArray();
            foreach (ProgressionBossAssembly assembly in progressionAssemblies)
                ReadBossAssemblyPeerObservation(assembly);
            receipt.assemblies = progressionAssemblies.ToArray();
            File.WriteAllText(Path.Combine(output, "floor-progression.json"),
                JsonUtility.ToJson(receipt, true), new UTF8Encoding(false));
            List<string> rows = new List<string>();
            rows.Add("role\tfloor\tfloorCounter\tfoyer\tnativeFloorReady\treadyUtc\tpeerReadyUtc"
                + "\tfingerprint\tpeerFingerprint\tdungeonSha\tpeerDungeonSha"
                + "\tdescriptorToLoadStartMs\tstartupTimerMs\tstartupSnapshotWaitMs\tstartupPrepareMs"
                + "\thostReadyToClientReadyMs\tcriteria\tpassed");
            foreach (ProgressionFloorEvidence row in progressionFloors)
                rows.Add(string.Join("\t", new string[] {
                    FloorProgressionCell(row.role), row.floor.ToString(CultureInfo.InvariantCulture),
                    row.floorCounter.ToString(CultureInfo.InvariantCulture), row.foyer.ToString(),
                    row.nativeFloorReady.ToString(), FloorProgressionCell(row.readyUtc),
                    FloorProgressionCell(row.peerReadyUtc), FloorProgressionCell(row.fingerprint),
                    FloorProgressionCell(row.peerFingerprint), FloorProgressionCell(row.dungeonSha),
                    FloorProgressionCell(row.peerDungeonSha),
                    FloorProgressionCell(row.descriptorToLoadStartMs),
                    FloorProgressionCell(row.startupTimerMs),
                    FloorProgressionCell(row.startupSnapshotWaitMs),
                    FloorProgressionCell(row.startupPrepareMs),
                    FloorProgressionCell(row.hostReadyToClientReadyMs),
                    FloorProgressionCell(row.criteria), row.passed.ToString()
                }));
            File.WriteAllLines(Path.Combine(output, "floor-progression.tsv"), rows.ToArray(),
                new UTF8Encoding(false));
            List<string> assemblyRows = new List<string>();
            assemblyRows.Add("role\tfloor\tpassed\tgate\tphase\tpresent\trequired\tacked\tradius"
                + "\tmeeting\tclosestMeeting\tlanding\tdistanceToLanding\tinsideMeetingCircle"
                + "\troomEntered\tboarded\tintroObserved\tbypassed\tintrosStarted"
                + "\tboardingsApplied\twaitedMs\tcriteria"
                + "\tslot\tclient\tlandingSlot\tlandingRead\tdistanceToLandingReason"
                + "\tstaging\tstagedMs"
                + "\tpeerRole\tpeerRecord\tpeerSlot\tpeerPhase\tpeerPresent\tpeerRequired"
                + "\tpeerAcked\tpeerClosestMeeting\tpeerLanding\tpeerDistanceToLanding"
                + "\tpeerDistanceToLandingReason\tpeerStaging\tpeerIntrosStarted"
                + "\tpeerBoardingsApplied\tpeerWaitedMs\tpeerPassed\tpeerFailure");
            foreach (ProgressionBossAssembly row in progressionAssemblies)
                assemblyRows.Add(string.Join("\t", new string[] {
                    FloorProgressionCell(row.role), row.floor.ToString(CultureInfo.InvariantCulture),
                    row.passed.ToString(), row.gateFound.ToString(),
                    row.phase.ToString(CultureInfo.InvariantCulture),
                    row.present.ToString(CultureInfo.InvariantCulture),
                    row.required.ToString(CultureInfo.InvariantCulture),
                    row.acknowledgements.ToString(CultureInfo.InvariantCulture),
                    FloorProgressionCell(row.radius), FloorProgressionCell(row.meeting),
                    FloorProgressionCell(row.closestMeeting), FloorProgressionCell(row.landing),
                    FloorProgressionCell(row.distanceToLanding), row.insideMeetingCircle.ToString(),
                    row.roomEntered.ToString(), row.boarded.ToString(), row.introObserved.ToString(),
                    row.bypassed.ToString(), row.introsStarted.ToString(CultureInfo.InvariantCulture),
                    row.boardingsApplied.ToString(CultureInfo.InvariantCulture),
                    FloorProgressionCell(row.waitedMs), FloorProgressionCell(row.criteria),
                    row.slot.ToString(CultureInfo.InvariantCulture), row.client.ToString(),
                    row.landingSlot.ToString(CultureInfo.InvariantCulture),
                    FloorProgressionCell(row.landingRead),
                    FloorProgressionCell(row.distanceToLandingReason),
                    FloorProgressionCell(row.staging), FloorProgressionCell(row.stagedMs),
                    FloorProgressionCell(row.peerRole), FloorProgressionCell(row.peerRecord),
                    FloorProgressionCell(row.peerSlot),
                    row.peerPhase.ToString(CultureInfo.InvariantCulture),
                    row.peerPresent.ToString(CultureInfo.InvariantCulture),
                    row.peerRequired.ToString(CultureInfo.InvariantCulture),
                    row.peerAcknowledgements.ToString(CultureInfo.InvariantCulture),
                    FloorProgressionCell(row.peerClosestMeeting),
                    FloorProgressionCell(row.peerLanding),
                    FloorProgressionCell(row.peerDistanceToLanding),
                    FloorProgressionCell(row.peerDistanceToLandingReason),
                    FloorProgressionCell(row.peerStaging),
                    row.peerIntrosStarted.ToString(CultureInfo.InvariantCulture),
                    row.peerBoardingsApplied.ToString(CultureInfo.InvariantCulture),
                    FloorProgressionCell(row.peerWaitedMs), row.peerPassed.ToString(),
                    FloorProgressionCell(row.peerFailure)
                }));
            File.WriteAllLines(Path.Combine(output, "boss-assembly.tsv"), assemblyRows.ToArray(),
                new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Log("PROGRESSION-RECEIPT-ERROR " + error);
        }
    }

    private static string FloorProgressionCell(string value)
    {
        return (value ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    // ---- boss-door assembly (the multiplayer product's gather handshake) ----------------------
    //
    // The product no longer teleports a player who touches a boss door. src/EtgMultiplayerBossAssembly.cs
    //   :197-211 holds the BOSS door's native proximity Update while gate.phase < 2,
    //   :151-160 refuses native boss-room entry unless the product's own boarding token matches,
    //   :225-241 counts a slot present only inside ExitGateRadius of gate.meeting,
    //   :389-398 with :527 require every connected slot's acknowledgement before the host commits,
    //   :445-465 commits phase 2 and starts the native intro,
    //   :347-368 with :151-160 board each participant onto its own gate.landing.
    // So the fixture walks to the product's meeting point, holds there, and waits for the product to
    // carry both ends in. It never teleports a bot, never writes a gate and never walks into the boss
    // room on its own.
    //
    // Two native timing facts decide whether the fixture can also *observe* that walk. Both were
    // measured on build/native237-floors-clean4b (2026-10-18): the host end reported closest=2.57 and
    // distanceToLanding=2.11 (failing=meeting;landing) although the product itself had counted it.
    //
    //   1. Presence and boarding happen in the same tick. The host's own centre is measured live
    //      (:234 -> TryCoopPosition, src/EtgMultiplayerLifecycle.cs:326) and the tick it becomes
    //      present the host boards itself (:515-519 -> :347-368). A coroutine samples after that
    //      Update, so the frame in which the host finally crosses the radius is never visible: the
    //      last pre-boarding sample stays just outside (2.57 against 2.50) while the product counts it.
    //   2. The native intro then walks the host player away from its landing. The client never runs
    //      the intro (:162-170), the host does: HandlePlayerWalkIn -> ForceWalkInDirectionWhilePaused
    //      (decompiled/GatlingGullIntroDoer.cs:101,:226; decompiled/GenericIntroDoer.cs:603,:696;
    //      decompiled/PlayerController.cs:6455-6469). Reading the landing only after phase 2 therefore
    //      reports the intro's scripted walk (2.11), not the product's own arrival.
    //
    // Nothing about the judgement changes here -- same radius, same centre, same 0.5625 arrival
    // tolerance, all read from the product -- only when the fixture drives and when it samples:
    //
    //   * the client holds outside the radius until the host's own slot is counted by the host
    //     (gate.present from the host's broadcast). That makes the host the end that stands inside the
    //     circle and waits, and it stays there for the whole time the client needs to close in; the
    //     client then walks in and is sampled inside on its crossing frame because its own boarding
    //     only starts when the host's answer arrives (:380-381, :389-398). The host's walk is thus
    //     observed on the host and the client's walk on the client, which is the only order in which
    //     both ends can ever be sampled inside.
    //   * the landing arrival is sampled from the tick the product boards this end (:352-367), which
    //     is where the product's own arrival test runs (:335-345, :380), and which is before the
    //     intro's scripted walk starts.
    private const float BossAssemblyWaitSeconds = 90f;
    // The client stops this far outside the product's own radius while it waits for the host's slot.
    // radius + 1.0 keeps both its live centre and the host's lagged view of it outside the circle, so
    // during the wait only the host's own slot can be present.
    private const float BossAssemblyStagingMargin = 1f;
    // The product keeps using a remote position for 1.5 s after its last packet
    // (src/EtgMultiplayerLifecycle.cs:332), so a presence read is only trusted for the host's own slot
    // after this end has been outside the circle longer than that window: until then the host's count
    // may still contain this end itself.
    private const float BossAssemblyStagingSettleSeconds = 1.6f;
    // Bounded so a host that never arrives still fails as a timeout instead of hanging the client.
    private const float BossAssemblyStagingSeconds = 25f;

    private float BossAssemblyRadius()
    {
        // src/EtgMultiplayerExits.cs:19 declares the same private const (2.5f) that
        // src/EtgMultiplayerBossAssembly.cs:235 compares the meeting distance against. Read the
        // product's value instead of copying the number into the fixture.
        System.Reflection.FieldInfo field = HarmonyLib.AccessTools.Field(
            typeof(EtgMultiplayer.EtgMultiplayerPlugin), "ExitGateRadius");
        if (field == null)
            throw new InvalidOperationException("product has no ExitGateRadius field");
        return (float)field.GetValue(null);
    }

    private object BossAssemblyGate(RoomHandler room)
    {
        // The product's own ledger (src/EtgMultiplayerBossAssembly.cs:16), keyed with the product's
        // own NetworkRoomKey (src/EtgMultiplayerRooms.cs:275-278). This is observation only: the
        // fixture never binds, retargets or moves a gate.
        System.Collections.IDictionary ledger = Field<object>("bossAssemblies")
            as System.Collections.IDictionary;
        if (ledger == null) return null;
        int key = (int)Call("NetworkRoomKey", room.area.basePosition);
        return ledger.Contains(key) ? ledger[key] : null;
    }

    private static T BossAssemblyField<T>(object gate, string name)
    {
        System.Reflection.FieldInfo field = HarmonyLib.AccessTools.Field(gate.GetType(), name);
        if (field == null)
            throw new InvalidOperationException("boss assembly gate has no field '" + name + "'");
        return (T)field.GetValue(gate);
    }

    private RoomHandler BossAssemblyApproach(RoomHandler boss)
    {
        // The product's own approach room is the neighbour whose native exit definition owns
        // gate.door (:116-124). Following it keeps the walk on the side the handshake counts, even
        // when the boss room has more than one non-EXIT neighbour.
        object gate = BossAssemblyGate(boss);
        if (gate == null) return null;
        DungeonDoorController door = BossAssemblyField<DungeonDoorController>(gate, "door");
        if (door == null) return null;
        foreach (RoomHandler candidate in boss.connectedRooms)
        {
            if (candidate == null) continue;
            RuntimeExitDefinition exit = boss.GetExitDefinitionForConnectedRoom(candidate);
            if (exit != null && exit.linkedDoor == door) return candidate;
        }
        return null;
    }

    private static string BossAssemblyPoint(Vector2 point)
    {
        return point.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
            + point.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    // Stop this fixture's own drive without tearing down the run-level combat observation
    // (ReleaseCombatInput also unsubscribes the shot/collision observers and is a run-level release).
    // Used while the client stages outside the product's circle and once the product owns the player:
    // a forcedInput left behind would move the player in any frame where the product has already
    // cleared its own override, which is exactly the window the native intro opens.
    private void SuspendCombatDrive()
    {
        if (combatPlayer == null) return;
        combatPlayer.usingForcedInput = false;
        combatPlayer.forcedInput = Vector2.zero;
        CombatTrigger(false);
    }

    private IEnumerator AssembleBossDoor(RoomHandler boss, int floor)
    {
        ProgressionBossAssembly record = new ProgressionBossAssembly();
        record.floor = floor;
        record.role = role;
        progressionAssemblies.Add(record);
        // slot = IsClient ? mySlot : 0 (src/EtgMultiplayerBossAssembly.cs:349); IsClient is
        // HasManualPeer (src/EtgMultiplayerMod.cs:878-881, :481) and mySlot is the product's byte
        // slot (src/EtgMultiplayerMod.cs:535).
        bool isClient = Field<bool>("HasManualPeer");
        int slot = isClient ? (int)Field<byte>("mySlot") : 0;
        record.slot = slot;
        record.client = isClient;
        float radius = BossAssemblyRadius();
        int phase = -1, present = 0, required = 0, acknowledgements = 0;
        long token = 0;
        bool gateFound = false, roomEntered = false, boarded = false, intro = false, bypassed = false;
        bool insideMeetingCircle = false;
        float closest = float.MaxValue, landingSquared = float.MaxValue;
        Vector2 meeting = Vector2.zero, landing = Vector2.zero;
        // This end's own cell of gate.landing plus why it was or was not readable. The product uses the
        // same slot for its arrival test and for its boarding (:338-340, :349-354), so reading another
        // cell would compare the player against a teammate's landing; a cell that cannot be read is
        // recorded with its reason instead of silently publishing nothing.
        int landingSlot = -1;
        string landingRead = "gate-not-found";
        // Client staging: see the block comment above BossAssemblyWaitSeconds.
        float stagedSince = -1f;
        bool stagingReleased = false, stagingHold = false;
        string staging = "none";
        float started = Time.realtimeSinceStartup;
        float until = started + BossAssemblyWaitSeconds;
        float nextLog = started;
        bool done = false;
        Log("PROGRESSION-ASSEMBLY-BEGIN floor=" + floor + " role=" + role + " slot=" + slot
            + " client=" + isClient + " radius=" + radius.ToString("0.00", CultureInfo.InvariantCulture));
        while (true)
        {
            CheckFloorProgressionPeerFailure();
            object gate = BossAssemblyGate(boss);
            // The product measures presence with the hitbox unit centre
            // (src/EtgMultiplayerLifecycle.cs:326, used by TryCoopPosition from the assembly's
            // EvaluateBossAssembly) and landing arrival with the player transform position
            // (src/EtgMultiplayerBossAssembly.cs:340). Use both, not a different proxy.
            Vector2 body = combatPlayer.specRigidbody != null
                ? combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                : combatPlayer.CenterPosition;
            Vector2 origin = combatPlayer.transform.position;
            float meetingNow = float.MaxValue;
            if (gate != null)
            {
                gateFound = true;
                landingRead = "gate-found-no-landing";
                meeting = BossAssemblyField<Vector2>(gate, "meeting");
                phase = BossAssemblyField<byte>(gate, "phase");
                present = BossAssemblyField<byte>(gate, "present");
                required = BossAssemblyField<byte>(gate, "required");
                acknowledgements = BossAssemblyField<byte>(gate, "acknowledgements");
                uint gateToken = BossAssemblyField<uint>(gate, "token");
                if (gateToken != 0) token = gateToken;
                if (token != 0 && BossAssemblyField<uint>(gate, "localToken") == token) boarded = true;
                Vector2[] landings = BossAssemblyField<Vector2[]>(gate, "landing");
                if (landings == null) landingRead = "landing-array-missing";
                else if (slot < 0 || slot >= landings.Length)
                    landingRead = "slot-out-of-range slot=" + slot.ToString(CultureInfo.InvariantCulture)
                        + " cells=" + landings.Length.ToString(CultureInfo.InvariantCulture);
                else
                {
                    // PrepareBossLanding only ever stores real boss-room floor cells (:247-276), so the
                    // array's (0,0) default means "this slot has no cell yet", not a position; it is
                    // published as a reason instead of as a fake distance to the map origin.
                    landing = landings[slot];
                    if (landing == Vector2.zero)
                        landingRead = "slot-unassigned slot=" + slot.ToString(CultureInfo.InvariantCulture);
                    else
                    {
                        landingSlot = slot;
                        landingRead = "slot=" + slot.ToString(CultureInfo.InvariantCulture);
                    }
                }
                meetingNow = (body - meeting).sqrMagnitude;
                if (meetingNow < closest) closest = meetingNow;
                if (BossAssemblyHandshake.InsideMeetingCircle(meetingNow, radius))
                    insideMeetingCircle = true;
                // The product's own arrival window: it tests this end's transform against this end's
                // landing while the gate is still at phase 1 (:335-345 evaluated at :380) and the
                // native intro only starts at the commit (:445-465). Sampling from the boarding tick on
                // therefore measures the product's arrival, not the intro's scripted walk.
                if (boarded)
                {
                    float arrival = (origin - landing).sqrMagnitude;
                    if (arrival < landingSquared) landingSquared = arrival;
                }
            }
            roomEntered |= combatPlayer.CurrentRoom == boss;
            intro |= GameManager.IsBossIntro;
            // Being inside before the product committed, without the product's own boarding record,
            // is exactly the shortcut this fixture must not take (:151-160 allows only that token).
            if (gateFound && phase < 2 && roomEntered && !boarded) bypassed = true;
            done = gateFound && phase >= 2 && roomEntered && boarded && intro
                && BossAssemblyHandshake.LandedAtLanding(landingSquared);
            if (done || bypassed) break;
            float now = Time.realtimeSinceStartup;
            if (now >= until) break;
            // Past the token the product owns this player (:347-368 boards it and holds its input;
            // the intro then holds BossIntro input), so the fixture stops feeding its own walk.
            bool productOwnsPlayer = boarded || combatPlayer.IsInputOverridden;
            // Hold at the product's meeting point; the door itself stays held by the product. No
            // movement input is issued while the product owns the player (boarding/intro override).
            if (gateFound && phase < 2 && !roomEntered && !productOwnsPlayer)
            {
                stagingHold = false;
                // Client staging: the host commits on the first tick its own live centre is present
                // (:515-519) and boards itself in that same tick (:347-368), so an end that arrives
                // second is never sampled inside. Waiting outside the radius until the host's own slot
                // is counted makes the host the end that stands in the circle, and the client's own
                // crossing is then observed while the host still has to be told about it.
                // The band just outside the product's own circle. Stopping here is what keeps this
                // end out of the host's presence count while it waits.
                bool canStage = meetingNow > radius * radius
                    && meetingNow <= (radius + BossAssemblyStagingMargin)
                        * (radius + BossAssemblyStagingMargin);
                if (isClient && required >= 2 && !stagingReleased && stagedSince < 0f && canStage)
                {
                    stagedSince = now;
                    staging = "hold";
                    Log("PROGRESSION-ASSEMBLY-STAGE floor=" + floor + " role=" + role + " stage=hold"
                        + " distance=" + Math.Sqrt(meetingNow).ToString("0.00",
                            CultureInfo.InvariantCulture)
                        + " radius=" + radius.ToString("0.00", CultureInfo.InvariantCulture)
                        + " present=" + present + "/" + required);
                }
                if (stagedSince >= 0f && !stagingReleased)
                {
                    bool othersCounted = present >= required - 1;
                    bool settled = now - stagedSince >= BossAssemblyStagingSettleSeconds;
                    if (othersCounted && settled)
                    {
                        stagingReleased = true; staging = "released-present";
                        Log("PROGRESSION-ASSEMBLY-STAGE floor=" + floor + " role=" + role
                            + " stage=released-present present=" + present + "/" + required
                            + " stagedMs=" + ((now - stagedSince) * 1000f)
                                .ToString("0", CultureInfo.InvariantCulture));
                    }
                    else if (now - stagedSince >= BossAssemblyStagingSeconds)
                    {
                        stagingReleased = true; staging = "released-timeout";
                        Log("PROGRESSION-ASSEMBLY-STAGE floor=" + floor + " role=" + role
                            + " stage=released-timeout present=" + present + "/" + required
                            + " stagedMs=" + ((now - stagedSince) * 1000f)
                                .ToString("0", CultureInfo.InvariantCulture));
                    }
                    else stagingHold = true;
                }
                if (stagingHold) SuspendCombatDrive();
                else CombatTick("boss-assembly", meeting);
            }
            if (productOwnsPlayer) SuspendCombatDrive();
            if (now >= nextLog)
            {
                nextLog = now + 5f;
                Log("PROGRESSION-ASSEMBLY-WAIT floor=" + floor + " role=" + role + " gate=" + gateFound
                    + " phase=" + phase + " present=" + present + "/" + required
                    + " acked=" + acknowledgements
                    + " closest=" + (closest == float.MaxValue ? "none" : Math.Sqrt(closest)
                        .ToString("0.00", CultureInfo.InvariantCulture))
                    + " boarded=" + boarded + " room=" + roomEntered + " intro=" + intro
                    + " staging=" + staging + " landingRead=" + landingRead
                    + " distanceToLanding=" + (landingSquared == float.MaxValue ? "none"
                        : Math.Sqrt(landingSquared).ToString("0.00", CultureInfo.InvariantCulture))
                    + " elapsed=" + (now - started).ToString("0.0", CultureInfo.InvariantCulture) + "s");
            }
            yield return null;
        }
        BossAssemblyHandshake.Observation observation = new BossAssemblyHandshake.Observation();
        observation.gateFound = gateFound;
        observation.phase = phase;
        observation.present = present;
        observation.required = required;
        observation.radius = radius;
        observation.sawInsideMeetingCircle = insideMeetingCircle || DirectBossMode;
        observation.closestMeetingSquared = closest;
        observation.landingSquared = landingSquared;
        observation.roomEntered = roomEntered;
        observation.boarded = boarded;
        observation.introObserved = intro;
        observation.bypassed = bypassed;
        observation.timedOut = !done && !bypassed;
        // Do not leave the fixture's own forced input behind; WalkCombatRoom re-establishes its own
        // goal on the next tick. Clearing it while a product override is still held is harmless and
        // keeps the fixture from moving a player it no longer drives.
        SuspendCombatDrive();
        string failed = BossAssemblyHandshake.Failed(observation);
        record.passed = failed.Length == 0;
        record.criteria = BossAssemblyHandshake.Criteria(observation);
        record.failure = failed;
        record.gateFound = gateFound;
        record.phase = phase;
        record.present = present;
        record.required = required;
        record.acknowledgements = acknowledgements;
        record.token = token;
        record.radius = radius.ToString("0.00", CultureInfo.InvariantCulture);
        record.meeting = BossAssemblyPoint(meeting);
        record.landing = landingSlot < 0 ? "none" : BossAssemblyPoint(landing);
        record.landingSlot = landingSlot;
        record.landingRead = landingRead;
        record.staging = staging;
        record.stagedMs = stagedSince < 0f ? "0" : ((Time.realtimeSinceStartup - stagedSince) * 1000f)
            .ToString("0", CultureInfo.InvariantCulture);
        // Published in world units; the pass/fail predicates compare squared distances exactly
        // like the product does.
        record.closestMeeting = closest == float.MaxValue ? "none"
            : Math.Sqrt(closest).ToString("0.00", CultureInfo.InvariantCulture);
        // A landing distance is only absent when there is nothing honest to publish, and then the
        // reason is carried next to it instead of being dropped.
        record.distanceToLanding = landingSquared == float.MaxValue ? "none"
            : Math.Sqrt(landingSquared).ToString("0.00", CultureInfo.InvariantCulture);
        record.distanceToLandingReason = landingSquared != float.MaxValue ? ""
            : !gateFound ? "gate-not-found"
                : !boarded ? "not-boarded:" + landingRead
                : landingSlot < 0 ? landingRead
                : "boarded-without-sample:" + landingRead;
        record.insideMeetingCircle = insideMeetingCircle;
        record.roomEntered = roomEntered;
        record.boarded = boarded;
        record.introObserved = intro;
        record.bypassed = bypassed;
        record.waitedMs = ((Time.realtimeSinceStartup - started) * 1000f)
            .ToString("0", CultureInfo.InvariantCulture);
        try { record.introsStarted = Field<long>("bossAssemblyIntrosStarted"); }
        catch (Exception) { record.introsStarted = -1; }
        try { record.boardingsApplied = Field<long>("bossBoardingsApplied"); }
        catch (Exception) { record.boardingsApplied = -1; }
        // Both ends' counters are recorded: bossBoardingsApplied is a per-process counter
        // (src/EtgMultiplayerBossAssembly.cs:22 incremented at :367), so one end can never show the
        // pair's total. The peer's own observation is published next to it.
        WriteBossAssemblyPeerObservation(record);
        WriteFloorProgressionReceipt();
        Log("PROGRESSION-ASSEMBLY floor=" + floor + " role=" + role + " passed=" + record.passed
            + " phase=" + phase + " present=" + present + "/" + required
            + " acked=" + acknowledgements + " radius=" + record.radius
            + " meeting=" + record.meeting + " closest=" + record.closestMeeting
            + " landing=" + record.landing + " distanceToLanding=" + record.distanceToLanding
            + " distanceToLandingReason=" + (string.IsNullOrEmpty(record.distanceToLandingReason)
                ? "none" : record.distanceToLandingReason)
            + " landingRead=" + record.landingRead
            + " room=" + roomEntered + " boarded=" + boarded + " intro=" + intro
            + " staging=" + record.staging + " stagedMs=" + record.stagedMs
            + " introsStarted=" + record.introsStarted
            + " boardingsApplied=" + record.boardingsApplied + " waitedMs=" + record.waitedMs
            + " failing=" + (failed.Length == 0 ? "none" : failed));
        if (!record.passed)
            FailFloorProgression(floor,
                bypassed ? "boss-assembly-bypassed" : "boss-assembly-timeout",
                "gate=" + gateFound + " phase=" + phase + " present=" + present + "/" + required
                + " acked=" + acknowledgements + " radius=" + record.radius
                + " closest=" + record.closestMeeting + " landing=" + record.landing
                + " landingRead=" + record.landingRead
                + " distanceToLanding=" + record.distanceToLanding
                + " distanceToLandingReason=" + (string.IsNullOrEmpty(record.distanceToLandingReason)
                    ? "none" : record.distanceToLandingReason)
                + " room=" + roomEntered
                + " boarded=" + boarded + " intro=" + intro + " staging=" + record.staging
                + " waitedMs=" + record.waitedMs
                + " failing=" + failed);
    }

    // Test-only: after floor 1 is ready, both peers warp to the product's own boss-door meeting
    // point. The native BossAssembly already owns entry (it boards every living participant onto
    // gate.landing and starts the native intro in one commit), so this fixture does not invent a
    // second teleport path: it only removes the long walk that made the two ends arrive seconds
    // apart. The ordinary boss-room fight then runs through WalkCombatRoom.
    private IEnumerator RunDirectBossFloor()
    {
        yield return WaitFloorProgressionReady(1);
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        Check(combatPlayer != null, "DIRECT-BOSS native primary player");
        // 观察窗口内抬高夹具血量（1000），伤害/碰撞/权限不变；否则 bot 在 boss 战中倒地会把
        // 入场后的完整窗口砍断（run35 B: "Combat bot downed"）。这是测试夹具参数，不是产品配置。
        RequestFixtureHealth();
        Log("DIRECT-BOSS fixture health=" + InstanceFixtureHealth.ToString("0.0", CultureInfo.InvariantCulture)
            + " damageAndCollisionUnmodified=True");
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler boss = null;
        foreach (RoomHandler room in data.rooms)
            if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
            { boss = room; break; }
        if (boss == null) FailFloorProgression(1, "boss-room-missing", "no native FLOOR_BOSS room generated");
        object gate = BossAssemblyGate(boss);
        Vector2 meeting = gate != null ? BossAssemblyField<Vector2>(gate, "meeting") : boss.area.UnitCenter;
        Log("DIRECT-BOSS warp floor=1 role=" + role + " boss=" + boss.GetRoomName()
            + " meeting=" + meeting.x.ToString("0.00", CultureInfo.InvariantCulture)
            + "," + meeting.y.ToString("0.00", CultureInfo.InvariantCulture)
            + " from=" + combatPlayer.CenterPosition.x.ToString("0.00", CultureInfo.InvariantCulture)
            + "," + combatPlayer.CenterPosition.y.ToString("0.00", CultureInfo.InvariantCulture));
        combatPlayer.SetInputOverride("etgm-direct-boss");
        try { combatPlayer.WarpToPoint(meeting, false, true); }
        finally { combatPlayer.ClearInputOverride("etgm-direct-boss"); }
        if (combatPlayer.specRigidbody != null) combatPlayer.specRigidbody.Velocity = Vector2.zero;
        yield return null;
        BossGullObserveBegin(boss, 1);
        yield return AssembleBossDoor(boss, 1);
        yield return WalkCombatRoom(boss, 1, 1);
        BossGullObserveEnd(1);
        Log("DIRECT-BOSS done floor=1 role=" + role + " room=" + boss.GetRoomName()
            + " bosses=" + combatBossSeen.Count);
    }

    private IEnumerator ClearFloorProgression(int floor)
    {
        float now = Time.realtimeSinceStartup;
        float deadline = now + Math.Max(120f, FloorProgressionSeconds);
        if (combatPlayer == null || GameManager.Instance.PrimaryPlayer != combatPlayer)
            FailFloorProgression(floor, "player-changed", "native primary player changed");
        // The previous floor's arrival elevator is a native cabin; walking out of it is the same
        // on-foot exit the full-run driver uses, not a warp.
        yield return FullRunLeaveArrivalElevator(deadline);
        CheckFloorProgressionPeerFailure();
        DungeonData data = GameManager.Instance.Dungeon.data;
        if (data.Exit == null)
            FailFloorProgression(floor, "exit-room-missing", "DungeonData.Exit is null");
        RoomHandler boss = null;
        foreach (RoomHandler room in data.rooms)
            if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
            { boss = room; break; }
        if (boss == null)
            FailFloorProgression(floor, "boss-room-missing", "no native FLOOR_BOSS room generated");
        // Walk up to the door, not through it: the product's gather handshake owns boss-room entry
        // (src/EtgMultiplayerBossAssembly.cs:151-160,197-211), so the boss room is the one room this
        // route never walks into directly. The route target is the product's own approach room when
        // the ledger already names one (:116-124); otherwise the boss room is targeted and the walk
        // stops on the room before it.
        RoomHandler approach = BossAssemblyApproach(boss);
        RoomHandler routeTarget = approach != null ? approach : boss;
        List<RoomHandler> route = CombatRoute(combatPlayer.CurrentRoom, routeTarget);
        int step = 0;
        // Detour ladder (tests/RealPlayCombat.cs WalkCombatRoute): a room on this route whose walk
        // fails is recorded unreachable and the same room graph is re-planned around it, bounded per
        // floor. The boss room stays the caller's (stopBefore, walked only after AssembleBossDoor), a
        // boss/exit/key-locked door still fails exactly as before, and a skipped room clears nothing
        // and contributes nothing to the floor evidence. The per-room peer poll keeps the same
        // boundary it always had (beforeRoom).
        combatRouteStep = 0;
        // #245: pump this leg locally (same stack discipline as RealPlayProbe.cs:1162-1184) so a walk
        // timeout names the phase/room instead of escaping past the receipt's finally block.
        progressionLegStarted = Time.realtimeSinceStartup;
        progressionStage = "floor " + floor + " boss approach";
        yield return PumpProgression(WalkCombatRoute(route, routeTarget, boss, floor,
            CheckFloorProgressionPeerFailure), "boss-approach", floor);
        progressionLegStarted = -1f;
        step = combatRouteStep;
        CheckFloorProgressionPeerFailure();
        Log("PROGRESSION-ASSEMBLY-ROUTE floor=" + floor + " role=" + role
            + " approach=" + (approach == null ? "none" : approach.GetRoomName())
            + " boss=" + boss.GetRoomName() + " rooms=" + route.Count + " current="
            + combatPlayer.CurrentRoom.GetRoomName());
        // Both ends gather inside the product's ExitGateRadius of gate.meeting and stop; the product
        // then boards each participant onto gate.landing and starts the native intro.
        // #80: the Gull's entry/landing/exit observation arms here, before the product's own
        // commit can start the native intro, and closes after the boss room is cleared. It adds
        // only bounded BOSS-GULL trace lines plus its own boss-gatling-<floor>.json receipt
        // (tests/RealPlayBossGullObservation.cs); it never touches this fixture's verdict.
        BossGullObserveBegin(boss, floor);
        yield return AssembleBossDoor(boss, floor);
        CheckFloorProgressionPeerFailure();
        progressionLegStarted = Time.realtimeSinceStartup;
        progressionStage = "floor " + floor + " boss room";
        yield return PumpProgression(WalkCombatRoom(boss, floor, ++step), "boss-room", floor);
        progressionLegStarted = -1f;
        BossGullObserveEnd(floor);
        CheckFloorProgressionPeerFailure();
        List<DraGunRoomPlaceable> dragunPlaceables = boss.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
        if (dragunPlaceables != null && dragunPlaceables.Count > 0)
        {
            float bridgeDeadline = Time.realtimeSinceStartup + 45f;
            while (true)
            {
                CheckFloorProgressionPeerFailure();
                bool bridgeReady = false;
                for (int i = 0; i < dragunPlaceables.Count; i++)
                {
                    DraGunRoomPlaceable placeable = dragunPlaceables[i];
                    if (placeable == null) continue;
                    MovingPlatform bridge = typeof(DraGunRoomPlaceable).GetField("m_deathBridge", Hidden)
                        .GetValue(placeable) as MovingPlatform;
                    if (FullRunBridgeReady(placeable.DraGunKilled, bridge == null ? null : bridge.specRigidbody))
                    {
                        bridgeReady = true;
                        break;
                    }
                }
                if (bridgeReady) break;
                if (Time.realtimeSinceStartup > bridgeDeadline)
                    FailFloorProgression(floor, "dragun-bridge-timeout", "native Dragun death bridge not ready");
                yield return null;
            }
            fullRunRegions = null; fullRunRollEdges.Clear();
            fullRunGoalRoom = null; fullRunGoalReachable = null;
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        }
        if (combatPlayer != null && combatPlayer.CurrentRoom != data.Exit
            && (combatPlayer.CurrentRoom != boss || !FullRunPositionInRoom(combatPlayer, data, boss)))
        {
            Vector2 bossGoal = CombatRoomGoal(boss, boss.area.UnitCenter);
            Log("PROGRESSION-BOSS-RETURN floor=" + floor + " role=" + role + " current="
                + (combatPlayer.CurrentRoom == null ? "null" : combatPlayer.CurrentRoom.GetRoomName())
                + " boss=" + boss.GetRoomName() + " goal=" + bossGoal);
            float returnUntil = Time.realtimeSinceStartup + 30f;
            while (combatPlayer.CurrentRoom != boss || !FullRunPositionInRoom(combatPlayer, data, boss))
            {
                CheckFloorProgressionPeerFailure();
                if (Time.realtimeSinceStartup >= returnUntil)
                    FailFloorProgression(floor, "boss-return-timeout",
                        "could not return inside defeated boss room " + boss.GetRoomName());
                CombatTick("boss-return", bossGoal);
                yield return null;
            }
            ReleaseCombatInput();
        }
        if (combatPlayer != null && combatPlayer.CurrentRoom == data.Exit
            && FullRunPositionInRoom(combatPlayer, data, data.Exit))
        {
            Log("PROGRESSION-BOSS-ALREADY-EXIT floor=" + floor + " role=" + role);
        }
        else
        {
            List<RoomHandler> exitRoute = CombatRoute(boss, data.Exit);
            if (exitRoute.Count == 0)
                FailFloorProgression(floor, "exit-route-missing", "native room graph has no boss->exit route");
            // #245: WalkFullRunBossExitRoute yields WalkCombatRoom one level down; the recursive pump is
            // what makes that grandchild timeout observable here instead of at the probe's top driver.
            progressionLegStarted = Time.realtimeSinceStartup;
            progressionStage = "floor " + floor + " boss egress and native departure";
            yield return PumpProgression(WalkFullRunBossExitRoute(boss, exitRoute, floor, step),
                "exit-route", floor);
            progressionLegStarted = -1f;
        }
        CheckFloorProgressionPeerFailure();
        // Both peers stand in the native exit room before either boards: the elevator's own
        // COOP_2_PLAYER gate refuses departure until every living player is inside its trigger.
        File.WriteAllText(Path.Combine(root, role + "-progression-exit" + floor + ".ok"), "ready",
            new UTF8Encoding(false));
        yield return WaitFloorProgressionFiles(floor, "progression-exit" + floor,
            Math.Max(150f, FloorProgressionSeconds));
        string departureKind = "";
        string departureName = "";
        ElevatorDepartureController elevator = FindFloorProgressionElevator(data);
        if (elevator != null)
        {
            departureKind = "elevator";
            departureName = elevator.gameObject.name;
            Log("PROGRESSION-DEPART-BEGIN floor=" + floor + " role=" + role + " kind=elevator"
                + " object=" + departureName + " spawn=" + elevator.spawnTransform.position);
            yield return FullRunBoardElevator(elevator, floor);
        }
        else
        {
            ExitController exitDoor = FindFloorProgressionExitDoor(data);
            if (exitDoor != null)
            {
                departureKind = "exit-door";
                departureName = exitDoor.gameObject.name;
                Log("PROGRESSION-DEPART-BEGIN floor=" + floor + " role=" + role + " kind=exit-door"
                    + " object=" + departureName);
                yield return WalkFloorProgressionExitDoor(exitDoor, floor, deadline);
            }
            else
            {
                BulletVeilController exitVeil = SelectFullRunEndingVeil(
                    UnityEngine.Object.FindObjectsOfType<BulletVeilController>(), data.Exit);
                if (exitVeil == null)
                    FailFloorProgression(floor, "native-exit-missing",
                        "no ElevatorDepartureController, ExitController, or BulletVeilController in data.Exit");
                departureKind = "bullet-hell";
                departureName = exitVeil.gameObject.name;
                Log("PROGRESSION-DEPART-BEGIN floor=" + floor + " role=" + role + " kind=bullet-hell"
                    + " object=" + departureName);
                yield return WalkFloorProgressionBulletHell(exitVeil, data, floor, deadline);
            }
        }
        yield return WaitFloorProgressionChanged(floor);
        combatFloors++;
        combatTransitions++;
        ProgressionDeparture departure = new ProgressionDeparture();
        departure.floor = floor;
        departure.kind = departureKind;
        departure.objectName = departureName;
        departure.startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        departure.counterAfter = FloorProgressionCounter();
        progressionDepartures.Add(departure);
        WriteFloorProgressionReceipt();
        Log("PROGRESSION-DEPART floor=" + floor + " role=" + role + " kind=" + departureKind
            + " object=" + departureName + " counterAfter=" + departure.counterAfter);
    }

    private static bool FloorProgressionExitArea(DungeonData data, RoomHandler room)
    {
        if (data == null || data.Exit == null || room == null) return false;
        return room == data.Exit || data.Exit.connectedRooms.Contains(room);
    }

    private ElevatorDepartureController FindFloorProgressionElevator(DungeonData data)
    {
        ElevatorDepartureController best = null;
        float bestDistance = float.MaxValue;
        foreach (ElevatorDepartureController candidate in
            UnityEngine.Object.FindObjectsOfType<ElevatorDepartureController>())
        {
            if (candidate == null || candidate.spawnTransform == null) continue;
            IntVector2 cell = ((Vector2)candidate.spawnTransform.position)
                .ToIntVector2(VectorConversions.Floor);
            RoomHandler room = data.CheckInBoundsAndValid(cell.x, cell.y)
                ? data.GetAbsoluteRoomFromPosition(cell) : null;
            // Only the native exit room or its immediate neighbour can own the departure elevator;
            // a global nearest search would board the arrival cabin and never change floors.
            if (!FloorProgressionExitArea(data, room)) continue;
            float distance = Vector2.Distance(combatPlayer.CenterPosition,
                candidate.spawnTransform.position);
            if (distance < bestDistance) { best = candidate; bestDistance = distance; }
        }
        return best;
    }

    private ExitController FindFloorProgressionExitDoor(DungeonData data)
    {
        ExitController best = null;
        float bestDistance = float.MaxValue;
        foreach (ExitController candidate in UnityEngine.Object.FindObjectsOfType<ExitController>())
        {
            if (candidate == null) continue;
            IntVector2 cell = ((Vector2)candidate.transform.position)
                .ToIntVector2(VectorConversions.Floor);
            RoomHandler room = data.CheckInBoundsAndValid(cell.x, cell.y)
                ? data.GetAbsoluteRoomFromPosition(cell) : null;
            if (!FloorProgressionExitArea(data, room)) continue;
            float distance = Vector2.Distance(combatPlayer.CenterPosition,
                candidate.transform.position);
            if (distance < bestDistance) { best = candidate; bestDistance = distance; }
        }
        return best;
    }

    private IEnumerator WalkFloorProgressionExitDoor(ExitController exitDoor, int floor,
        float deadline)
    {
        SpeculativeRigidbody body = exitDoor.GetComponentInChildren<SpeculativeRigidbody>();
        if (body == null)
            FailFloorProgression(floor, "exit-door-body-missing",
                "native ExitController has no SpeculativeRigidbody");
        while (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor
            && !GameManager.Instance.IsLoadingLevel)
        {
            CheckFloorProgressionPeerFailure();
            if (Time.realtimeSinceStartup >= deadline)
                FailFloorProgression(floor, "exit-door-timeout", "native ExitController not crossed");
            CombatTick("progression-exit-door", body.UnitCenter);
            yield return null;
        }
        if (combatPlayer != null)
        {
            combatPlayer.usingForcedInput = false;
            combatPlayer.forcedInput = Vector2.zero;
        }
        CombatTrigger(false);
    }

    private IEnumerator WalkFloorProgressionBulletHell(BulletVeilController exitVeil, DungeonData data,
        int floor, float deadline)
    {
        PixelCollider trigger = FullRunEndingTrigger(exitVeil, data.Exit);
        if (trigger == null)
            FailFloorProgression(floor, "bullet-hell-veil-trigger-missing",
                "native BulletVeilController trigger missing");
        while (!GameManager.Instance.IsLoadingLevel
            && GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.END_TIMES)
        {
            CheckFloorProgressionPeerFailure();
            if (Time.realtimeSinceStartup >= deadline)
                FailFloorProgression(floor, "bullet-hell-veil-timeout",
                    "native BulletVeilController not crossed");
            CombatTick("ending-exit", FullRunEndingGoal(combatPlayer, trigger));
            DriveFullRunEndingEntry(trigger);
            yield return null;
        }
        ReleaseCombatInput();
        while (GameManager.Instance.IsLoadingLevel
            || GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.END_TIMES
            || GameManager.Instance.PrimaryPlayer == null
            || GameManager.Instance.PrimaryPlayer.IsInputOverridden
            || UnityEngine.Object.FindObjectOfType<ArkController>() == null)
        {
            CheckFloorProgressionPeerFailure();
            if (Time.realtimeSinceStartup >= deadline)
                FailFloorProgression(floor, "endtimes-ready-timeout", "END_TIMES scene not ready");
            yield return null;
        }
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        combatObstacles.Clear(); fullRunRegions = null; fullRunRollEdges.Clear();
        fullRunGoalRoom = null; fullRunGoalReachable = null;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        File.WriteAllText(Path.Combine(root, role + "-progression-endtimes" + floor + ".ok"), "ready",
            new UTF8Encoding(false));
        yield return WaitFloorProgressionFiles(floor, "progression-endtimes" + floor,
            Math.Max(150f, FloorProgressionSeconds));
        if (role == "A")
        {
            HellDragZoneController zone = null;
            foreach (HellDragZoneController candidate in UnityEngine.Object.FindObjectsOfType<HellDragZoneController>())
            {
                if (candidate == null || !candidate.gameObject.activeInHierarchy) continue;
                if (candidate.specRigidbody != null && candidate.specRigidbody.enabled)
                {
                    zone = candidate;
                    break;
                }
            }
            if (zone == null)
                FailFloorProgression(floor, "hell-drag-missing",
                    "no active native HellDragZoneController in END_TIMES");
            bool holeActive = zone.HoleObject != null && zone.HoleObject.activeInHierarchy;
            Vector2 hellGoal = holeActive
                ? (Vector2)zone.HoleObject.transform.position
                : zone.specRigidbody.UnitCenter;
            Log("PROGRESSION-HELL-DRAG floor=" + floor + " role=" + role + " goal=" + hellGoal
                + " holeActive=" + holeActive);
            float endingDeadline = Math.Max(deadline, Time.realtimeSinceStartup + 180f);
            while (combatPlayer == null || combatPlayer.CurrentInputState == PlayerInputState.NoInput
                || combatPlayer.IsInputOverridden || !combatPlayer.IsVisible)
            {
                CheckFloorProgressionPeerFailure();
                if (Time.realtimeSinceStartup >= endingDeadline)
                    FailFloorProgression(floor, "endtimes-control-timeout",
                        "player control did not unlock in END_TIMES");
                SuspendCombatDrive();
                yield return null;
            }
            fullRunEndingEntered = true;
            fullRunEndingHazards.Clear();
            try
            {
                combatObstacles.Clear(); fullRunRegions = null; fullRunRollEdges.Clear();
                fullRunGoalRoom = null; fullRunGoalReachable = null;
                combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
                DungeonData endData = GameManager.Instance.Dungeon != null
                    ? GameManager.Instance.Dungeon.data
                    : null;
                if (endData == null)
                    FailFloorProgression(floor, "hell-drag-data-missing",
                        "no DungeonData in END_TIMES");
                IntVector2 hellCell = hellGoal.ToIntVector2(VectorConversions.Floor);
                RoomHandler endRoom = endData.GetAbsoluteRoomFromPosition(hellCell);
                List<Vector2> hellCandidates = new List<Vector2>();
                for (int y = hellCell.y - 6; y <= hellCell.y + 6; y++)
                {
                    for (int x = hellCell.x - 6; x <= hellCell.x + 6; x++)
                    {
                        if (!endData.CheckInBoundsAndValid(x, y)) continue;
                        if (!FullRunWalkable(endData, x, y) || endData[x, y].isOccupied
                            || endData.isTopWall(x, y))
                            continue;
                        if (endRoom != null && endData.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != endRoom)
                            continue;
                        hellCandidates.Add(new Vector2(x + 0.5f, y + 0.5f));
                    }
                }
                if (hellCandidates.Count == 0)
                    FailFloorProgression(floor, "hell-drag-candidates-missing",
                        "no walkable cells near HellDragZoneController at " + hellGoal);
                hellCandidates.Sort(delegate(Vector2 a, Vector2 b)
                {
                    float da = Vector2.Distance(a, hellGoal);
                    float db = Vector2.Distance(b, hellGoal);
                    bool aOutside = da >= 2.7f;
                    bool bOutside = db >= 2.7f;
                    if (aOutside != bOutside) return aOutside ? -1 : 1;
                    return da.CompareTo(db);
                });
                Log("PROGRESSION-HELL-DRAG-ROUTE floor=" + floor + " candidates=" + hellCandidates.Count
                    + " first=" + hellCandidates[0]);
                yield return SelectFullRunWalkCandidate(hellCandidates, endRoom, endingDeadline);
                List<Vector2> hellPath = new List<Vector2>();
                int hellPathIndex = 0;
                float hellRepathAt = 0f;
                float traceAt = 0f;
                while (!GameManager.Instance.IsLoadingLevel
                    && Field<int>("hostFloorCounter") == floor)
                {
                    CheckFloorProgressionPeerFailure();
                    if (Time.realtimeSinceStartup >= endingDeadline)
                        FailFloorProgression(floor, "hell-drag-timeout",
                            "native HellDragZoneController did not trigger");
                    if (combatPlayer == null || combatPlayer.CurrentInputState == PlayerInputState.NoInput
                        || combatPlayer.IsInputOverridden || !combatPlayer.IsVisible)
                    {
                        if (combatPlayer != null && Time.realtimeSinceStartup >= traceAt)
                        {
                            traceAt = Time.realtimeSinceStartup + 2f;
                            Log("PROGRESSION-HELL-DRAG-WAIT floor=" + floor + " here=" + combatPlayer.CenterPosition
                                + " goal=" + hellGoal + " dist="
                                + Vector2.Distance(combatPlayer.CenterPosition, hellGoal).ToString("0.00", CultureInfo.InvariantCulture)
                                + " inputState=" + combatPlayer.CurrentInputState
                                + " override=" + combatPlayer.IsInputOverridden
                                + " visible=" + combatPlayer.IsVisible
                                + " path=" + hellPathIndex + "/" + hellPath.Count);
                        }
                        SuspendCombatDrive();
                        yield return null;
                        continue;
                    }
                    Vector2 here = combatPlayer.CenterPosition;
                    combatPathStart = here.ToIntVector2(VectorConversions.Floor);
                    if (Time.realtimeSinceStartup >= hellRepathAt || hellPathIndex >= hellPath.Count)
                    {
                        hellRepathAt = Time.realtimeSinceStartup + 1f;
                        hellPath.Clear();
                        hellPathIndex = 0;
                        if (Pathfinding.Pathfinder.HasInstance)
                        {
                            Pathfinding.Path path = FullRunFindPath(here, hellGoal, true);
                            if (path != null)
                                foreach (IntVector2 cell in path.Positions)
                                    hellPath.Add(Pathfinding.Pathfinder.GetClearanceOffset(cell, path.Clearance));
                        }
                        hellPath.Add(hellGoal);
                    }
                    while (hellPathIndex < hellPath.Count - 1
                        && Vector2.Distance(here, hellPath[hellPathIndex]) <= 0.6f)
                        hellPathIndex++;
                    Vector2 stepTarget = hellPathIndex < hellPath.Count ? hellPath[hellPathIndex] : hellGoal;
                    Vector2 delta = stepTarget - here;
                    combatPlayer.usingForcedInput = true;
                    combatPlayer.forcedInput = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector2.zero;
                    CombatTrigger(false);
                    if (Time.realtimeSinceStartup >= traceAt)
                    {
                        traceAt = Time.realtimeSinceStartup + 2f;
                        Log("PROGRESSION-HELL-DRAG-WAIT floor=" + floor + " here=" + here
                            + " goal=" + hellGoal + " dist="
                            + Vector2.Distance(here, hellGoal).ToString("0.00", CultureInfo.InvariantCulture)
                            + " inputState=" + combatPlayer.CurrentInputState
                            + " override=" + combatPlayer.IsInputOverridden
                            + " visible=" + combatPlayer.IsVisible
                            + " path=" + hellPathIndex + "/" + hellPath.Count
                            + " forced=" + combatPlayer.forcedInput);
                    }
                    yield return null;
                }
            }
            finally
            {
                fullRunEndingEntered = false;
                ReleaseCombatInput();
            }
        }
    }

    private IEnumerator WaitFloorProgressionChanged(int floor)
    {
        float until = Time.realtimeSinceStartup + Math.Max(120f, FloorProgressionSeconds);
        while (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") <= floor)
        {
            CheckFloorProgressionPeerFailure();
            if (Time.realtimeSinceStartup >= until)
                FailFloorProgression(floor, "departure-timeout",
                    "native departure did not change floor counter from " + floor);
            yield return null;
        }
        Log("PROGRESSION-DEPART-LOADED floor=" + floor + " role=" + role + " counter="
            + FloorProgressionCounter() + " loading=" + GameManager.Instance.IsLoadingLevel);
    }

    // The native Mask_Gun prefab is the same diagnostic weapon the full-run driver verifies. It is
    // added once on floor 1 so the fixture can actually clear every natural boss with a native gun;
    // it does not touch floor loading, layout, damage permissions or the elevator gate.
    private void PrepareFloorProgressionGun()
    {
        Gun gun = null;
        int matches = 0;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate == null || candidate.PickupObjectId != 338 || candidate.name != "Mask_Gun")
                continue;
            gun = candidate;
            matches++;
        }
        Check(matches == 1 && gun != null && gun.InfiniteAmmo && gun.DefaultModule != null
            && gun.DefaultModule.projectiles != null && gun.DefaultModule.projectiles.Count > 0,
            "floor progression native Mask_Gun 338 prefab");
        Gun acquired = combatPlayer.inventory.AddGunToInventory(gun, true);
        Check(acquired != null && combatPlayer.CurrentGun == acquired,
            "floor progression fixture gun equipped");
        progressionFixtureGunId = acquired.PickupObjectId;
        progressionFixtureGunName = acquired.name;
        Log("PROGRESSION-GUN role=" + role + " id=" + progressionFixtureGunId
            + " name=" + progressionFixtureGunName + " infiniteAmmo=" + acquired.InfiniteAmmo);
    }

    // #23 heap composition: per-floor object census, called only at floor enter/leave and at PASS
    // (never per frame). It records heap size plus the classes a client replica layer can retain:
    // replica enemies `EtgmEnemy_*`, other `Etgm*` helpers, native AIActors, Projectiles and their
    // `Etgm*` replicas, Renderers and tk2d animators. "Heap grows every floor" can then be attributed
    // to a class instead of guessed. The census allocates its own arrays, so the heap before/after
    // delta is logged as scanKB and never treated as a leak.
    private void LogHeapComposition(string phase, int floor)
    {
        long before = GC.GetTotalMemory(false);
        int gcBefore = GC.CollectionCount(0);
        GameObject[] objects = UnityEngine.Object.FindObjectsOfType<GameObject>();
        int replicaEnemies = 0;
        int etgmHelpers = 0;
        for (int i = 0; i < objects.Length; i++)
        {
            string name = objects[i] == null ? "" : objects[i].name;
            if (name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) replicaEnemies++;
            else if (name.StartsWith("Etgm", StringComparison.Ordinal)) etgmHelpers++;
        }
        Projectile[] projectiles = UnityEngine.Object.FindObjectsOfType<Projectile>();
        int replicaProjectiles = 0;
        for (int i = 0; i < projectiles.Length; i++)
        {
            Projectile candidate = projectiles[i];
            if (candidate != null && candidate.gameObject != null
                && candidate.gameObject.name.StartsWith("Etgm", StringComparison.Ordinal))
                replicaProjectiles++;
        }
        int actors = UnityEngine.Object.FindObjectsOfType<AIActor>().Length;
        int renderers = UnityEngine.Object.FindObjectsOfType<Renderer>().Length;
        int animators = UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>().Length;
        long after = GC.GetTotalMemory(false);
        Log("HEAP-COMPOSITION phase=" + phase + " floor=" + floor + " role=" + role
            + " heapMB=" + (after / 1048576L)
            + " scanKB=" + ((after - before) / 1024L)
            + " gc=" + (GC.CollectionCount(0) - gcBefore)
            + " objects=" + objects.Length + " replicaEnemies=" + replicaEnemies
            + " etgmHelpers=" + etgmHelpers
            + " projectiles=" + projectiles.Length + " replicaProjectiles=" + replicaProjectiles
            + " actors=" + actors + " renderers=" + renderers + " animators=" + animators);
    }

    // #274 F1: read-only floor resource snapshot (ETGM_FLOOR_RESOURCE_SNAPSHOT=1, default off).
    // Called once per floor enter and once per floor leave on each peer, next to LogHeapComposition.
    // It reads only fields the product already keeps: the two uncapped caches (enemyTemplateCache,
    // GoopDefinitionCache) and the floor tables ClearProjectileState/ClearGoopState own. The line is
    // the only new output; nothing in the product reads it and no assertion depends on it.
    private static readonly bool floorResourceSnapshotEnabled =
        Environment.GetEnvironmentVariable("ETGM_FLOOR_RESOURCE_SNAPSHOT") == "1";
    private static readonly string[] floorResourceProjectileTables = new string[]
    {
        "pendingProjectiles", "removedProjectileIds", "hostProjectileIds",
        "lateCreateProjectileIds", "lateCreateProjectileOrder",
        "remoteProjectiles", "remoteProjectileIds", "hostProjectiles",
        "enemyBulletTemplates", "descriptorCatalog"
    };
    private static readonly string[] floorResourceGoopTables = new string[]
    {
        "goopBatch", "goopJournal", "goopUnresolvedOpIds", "goopUnresolvedAsks",
        "goopDefinitions", "goopReceivedDefinitionKeys", "goopRegisteredDefinitionKeys",
        "goopDefinitionIndex", "goopDefinitionByName"
    };
    private static readonly string[] floorResourceKeyTables = new string[]
    {
        "remoteProjectiles", "hostProjectiles", "ownerResourceKeys",
        "enemyBulletTemplates", "descriptorCatalog"
    };
    // Plan v4 C.4 / A1(a): the five tables that must be empty after the floor cleanup. A1(a)
    // compares leave(N) ids against enter(N+1), so each one gets <=8 cheap id samples. When a
    // table or its items cannot be rendered as a token the field says keys-unavailable.
    private static readonly string[] floorResourceIdTables = new string[]
    {
        "pendingProjectiles", "removedProjectileIds", "hostProjectileIds",
        "lateCreateProjectileIds", "lateCreateProjectileOrder"
    };

    private void LogFloorResourceSnapshot(string phase, int floor)
    {
        if (!floorResourceSnapshotEnabled) return;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        System.Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        StringBuilder line = new StringBuilder("RESOURCE-SNAPSHOT phase=");
        line.Append(phase).Append(" floor=").Append(floor.ToString(CultureInfo.InvariantCulture))
            .Append(" role=").Append(role).Append(" frame=")
            .Append(Time.frameCount.ToString(CultureInfo.InvariantCulture));
        AppendFloorResourceTable(line, product, "enemyTemplateCache", mod);
        AppendFloorResourceTable(line, product, "GoopDefinitionCache", null);
        foreach (string name in floorResourceProjectileTables)
            AppendFloorResourceTable(line, product, name, mod);
        foreach (string name in floorResourceGoopTables)
            AppendFloorResourceTable(line, product, name, mod);
        foreach (string name in floorResourceKeyTables)
            AppendFloorResourceKeys(line, product, name, mod);
        foreach (string name in floorResourceIdTables)
            AppendFloorResourceIds(line, product, name, mod);
        AppendFloorResourceSources(line, product, "enemyTemplateCache", mod);
        AppendFloorResourceSources(line, product, "GoopDefinitionCache", null);
        long heapBytes = GC.GetTotalMemory(false);
        long heapSizeBytes = ProbeHeapSize();
        double snapshotMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - started)
            / System.Diagnostics.Stopwatch.Frequency;
        line.Append(" snapshotMs=").Append(snapshotMs.ToString("F2", CultureInfo.InvariantCulture))
            .Append(" heapBytes=").Append(heapBytes.ToString(CultureInfo.InvariantCulture))
            .Append(" heapSizeBytes=").Append(heapSizeBytes.ToString(CultureInfo.InvariantCulture))
            .Append(" gc0=").Append(GC.CollectionCount(0).ToString(CultureInfo.InvariantCulture));
        Log(line.ToString());
    }

    private static System.Reflection.FieldInfo FloorResourceField(System.Type product, string name)
    {
        return product.GetField(name, System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Static
            | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic);
    }

    private static object FloorResourceRead(System.Type product, string name, object target)
    {
        System.Reflection.FieldInfo field = FloorResourceField(product, name);
        if (field == null) return null;
        try { return field.GetValue(target); } catch (Exception) { return null; }
    }

    // Dictionary<TKey,TValue> implements the non-generic IDictionary, List<T> the non-generic
    // ICollection, and HashSet<T> neither, so its Count property is the last resort.
    private static int FloorResourceCount(object collection)
    {
        if (collection == null) return -1;
        System.Collections.IDictionary dictionary = collection as System.Collections.IDictionary;
        if (dictionary != null) return dictionary.Count;
        System.Collections.ICollection items = collection as System.Collections.ICollection;
        if (items != null) return items.Count;
        System.Reflection.PropertyInfo count = collection.GetType().GetProperty("Count");
        if (count == null) return -1;
        try
        {
            return System.Convert.ToInt32(count.GetValue(collection, null),
                CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    private static void AppendFloorResourceTable(StringBuilder line, System.Type product,
        string name, object target)
    {
        int count = FloorResourceCount(FloorResourceRead(product, name, target));
        line.Append(' ').Append(name).Append('=');
        if (count < 0) line.Append("missing");
        else line.Append(count.ToString(CultureInfo.InvariantCulture));
    }

    // One token per key, safe for a space/'='/',' delimited log line. Private key structs such as
    // GoopDefinitionKey expose a public string field Name; ProjectileResourceKey exposes its
    // readonly value fields. A key type with no printable identity is reported, not guessed.
    private static string FloorResourceSample(object key)
    {
        if (key == null) return null;
        string text = key as string;
        if (text != null) return text;
        System.Type type = key.GetType();
        if (type.IsPrimitive || type.IsEnum)
            return System.Convert.ToString(key, CultureInfo.InvariantCulture);
        System.Reflection.FieldInfo nameField = type.GetField("Name",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        if (nameField != null && nameField.FieldType == typeof(string))
            return (string)nameField.GetValue(key);
        System.Reflection.FieldInfo[] fields = type.GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        if (fields.Length == 0 || fields.Length > 5) return null;
        StringBuilder parts = new StringBuilder();
        for (int i = 0; i < fields.Length; i++)
        {
            object value = fields[i].GetValue(key);
            System.Type fieldType = fields[i].FieldType;
            if (value != null && !(fieldType == typeof(string) || fieldType.IsPrimitive
                || fieldType.IsEnum)) return null;
            if (i > 0) parts.Append('/');
            parts.Append(value == null ? "" : System.Convert.ToString(value, CultureInfo.InvariantCulture));
        }
        return parts.ToString();
    }

    private static string FloorResourceToken(string value)
    {
        if (value == null) return null;
        StringBuilder clean = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            clean.Append(c == ' ' || c == '\t' || c == ',' || c == '=' ? '_' : c);
        }
        return clean.ToString();
    }

    private static void AppendFloorResourceKeys(StringBuilder line, System.Type product,
        string name, object target)
    {
        line.Append(" keys.").Append(name).Append('=');
        object collection = FloorResourceRead(product, name, target);
        System.Collections.IDictionary dictionary = collection as System.Collections.IDictionary;
        System.Collections.IList list = collection as System.Collections.IList;
        System.Collections.IEnumerable sequence = null;
        if (dictionary != null) sequence = dictionary.Keys;
        else if (list != null) sequence = list;
        if (sequence == null) { line.Append("keys-unavailable"); return; }
        List<string> samples = new List<string>();
        foreach (object item in sequence)
        {
            string sample = FloorResourceToken(FloorResourceSample(item));
            if (sample == null) { line.Append("keys-unavailable"); return; }
            samples.Add(sample);
            if (samples.Count >= 8) break;
        }
        if (samples.Count == 0) { line.Append("none"); return; }
        line.Append(string.Join(",", samples.ToArray()));
    }

    // Cheap id samples for the five must-empty tables. Four are id->payload maps (the key is the
    // id); hostProjectileIds is Projectile->uint, so its ValueCollection holds the cheap id.
    // lateCreateProjectileOrder is a Queue<uint>, so its enumeration order is the queue order.
    private static void AppendFloorResourceIds(StringBuilder line, System.Type product,
        string name, object target)
    {
        line.Append(" ids.").Append(name).Append('=');
        object collection = FloorResourceRead(product, name, target);
        System.Collections.IEnumerable sequence = null;
        System.Collections.IDictionary dictionary = collection as System.Collections.IDictionary;
        if (dictionary != null)
        {
            sequence = name == "hostProjectileIds"
                ? (System.Collections.IEnumerable)dictionary.Values
                : (System.Collections.IEnumerable)dictionary.Keys;
        }
        else if (collection is System.Collections.IEnumerable)
        {
            sequence = (System.Collections.IEnumerable)collection;
        }
        if (sequence == null) { line.Append("keys-unavailable"); return; }
        List<string> samples = new List<string>();
        foreach (object item in sequence)
        {
            string sample = FloorResourceToken(FloorResourceSample(item));
            if (sample == null) { line.Append("keys-unavailable"); return; }
            samples.Add(sample);
            if (samples.Count >= 8) break;
        }
        if (samples.Count == 0) { line.Append("none"); return; }
        line.Append(string.Join(",", samples.ToArray()));
    }

    private static void AppendFloorResourceSources(StringBuilder line, System.Type product,
        string name, object target)
    {
        line.Append(" src.").Append(name).Append('=');
        object collection = FloorResourceRead(product, name, target);
        System.Collections.IDictionary dictionary = collection as System.Collections.IDictionary;
        if (dictionary == null) { line.Append("keys-unavailable"); return; }
        List<string> samples = new List<string>();
        foreach (object key in dictionary.Keys)
        {
            string sample = FloorResourceToken(FloorResourceSample(key));
            if (sample == null) { line.Append("keys-unavailable"); return; }
            samples.Add(sample);
            if (samples.Count >= 8) break;
        }
        if (samples.Count == 0) { line.Append("none"); return; }
        line.Append(string.Join(",", samples.ToArray()));
    }

    private IEnumerator RunFloorProgression()
    {
        progressionStartedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        progressionStatus = "INCOMPLETE";
        progressionStage = "setup";
        progressionFailureFloor = 0;
        progressionFailureReason = "";
        progressionFailureDetail = "";
        progressionLegStarted = -1f;
        progressionFailureKind = "";
        progressionFailurePhase = "";
        progressionFailureRoom = "";
        progressionFailureTarget = "";
        progressionFailureGoal = "";
        progressionFailureNearest = "";
        progressionFailureNext = "";
        progressionFailureDoor = "";
        progressionFailureSealed = false;
        progressionFailureElapsedMs = 0;
        progressionFailureDeadlineSeconds = 0;
        progressionFailureLine = "";
        progressionFailureLastPosition = "";
        progressionFailureSignals = "";
        progressionFloors.Clear();
        progressionDepartures.Clear();
        progressionAssemblies.Clear();
        CloseFloorProgressionProductLog();
        try
        {
            RequestFixtureHealth();
            combatPlayer = GameManager.Instance.PrimaryPlayer;
            Check(combatPlayer != null && combatPlayer.healthHaver != null,
                "floor progression native player exists");
            Check(!combatPlayer.healthHaver.PreventAllDamage,
                "floor progression native damage enabled");
            combatPlayer.PostProcessProjectile += ObserveCombatPlayerShot;
            combatPlayer.specRigidbody.OnCollision += ObserveCombatCollision;
            combatActive = true;
            combatLastPosition = combatPlayer.CenterPosition;
            combatObstacles.Clear();
            combatPath.Clear();
            combatPathAt = 0;
            combatRepathAt = 0f;
            combatAvoidUntil = 0f;
            combatRollAt = Time.realtimeSinceStartup + 2f;
            int floors = FloorProgressionRequestedFloors;
            Log("PROGRESSION start role=" + role + " floors=" + floors + " seconds="
                + FloorProgressionSeconds.ToString("0", CultureInfo.InvariantCulture)
                + " fixtureHealthMaximum=" + InstanceFixtureHealth.ToString("0.0",
                    CultureInfo.InvariantCulture) + " godMode=false directFloorLoads=false"
                + " fixtureWarps=false");
            LogHeapComposition("start", 0);
            for (int floor = 1; floor <= floors; floor++)
            {
                progressionCurrentFloor = floor;
                progressionStage = "floor " + floor + " readiness";
                yield return WaitFloorProgressionReady(floor);
                Log("READY native floor " + floor);
                LogFloorResourceSnapshot("enter", floor);
                LogHeapComposition("enter", floor);
                if (floor == 1 && progressionFixtureGunId == 0) PrepareFloorProgressionGun();
                progressionStage = "floor " + floor + " timing evidence";
                yield return WaitFloorProgressionEvidence(floor);
                progressionStage = "floor " + floor + " peer exchange";
                yield return ExchangeFloorProgression(floor);
                // #368: optional data-driven enemy roster (tests/RealPlayEnemyRoster.cs); only runs when
                // ETGM_PROBE_ENEMY_ROSTER names a roster file, on floor 1, before any clearing.
                if (floor == 1) EnemyRosterGateLog();
                if (floor == 1 && EnemyRosterRequested)
                {
                    progressionStage = "floor 1 enemy roster";
                    yield return RunEnemyRoster();
                }
                if (floor >= floors) break;
                progressionStage = "floor " + floor + " boss egress and native departure";
                LogFloorResourceSnapshot("leave", floor);
                LogHeapComposition("leave", floor);
                // #245: pump the whole clear-floor subtree here, so its finally (receipt/TSV) always
                // runs even when a grandchild walk throws; leg phases are set inside.
                progressionLegStarted = Time.realtimeSinceStartup;
                yield return PumpProgression(ClearFloorProgression(floor), "clear-floor", floor);
                progressionLegStarted = -1f;
            }
            LogHeapComposition("pass", floors);
            progressionStatus = "PASS";
            Log("PROGRESSION PASS floors=" + floors + " departures=" + progressionDepartures.Count);
        }
        finally
        {
            ReleaseCombatInput();
            if (combatTrace != null) { combatTrace.Dispose(); combatTrace = null; }
            CloseFloorProgressionProductLog();
            if (progressionStatus != "PASS")
            {
                progressionStatus = "FAIL";
                if (progressionFailureFloor <= 0) progressionFailureFloor = progressionCurrentFloor;
                if (string.IsNullOrEmpty(progressionFailureReason))
                {
                    progressionFailureReason = "unexpected-failure";
                    progressionFailureDetail = "failure during " + progressionStage;
                }
            }
            WriteFloorProgressionReceipt();
        }
    }
}

// Pure, Unity-free parsing of the product's floor lines. It is deliberately a separate class so an
// offline self-check can compile and exercise it without a running game; the driver and the wrapper
// receipt consume exactly these fields.
internal static class FloorProgressionLog
{
    internal static string Field(string line, string key)
    {
        if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(key)) return "";
        string token = key + "=";
        int at = line.IndexOf(token, StringComparison.Ordinal);
        while (at >= 0)
        {
            bool boundary = at == 0 || line[at - 1] == ' ' || line[at - 1] == '['
                || line[at - 1] == ',' || line[at - 1] == '\t';
            if (boundary) break;
            at = line.IndexOf(token, at + 1, StringComparison.Ordinal);
        }
        if (at < 0) return "";
        int start = at + token.Length;
        int end = start;
        while (end < line.Length)
        {
            char c = line[end];
            if (c == ' ' || c == ']' || c == ',' || c == '\t' || c == '\r' || c == '\n') break;
            end++;
        }
        return line.Substring(start, end - start);
    }

    internal static string[] FingerprintLines(IEnumerable<string> lines, string end, int floor)
    {
        List<string> result = new List<string>();
        string suffix = " floor=" + floor.ToString(CultureInfo.InvariantCulture) + " ";
        string marker = "end=" + end;
        foreach (string line in lines)
        {
            if (line == null || line.IndexOf("FLOOR-FINGERPRINT", StringComparison.Ordinal) < 0)
                continue;
            if (line.IndexOf(marker, StringComparison.Ordinal) < 0) continue;
            if (line.IndexOf(suffix, StringComparison.Ordinal) < 0) continue;
            // 2026-10-18: 只认"真的进了这一层"的指纹。客机换层途中会先打一条
            // foyer=1 / loading=0 的指纹（大厅那一帧的布局，index 与目标层不同）：
            // 实测 floor 1 上客机出现 B3415992(foyer=1,rooms=4) 与 F0596608(foyer=0,rooms=23) 两条，
            // 主机只有后者。判据仍是"本层指纹两端唯一且相等"，只是不把 foyer 那一帧算进来。
            if (line.IndexOf(" foyer=0", StringComparison.Ordinal) < 0) continue;
            // 2026-10-18（第 2 层暴露）：换层后客机还会留下一条 loading=0 的旧条目，
            // 它带着上一层 layout（实测 floor 2 出现 index=2 foyer=0 loading=0 layout=F0596608，
            // 而本层是 index=3 loading=1 layout=268572BE）。只认正在装载的那一条。
            if (line.IndexOf(" loading=1", StringComparison.Ordinal) < 0) continue;
            result.Add(line);
        }
        return result.ToArray();
    }

    internal static string[] DungeonLines(IEnumerable<string> lines, bool host, int floor)
    {
        List<string> result = new List<string>();
        string marker = "DUNGEON-LAYOUT " + (host ? "CAPTURE" : "REPLAY") + " floor="
            + floor.ToString(CultureInfo.InvariantCulture) + " ";
        foreach (string line in lines)
        {
            if (line == null) continue;
            if (line.IndexOf(marker, StringComparison.Ordinal) < 0) continue;
            result.Add(line);
        }
        return result.ToArray();
    }

    internal static string TimingLine(IEnumerable<string> lines, string timingRole,
        string eventName, int floor)
    {
        string marker = "FLOOR-TIMING role=" + timingRole + " event=" + eventName + " gen="
            + floor.ToString(CultureInfo.InvariantCulture) + " ";
        string found = "";
        foreach (string line in lines)
        {
            if (line == null) continue;
            if (line.IndexOf(marker, StringComparison.Ordinal) < 0) continue;
            found = line;
        }
        return found;
    }

    internal static string[] TransitionLines(IEnumerable<string> lines, int floor)
    {
        List<string> result = new List<string>();
        string marker = "FLOOR-TRANSITION floor="
            + floor.ToString(CultureInfo.InvariantCulture) + " ";
        foreach (string line in lines)
        {
            if (line == null) continue;
            if (line.IndexOf(marker, StringComparison.Ordinal) < 0) continue;
            result.Add(line);
        }
        return result.ToArray();
    }

    internal static string TimingFields(string line)
    {
        if (string.IsNullOrEmpty(line)) return "";
        List<string> keys = new List<string>();
        keys.Add("role"); keys.Add("event"); keys.Add("gen"); keys.Add("epoch"); keys.Add("scene");
        if (Field(line, "role") == "host")
        {
            keys.Add("early"); keys.Add("earlyLeadMs"); keys.Add("descriptorWallMs");
            keys.Add("loadMs"); keys.Add("earlySendsTotal"); keys.Add("earlySkipsTotal");
            keys.Add("peerReady"); keys.Add("wallMs");
        }
        else
        {
            keys.Add("descriptorWallMs"); keys.Add("descriptorToLoadStartMs");
            keys.Add("startup"); keys.Add("loadMs"); keys.Add("wallMs");
        }
        List<string> parts = new List<string>();
        foreach (string key in keys) parts.Add(key + "=" + Field(line, key));
        if (Field(line, "role") == "client")
        {
            parts.Add("timerMs=" + StartupValue(line, "timerMs"));
            parts.Add("snapshotWaitMs=" + StartupValue(line, "snapshotWaitMs"));
            parts.Add("prepareMs=" + StartupValue(line, "prepareMs"));
        }
        return string.Join(" ", parts.ToArray());
    }

    internal static string StartupValue(string line, string key)
    {
        if (string.IsNullOrEmpty(line)) return "";
        int start = line.IndexOf("startup=[", StringComparison.Ordinal);
        if (start < 0) return "";
        int end = line.IndexOf(']', start);
        if (end < 0) return "";
        string body = line.Substring(start + 9, end - start - 9);
        string[] parts = body.Split(',');
        foreach (string part in parts)
        {
            int equals = part.IndexOf('=');
            if (equals <= 0) continue;
            if (part.Substring(0, equals).Trim() == key) return part.Substring(equals + 1).Trim();
        }
        return "";
    }

    internal static bool TimingComplete(string hostLine, string clientLine, out string missing)
    {
        missing = "";
        if (string.IsNullOrEmpty(hostLine)) { missing = "host-line"; return false; }
        if (string.IsNullOrEmpty(clientLine)) { missing = "client-line"; return false; }
        if (Field(hostLine, "role") != "host" || Field(hostLine, "event") != "load-end")
        { missing = "host-role-event"; return false; }
        string[] hostKeys = { "gen", "epoch", "scene", "early", "earlyLeadMs",
            "descriptorWallMs", "loadMs", "earlySendsTotal", "earlySkipsTotal", "peerReady", "wallMs" };
        foreach (string key in hostKeys)
            if (Field(hostLine, key).Length == 0) { missing = "host." + key; return false; }
        if (!IsInteger(Field(hostLine, "loadMs"))) { missing = "host.loadMs-value"; return false; }
        if (Field(clientLine, "role") != "client" || Field(clientLine, "event") != "load-end")
        { missing = "client-role-event"; return false; }
        string[] clientKeys = { "gen", "epoch", "scene", "descriptorWallMs",
            "descriptorToLoadStartMs", "startup", "loadMs", "wallMs" };
        foreach (string key in clientKeys)
            if (Field(clientLine, key).Length == 0) { missing = "client." + key; return false; }
        if (!IsInteger(Field(clientLine, "descriptorToLoadStartMs")))
        { missing = "client.descriptorToLoadStartMs-value"; return false; }
        string[] startupKeys = { "timerMs", "snapshotWaitMs", "prepareMs" };
        foreach (string key in startupKeys)
            if (!IsInteger(StartupValue(clientLine, key))) { missing = "client.startup." + key; return false; }
        return true;
    }

    private static bool IsInteger(string text)
    {
        int value;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    internal static string DeltaMs(string earlierUtc, string laterUtc)
    {
        DateTime earlier, later;
        if (!DateTime.TryParse(earlierUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                out earlier)) return "";
        if (!DateTime.TryParse(laterUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                out later)) return "";
        double milliseconds = (later - earlier).TotalMilliseconds;
        if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds)) return "";
        return Math.Round(milliseconds).ToString("0", CultureInfo.InvariantCulture);
    }

    internal static string JoinDistinct(string[] values)
    {
        List<string> unique = new List<string>();
        foreach (string value in values)
        {
            if (string.IsNullOrEmpty(value)) continue;
            if (!unique.Contains(value)) unique.Add(value);
        }
        return string.Join(";", unique.ToArray());
    }

    internal static string[] SplitDistinct(string text)
    {
        if (string.IsNullOrEmpty(text)) return new string[0];
        List<string> unique = new List<string>();
        string[] parts = text.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
            if (!unique.Contains(part)) unique.Add(part);
        return unique.ToArray();
    }
}
