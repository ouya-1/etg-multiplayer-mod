using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Brave.BulletScript;
using UnityEngine;

// g164/g166: the wave schedules a projectile case can run under, the phase-2 handshake that
// has to close before the first wave may be dispatched, and the load-complete receipt peer B
// waits on before it may leave phase 2.
//
// Two schedules exist and are selected independently by -etgm-projectile-wave-mode:
//
//   legacy        the original wall-clock schedule (Time.realtimeSinceStartup + 3.25s
//                 between waves, cut off by the requested seconds).  Kept byte-for-byte
//                 compatible so earlier evidence stays comparable.
//   script-overlap  a deterministic schedule counted in native BulletScript ticks.  The tick
//                 clock is a real BulletScriptSource driving a real Brave.BulletScript.Script:
//                 the same engine entry the game uses for enemy patterns (see
//                 decompiled/BulletScriptSource.cs and Brave.BulletScript/Bullet.cs).  Wave N+1
//                 is due 90 native ticks after wave N and every wave's bullets live 180 ticks,
//                 so 90 < 180 puts the next wave out while the previous is still alive and the
//                 load genuinely overlaps.
//
// g164 rejected the previous draft because its "script tick" was the driver's Unity coroutine
// frame counter -- that is not a native tick at all, and a machine that runs at a different
// frame rate (or a project that changes Time.timeScale) would silently produce a different
// number of ticks per frame.  The clock here is the engine's own: a BulletScriptSource is
// spawned, a Script that does `for (;;) { ticks++; yield return Wait(1); }` is initialised on
// it, and the driver reads Script.Tick.  A native tick only advances when BraveTime.DeltaTime
// has accumulated a full 1/60s inside Bullet.FrameUpdate, so a slow or fast frame genuinely
// changes how many ticks pass, and the schedule reads that instead of pretending a frame is a
// tick.  The clock is deliberately NOT the first bullet: an ordinary collision can destroy a
// bullet long before the schedule is over, and the scheduler must survive its bullets.
public sealed class ProjectileCaseWavePlan
{
    public const string ModeLegacy = "legacy";
    public const string ModeScriptOverlap = "script-overlap";

    // The recommended deterministic overlap load.  These are script ticks, the same unit
    // Bullet.Top() counts with Wait(1), never Unity frames or real seconds.
    public const int OverlapWaves = 5;
    public const int OverlapSpacingTicks = 90;
    public const int OverlapLifetimeTicks = 180;

    public readonly string mode;
    public readonly int perWaveCount;
    public readonly int waves;
    public readonly int spacingTicks;
    public readonly int lifetimeTicks;
    // Legacy only: the wall-clock budget that cuts the wave loop off, exactly as before.
    public readonly float legacySeconds;
    // Overlap only: a lower bound on how long the case stays in phase 2.  It never
    // truncates a wave; it only keeps the observation open long enough for the last wave to
    // live out its lifetime.
    public readonly float minimumSeconds;

    public bool Overlaps { get { return mode == ModeScriptOverlap; } }
    public int RequestedTotal { get { return perWaveCount * waves; } }

    private ProjectileCaseWavePlan(string mode, int perWaveCount, int waves, int spacingTicks,
        int lifetimeTicks, float legacySeconds, float minimumSeconds)
    {
        this.mode = mode;
        this.perWaveCount = perWaveCount;
        this.waves = waves;
        this.spacingTicks = spacingTicks;
        this.lifetimeTicks = lifetimeTicks;
        this.legacySeconds = legacySeconds;
        this.minimumSeconds = minimumSeconds;
    }

    // Parses the argv value.  An unset or empty value is the compatible legacy entry point;
    // an unknown value is refused instead of being silently treated as legacy, so a typo
    // cannot quietly run the old load and be published as an overlap result.
    public static string ParseMode(string requested)
    {
        if (String.IsNullOrEmpty(requested)) return ModeLegacy;
        if (requested == ModeLegacy) return ModeLegacy;
        if (requested == ModeScriptOverlap) return ModeScriptOverlap;
        throw new ArgumentException("Unknown projectile case wave mode: " + requested);
    }

