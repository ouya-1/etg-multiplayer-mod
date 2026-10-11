using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private const string CombatEnemyGuid = "01972dee89fc4404a5c408d50007dad5";
    private bool droppedHitAcknowledgement;
    private AIActor ownedCombatTarget;

    private IEnumerator RunCombatScenario()
    {
        Check(!GameManager.Instance.PrimaryPlayer.healthHaver.PreventAllDamage,
            "four-player scenario runs with GodMode disabled");
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.PostProcessProjectile += ObserveCombatProjectile;
        if (role == "A")
        {
            Vector2 position;
            Check(FindFormationSpot(4, out position), "combat target has a clear location");
            if (failed) yield break;
            ownedCombatTarget = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), position,
                GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
            ownedCombatTarget.enabled = false;
            if (ownedCombatTarget.behaviorSpeculator != null) ownedCombatTarget.behaviorSpeculator.enabled = false;
            if (ownedCombatTarget.aiShooter != null) ownedCombatTarget.aiShooter.enabled = false;
            if (ownedCombatTarget.bulletBank != null) ownedCombatTarget.bulletBank.enabled = false;
            ownedCombatTarget.State = AIActor.ActorState.Normal;
            ownedCombatTarget.IsGone = false;
            ownedCombatTarget.specRigidbody.enabled = true;
            ownedCombatTarget.specRigidbody.CollideWithOthers = true;
            ownedCombatTarget.specRigidbody.Reinitialize();
            ownedCombatTarget.sprite.renderer.enabled = true;
            ownedCombatTarget.healthHaver.SetHealthMaximum(60f);
            ownedCombatTarget.healthHaver.ForceSetCurrentHealth(60f);
            ownedCombatTarget.healthHaver.PreventAllDamage = false;
            ownedCombatTarget.healthHaver.IsVulnerable = true;
            ownedCombatTarget.healthHaver.Update();
        }
        yield return WaitFor("host combat target replicated", delegate { return FindCombatTarget() != null; }, 20f);
        if (failed) yield break;
        Mark("combat-ready");
        yield return WaitFor("all four combat-ready", delegate { return AllMarked("combat-ready"); }, 20f);
        if (failed) yield break;

        foreach (string shooter in new string[] { "B", "C", "D", "A" })
        {
            int character = Identities[Array.IndexOf(Roles, shooter)];
            // 判据是"权威端把这一发记到该角色名下"，不是"第一发必中"：单发可能被挡、被别的碰撞体
            // 拦下（实测同一候选、同一瞄准读数下，偶发一发没有任何端的伤害记账）。所以这里做**有界
            // 重射**（最多 3 发），判据本身不放宽——仍然要求 DamageForCharacter > 0。
            int attempts = 0;
            bool damaged = false;
            while (attempts < 3 && !damaged)
            {
                attempts++;
                if (role == shooter) yield return FireCombatShot(FindCombatTarget(), 6f);
                float damageUntil = Time.unscaledTime + 4f;
                while (Time.unscaledTime < damageUntil && DamageForCharacter(character) <= 0d)
                    yield return null;
                damaged = DamageForCharacter(character) > 0d;
            }
            Check(damaged, "authoritative damage by " + shooter + " (shots=" + attempts + ")");
            if (failed) yield break;
            if (role == shooter && role != "A")
            {
                yield return WaitFor("retried hit acknowledged for " + shooter, delegate
                {
                    return droppedHitAcknowledgement && Map("pendingEnemyHits").Count == 0;
                }, 10f);
                if (failed) yield break;
            }
            Mark("damage-" + shooter);
            yield return WaitFor("all four observed damage by " + shooter, delegate { return AllMarked("damage-" + shooter); }, 20f);
            if (failed) yield break;
        }
        if (role == "A")
        {
            double sum = TotalDamage();
            Check(ownedCombatTarget != null && Math.Abs(sum - (60f - ownedCombatTarget.healthHaver.GetCurrentHealth())) < 0.001,
                "host statistics equal actual target health loss before the kill");
            if (failed) yield break;
        }
        if (role == "D") yield return FireCombatShot(FindCombatTarget(), 1000f);
        yield return WaitFor("remote killing blow and removal", delegate
        {
            return KillsForCharacter(6) == 1 && FindCombatTarget() == null;
        }, 15f);
        if (failed) yield break;
        Check(Math.Abs(TotalDamage() - 60d) < 0.001, "all-player damage sums to real enemy health, without retry or overkill inflation");
        if (failed) yield break;
        Log("COMBAT VERIFIED damage=" + TotalDamage() + " remote-kills=" + KillsForCharacter(6));
        Mark("combat");
        yield return WaitFor("all four combat completion", delegate { return AllMarked("combat"); }, 20f);
    }

    private AIActor FindCombatTarget()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead
                || Value<string>(entry.Value, "guid") != CombatEnemyGuid) continue;
            Vector3 position = actor.transform.position;
            RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y)));
            if (room == gm.Dungeon.data.Entrance) return actor;
        }
        return null;
    }

    private IEnumerator FireCombatShot(AIActor target, float damage)
    {
        if (target == null) { Check(false, "combat target is available for firing"); yield break; }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Gun gun = player.CurrentGun;
        if (gun == null) { Check(false, "native player gun is available"); yield break; }
        ProjectileData data = new ProjectileData();
        Log("TARGET collider=" + target.specRigidbody.enabled + "/" + target.specRigidbody.CollideWithOthers
            + " gone=" + target.IsGone + " state=" + target.State);
        data.SetAll(gun.DefaultModule.projectiles[0].baseData);
        data.damage = damage;
        data.speed = 25f;
        data.range = 30f;
        data.force = 0f;
        gun.DefaultModule.angleVariance = 0f;
        // Gun.Attack returns OnCooldown when the barrel line is blocked, and the
        // same rule applies when RequiresFundsToShoot and the player is broke.
        // Fire the way a real player with money and a clear muzzle would: top up
        // the consumable reserve and nudge the shooter until the line to the
        // target is clear (this is what stalled host continuation's ledger).
        if (gun.RequiresFundsToShoot)
        {
            int needed = Mathf.Max(50, gun.CurrencyCostPerShot * 4);
            if (player.carriedConsumables.Currency < needed)
                player.carriedConsumables.Currency = needed;
        }
        // IsGunBlocked only pointcasts the shooter's own tile, so it cannot see a
        // wall further along the shot: a replica ten units away across a corridor
        // wall reads "not blocked" and the bullet dies on the wall with no
        // OnHitEnemy ever firing.  When the tile line is blocked, walk the
        // shooter to a clear cell beside the target first, like a real player.
        NudgeForClearMuzzle(player, gun, target.specRigidbody.UnitCenter);
        Vector2 firingSpot = player.CenterPosition;
        bool walked = false;
        if (CombatLineBlocked(gun.barrelOffset.position.XY(), target.specRigidbody.UnitCenter))
        {
            List<Vector2> spots = CollectFiringSpots(target);
            int tries = Math.Min(3, spots.Count);
            for (int i = 0; i < tries; i++)
            {
                walked = true;
                firingSpot = spots[i];
                player.WarpToPoint(spots[i], false, true);
                player.specRigidbody.Velocity = Vector2.zero;
                // The muzzle is a rotating offset on the gun, so barrelOffset only
                // reflects the new stance on the next frame; aiming in the same
                // frame as the warp would fire along the stale direction.
                yield return null;
                NudgeForClearMuzzle(player, gun, target.specRigidbody.UnitCenter);
                if (!CombatLineBlocked(gun.barrelOffset.position.XY(), target.specRigidbody.UnitCenter)) break;
            }
        }
        Log("AIM muzzle=" + gun.barrelOffset.position + " target=" + target.specRigidbody.UnitCenter
            + " blocked=" + gun.IsGunBlocked() + " funds=" + gun.RequiresFundsToShoot
            + " currency=" + player.carriedConsumables.Currency + " walked=" + walked
            + " spot=" + firingSpot
            + " losBlocked=" + CombatLineBlocked(gun.barrelOffset.position.XY(), target.specRigidbody.UnitCenter));
        Log("AIMDIR center=" + player.CenterPosition + " aimPoint=" + player.forceAimPoint
            + " gunAngle=" + gun.CurrentAngle.ToString("0.0")
            + " want=" + (Mathf.Atan2(target.specRigidbody.UnitCenter.y - player.CenterPosition.y,
                target.specRigidbody.UnitCenter.x - player.CenterPosition.x) * Mathf.Rad2Deg).ToString("0.0"));
        gun.ClearCooldowns();
        gun.ClearReloadData();
        Log("FIRE native gun result=" + gun.Attack(data) + " damage=" + damage);
    }

    private void ObserveCombatProjectile(Projectile projectile, float chance)
    {
        Log("PROJECTILE owner=" + projectile.OwnerName + " start=" + projectile.transform.position
            + " damage=" + projectile.baseData.damage);
        projectile.OnHitEnemy += delegate(Projectile shot, SpeculativeRigidbody body, bool killed)
        {
            Log("PROJECTILE CONTACT name=" + body.gameObject.name + " killed=" + killed);
        };
        StartCoroutine(LogCombatTrajectory(projectile));
    }

    private IEnumerator LogCombatTrajectory(Projectile projectile)
    {
        Vector2 start = projectile.transform.position.XY();
        for (int sample = 0; sample < 8; sample++)
        {
            yield return null;
            if (projectile == null || projectile.specRigidbody == null)
            {
                Log("PROJECTILE END sample=" + sample + " last= " + start);
                yield break;
            }
            start = projectile.transform.position.XY();
            if (sample == 0)
                Log("PROJECTILE MOTION position=" + projectile.transform.position
                    + " velocity=" + projectile.specRigidbody.Velocity);
        }
        Log("PROJECTILE END alive last=" + start);
    }

    public static bool DropFirstHitAcknowledgement(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || scenario.mod == null || scenario.role == "A"
            || data[4] != 0x21 || scenario.droppedHitAcknowledgement) return true;
        scenario.droppedHitAcknowledgement = true;
        scenario.Log("TEST DROP first hit acknowledgement");
        return false;
    }

    private double DamageForCharacter(int character)
    {
        foreach (DictionaryEntry entry in Map("runStats"))
            if (Value<byte>(entry.Value, "character") == character)
                return Value<double>(entry.Value, "damageDealt");
        return 0d;
    }

    private int KillsForCharacter(int character)
    {
        foreach (DictionaryEntry entry in Map("runStats"))
            if (Value<byte>(entry.Value, "character") == character) return Value<int>(entry.Value, "kills");
        return 0;
    }

    private double TotalDamage()
    {
        double damage = 0d;
        foreach (DictionaryEntry entry in Map("runStats")) damage += Value<double>(entry.Value, "damageDealt");
        return damage;
    }

    private void AimGunAt(PlayerController player, Gun gun, Vector2 targetCenter)
    {
        // Aim the barrel line at the target and iterate to a fixed point: the
        // barrel is a rotating offset, so a single pass leaves the muzzle
        // somewhere else and the bullet leaves a few degrees wide.  Iterating is
        // stable as long as the target is not almost on top of the muzzle, which
        // is why the fixture keeps the target at least five units away.
        Vector2 aim = targetCenter;
        for (int pass = 0; pass < 8; pass++)
        {
            Vector2 muzzle = gun.barrelOffset.position.XY();
            Vector2 next = muzzle + (targetCenter - muzzle).normalized * 20f;
            player.forceAimPoint = next;
            player.ForceIdleFacePoint(targetCenter - player.CenterPosition, false);
            gun.HandleAimRotation(next);
            bool converged = (next - aim).sqrMagnitude < 0.01f;
            aim = next;
            if (converged && pass > 0) break;
        }
    }

    private void NudgeForClearMuzzle(PlayerController player, Gun gun, Vector2 targetCenter)
    {
        Vector2[] nudges = new Vector2[]
        {
            Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right,
            new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f),
            new Vector2(1.5f, -1.5f), new Vector2(-1.5f, -1.5f),
        };
        for (int i = 0; i < nudges.Length; i++)
        {
            if (i > 0)
            {
                player.WarpToPoint(player.CenterPosition + nudges[i] * 1.5f, false, true);
                player.specRigidbody.Velocity = Vector2.zero;
            }
            AimGunAt(player, gun, targetCenter);
            if (!gun.IsGunBlocked()) break;
        }
    }

    // Tiles block bullets, so the shot is only real when the tile line between
    // muzzle and target is clear.  WALL is the blocker; pits and open doors are
    // flown over.
    private static bool CombatLineBlocked(Vector2 from, Vector2 to)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
        DungeonData data = gm.Dungeon.data;
        float distance = Vector2.Distance(from, to);
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance / 0.5f));
        for (int i = 1; i < steps; i++)
        {
            Vector2 point = Vector2.Lerp(from, to, (float)i / steps);
            int x = Mathf.FloorToInt(point.x);
            int y = Mathf.FloorToInt(point.y);
            if (!data.CheckInBoundsAndValid(x, y)) return true;
            if (data[x, y].type == CellType.WALL) return true;
        }
        return false;
    }

    // Clear cells of the target's room that also have an unblocked tile line to
    // it, nearest first.  The room is resolved from the collider centre, not the
    // actor origin: an actor's origin routinely sits in a wall cell, where
    // GetAbsoluteRoomFromPosition returns null and no spot is ever offered.
    private static List<Vector2> CollectFiringSpots(AIActor target)
    {
        GameManager gm = GameManager.Instance;
        if (target == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return new List<Vector2>();
        Vector2 center = target.specRigidbody != null ? target.specRigidbody.UnitCenter : target.CenterPosition;
        RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
            new IntVector2(Mathf.FloorToInt(center.x), Mathf.FloorToInt(center.y)));
        return CollectClearLineCells(room, center, 25f, 144f, 8);
    }

    // Clear cells of a room that also have an unblocked tile line to a point,
    // nearest first.  The room is resolved from the collider centre, not the
    // actor origin: an actor's origin routinely sits in a wall cell, where
    // GetAbsoluteRoomFromPosition returns null and no spot is ever offered.
    private static List<Vector2> CollectClearLineCells(RoomHandler room, Vector2 center,
        float minSquared, float maxSquared, int limit)
    {
        List<Vector2> spots = new List<Vector2>();
        if (room == null) return spots;
        List<KeyValuePair<float, Vector2>> ranked = new List<KeyValuePair<float, Vector2>>();
        foreach (Vector2 cell in ClearCells(room))
        {
            if (CombatLineBlocked(cell, center)) continue;
            float distance = (cell - center).sqrMagnitude;
            if (distance < minSquared || distance > maxSquared) continue;
            ranked.Add(new KeyValuePair<float, Vector2>(distance, cell));
        }
        ranked.Sort(delegate(KeyValuePair<float, Vector2> a, KeyValuePair<float, Vector2> b)
        {
            return a.Key.CompareTo(b.Key);
        });
        for (int i = 0; i < ranked.Count && spots.Count < limit; i++) spots.Add(ranked[i].Value);
        return spots;
    }

    // The combat fixture's shooter is role C.  Place the target on a clear cell
    // 3-8 units from C's formation spot so the native shot arrives without any
    // repositioning, which is the geometry the plain formation spawn never
    // guaranteed.
    private static bool FindTargetSpotNearShooter(int shooterSlot, out Vector2 spot)
    {
        spot = Vector2.zero;
        Vector2 anchor;
        if (!FindFormationSpot(shooterSlot, out anchor)) return false;
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.Entrance == null) return false;
        List<Vector2> spots = CollectClearLineCells(gm.Dungeon.data.Entrance, anchor, 25f, 100f, 1);
        if (spots.Count == 0) return false;
        spot = spots[0];
        return true;
    }

    private void WriteCombatStats(string stage)
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + "-stats.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("slot\tcharacter\tdamage\tkills\tdamageTaken\tdeaths\trevives");
            foreach (DictionaryEntry entry in Map("runStats"))
                file.WriteLine(entry.Key + "\t" + Value<byte>(entry.Value, "character")
                    + "\t" + Value<double>(entry.Value, "damageDealt").ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + "\t" + Value<int>(entry.Value, "kills")
                    + "\t" + Value<double>(entry.Value, "damageTaken").ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + "\t" + Value<int>(entry.Value, "deaths") + "\t" + Value<int>(entry.Value, "revives"));
        }
    }
}
