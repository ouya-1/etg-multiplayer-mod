using System;
using System.Collections.Generic;
using System.Globalization;

// R7.1 (plan 10.1): the load ladder needs a workload vector and an honest tier verdict.
// The two variants are the plan's own two questions:
//   * churn   - a fixed tempo of native kills and respawns (death/loot traffic)
//   * resident - hold the target group (timing load, no clear)
// A tier label may never be claimed from the request: the plan forbids calling something
// "1B"/"5B" before a credible B vector exists, and a safety cap that truncated the target
// makes the workload INVALID instead of quietly smaller ("取消隐藏 160 cap 对 5B 标签的欺骗:
// 安全 cap 可保留，但实际没达到就标 workload INVALID").
public static class StutterWorkloadAccounting
{
    public const string VariantChurn = "churn";
    public const string VariantResident = "resident";
    public const double WindowSeconds = 10.0;

    public struct Window
    {
        public int index;
        public double seconds;
        public int enemies;          // fixture-target enemies at the window's median sample
        public int enemiesActiveRoom; // native active-room enemies (the load the party fights)
        public int enemiesFloor;      // all-floor sampled enemies (what the mod tracks)
        public int enemiesPeak;
        public int bullets;          // live projectiles at the window's median sample
        public int bulletsPeak;
        public long shots;           // real native shots fired in the window
        public long packetsIn;
        public long bytesIn;
        public int spawned;          // fixture spawns in the window
        public int killed;           // native deaths in the window
        public int goopCells;
        public int goopOps;
        public int pickups;          // ground pickups that appeared in the window (spawn events)
        public int pickupsRemoved;   // ground pickups that left the registry in the window
        public bool cleared;         // the active room lost its last enemy inside this window
    }

    public static string Describe(Window w)
    {
        return "w" + w.index + " sec=" + w.seconds.ToString("0.0", CultureInfo.InvariantCulture)
            + " enemies=" + w.enemies + "/" + w.enemiesPeak
            + " room=" + w.enemiesActiveRoom + " floor=" + w.enemiesFloor
            + " bullets=" + w.bullets + "/" + w.bulletsPeak
            + " shots=" + w.shots + " spawned=" + w.spawned + " killed=" + w.killed
            + " pkt=" + w.packetsIn + "/" + w.bytesIn
            + " goop=" + w.goopCells + "/" + w.goopOps + " pickups=" + w.pickups
            + " pickupsGone=" + w.pickupsRemoved
            + (w.cleared ? " CLEARED" : "");
    }

    // The honest tier label.  "1B"/"2B"/"5B" only exist once a frozen B vector does AND the run
    // itself shows the dimensions that vector was frozen from (a basis file alone cannot turn
    // a run that never produced death/loot/goop samples into a calibrated load).
    public static string Label(string variant, int enemies, double fireInterval, bool hasFrozenB,
        string basisName)
    {
        string basis = variant == VariantResident ? "resident" : "churn";
        string measured = basis + " enemies=" + enemies + " fire=" + Fire(fireInterval);
        if (hasFrozenB) return measured + " (B basis " + basisName + ")";
        return "UNLABELED(" + measured + ")";
    }