    public static ProjectileCaseWavePlan Create(string requestedMode, int count, float seconds)
    {
        string mode = ParseMode(requestedMode);
        if (count < 1) throw new ArgumentOutOfRangeException("count");
        if (mode == ModeLegacy)
            return new ProjectileCaseWavePlan(mode, count, 0, 0, 0, seconds, 0f);
        // Overlap: the requested count stays the per-wave count (it is not ignored and not
        // reduced), the wave count and the tick spacing are fixed, and the caller's seconds
        // becomes a floor on the observation window rather than a wave truncation.
        return new ProjectileCaseWavePlan(mode, count, OverlapWaves, OverlapSpacingTicks,
            OverlapLifetimeTicks, 0f, seconds);
    }

    // True while wave index `nextWave` (zero based) is due at the given native script tick.
    // Legacy is wall-clock driven and answers from the caller's own realtime comparison.
    public bool WaveDue(int nextWave, int tick)
    {
        if (mode != ModeScriptOverlap) return false;
        if (nextWave >= waves) return false;
        return tick >= nextWave * spacingTicks;
    }

    // The tick the whole schedule is over at: the last wave's dispatch tick plus its lifetime,
    // so the final wave has really lived out its bullets rather than only having been fired.
    public int FinalLifecycleTick { get { return (waves - 1) * spacingTicks + lifetimeTicks; } }

    // The overlap proof: with a 90-tick spacing a later wave is dispatched while the
    // previous wave's bullets are still inside their 180-tick lifetime.  A plan whose
    // spacing reached or passed the lifetime could not overlap, and that is a real defect
    // rather than a note, so it is refused here instead of being discovered after a run.
    public void RequireOverlapPossible()
    {
        if (mode != ModeScriptOverlap) return;
        if (spacingTicks >= lifetimeTicks)
            throw new InvalidOperationException("Overlap schedule cannot overlap: spacing "
                + spacingTicks + " ticks is not below the " + lifetimeTicks + "-tick lifetime.");
        if (waves < 2)
            throw new InvalidOperationException("Overlap schedule needs at least two waves.");
    }

    public string Describe()
    {
        if (mode == ModeLegacy)
            return "legacy wall-clock waves, " + perWaveCount.ToString(CultureInfo.InvariantCulture)
                + " per wave, cut off at " + legacySeconds.ToString("F2", CultureInfo.InvariantCulture) + "s";
        return "script-overlap " + waves.ToString(CultureInfo.InvariantCulture) + " waves, "
            + perWaveCount.ToString(CultureInfo.InvariantCulture) + " per wave, "
            + spacingTicks.ToString(CultureInfo.InvariantCulture) + "-tick spacing, "
            + lifetimeTicks.ToString(CultureInfo.InvariantCulture) + "-tick lifetime, minimum "
            + minimumSeconds.ToString("F2", CultureInfo.InvariantCulture) + "s observation";
    }
}

// g166: the native script-tick clock.  A real BulletScriptSource is created on a host
// GameObject and a real Brave.BulletScript.Script is initialised on it; the game's own
// BulletScriptSource.Update advances RootBullet.FrameUpdate(), and every accumulated 1/60s of
// BraveTime.DeltaTime ticks the script once.  The driver asks this clock for the current tick
// count instead of counting its own coroutine frames, so a slow frame, a fast frame or a
// changed Time.timeScale moves the tick count exactly as the engine moves it -- not as a
// decorative counter that pretends each frame is one tick.
//
// The script has no bullets of its own: it exists only to keep the engine tick clock running
// across the whole schedule.  That is what lets the schedule survive a wave whose bullets were
// all destroyed by ordinary collisions.
public sealed class ProjectileCaseScriptClock
{
    // The native script the engine drives.  It is a real Brave.BulletScript.Script whose only
    // work is to yield one tick forever, so Bullet.Tick is the engine's own accumulated 1/60s
    // count.  StartTask is protected on Bullet, so the subclass re-exposes it here instead of
    // the clock reaching into a protected member from outside the hierarchy, and the fields the
    // clock needs are set directly because the engine's own Script declares no constructor of
    // its own (so Bullet's optional-argument constructor is not reachable through it).
    private sealed class TickScript : Script
    {
        public TickScript()
        {
            BankName = "default";
            SuppressVfx = true;
            // The clock is a counter, not a projectile: no motion is written onto its body.
            DisableMotion = true;
        }
        public void StartForever() { StartTask(TickForever()); }
        private static IEnumerator TickForever()
        {
            while (true) yield return 1;
        }
    }

    private readonly bool ready;
    private readonly string error;
    private readonly Projectile projectile;
    // The script instance the engine really drives; kept typed so the tick read is the engine
    // Bullet.Tick property and not a fixture-owned number.
    private readonly TickScript script;

