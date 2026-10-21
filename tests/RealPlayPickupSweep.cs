// #239 plan v5 §8.1: "pickup-sweep-2p" -- controlled two-peer coin sweep.
// NOT a full-run acceptance: the host clears the first combat room, drops the pinned native death
// reward (10 coins, real enemy reward path), the client stands 1.5 s (AC1 attraction window) and then
// force-walks every coin it sees.  Both peers sample 4 Hz; the analyzer judges AC1/AC2/AC3 from the
// samples plus the peers' player.log lines.  No product logic is simulated here.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string PickupSweepEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan
    private const int PickupSweepCurrencyTotal = 10;
    private const float PickupSweepSampleSeconds = 0.25f;
    private const float PickupSweepStandSeconds = 1.5f;
    private const float PickupSweepSettleSeconds = 2f;

    private bool PickupSweepRequested()
    {
        return Arg("-etgm-pickup-sweep") == "true";
    }

    private string PickupSweepDirectory()
    {
        string dir = Path.Combine(root, "pickup-sweep");
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        return dir;
    }

    private int PickupSweepItems()
    {
        string raw = Arg("-etgm-pickup-sweep-items");
        int value;
        return !String.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : PickupSweepCurrencyTotal;
    }

    // Native death reward: a real enemy, its reward pinned to the fixture total, killed through the
    // normal health path (same template as tests/FourPlayerCurrencyScenario.cs:100-128).
    private IEnumerator PickupSweepDropReward()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        Check(room != null, "pickup sweep needs the first combat room");
        yield return PickupSweepClearRoom(room);
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(PickupSweepEnemyGuid);
        Check(prefab != null, "pickup sweep resolves a real enemy prefab");
        IntVector2? cell = room.GetNearestAvailableCell(player.CenterPosition + new Vector2(6f, 0f), IntVector2.One, CellTypes.FLOOR);
        Check(cell.HasValue, "pickup sweep finds a spawn cell in the room");
        AIActor actor = AIActor.Spawn(prefab, cell.Value, room, false, AIActor.AwakenAnimationType.Default, false);
        Check(actor != null, "pickup sweep spawns a real enemy on the host");
        if (actor.healthHaver != null)
        {
            actor.healthHaver.SetHealthMaximum(60f);
            actor.healthHaver.ForceSetCurrentHealth(60f);
        }
        actor.CanDropCurrency = true;
        actor.AssignedCurrencyToDrop = PickupSweepItems();
        Vector2 deathPosition = actor.transform.position;
        File.WriteAllText(Path.Combine(PickupSweepDirectory(), "death.tsv"),
            deathPosition.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + deathPosition.y.ToString("R", CultureInfo.InvariantCulture));
        yield return new WaitForSeconds(1f);
        actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "pickup-sweep", CoreDamageTypes.None, DamageCategory.Normal, true);
        Log("PICKUP-SWEEP death at " + deathPosition);
    }

    private IEnumerator PickupSweepClearRoom(RoomHandler room)
    {
        float deadline = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < deadline)
        {
            List<AIActor> alive = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            bool any = false;
            if (alive != null)
                foreach (AIActor actor in alive)
                {
                    if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    any = true;
                    actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "pickup-sweep-clear",
                        CoreDamageTypes.None, DamageCategory.Normal, true);
                }
            if (!any) break;
            yield return new WaitForSeconds(0.25f);
        }
        List<AIActor> remaining = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        int live = 0;
        if (remaining != null)
            foreach (AIActor actor in remaining)
                if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead) live++;
        Check(live == 0, "pickup sweep room is empty before the reward drops (live=" + live + ")");
        Log("PICKUP-SWEEP room cleared");
    }

    // #239 A / RED-baseline safety: the RED product has no `WorldCoin.attractSlot` (and future fields can
    // disappear again), so every reflection read in this scenario is null-safe. A missing field is recorded
    // as "absent" and sampling continues; nothing here throws for a shape difference between products.
    private static bool PickupSweepTryMember<T>(object target, string name, out T value)
    {
        value = default(T);
        if (target == null) return false;
        try
        {
            FieldInfo field = target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return false;
            object raw = field.GetValue(target);
            if (raw == null || !(raw is T)) return false;
            value = (T)raw;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static T PickupSweepMember<T>(object target, string name, T fallback)
    {
        T value;
        return PickupSweepTryMember<T>(target, name, out value) ? value : fallback;
    }

    private T PickupSweepField<T>(string name, T fallback)
    {
        try { return Field<T>(name); } catch (Exception) { return fallback; }
    }

    private IDictionary PickupSweepCoins()
    {
        return PickupSweepField<IDictionary>("worldCoins", null);
    }

    private static bool PickupSweepGrounded(object world)
    {
        byte phase;
        return world != null && PickupSweepTryMember<byte>(world, "phase", out phase) && phase == 1;
    }

    private static bool PickupSweepSharedPosition(object world, out Vector2 position)
    {
        return PickupSweepTryMember<Vector2>(world, "position", out position);
    }

    // RED (5d909b0) has no WorldCoin.attractSlot at all: the column must say so instead of throwing or
    // pretending the value is -1 (which is a real "native magnet owns it" state in the candidate).
    private static string PickupSweepAttractSlot(object world)
    {
        int slot;
        return PickupSweepTryMember<int>(world, "attractSlot", out slot)
            ? slot.ToString(CultureInfo.InvariantCulture) : "absent";
    }

    private int PickupSweepLiveCoins(Vector2 center, float radius, List<uint> ids)
    {
        int count = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            count++;
            if (ids != null) ids.Add((uint)entry.Key);
        }
        return count;
    }

    private int PickupSweepCoinSum(Vector2 center, float radius)
    {
        int total = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            total += PickupSweepMember<int>(world, "amount", 0);
        }
        return total;
    }

    private int PickupSweepPreventResidual(Vector2 center, float radius)
    {
        int residual = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup != null && PickupSweepMember<bool>(pickup, "PreventPickup", false)) residual++;
        }
        return residual;
    }

    private bool PickupSweepNearestCoin(Vector2 center, float radius, out Vector2 target)
    {
        target = Vector2.zero;
        float best = radius * radius;
        bool found = false;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return false;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            if (!PickupSweepGrounded(world)) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup == null) continue;
            Vector2 replica = pickup.transform.position;
            float distance = (replica - center).sqrMagnitude;
            if (distance <= best)
            {
                best = distance;
                target = replica;
                found = true;
            }
        }
        return found;
    }

    private int PickupSweepClaimCount()
    {
        IDictionary claims = PickupSweepField<IDictionary>("clientClaims", null);
        return claims == null ? 0 : claims.Count;
    }

    private void PickupSweepSample(StreamWriter file, string phase, float startedAt, Vector2 deathPosition)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || file == null) return;
        Vector2 here = player.CenterPosition;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return;
        float now = Time.realtimeSinceStartup - startedAt;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup == null) continue;
            Vector2 replica = pickup.transform.position;
            float dRep = Vector2.Distance(here, replica);
            if (dRep > 12f) continue;
            PickupMover mover = pickup.GetComponent<PickupMover>();
            int claimState = 0;
            IDictionary claims = PickupSweepField<IDictionary>("clientClaims", null);
            if (claims != null)
                foreach (DictionaryEntry claim in claims)
                    if (PickupSweepMember<uint>(claim.Value, "CoinId", 0u) == (uint)entry.Key)
                        claimState = PickupSweepMember<byte>(claim.Value, "State", 0) + 1;
            file.WriteLine(string.Join("\t", new string[]
            {
                phase,
                now.ToString("F2", CultureInfo.InvariantCulture),
                role,
                Convert.ToString(entry.Key, CultureInfo.InvariantCulture),
                shared.x.ToString("F2", CultureInfo.InvariantCulture),
                shared.y.ToString("F2", CultureInfo.InvariantCulture),
                replica.x.ToString("F2", CultureInfo.InvariantCulture),
                replica.y.ToString("F2", CultureInfo.InvariantCulture),
                here.x.ToString("F2", CultureInfo.InvariantCulture),
                here.y.ToString("F2", CultureInfo.InvariantCulture),
                dRep.ToString("F2", CultureInfo.InvariantCulture),
                Vector2.Distance(replica, shared).ToString("F2", CultureInfo.InvariantCulture),
                mover != null && mover.enabled ? "1" : "0",
                mover != null ? "1" : "0",
                PickupSweepMember<bool>(pickup, "PreventPickup", false) ? "1" : "0",
                claimState.ToString(CultureInfo.InvariantCulture),
                PickupSweepAttractSlot(world)
            }));
        }
    }

    // #239 F5-2: AC2/AC3 assertions must not abort before the evidence is on disk.  Every condition is
    // recorded here, the result/alive files are written and flushed, and only the summary at the end throws.
    private void PickupSweepRecord(List<string> failures, bool ok, string text)
    {
        if (ok) { Log("PICKUP-SWEEP CHECK " + text); return; }
        failures.Add(text);
        Log("PICKUP-SWEEP FAIL " + text);
    }

    private IEnumerator PickupSweepChecks()
    {
        string sweepCase = "pickup-sweep-2p";
        Log("PICKUP-SWEEP scenario=" + sweepCase + " role=" + role + " items=" + PickupSweepItems());
        if (role != "A" && role != "B")
        {
            Check(false, "pickup sweep needs the two-peer roles A,B");
            yield break;
        }
        yield return Wait("pickup sweep session", delegate { return PickupSweepField<bool>("sessionStarted", false); }, 60f);
        GameManager gm = GameManager.Instance;
        Check(gm != null && gm.PrimaryPlayer != null, "pickup sweep needs a native player");
        PlayerController player = gm.PrimaryPlayer;
        string sweepRoot = PickupSweepDirectory();
        int walletBefore = player.carriedConsumables.Currency;
        long rejectsBefore = PickupSweepField<long>("coinCollectRejects", 0L);
        long starvedBefore = PickupSweepField<long>("coinClaimStarved", 0L);
        int items = PickupSweepItems();
        List<string> sweepFailures = new List<string>();

        if (role == "A") yield return PickupSweepDropReward();

        yield return Wait("pickup sweep death plan", delegate
        { return File.Exists(Path.Combine(sweepRoot, "death.tsv")); }, 30f);
        string[] deathFields = File.ReadAllText(Path.Combine(sweepRoot, "death.tsv")).Split('\t');
        Vector2 deathPosition = new Vector2(float.Parse(deathFields[0], CultureInfo.InvariantCulture),
            float.Parse(deathFields[1], CultureInfo.InvariantCulture));

        int pieces = 0;
        yield return Wait("pickup sweep reward pieces", delegate
        { return PickupSweepLiveCoins(deathPosition, 7f, null) > 0; }, 45f,
            delegate { return "pieces=" + PickupSweepLiveCoins(deathPosition, 7f, null) + " expected=" + items; });
        pieces = PickupSweepLiveCoins(deathPosition, 7f, null);
        int pieceSum = PickupSweepCoinSum(deathPosition, 7f);
        Check(pieces > 0, "pickup sweep sees the shared reward coins (pieces=" + pieces + ")");
        Check(pieceSum == items, "the shared reward pieces sum to the pinned total (sum=" + pieceSum + " expected=" + items + ")");

        string samplesPath = Path.Combine(output, "pickup-sweep-samples-" + role + ".tsv");
        string eventsPath = Path.Combine(output, "pickup-sweep-events-" + role + ".tsv");
        StreamWriter samples = new StreamWriter(samplesPath, false, Encoding.UTF8);
        StreamWriter events = new StreamWriter(eventsPath, false, Encoding.UTF8);
        samples.WriteLine("phase\tt\trole\tcoinId\tsharedX\tsharedY\treplicaX\treplicaY\tplayerX\tplayerY\tdRep\tdShared\tmover\tpm\tpreventPickup\tclaimState\tattractSlot");
        events.WriteLine("phase\tt\trole\tevent\tdetail");
        float startedAt = Time.realtimeSinceStartup;
        events.WriteLine("start\t0\t" + role + "\tsetup\tpieces=" + pieces + " total=" + items + " death=" + deathPosition);
        try
        {
            // AC1 window: the client stands still next to the heap; only the coin may move.
            yield return Barrier("pickup-sweep-ready");
            if (role == "B")
            {
                player.WarpToPoint(deathPosition + Vector2.up * 4.6f, false, true);
                events.WriteLine("window\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                    + "\t" + role + "\twarp\t" + (deathPosition + Vector2.up * 4.6f));
            }
            float windowEnd = Time.realtimeSinceStartup + PickupSweepStandSeconds;
            while (Time.realtimeSinceStartup < windowEnd)
            {
                PickupSweepSample(samples, "window", startedAt, deathPosition);
                yield return new WaitForSeconds(PickupSweepSampleSeconds);
            }
            // F5-5: approach the nearest coin to 1.2 units and hold 1.0 s before touching it, so first
            // contact is not an instantaneous reject on either product.  The AC1 window above is unchanged.
            if (role == "B")
            {
                Vector2 approachTarget;
                if (PickupSweepNearestCoin(player.CenterPosition, 12f, out approachTarget))
                {
                    Vector2 away = player.CenterPosition - approachTarget;
                    if (away.sqrMagnitude < 0.0001f) away = Vector2.up;
                    Vector2 stand = approachTarget + away.normalized * 1.2f;
                    float approachEnd = Time.realtimeSinceStartup + 6f;
                    while (Time.realtimeSinceStartup < approachEnd)
                    {
                        if (Vector2.Distance(player.CenterPosition, stand) <= 0.35f) break;
                        player.ForceMoveToPoint(stand, 0f, 0.9f);
                        PickupSweepSample(samples, "approach", startedAt, deathPosition);
                        yield return new WaitForSeconds(PickupSweepSampleSeconds);
                    }
                    float holdEnd = Time.realtimeSinceStartup + 1f;
                    while (Time.realtimeSinceStartup < holdEnd)
                    {
                        PickupSweepSample(samples, "hold", startedAt, deathPosition);
                        yield return new WaitForSeconds(PickupSweepSampleSeconds);
                    }
                    events.WriteLine("approach\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                        + "\t" + role + "\tstand\t" + stand);
                }
            }
            events.WriteLine("walk\t" + (Time.realtimeSinceStartup - startedAt).ToString(CultureInfo.InvariantCulture)
                + "\t" + role + "\tbegin\tcoins=" + PickupSweepLiveCoins(deathPosition, 12f, null));
            // Collection: the client walks onto every coin it sees; the host stays put (negative control).
            float walkEnd = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < walkEnd)
            {
                if (role == "B")
                {
                    Vector2 target;
                    if (PickupSweepNearestCoin(player.CenterPosition, 12f, out target))
                        player.ForceMoveToPoint(target, 0f, 0.9f);
                }
                PickupSweepSample(samples, "walk", startedAt, deathPosition);
                int left = PickupSweepLiveCoins(deathPosition, 8f, null);
                if (left == 0 && Time.realtimeSinceStartup > windowEnd + 1f) break;
                yield return new WaitForSeconds(PickupSweepSampleSeconds);
            }
            events.WriteLine("settle\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                + "\t" + role + "\tbegin\tleft=" + PickupSweepLiveCoins(deathPosition, 8f, null));
            yield return new WaitForSeconds(PickupSweepSettleSeconds);
            PickupSweepSample(samples, "settle", startedAt, deathPosition);
        }
        finally
        {
            samples.Flush();
            samples.Close();
            events.Flush();
            events.Close();
        }

        // F5-1/F5-2/F5-3: per-role facts are written into THIS role's directory (same place as the
        // samples) before any assertion, then judged without aborting, so RED still leaves complete files.
        int walletAfter = player.carriedConsumables.Currency;
        long rejectsAfter = PickupSweepField<long>("coinCollectRejects", rejectsBefore);
        long starvedAfter = PickupSweepField<long>("coinClaimStarved", starvedBefore);
        long rejectDelta = rejectsAfter - rejectsBefore;
        long starvedDelta = starvedAfter - starvedBefore;
        int walletDelta = walletAfter - walletBefore;
        List<uint> aliveIds = new List<uint>();
        int survivors = PickupSweepLiveCoins(deathPosition, 8f, aliveIds);
        int preventResidual = PickupSweepPreventResidual(deathPosition, 8f);
        int claims = PickupSweepClaimCount();
        long cumulative = 0L;
        object ledger = PickupSweepField<object>("incomeLedger", null);
        if (ledger != null) cumulative = PickupSweepMember<long>(ledger, "TotalCommitted", 0L);
        byte slotNow = PickupSweepField<byte>("mySlot", 0);

        string alivePath = Path.Combine(output, "alive-" + role + ".txt");
        string resultPath = Path.Combine(output, "pickup-sweep-result-" + role + ".tsv");
        File.WriteAllText(alivePath, string.Join(",", aliveIds.ConvertAll(delegate(uint id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray()));
        File.WriteAllText(resultPath, string.Join("\t", new string[]
        {
            "role\tslot\twalletBefore\twalletAfter\twalletDelta\trejectsBefore\trejectsAfter\trejectDelta\tstarvedBefore\tstarvedAfter\tstarvedDelta\tsurvivors\tpreventResidual\tclaims\tincomeCommitted\tpieces\tpieceSum"
        }) + Environment.NewLine + string.Join("\t", new string[]
        {
            role, slotNow.ToString(CultureInfo.InvariantCulture),
            walletBefore.ToString(CultureInfo.InvariantCulture), walletAfter.ToString(CultureInfo.InvariantCulture),
            walletDelta.ToString(CultureInfo.InvariantCulture),
            rejectsBefore.ToString(CultureInfo.InvariantCulture), rejectsAfter.ToString(CultureInfo.InvariantCulture),
            rejectDelta.ToString(CultureInfo.InvariantCulture),
            starvedBefore.ToString(CultureInfo.InvariantCulture), starvedAfter.ToString(CultureInfo.InvariantCulture),
            starvedDelta.ToString(CultureInfo.InvariantCulture),
            survivors.ToString(CultureInfo.InvariantCulture),
            preventResidual.ToString(CultureInfo.InvariantCulture), claims.ToString(CultureInfo.InvariantCulture),
            cumulative.ToString(CultureInfo.InvariantCulture), pieces.ToString(CultureInfo.InvariantCulture),
            pieceSum.ToString(CultureInfo.InvariantCulture)
        }) + Environment.NewLine);
        Log("PICKUP-SWEEP result role=" + role + " slot=" + slotNow + " wallet=" + walletBefore + "->" + walletAfter
            + " rejectDelta=" + rejectDelta + " starvedDelta=" + starvedDelta + " survivors=" + survivors
            + " prevent=" + preventResidual + " claims=" + claims + " committed=" + cumulative);

        yield return Barrier("pickup-sweep-collected");
        PickupSweepSample(samples, "final", startedAt, deathPosition);
        if (role == "B")
        {
            int aliveA = 0;
            // Path.Combine(a, b, c) is not in the Unity 3.5 mscorlib this probe compiles against.
            string otherAlive = Path.Combine(Path.Combine(root, "A"), "alive-A.txt");
            if (File.Exists(otherAlive))
            {
                string rawAlive = File.ReadAllText(otherAlive).Trim();
                aliveA = rawAlive.Length == 0 ? 0 : rawAlive.Split(',').Length;
            }
            PickupSweepRecord(sweepFailures, aliveA == 0 && aliveIds.Count == 0,
                "both processes agree no coin survives the sweep (A=" + aliveA + " B=" + aliveIds.Count + ")");
        }
        PickupSweepRecord(sweepFailures, walletDelta == items,
            "the " + role + " wallet gained exactly +" + items + " (delta=" + walletDelta + ")");
        // F5-3: only a *new* refusal fails the sweep; the before/after/delta readings stay in the row.
        PickupSweepRecord(sweepFailures, rejectDelta == 0,
            "no claim was rejected on the " + role + " side (before=" + rejectsBefore + " after=" + rejectsAfter + " delta=" + rejectDelta + ")");
        PickupSweepRecord(sweepFailures, survivors == 0, "no coin piece survives on the " + role + " process (survivors=" + survivors + ")");
        PickupSweepRecord(sweepFailures, preventResidual == 0, "no PreventPickup residual on the " + role + " process (residual=" + preventResidual + ")");
        PickupSweepRecord(sweepFailures, claims == 0, "no open client claim is left on the " + role + " process (claims=" + claims + ")");
        PickupSweepRecord(sweepFailures, starvedDelta == 0,
            "no claim starved on the " + role + " side (before=" + starvedBefore + " after=" + starvedAfter + " delta=" + starvedDelta + ")");
        if (role == "A")
            PickupSweepRecord(sweepFailures, cumulative >= items, "the host income ledger holds the team income (cumulative=" + cumulative + ")");
        Check(sweepFailures.Count == 0, "pickup sweep failed " + sweepFailures.Count + " check(s): " + string.Join(" | ", sweepFailures.ToArray()));
        Log("PICKUP-SWEEP PASS " + sweepCase + " role=" + role);
    }
}
