using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private readonly List<PixelCollider> flightBlockers = new List<PixelCollider>();
    private AIActor incomingEnemy;
    private bool loggedIncomingContact;
    private bool droppedContactAck;
    private bool droppedVitalsReport;

    private IEnumerator RunIncomingAttackScenario()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        HealthHaver health = player.healthHaver;
        health.Armor = 1f;
        health.IsVulnerable = true;
        Log("VITALS start hp=" + health.GetCurrentHealth() + " armor=" + health.Armor
            + " body=" + player.specRigidbody.UnitCenter
            + " hitbox=" + player.specRigidbody.GetUnitCenter(ColliderType.HitBox));
        foreach (SpeculativeRigidbody body in UnityEngine.Object.FindObjectsOfType<SpeculativeRigidbody>())
        {
            if (body == null || (body.UnitCenter - player.specRigidbody.UnitCenter).sqrMagnitude > 100f) continue;
            foreach (PixelCollider collider in body.PixelColliders)
                if (collider.Enabled && (collider.CollisionLayer == CollisionLayer.BulletBlocker
                    || collider.CollisionLayer == CollisionLayer.BulletBreakable
                    || collider.CollisionLayer == CollisionLayer.EnemyBulletBlocker))
                {
                    collider.Enabled = false;
                    flightBlockers.Add(collider);
                }
        }
        if (role == "A")
        {
            Vector2 position;
            Check(FindFormationSpot(5, out position), "incoming enemy has a clear location");
            if (failed) yield break;
            incomingEnemy = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), position,
                GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
            incomingEnemy.enabled = false;
            incomingEnemy.behaviorSpeculator.enabled = false;
            incomingEnemy.aiShooter.enabled = false;
            incomingEnemy.bulletBank.enabled = false;
            incomingEnemy.State = AIActor.ActorState.Normal;
            incomingEnemy.IsGone = false;
        }
        yield return WaitFor("incoming enemy replicated", delegate { return FindCombatTarget() != null; }, 15f);
        if (failed) yield break;
        Mark("incoming-ready");
        yield return WaitFor("all four incoming-ready", delegate { return AllMarked("incoming-ready"); }, 20f);
        if (failed) yield break;

        Check(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("playerVitals", Hidden) != null,
            "per-player network vitals are implemented");
        if (failed) yield break;
        yield return WaitFor("initial four-player health and armor", delegate
        {
            return Map("playerVitals").Count == 4 && AllVitalsHave(3f, 1f);
        }, 10f);
        if (failed) yield break;
        foreach (string phase in new string[] { "armor", "health" })
        foreach (string victim in new string[] { "B", "C", "D", "A" })
        {
            string stage = phase + "-" + victim;
            yield return WaitFor("native vulnerability before " + stage, delegate
            {
                return health.IsVulnerable && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal;
            }, 6f);
            if (failed) yield break;
            Mark("shot-ready-" + stage);
            yield return WaitFor("all ready before " + stage, delegate { return AllMarked("shot-ready-" + stage); }, 10f);
            if (failed) yield break;
            float before = health.GetCurrentHealth();
            float armorBefore = health.Armor;
            // A lingering fixture shot from a previous stage can land the
            // hit without a new snapshot arriving after this stage's capture:
            // clear the fixture enemy's in-flight shots first (it is the only
            // projectile source in this scenario).
            if (role == "A") ClearIncomingShots();
            yield return YieldUnscaled(0.3f);
            // Precise per-stage ledger (review ruling on the old ">=1 && <=6"
            // contact-count assertion): remember every slot's shared health
            // outcome before this stage and require the stage to change exactly
            // one slot by exactly the expected amount.
            Dictionary<int, double[]> ledgerBefore = SnapshotVitalsLedger();
            long snapshots = Field<long>("projectileSnapshotsReceived");
            if (role == victim)
                Log("SNAPBASE " + stage + " role=" + role + " base=" + snapshots);
            int shotAttempt = 0;
            float nextShotAt = 0f;
            if (role == "A") { FireIncomingShot(victim, shotAttempt++); nextShotAt = Time.realtimeSinceStartup + 2f; }
            if (role == victim && phase == "armor")
            {
                yield return WaitFor("incoming projectile rendered on " + victim, delegate
                {
                    return VisibleIncomingProjectile() != null;
                }, 5f);
                if (failed) yield break;
                Projectile visible = VisibleIncomingProjectile();
                Check(visible != null && visible.sprite.renderer.enabled,
                    "native incoming projectile sprite is enabled on " + victim);
                yield return Capture("incoming-" + victim);
                if (failed) yield break;
            }
            float deadline = Time.realtimeSinceStartup + 12f;
            bool replicaSeenThisStage = false;
            while (Time.realtimeSinceStartup < deadline && !AllMarked("incoming-hit-" + stage))
            {
                // The victim's own mark is the moment the measurement starts
                // being exact: from then on a second shot would add another
                // 0.5 and the shared values (health 2.5, damageTaken 1.0) can
                // never converge.  Stop re-firing the moment the hit lands.
                // (Do not sweep the shot that just hit: the host still tracks
                // it until the victim's own contact report arrives, and
                // removing it early would silently drop that report.)
                bool victimMarked = File.Exists(Path.Combine(Path.Combine(root, victim),
                    "incoming-hit-" + stage + ".ok"));
                // A transient blocker (sliding fixture enemy, shot debris) can
                // kill a shot at its spawn point: re-fire with a different
                // offset until the victim registers the hit.
                if (role == "A" && !victimMarked && Time.realtimeSinceStartup >= nextShotAt && shotAttempt < 4)
                {
                    FireIncomingShot(victim, shotAttempt++);
                    nextShotAt = Time.realtimeSinceStartup + 2f;
                }
                if (role == victim && VisibleIncomingProjectile() != null) replicaSeenThisStage = true;
                if (role == victim && (health.GetCurrentHealth() < before || health.Armor < armorBefore)
                    && !File.Exists(Path.Combine(directory, "incoming-hit-" + stage + ".ok")))
                {
                    Check(phase == "armor"
                        ? health.Armor == armorBefore - 1f && health.GetCurrentHealth() == before
                        : Math.Abs(before - health.GetCurrentHealth() - 0.5f) < 0.001f,
                        "native host enemy projectile removes " + phase + " on " + victim);
                    if (role != "A")
                    {
                        // Damage has two legitimate networked paths: the local
                        // replica contact (new snapshots arrive first) or the
                        // host proxy hit flowing back through the authoritative
                        // vitals broadcast (can win the race before any new
                        // snapshot).  Either proves networked damage.
                        long snapshotNow = Field<long>("projectileSnapshotsReceived");
                        Log("SNAPCHECK " + stage + " role=" + role + " base=" + snapshots
                            + " now=" + snapshotNow + " replicaSeen=" + replicaSeenThisStage);
                        Check(snapshotNow > snapshots || replicaSeenThisStage,
                            "incoming damage follows actual UDP projectile snapshots");
                    }
                    Mark("incoming-hit-" + stage);
                }
                else if (role != victim && !File.Exists(Path.Combine(directory, "incoming-hit-" + stage + ".ok"))
                    && File.Exists(Path.Combine(Path.Combine(root, victim), "incoming-hit-" + stage + ".ok")))
                    Mark("incoming-hit-" + stage);
                ObserveIncomingContact();
                yield return null;
            }
            Check(AllMarked("incoming-hit-" + stage), "real enemy projectile hit completes for " + stage);
            if (failed) yield break;
            int character = Identities[Array.IndexOf(Roles, victim)];
            // Diagnostic: if the convergence below times out, the log must name
            // the diverging value instead of only reporting that the wait
            // expired.
            {
                int diagSlot = SlotForCharacter(character);
                IDictionary vitalsMap = Map("playerVitals");
                IDictionary statsMap = Map("runStats");
                object vitalsValue = vitalsMap.Contains(diagSlot) ? vitalsMap[diagSlot] : null;
                object statsValue = statsMap.Contains(diagSlot) ? statsMap[diagSlot] : null;
                Log("VITALS-DIAG " + stage + " slot=" + diagSlot
                    + " armor=" + (vitalsValue != null ? Value<float>(vitalsValue, "armor").ToString("R", CultureInfo.InvariantCulture) : "none")
                    + " health=" + (vitalsValue != null ? Value<float>(vitalsValue, "health").ToString("R", CultureInfo.InvariantCulture) : "none")
                    + " damageTaken=" + (statsValue != null ? Value<double>(statsValue, "damageTaken").ToString("R", CultureInfo.InvariantCulture) : "none")
                    + " deaths=" + (vitalsValue != null ? Value<int>(vitalsValue, "deaths").ToString(CultureInfo.InvariantCulture) : "none")
                    + " localHealth=" + (player != null && player.healthHaver != null
                        ? player.healthHaver.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture) : "none")
                    + " localCurrency=" + (player != null && player.carriedConsumables != null
                        ? player.carriedConsumables.Currency.ToString(CultureInfo.InvariantCulture) : "none"));
            }
            yield return WaitFor("shared native health and statistics for " + stage, delegate
            {
                int slot = SlotForCharacter(character);
                object vitals = Map("playerVitals")[slot];
                object stats = Map("runStats")[slot];
                return vitals != null && stats != null && Value<float>(vitals, "armor") == 0f
                    && Math.Abs(Value<float>(vitals, "health") - (phase == "armor" ? 3f : 2.5f)) < 0.001f
                    && Math.Abs(Value<double>(stats, "damageTaken") - (phase == "armor" ? 0.5d : 1d)) < 0.001d;
            }, 10f);
            if (failed) yield break;
            Mark("shared-vitals-" + stage);
            // Per-stage ledger: stage -> victim slot -> HP/armor delta, with
            // every other slot required to be untouched.  This replaces the
            // loose contact-count range the review rejected.
            {
                int ledgerSlot = SlotForCharacter(character);
                double[] expected = phase == "armor"
                    ? new double[] { 0.0, -1.0, 0.5, 1.0, 0.0 }
                    : new double[] { -0.5, 0.0, 0.5, 0.0, 0.0 };
                Dictionary<int, double[]> after = SnapshotVitalsLedger();
                Check(VitalsLedgerMatches(ledgerBefore, after, ledgerSlot, expected),
                    "the " + stage + " stage changed exactly slot " + ledgerSlot
                    + " by the expected health/armor delta (" + VitalsLedgerLine(ledgerBefore, after) + ")");
                // A late duplicate would show up as a second change: hold the
                // line for a moment and re-read.
                yield return YieldUnscaled(1.2f);
                Dictionary<int, double[]> quiet = SnapshotVitalsLedger();
                Check(VitalsLedgerStable(after, quiet),
                    "no duplicate or late damage arrived after the " + stage + " convergence ("
                    + VitalsLedgerLine(after, quiet) + ")");
            }
            // Diagnostic: the accepted-contact counter depends on which of two
            // legitimate paths won the race, so it is bounded and reported, not
            // gated on an exact value.
            if (role == "A")
                Log("CONTACT-COUNT " + stage + " accepted=" + Field<long>("projectileContactsAccepted"));
            if (failed) yield break;
            yield return WaitFor("all four shared vitals for " + stage, delegate
            {
                return AllMarked("shared-vitals-" + stage);
            }, 10f);
            if (failed) yield break;
        }
        Check(AllVitalsHave(2.5f, 0f), "all four own health outcomes converge without cross-player duplicate hits");
        if (role != "A")
        {
            yield return WaitFor("lost contact acknowledgement retried and retired", delegate
            {
                return droppedContactAck && droppedVitalsReport && Map("pendingProjectileContacts").Count == 0;
            }, 10f);
            // Diagnostic only: when this gate times out, say which of its three inputs is missing
            // (the fixture's deliberate drops, or the product's pending-contact queue).  The gate,
            // its 10s budget and its semantics are untouched.
            if (failed)
                Log("CONTACT-DIAG lostContact ack=" + (droppedContactAck ? 1 : 0)
                    + " vitals=" + (droppedVitalsReport ? 1 : 0)
                    + " pending=" + Map("pendingProjectileContacts").Count
                    + " accepted=" + Field<long>("projectileContactsAccepted")
                    + " role=" + role);
            if (failed) yield break;
        }
        else
        {
            long contacts = Field<long>("projectileContactsAccepted");
            // This counter only advances when a client's contact report wins the
            // race against the host's own authoritative removal of the same
            // shot, and both paths are legitimate (see the SNAPCHECK comment
            // above), so an exact total is not a product property: measured 7
            // (an extra shot in flight) in one run and 1 (the host consumed the
            // rest first) in another after blank replays began clearing host
            // projectiles.  What must hold is that the report path is alive and
            // that no shot is consumed twice; the exact per-stage outcomes are
            // asserted above, and the final "converge without cross-player
            // duplicate hits" check guards double application.
            // Eight stages can each win the contact race at most once: the
            // semantic guarantee is the per-stage ledger above, this bound only
            // catches a runaway counter.
            Check(contacts <= 8,
                "host accepted at most one remote contact per stage (accepted=" + contacts + ")");
        }
        if (role == "A")
        {
            Check(Map("remoteTargetBodies").Count == 3, "host has one native aim proxy for each remote player");
            Vector3 originalPosition = incomingEnemy.transform.position;
            try
            {
                foreach (DictionaryEntry entry in Map("remoteTargetBodies"))
                {
                    SpeculativeRigidbody target = entry.Value as SpeculativeRigidbody;
                    Vector2 enemyOffset = incomingEnemy.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                        - (Vector2)incomingEnemy.transform.position;
                    incomingEnemy.transform.position = target.GetUnitCenter(ColliderType.HitBox)
                        + Vector2.up * 0.75f - enemyOffset;
                    incomingEnemy.specRigidbody.Reinitialize();
                    typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("TickRemoteTargets", Hidden).Invoke(mod, new object[] { 1f });
                    Check(incomingEnemy.TargetRigidbody == target, "native enemy selects remote target slot " + entry.Key);
                    incomingEnemy.bulletBank.FixedPlayerRigidbody = target;
                    Check((incomingEnemy.bulletBank.PlayerPosition() - target.GetUnitCenter(ColliderType.HitBox)).sqrMagnitude < 0.001f,
                        "native enemy bank resolves actual remote target position for slot " + entry.Key);
                    incomingEnemy.bulletBank.FixedPlayerRigidbody = null;
                }
            }
            finally
            {
                // The fixture was moved close enough to deal body-contact
                // damage. Restore it before the next native physics update.
                incomingEnemy.transform.position = originalPosition;
                incomingEnemy.specRigidbody.Reinitialize();
                incomingEnemy.bulletBank.FixedPlayerRigidbody = null;
            }
        }
        WriteVitals("incoming");
        foreach (PixelCollider collider in flightBlockers) collider.Enabled = true;
        flightBlockers.Clear();
        Mark("incoming-complete");
        yield return WaitFor("all four incoming tests complete", delegate { return AllMarked("incoming-complete"); }, 15f);
    }

    private int SlotForCharacter(int character)
    {
        if ((int)GameManager.Instance.PrimaryPlayer.characterIdentity == character) return Field<byte>("mySlot");
        foreach (DictionaryEntry entry in Map("remotePlayers"))
            if (Value<byte>(entry.Value, "charIdentity") == character) return (int)entry.Key;
        return -1;
    }

    private bool AllVitalsHave(float health, float armor)
    {
        if (Map("playerVitals").Count != 4) return false;
        foreach (DictionaryEntry entry in Map("playerVitals"))
            if (Math.Abs(Value<float>(entry.Value, "health") - health) > 0.001f
                || Value<float>(entry.Value, "armor") != armor) return false;
        return true;
    }

    public static bool DropFirstContactAck(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A" || data[4] != 0x33 || test.droppedContactAck) return true;
        test.droppedContactAck = true;
        test.Log("TEST DROP first projectile contact acknowledgement");
        return false;
    }

    public static bool DropFirstDamageVitalsReport(byte[] pkt)
    {
        FourPlayerScenario test = activeScenario;
        // A client's own report is magic(4) + type/flags(4) + one VitalsRecordSize(56) = 64 bytes;
        // `damageTaken` sits at record+20, i.e. packet offset+28, which is what the check below
        // reads.  The old `pkt.Length < 68` bound predates the current 56-byte record and made this
        // hook impossible to trigger (a 64-byte report was always skipped), which is why the
        // "lost contact acknowledgement retried and retired" gate could never pass.  Measured
        // layout read from src/EtgMultiplayerVitals.cs (WriteVitalsRecord / VitalsRecordSize).
        if (test == null || test.role == "A" || test.droppedVitalsReport || pkt.Length < 64) return true;
        // The world envelope is 36 bytes (`WireProtocol.EnvelopeSize`), not 12: this stale offset made
        // every hook that reads an inner type from an enveloped packet blind to it.
        int offset = pkt[4] == 0x0F ? EtgMultiplayer.WireProtocol.EnvelopeSize : 0;
        if (pkt[offset + 4] != 0x34 || BitConverter.ToDouble(pkt, offset + 28) <= 0d) return true;
        test.droppedVitalsReport = true;
        test.Log("TEST DROP first damage-bearing vitals report");
        return false;
    }

    private void WriteVitals(string stage)
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + "-vitals.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("slot\thealth\tarmor\tdamageTaken\tarmorLost\tdeaths");
            foreach (DictionaryEntry entry in Map("playerVitals"))
                file.WriteLine(entry.Key + "\t" + Number(Value<float>(entry.Value, "health"))
                    + "\t" + Number(Value<float>(entry.Value, "armor"))
                    + "\t" + Value<double>(entry.Value, "damageTaken").ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + "\t" + Value<double>(entry.Value, "armorLost").ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + "\t" + Value<int>(entry.Value, "deaths"));
        }
    }

    private void ClearIncomingShots()
    {
        int cleared = 0;
        List<object> shots = new List<object>();
        foreach (DictionaryEntry entry in Map("hostProjectiles")) shots.Add(entry.Value);
        foreach (object state in shots)
        {
            Projectile shot = Value<Projectile>(state, "projectile");
            if (shot == null) continue;
            try { shot.DieInAir(false, true, true, false); cleared++; }
            catch (Exception e) { Log("clear shot failed: " + e.Message); }
        }
        if (cleared > 0) Log("cleared " + cleared + " lingering fixture shot(s)");
    }

    private void FireIncomingShot(string victim, int attempt)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 point = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        if (victim != "A")
        {
            int identity = Identities[Array.IndexOf(Roles, victim)];
            foreach (DictionaryEntry entry in Map("remotePlayers"))
                if (Value<byte>(entry.Value, "charIdentity") == identity)
                {
                    Vector2 position = Value<Vector3>(entry.Value, "netPos");
                    PlayerController prefab = ((GameObject)BraveResources.Load(
                        Characters[Array.IndexOf(Roles, victim)])).GetComponent<PlayerController>();
                    PixelCollider collider = prefab.specRigidbody.HitboxPixelCollider;
                    point = position + new Vector2(collider.ManualOffsetX + collider.ManualWidth * 0.5f,
                        collider.ManualOffsetY + collider.ManualHeight * 0.5f) / 16f;
                }
        }
        // The shot spawns above the victim and travels down: with the room
        // capacity bias the fixture can land under an overhang or behind a
        // transient blocker, so retry attempts rotate through offsets and
        // pick the first whose cell is open (the victim's own center counts
        // as open and registers as an immediate overlap hit).
        Vector2 start = point + Vector2.up;
        Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
        float[] offsets = new float[] { 1f, 0.5f, 0.25f, 0f };
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector2 candidate = point + Vector2.up * offsets[(i + attempt) % offsets.Length];
            IntVector2 cell = candidate.ToIntVector2(VectorConversions.Floor);
            if (i == offsets.Length - 1
                || (data.CheckInBoundsAndValid(cell.x, cell.y) && data[cell.x, cell.y].type != CellType.WALL))
            {
                start = candidate;
                break;
            }
        }
        Projectile shot = incomingEnemy.bulletBank.CreateProjectileFromBank(start, -90f, "default", null, true)
            .GetComponent<Projectile>();
        shot.Start();
        shot.baseData.damage = 0.5f;
        shot.baseData.speed = 2f;
        shot.baseData.range = 8f;
        shot.UpdateSpeed();
        shot.SendInDirection(Vector2.down, true);
        Log("INCOMING native bank shot victim=" + victim + " start=" + start + " target=" + point);
        StartCoroutine(LogIncomingShotState(shot, victim));
    }

    private IEnumerator LogIncomingShotState(Projectile shot, string victim)
    {
        yield return new WaitForSeconds(1f);
        bool alive = shot != null && shot.gameObject != null && shot.gameObject.activeInHierarchy;
        Log("INCOMING DIAG victim=" + victim + " alive=" + alive
            + " position=" + (shot != null ? shot.transform.position.ToString() : "null")
            + " velocity=" + (alive && shot.specRigidbody != null ? shot.specRigidbody.Velocity.ToString() : "?"));
    }

    private void ObserveIncomingContact()
    {
        if (role == "A") return;
        foreach (DictionaryEntry entry in Map("remoteProjectiles"))
        {
            Projectile shot = Value<Projectile>(entry.Value, "projectile");
            if (shot == null || loggedIncomingContact) continue;
            loggedIncomingContact = true;
            Log("REPLICA visible=" + (shot.sprite != null && shot.sprite.renderer.enabled)
                + " position=" + shot.transform.position + " velocity=" + shot.specRigidbody.Velocity);
            shot.specRigidbody.OnPreRigidbodyCollision += delegate(SpeculativeRigidbody a, PixelCollider ac,
                SpeculativeRigidbody b, PixelCollider bc)
            {
                Log("INCOMING CONTACT " + b.name + " collider=" + bc.CollisionLayer
                    + " skip=" + PhysicsEngine.SkipCollision);
            };
        }
    }

    private Projectile VisibleIncomingProjectile()
    {
        Vector2 center = GameManager.Instance.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        foreach (DictionaryEntry entry in Map(role == "A" ? "hostProjectiles" : "remoteProjectiles"))
        {
            Projectile shot = Value<Projectile>(entry.Value, "projectile");
            if (shot != null && shot.sprite != null && shot.sprite.renderer.enabled
                && (shot.specRigidbody.UnitCenter - center).sqrMagnitude < 9f) return shot;
        }
        return null;
    }
    // Shared per-slot outcome row: health, armor, damageTaken, armorLost, deaths.
    private Dictionary<int, double[]> SnapshotVitalsLedger()
    {
        Dictionary<int, double[]> snapshot = new Dictionary<int, double[]>();
        IDictionary vitalsMap = Map("playerVitals");
        IDictionary statsMap = Map("runStats");
        for (int slot = 0; slot < Roles.Length; slot++)
        {
            double[] row = new double[5];
            if (vitalsMap.Contains(slot) && vitalsMap[slot] != null)
            {
                row[0] = Value<float>(vitalsMap[slot], "health");
                row[1] = Value<float>(vitalsMap[slot], "armor");
                // armorLost lives on the vitals record; the run-stats record
                // only carries damageTaken (reading armorLost from it threw).
                row[3] = Value<double>(vitalsMap[slot], "armorLost");
                row[4] = Value<int>(vitalsMap[slot], "deaths");
            }
            if (statsMap.Contains(slot) && statsMap[slot] != null)
                row[2] = Value<double>(statsMap[slot], "damageTaken");
            snapshot[slot] = row;
        }
        return snapshot;
    }

    private static bool VitalsLedgerMatches(Dictionary<int, double[]> before,
        Dictionary<int, double[]> after, int expectedSlot, double[] expectedDelta)
    {
        for (int slot = 0; slot < before.Count; slot++)
        {
            double[] delta = VitalsLedgerDelta(before, after, slot);
            if (slot == expectedSlot)
            {
                if (!VitalsLedgerDeltaEquals(delta, expectedDelta)) return false;
            }
            else if (!VitalsLedgerDeltaEquals(delta, new double[5])) return false;
        }
        return true;
    }

    private static bool VitalsLedgerStable(Dictionary<int, double[]> before, Dictionary<int, double[]> after)
    {
        for (int slot = 0; slot < before.Count; slot++)
            if (!VitalsLedgerDeltaEquals(VitalsLedgerDelta(before, after, slot), new double[5])) return false;
        return true;
    }

    private static double[] VitalsLedgerDelta(Dictionary<int, double[]> before, Dictionary<int, double[]> after, int slot)
    {
        double[] delta = new double[5];
        double[] a, b;
        if (!before.TryGetValue(slot, out a) || !after.TryGetValue(slot, out b)) return delta;
        for (int i = 0; i < 5; i++) delta[i] = b[i] - a[i];
        return delta;
    }

    private static bool VitalsLedgerDeltaEquals(double[] actual, double[] expected)
    {
        for (int i = 0; i < 5; i++)
            if (Math.Abs(actual[i] - expected[i]) > 0.001) return false;
        return true;
    }

    private static string VitalsLedgerLine(Dictionary<int, double[]> before, Dictionary<int, double[]> after)
    {
        string line = "";
        for (int slot = 0; slot < before.Count; slot++)
        {
            double[] delta = VitalsLedgerDelta(before, after, slot);
            line += (line.Length > 0 ? " " : "") + "p" + (slot + 1) + "=["
                + delta[0].ToString("0.##", CultureInfo.InvariantCulture) + ","
                + delta[1].ToString("0.##", CultureInfo.InvariantCulture) + ","
                + delta[2].ToString("0.##", CultureInfo.InvariantCulture) + ","
                + delta[3].ToString("0.##", CultureInfo.InvariantCulture) + ","
                + delta[4].ToString("0.##", CultureInfo.InvariantCulture) + "]";
        }
        return line;
    }
}