    public bool Ready { get { return ready; } }
    public string Error { get { return error; } }
    public string ScriptTypeName { get { return script == null ? null : script.GetType().FullName; } }

    private ProjectileCaseScriptClock(Projectile projectile, TickScript script, bool ready, string error)
    {
        this.projectile = projectile;
        this.script = script;
        this.ready = ready;
        this.error = error;
    }

    // Creates the clock through the same native creation entry the case bullets use: the bank
    // spawns a real projectile and attaches a real BulletScriptBehavior, which the engine then
    // advances once per frame (see decompiled/BulletScriptBehavior.cs and
    // decompiled/Brave.BulletScript/Bullet.cs:FrameUpdate, whose tick accumulation needs the
    // projectile).  This is what makes the clock the engine's, not the fixture's: nothing in the
    // schedule counts frames, and the clock keeps ticking even if every case bullet is destroyed
    // by a collision.  A missing bank or a spawn that produced no projectile is a hard error,
    // never a silent fallback to a frame counter.
    public static ProjectileCaseScriptClock Create(AIBulletBank bank, Vector2 position)
    {
        try
        {
            if (bank == null) throw new ArgumentNullException("bank");
            TickScript script = new TickScript();
            script.BulletManager = bank;
            script.Position = position;
            script.Direction = 0f;
            bank.BulletSpawnedHandler(script);
            if (script.Projectile == null)
                throw new InvalidOperationException("Native script clock did not get a projectile.");
            // The clock must not take part in the fight: it exists only to count native ticks, so
            // it neither damages the player nor pushes other bullets around.  Collision and
            // damage for the case's own bullets are untouched.
            script.Projectile.collidesWithPlayer = false;
            script.Projectile.collidesWithEnemies = false;
            // Top() is null on this script, so Initialize adds no task; the forever task is what
            // keeps Bullet.Tick advancing for the whole schedule.
            script.Initialize();
            script.StartForever();
            return new ProjectileCaseScriptClock(script.Projectile, script, true, null);
        }
        catch (Exception failure)
        {
            return new ProjectileCaseScriptClock(null, null, false, failure.ToString());
        }
    }

    // The engine tick count the scheduler script has really run.  Read from Bullet.Tick, which
    // increments once per DoTick (one accumulated 1/60s), never from a frame counter.
    public int Ticks { get { return script == null ? 0 : script.Tick; } }

    public bool IsEnded { get { return script == null || script.IsEnded; } }

    // True while the clock's projectile still takes part in collision.  The case requires the
    // clock to be a counter rather than a combatant, so this is published instead of assumed.
    public bool ProjectileCollides
    {
        get
        {
            if (projectile == null) return false;
            return projectile.collidesWithPlayer || projectile.collidesWithEnemies;
        }
    }

    // Advances the clock one engine frame.  In the live case the engine's own
    // BulletScriptBehavior calls FrameUpdate on its Update; this entry exists so the offline
    // fixture advances the identical code path instead of re-implementing it.  The bullet's own
    // LocalDeltaTime is private to the engine type and is never written here: FrameUpdate reads
    // it from the projectile's owner or, with none, from the engine's cached frame delta.
    public void TickForFrame()
    {
        if (script != null) script.FrameUpdate();
    }

    // Removes the clock from the world: its projectile is destroyed through the same native
    // ending the case bullets use, so it cannot remain in the product's projectile maps.
    public void Stop()
    {
        try
        {
            if (script != null) script.Vanish(true);
        }
        catch (Exception) { }
        try
        {
            if (projectile != null && projectile.gameObject != null)
                UnityEngine.Object.Destroy(projectile.gameObject);
        }
        catch (Exception) { }
    }
}


// The independent phase-2 handshake.  Before it existed, each peer ended the idle barrier
// and called BeginProjectileCasePhase(2) on its own, so peer A could start firing while peer
// B was still in phase 1 -- and phase 1 is exactly where the event gate stops recording
// (RealPlayProjectileCaseDiagnostics.CaseDiagnosticsActive requires phase >= 2), which is how
// g161 lost the first phase-2 creation call.  This handshake is deliberately separate from
// the phase number itself: a peer only releases it after it has really entered phase 2 and
// started observing, so the receiver is already recording before the first bullet arrives.
public sealed class ProjectileCaseHandshake
{
    public const string StagePhase2Ready = "projectile-case-phase2-ready";
    // A bounded wait: a peer that never reaches phase 2 must fail the case in finite time
    // instead of hanging, and the failure is reported rather than a fabricated release.
    public readonly float timeoutSeconds;
    // The exact roster the handshake waits for.  Both peers run the same RoleCount, so both
    // derive the same names from the launch arguments and an unknown name is refused
    // instead of quietly counting toward completion.
    private readonly string[] roster;
    private readonly HashSet<string> released = new HashSet<string>(StringComparer.Ordinal);