    // Reads a frozen B-vector table (freeze_b_vector.py output).  A table without the four
    // churn/loot/goop dimensions is only a partial basis, and says so here instead of being
    // accepted as one.
    public static bool BasisIsComplete(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            string[] lines = System.IO.File.ReadAllLines(path);
            bool churn = false, goop = false, pickups = false, duty = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("spawned") && !line.Contains("peak=0")) churn = true;
                if (line.StartsWith("killed") && !line.Contains("peak=0")) churn = true;
                if (line.StartsWith("goop") && !line.Contains("peak=0")) goop = true;
                if (line.StartsWith("pickups") && !line.Contains("peak=0")) pickups = true;
                if (line.StartsWith("aliveDuty")) duty = true;
            }
            return churn && goop && pickups && duty;
        }
        catch (Exception) { return false; }
    }

    // The frozen ceiling of one dimension ("enemiesPeak p50=.. p95=.. peak=N").  It is what a
    // live run has to stay inside: a run heavier than anything the basis ever froze is not
    // covered by that basis, and wearing its name would claim a calibration nobody measured.
    // 0 means the dimension (or the file) is not there, and the check is skipped.
    public static int BasisPeak(string path, string dimension)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(dimension)) return 0;
        try
        {
            string[] lines = System.IO.File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.StartsWith(dimension)) continue;
                int at = line.IndexOf("peak=", StringComparison.Ordinal);
                if (at < 0) continue;
                int value = 0;
                int index = at + 5;
                while (index < line.Length && line[index] >= '0' && line[index] <= '9')
                    value = value * 10 + (line[index++] - '0');
                return value;
            }
            return 0;
        }
        catch (Exception) { return 0; }
    }

    private static string Fire(double fireInterval)
    {
        return fireInterval.ToString("0.###", CultureInfo.InvariantCulture) + "s";
    }

    public struct Verdict
    {
        public bool valid;
        public string label;
        public string reasons;
    }

    public sealed class Request
    {
        public string variant = VariantChurn;
        public int requestedEnemies;
        public int reachedEnemies;
        public bool capTruncated;
        public double requestedSeconds;
        public double effectiveSeconds;
        public double fireInterval;
        public int roomClears;
        public int windows;
        public bool hasFrozenB;                 // a *complete* frozen basis was supplied
        public string basisName = "";
        // What this run itself produced.  Only the dimensions the run's own variant is supposed
        // to exercise are required of it (churn: deaths; resident: a held group).  Loot and goop
        // are dimensions of the *basis*, not obligations of every run: no run type produces the
        // churn tempo and ground loot at once, and demanding both would make the tier name
        // unreachable while looking strict (see R7-P02).
        public long spawned, killed, goop, pickups;
        // The frozen basis covers loads up to this many enemies in the group the party fights.
        // The check is on the *requested* load - the thing the tier name claims - not on the
        // incidental floor count, which drifts with the map (57 vs 59 on the same fixture).
        public int frozenEnemiesPeak;           // 0 = no ceiling known, check skipped
        // True when this process's own view held the group it asked for.  Only that process
        // can measure the churn deltas, so only that process owes them: on the same run the
        // host's room held all 14 while a client's room held 2 enemies of its own, and the
        // client never sees the group spawn or die.  Demanding churn samples from it would
        // refuse a real measurement for a reason it cannot fix.
        public bool fixtureVisible;
    }

    // The verdict answers one question: does this run's measured workload stand for what it
    // claims?  Everything that would make the label a lie is a reason, and one reason is
    // enough for INVALID.
    public static Verdict Evaluate(Request request)
    {
        List<string> reasons = new List<string>();
        if (request.capTruncated)
            reasons.Add("enemy cap truncated the request (" + request.reachedEnemies + "/"
                + request.requestedEnemies + ")");
        else if (request.reachedEnemies < request.requestedEnemies)
            reasons.Add("reached " + request.reachedEnemies + " of " + request.requestedEnemies + " enemies");
        if (request.effectiveSeconds < request.requestedSeconds * 0.9)
            reasons.Add("effective combat " + request.effectiveSeconds.ToString("0.0", CultureInfo.InvariantCulture)
                + "s of " + request.requestedSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s");
        if (request.windows <= 0) reasons.Add("no complete " + WindowSeconds + "s window");
        if (request.variant == VariantResident && request.roomClears > 0)
            reasons.Add("resident group was cleared " + request.roomClears + " time(s)");
        // A tier name claims a load; a run that never requested one has nothing to claim.
        if (request.requestedEnemies <= 0) reasons.Add("no enemy target requested");
        // The dimension each variant is *for*.  A churn run with no deaths never sampled churn
        // traffic whatever else it did, so it does not get to speak for that tier.
        if (request.hasFrozenB && request.variant == VariantChurn && request.fixtureVisible
            && (request.spawned + request.killed) == 0)
            reasons.Add("churn run held the fixture group but produced no death churn samples (spawned="
                + request.spawned + " killed=" + request.killed + ")");
        if (request.hasFrozenB && request.frozenEnemiesPeak > 0
            && request.requestedEnemies > request.frozenEnemiesPeak)
            reasons.Add("the requested load of " + request.requestedEnemies
                + " enemies is above the frozen B envelope of " + request.frozenEnemiesPeak);
        Verdict verdict = new Verdict();
        verdict.valid = reasons.Count == 0;
        // The label names the load the tier is *defined* by - the requested target - not the
        // floor count the map happened to hold (57 vs 59 vs 101 on the same fixture).  What
        // was actually reached still has to match the request, and is reported by the caller.
        verdict.label = Label(request.variant, request.requestedEnemies, request.fireInterval,
            request.hasFrozenB && reasons.Count == 0, request.basisName);
        verdict.reasons = reasons.Count == 0 ? "none" : string.Join("; ", reasons.ToArray());
        return verdict;
    }

    // Duty cycle = fraction of window samples where the active room held at least one live
    // enemy.  Waiting after a clear must not read as combat time (plan 10.4).
    public static double AliveDutyCycle(IList<int> samples)
    {
        if (samples == null || samples.Count == 0) return 0.0;
        int alive = 0;
        for (int i = 0; i < samples.Count; i++) if (samples[i] > 0) alive++;
        return (double)alive / samples.Count;
    }

    public static int Percentile(IList<int> values, double fraction)
    {
        if (values == null || values.Count == 0) return 0;
        List<int> sorted = new List<int>(values);
        sorted.Sort();
        int index = (int)Math.Round((sorted.Count - 1) * fraction);
        if (index < 0) index = 0;
        if (index >= sorted.Count) index = sorted.Count - 1;
        return sorted[index];
    }

    // The same accounting on the *old* shape: a run that hit the cap, ended early or cleared
    // a "resident" group still reported the tier it asked for.  Kept as the counterexample
    // the offline case drives.
    public static string LegacyLabel(string requestedLabel, Request request)
    {
        return requestedLabel;
    }

    // R7.1 ladder (plan 10.4).  The frozen B basis (b-vector-full2-20260914) covers 57 held
    // enemies; 2B asks ~2x of it and 5B ~5x.  The tier decides which *gates* apply: B and 2B
    // keep every normal release gate, and only the 5B overload tier drops the latency promise
    // the plan withholds from it ("不要求无限负载下无延迟") while keeping the hard ones - no
    // long frame attributed to the mod, every long frame accounted for, bounded caches, and no
    // reliable-queue overflow.
    public const int LadderBaseEnemies = 57;
    public static bool IsOverloadTier(int floodIds, int enemyTarget)
    {
        return floodIds > 0 || enemyTarget >= LadderBaseEnemies * 5;
    }

    // The frame-sample floor per tier: a release gate on B/2B (the mod has to stay smooth
    // there) and only a "was this run measurable at all" floor on 5B, whose contract is
    // bounded, fair degradation rather than smoothness.
    public static long FrameSampleFloor(bool overload, double seconds)
    {
        return (long)(seconds * (overload ? 5.0 : 20.0));
    }

    // The rule this replaces: a hard-coded 48-enemy threshold written when the arena held 44
    // enemies.  It calls the B tier (57) an overload - dropping the release gates from the tier
    // that must keep them - and still holds 5B to a 20 fps bar.  Driven by R7-P03.
    public static bool LegacyOverloadTier(int floodIds, int enemyTarget)
    {
        return floodIds > 0 || enemyTarget >= 48;
    }

    // The rule this replaces: a tier name required the *same run* to show every frozen
    // dimension, churn tempo included.  No run type does that - the soak that kills on a
    // tempo never drops ground loot, and the scenario that shares loot never kills on a
    // tempo - so the name was unreachable while still looking like a strict gate.  Driven by
    // R7-P02 as the counterexample.
    public static bool LegacyRequiresEveryDimensionInOneRun(Request request)
    {
        return (request.spawned + request.killed) > 0 && request.goop > 0 && request.pickups > 0;
    }
}