    public ProjectileCaseHandshake(string[] roster, float timeoutSeconds)
    {
        if (roster == null || roster.Length < 1) throw new ArgumentOutOfRangeException("roster");
        this.roster = (string[])roster.Clone();
        foreach (string participant in this.roster)
            if (String.IsNullOrEmpty(participant))
                throw new ArgumentException("A handshake participant must name itself.");
        this.timeoutSeconds = timeoutSeconds;
    }

    public int ReleasedCount { get { return released.Count; } }
    public int Participants { get { return roster.Length; } }
    public bool Complete { get { return released.Count >= roster.Length; } }

    // Idempotent: a peer that re-announces readiness does not inflate the count, so the
    // handshake cannot be satisfied by one peer announcing more than once.
    public bool Release(string participant)
    {
        if (String.IsNullOrEmpty(participant))
            throw new ArgumentException("A handshake participant must name itself.");
        // A name outside the roster is refused: an extra announcer must never stand in for a
        // peer that is still in phase 1.
        bool known = false;
        foreach (string name in roster)
            if (name == participant) { known = true; break; }
        if (!known)
            throw new ArgumentException("Handshake participant is not in the roster: " + participant);
        released.Add(participant);
        return Complete;
    }

    public bool HasReleased(string participant)
    {
        return released.Contains(participant);
    }

    // The peers that have not announced yet, in roster order, for the failure receipt.
    public string[] Pending()
    {
        List<string> pending = new List<string>();
        foreach (string name in roster)
            if (!released.Contains(name)) pending.Add(name);
        return pending.ToArray();
    }

    public string DescribePending()
    {
        return String.Join(",", Pending());
    }
}

// g166: the load-complete receipt.  Peer B must not leave phase 2 until peer A has confirmed
// that the whole schedule ran AND that the last wave's bullets really drained, and the receipt
// has to be a real exchange rather than both peers deciding on their own that the window is
// over.  It is a second, separate release on top of the phase-2-ready handshake: ready means
// "I am observing", complete means "the load is finished and drained".  A timeout or an
// interrupted schedule leaves it unreleased, so the waiting peer fails loudly instead of
// leaving phase 2 on an unfinished run.
public sealed class ProjectileCaseLoadComplete
{
    public sealed class Receipt
    {
        public string role;
        public bool wavesDispatched, lifetimeElapsed, drained;
        public int waves, expectedWaves, dispatched, peakAlive, staticAlive;
        public float receiptSeconds;
        public long qpc;
    }

    private readonly string[] roster;
    private readonly Dictionary<string, Receipt> receipts =
        new Dictionary<string, Receipt>(StringComparer.Ordinal);

    public ProjectileCaseLoadComplete(string[] roster)
    {
        if (roster == null || roster.Length < 1) throw new ArgumentOutOfRangeException("roster");
        this.roster = (string[])roster.Clone();
        foreach (string participant in this.roster)
            if (String.IsNullOrEmpty(participant))
                throw new ArgumentException("A load-complete participant must name itself.");
    }

    // Only a receipt that really established completion counts.  A partial one is recorded but
    // never stands in for the finished load, so an interrupted run cannot be published as
    // complete.
    public bool Receives(string role, Receipt receipt)
    {
        if (receipt == null) throw new ArgumentNullException("receipt");
        bool known = false;
        foreach (string name in roster)
            if (name == role) { known = true; break; }
        if (!known) throw new ArgumentException("Load-complete role is not in the roster: " + role);
        receipts[role] = receipt;
        return Complete;
    }

    public bool Complete
    {
        get
        {
            foreach (string name in roster)
            {
                Receipt receipt;
                if (!receipts.TryGetValue(name, out receipt)) return false;
                if (!receipt.wavesDispatched || !receipt.lifetimeElapsed || !receipt.drained) return false;
            }
            return true;
        }
    }

    public bool HasReceipt(string role) { return receipts.ContainsKey(role); }

    public Receipt Get(string role)
    {
        Receipt receipt;
        return receipts.TryGetValue(role, out receipt) ? receipt : null;
    }

    public string DescribePending()
    {
        List<string> pending = new List<string>();
        foreach (string name in roster)
        {
            Receipt receipt;
            if (!receipts.TryGetValue(name, out receipt)) { pending.Add(name + ":none"); continue; }
            if (receipt.wavesDispatched && receipt.lifetimeElapsed && receipt.drained) continue;
            pending.Add(name + ":" + receipt.waves + "/" + receipt.expectedWaves
                + (receipt.lifetimeElapsed ? "" : "-lifetime") + (receipt.drained ? "" : "-draining"));
        }
        // The runtime's String.Join only offers the array overload here, so the list is
        // materialised before joining.
        return String.Join(",", pending.ToArray());
    }
}

// The recorded dispatch of one wave: its native script tick, the QPC reading and Unity frame
// the driver observed when it fired, how many bullets that wave really created, and how many
// of them were still alive at that instant plus one lifetime later.  These are the numbers
// that let a later reader check overlap from the evidence instead of trusting the request.
public sealed class ProjectileCaseWaveRecord
{
    public int wave, count, tick, frame;
    public long qpc;
    public float seconds;
    // g166: real-liveness evidence, not a plan extrapolation.  aliveAtDispatch is the number
    // of this run's own bullet identities still present when the wave went out, and
    // aliveAtNextDispatch the same count observed when the following wave was dispatched, so
    // two consecutive waves really overlapped in the world rather than only in the schedule.
    public int aliveAtDispatch;
    public int aliveAtNextDispatch;
    public bool overlappedWithPrevious;
}

// g170: the real cross-peer carrier for the load-complete receipt.  The in-process
// ProjectileCaseLoadComplete only ever sees receipts written by the peer that produced them, so a
// peer that never dispatched a wave could decide on its own that the window was over (g169's
// abandoned draft) or hang forever waiting for one.  This helper moves the receipt between the two
// real peers over the same shared directory the probe already uses for cross-peer evidence
// (`RealPlayProbe.Barrier` writes `<role>-<label>.ok` under the run root, and the TSV exchanges
// compare `A-*.tsv` against `B-*.tsv`).  It is a plain line-oriented text round-trip so the same
// real code runs in the live two-peer case and in the offline observation fixture.
//
// It is deliberately transport-only: it neither decides completion nor invents a receipt.  The
// live case writes the receipt the schedule really produced and reads back the peer's real file.
public static class ProjectileCaseReceiptExchange
{
    // The bounded per-peer file name.  `<role>` is the real role token the probe already uses for
    // its rendezvous files, so a peer cannot read its own write back and mistake it for the peer's.
    public static string PathFor(string root, string role)
    {
        if (String.IsNullOrEmpty(root)) throw new ArgumentNullException("root");
        if (String.IsNullOrEmpty(role)) throw new ArgumentException("A receipt is named by its peer role.");
        return System.IO.Path.Combine(root, role + "-projectile-case-load-complete.txt");
    }

    // Writes the receipt the peer really observed.  The authority flag is carried explicitly so a
    // reader can tell the schedule authority's receipt (it dispatched the waves) from the observing
    // peer's receipt (it read the authority's numbers and confirmed its own world drained).
    public static void Write(string root, ProjectileCaseLoadComplete.Receipt receipt, bool authority)
    {
        if (receipt == null) throw new ArgumentNullException("receipt");
        StringBuilder text = new StringBuilder();
        text.Append("role=").Append(receipt.role).Append('\n')
            .Append("authority=").Append(authority ? "1" : "0").Append('\n')
            .Append("waves=").Append(receipt.waves.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("expectedWaves=").Append(receipt.expectedWaves.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("dispatched=").Append(receipt.dispatched.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("peakAlive=").Append(receipt.peakAlive.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("staticAlive=").Append(receipt.staticAlive.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append("wavesDispatched=").Append(receipt.wavesDispatched ? "1" : "0").Append('\n')
            .Append("lifetimeElapsed=").Append(receipt.lifetimeElapsed ? "1" : "0").Append('\n')
            .Append("drained=").Append(receipt.drained ? "1" : "0").Append('\n')
            .Append("receiptSeconds=").Append(receipt.receiptSeconds.ToString("R", CultureInfo.InvariantCulture)).Append('\n')
            .Append("qpc=").Append(receipt.qpc.ToString(CultureInfo.InvariantCulture)).Append('\n');
        File.WriteAllText(PathFor(root, receipt.role), text.ToString());
    }

    // Reads one peer's real receipt back.  A missing or malformed file returns false with a
    // non-null failure; it never fabricates a receipt.
    public static bool TryRead(string root, string role, out ProjectileCaseLoadComplete.Receipt receipt, out string failure)
    {
        receipt = null;
        failure = null;
        string path;
        try { path = PathFor(root, role); }
        catch (Exception error) { failure = error.Message; return false; }
        if (!File.Exists(path)) { failure = "no receipt file for " + role; return false; }
        try
        {
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(path))
            {
                int at = line.IndexOf('=');
                if (at <= 0) continue;
                fields[line.Substring(0, at)] = line.Substring(at + 1);
            }
            string readRole;
            if (!fields.TryGetValue("role", out readRole) || readRole != role)
            { failure = "receipt file for " + role + " names a different role"; return false; }
            ProjectileCaseLoadComplete.Receipt parsed = new ProjectileCaseLoadComplete.Receipt();
            parsed.role = readRole;
            // authority is transport metadata: it is validated here so a receipt that does not
            // declare its own producer is refused rather than silently read.
            string authority;
            if (!fields.TryGetValue("authority", out authority) || (authority != "0" && authority != "1"))
            { failure = "receipt file for " + role + " has no authority flag"; return false; }
            parsed.waves = Int(fields, "waves", ref failure);
            parsed.expectedWaves = Int(fields, "expectedWaves", ref failure);
            parsed.dispatched = Int(fields, "dispatched", ref failure);
            parsed.peakAlive = Int(fields, "peakAlive", ref failure);
            parsed.staticAlive = Int(fields, "staticAlive", ref failure);
            parsed.qpc = Long(fields, "qpc", ref failure);
            string receiptSecondsText;
            float receiptSecondsValue;
            if (fields.TryGetValue("receiptSeconds", out receiptSecondsText))
            {
                if (!float.TryParse(receiptSecondsText, NumberStyles.Float, CultureInfo.InvariantCulture, out receiptSecondsValue))
                { failure = "receipt field 'receiptSeconds' is not a number"; return false; }
                parsed.receiptSeconds = receiptSecondsValue;
            }
            if (failure != null) return false;
            parsed.wavesDispatched = Flag(fields, "wavesDispatched", ref failure);
            parsed.lifetimeElapsed = Flag(fields, "lifetimeElapsed", ref failure);
            parsed.drained = Flag(fields, "drained", ref failure);
            if (failure != null) return false;
            receipt = parsed;
            return true;
        }
        catch (Exception error)
        {
            failure = "receipt file for " + role + " could not be read: " + error.Message;
            return false;
        }
    }

    // Reads every peer's real receipt into the in-process exchange.  A peer that has not written
    // one yet is simply absent, so a caller can poll this until it returns true or its own bound
    // expires; a malformed receipt is a loud failure instead of a silent skip.
    public static bool TryReadAll(string root, ProjectileCaseLoadComplete complete, string[] roster, out string failure)
    {
        failure = null;
        if (complete == null) throw new ArgumentNullException("complete");
        if (roster == null) throw new ArgumentNullException("roster");
        foreach (string peer in roster)
        {
            ProjectileCaseLoadComplete.Receipt receipt;
            string problem;
            if (!TryRead(root, peer, out receipt, out problem))
            {
                // A missing file is "not written yet"; anything else is malformed and refused.
                if (problem != null && problem.StartsWith("no receipt file", StringComparison.Ordinal)) return false;
                failure = problem;
                return false;
            }
            complete.Receives(peer, receipt);
        }
        return complete.Complete;
    }

    private static int Int(Dictionary<string, string> fields, string name, ref string failure)
    {
        string value;
        int parsed;
        if (!fields.TryGetValue(name, out value) || !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
        { failure = "receipt field '" + name + "' is missing or not an integer"; return 0; }
        return parsed;
    }

    private static long Long(Dictionary<string, string> fields, string name, ref string failure)
    {
        string value;
        long parsed;
        if (!fields.TryGetValue(name, out value) || !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
        { failure = "receipt field '" + name + "' is missing or not an integer"; return 0; }
        return parsed;
    }

    private static bool Flag(Dictionary<string, string> fields, string name, ref string failure)
    {
        string value;
        if (!fields.TryGetValue(name, out value) || (value != "0" && value != "1"))
        { failure = "receipt field '" + name + "' is missing or not a 0/1 flag"; return false; }
        return value == "1";
    }
}
