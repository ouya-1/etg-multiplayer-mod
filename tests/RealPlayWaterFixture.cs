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
    private static KickableObject FullRunWaterPrefab()
    {
        AssetBundle bundle = ResourceManager.LoadAssetBundle("shared_auto_002");
        GameObject asset = bundle == null ? null :
            bundle.LoadAsset<GameObject>("assets/data/prefabs/interactable objects/blue drum.prefab");
        KickableObject candidate = asset == null ? null : asset.GetComponent<KickableObject>();
        return candidate != null && !candidate.gameObject.scene.IsValid() && candidate.name == "Blue Drum"
            && candidate.leavesGoopTrail && candidate.goopType != null && !candidate.goopType.CanBeIgnited
            && candidate.GetComponent<MinorBreakable>() != null && candidate.specRigidbody != null ? candidate : null;
    }
    private static GoopDefinition FullRunOilDefinition()
    {
        AssetBundle bundle = ResourceManager.LoadAssetBundle("shared_auto_001");
        GoopDefinition oil = bundle == null ? null : bundle.LoadAsset<GoopDefinition>("assets/data/goops/oil goop.asset");
        return oil != null && oil.CanBeIgnited ? oil : null;
    }
    private static bool FullRunWaterSite(DungeonData data, RoomHandler room, Vector2 origin)
    {
        for (int x = -2; x <= 5; x++)
            for (int y = -3; y <= 4; y++)
            {
                IntVector2 cell = (origin + new Vector2(x, y)).ToIntVector2(VectorConversions.Floor);
                if (!data.CheckInBoundsAndValid(cell.x, cell.y) || data[cell.x, cell.y].type != CellType.FLOOR
                    || data[cell.x, cell.y].isOccupied || data.isTopWall(cell.x, cell.y)
                    || data[cell.x, cell.y].parentRoom != room) return false;
            }
        return true;
    }
    private static bool FullRunFixtureBurning(Vector2 point)
    {
        foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
            if (manager != null && manager.IsPositionOnFire(point)) return true;
        return false;
    }
    private static bool FullRunFixtureWater(Vector2 point, GoopDefinition definition)
    {
        foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
            if (manager != null && manager.goopDefinition == definition && manager.IsPositionInGoop(point)) return true;
        return false;
    }
    private static bool FullRunWaterPassed(bool baseline, bool moved, bool animated, bool wet,
        bool targetOut, bool controlBurning, bool controlWet, float distance)
    {
        return baseline && moved && animated && wet && targetOut && controlBurning && !controlWet
            && !float.IsNaN(distance) && !float.IsInfinity(distance) && distance >= .5f;
    }
    private static bool FullRunFixtureMotionObserved(Vector2 previous, Vector2 current, ref int changes)
    {
        float step = Vector2.Distance(previous, current);
        if (!float.IsInfinity(step) && step > .01f) changes++;
        return changes >= 2;
    }
    private IEnumerator WalkFullRunFixturePoint(RoomHandler room, DungeonData data, Vector2 point)
    {
        List<Vector2> goals = new List<Vector2> { point };
        yield return SelectFullRunWalkCandidate(goals, room, Time.realtimeSinceStartup + 30f);
        float until = Time.realtimeSinceStartup + 30f, traceAt = 0f;
        while (Vector2.Distance(combatPlayer.CenterPosition, point) > .3f)
        {
            CheckFullRunCoopWorld(data, room, 1);
            Check(!Field<bool>("localDowned") && !combatPlayer.healthHaver.IsDead, "WATER-FIXTURE player remains alive");
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Water fixture walk");
            if (Time.realtimeSinceStartup >= traceAt)
            {
                traceAt = Time.realtimeSinceStartup + 2f;
                Log("WATER-FIXTURE walk position=" + combatPlayer.CenterPosition + " goal=" + point
                    + " distance=" + Vector2.Distance(combatPlayer.CenterPosition, point));
            }
            CombatTrigger(false); CombatMoveTo(point, .2f); yield return null;
        }
        StopFullRunCoopInput();
    }
    private IEnumerator RunFullRunWaterFixture()
    {
        string evidence = Path.Combine(output, "water-fixture.tsv");
        string header = "role\tworld\tactor\tid\tbaseline\tmoved\tanimated\twater\ttargetOut\tcontrolBurning\tcontrolWet\tdistance\tstatus\tdetail";
        File.WriteAllLines(evidence, new[] { header, role + "\t1\tA\t0\tFalse\tFalse\tFalse\tFalse\tFalse\tFalse\tFalse\t0\tPENDING\tcontrolled setup; not natural fireplace acceptance" });
        if (!fullRunArrivalChecked)
        {
            yield return FullRunLeaveArrivalElevator(Time.realtimeSinceStartup + 45f);
            fullRunArrivalChecked = true;
        }
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler room = combatPlayer.CurrentRoom;
        KickableObject prefab = FullRunWaterPrefab();
        GoopDefinition oil = FullRunOilDefinition();
        Check(prefab != null, "WATER-FIXTURE shared_auto_002 native Blue Drum prefab");
        Check(oil != null, "WATER-FIXTURE shared_auto_001 native ignitable Oil Goop");
        Log("WATER-FIXTURE resources barrel=" + prefab.name + " water=" + prefab.goopType.name
            + " oil=" + oil.name + " ignitedLifetime=" + oil.ignitedLifetime);
        string manifest = Path.Combine(root, "water-fixture-position.tsv");
        if (role == "A")
        {
            List<Vector2> sites = new List<Vector2>(fullRunFloorCells[room]);
            Vector2 arrival = combatPlayer.CenterPosition;
            sites.Sort(delegate(Vector2 a, Vector2 b) { return (a - arrival).sqrMagnitude.CompareTo((b - arrival).sqrMagnitude); });
            bool found = false;
            foreach (Vector2 site in sites)
                if (Vector2.Distance(site, arrival) <= 14f && FullRunWaterSite(data, room, site))
                {
                    File.WriteAllText(manifest, site.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + site.y.ToString("R", CultureInfo.InvariantCulture));
                    found = true; break;
                }
            Check(found, "WATER-FIXTURE unobstructed native floor beside arrival elevator");
        }
        yield return Barrier("water-fixture-position");
        string[] coordinates = File.ReadAllText(manifest).Split('\t');
        Check(coordinates.Length == 2, "WATER-FIXTURE authority placement manifest");
        Vector2 origin = new Vector2(float.Parse(coordinates[0], CultureInfo.InvariantCulture),
            float.Parse(coordinates[1], CultureInfo.InvariantCulture));
        Check(FullRunWaterSite(data, room, origin), "WATER-FIXTURE both peers admit same clear site");
        // Only setup is duplicated. Native kick input and ignition originate on A, never mirrored by this fixture.
        GameObject clone = UnityEngine.Object.Instantiate(prefab.gameObject, origin, Quaternion.identity);
        clone.name = "FullRunWaterFixture";
        clone.transform.parent = room.hierarchyParent;
        clone.SetActive(true);
        KickableObject barrel = clone.GetComponent<KickableObject>();
        barrel.ConfigureOnPlacement(room);
        room.RegisterInteractable(barrel);
        barrel.specRigidbody.Initialize();
        yield return null;
        int id = (int)AccessTools.Method(mod.GetType(), "KickableEnvironmentId").Invoke(null, new object[] { barrel });
        Check(id != 0, "WATER-FIXTURE native Start registered environment identity");
        string identity = Path.Combine(root, "water-fixture-id-" + role + ".txt");
        File.WriteAllText(identity, id.ToString(CultureInfo.InvariantCulture));
        yield return Barrier("water-fixture-created");
        foreach (string peer in roles)
            Check(File.ReadAllText(Path.Combine(root, "water-fixture-id-" + peer + ".txt")) == id.ToString(CultureInfo.InvariantCulture),
                "WATER-FIXTURE matching cross-peer barrel identity " + peer);
        Vector2 center = barrel.specRigidbody.UnitCenter;
        Vector2 stand = new Vector2(barrel.specRigidbody.UnitBottomLeft.x - .65f, center.y);
        Vector2 fire = center + Vector2.right * 2f, control = center + Vector2.up * 3f;
        yield return WalkFullRunFixturePoint(room, data, role == "A" ? stand : center + Vector2.down * 2.5f);
        if (role == "A")
            yield return WalkFullRunInteraction(room, data, barrel, stand, "water-fixture-kick");
        yield return Barrier("water-fixture-ready");
        if (role == "A")
        {
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(oil);
            manager.AddGoopCircle(fire, .8f);
            manager.AddGoopCircle(control, .8f);
            manager.IgniteGoopCircle(fire, .8f);
            manager.IgniteGoopCircle(control, .8f);
        }
        yield return Wait("WATER-FIXTURE both native fires visible", delegate {
            return FullRunFixtureBurning(fire) && FullRunFixtureBurning(control);
        }, 10f);
        Check(!FullRunFixtureWater(fire, barrel.goopType) && !FullRunFixtureWater(control, barrel.goopType),
            "WATER-FIXTURE baseline has no water");
        CaptureProbeScreenshot(Path.Combine(output, "water-fixture-before.png"));
        yield return Barrier("water-fixture-burning");
        Vector2 initial = barrel.transform.position, previous = initial;
        int sprite = barrel.sprite.spriteId, positionChanges = 0;
        bool moved = false, animated = false, wet = false, targetOut = false, controlBurning = false, controlWet = false;
        float distance = 0f, until = Time.realtimeSinceStartup + 12f, stableSince = -1f;
        using (StreamWriter trace = new StreamWriter(Path.Combine(output, "water-fixture-motion.tsv"), false))
        {
            trace.WriteLine("time\tx\ty\tvx\tvy\tsprite\tbroken\twater\ttargetFire\tcontrolFire\tcontrolWater\tpositionChanges");
            // Hold the native interact action for one update; observe every subsequent frame, including initial motion.
            if (role == "A") fullRunBindings[fullRunActions.InteractAction].value = 1f;
            try
            {
                do
                {
                    yield return null;
                    StopFullRunCoopInput();
                    CheckFullRunCoopWorld(data, room, 1);
                    if (barrel != null)
                    {
                        distance = Math.Max(distance, Vector2.Distance(initial, barrel.transform.position));
                        // Replica poses move without client physics; require multiple observed positions, not velocity.
                        moved |= FullRunFixtureMotionObserved(previous, barrel.transform.position, ref positionChanges);
                        previous = barrel.transform.position;
                        animated |= barrel.sprite.spriteId != sprite;
                    }
                    wet = FullRunFixtureWater(fire, prefab.goopType);
                    targetOut = !FullRunFixtureBurning(fire);
                    controlBurning = FullRunFixtureBurning(control);
                    controlWet = FullRunFixtureWater(control, prefab.goopType);
                    trace.WriteLine(Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + (barrel == null ? "NA\tNA\tNA\tNA\tNA\tTrue" :
                        barrel.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + barrel.transform.position.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + barrel.specRigidbody.Velocity.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + barrel.specRigidbody.Velocity.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + barrel.sprite.spriteId + "\t" + barrel.GetComponent<MinorBreakable>().IsBroken)
                        + "\t" + wet + "\t" + !targetOut + "\t" + controlBurning + "\t" + controlWet + "\t" + positionChanges);
                    bool passed = FullRunWaterPassed(true, moved, animated, wet, targetOut, controlBurning, controlWet, distance);
                    if (!passed) stableSince = -1f;
                    else if (stableSince < 0f) stableSince = Time.realtimeSinceStartup;
                    else if (Time.realtimeSinceStartup - stableSince >= .3f) break;
                } while (Time.realtimeSinceStartup < until);
            }
            finally { StopFullRunCoopInput(); }
        }
        bool success = stableSince >= 0f && Time.realtimeSinceStartup - stableSince >= .3f
            && FullRunWaterPassed(true, moved, animated, wet, targetOut, controlBurning, controlWet, distance);
        File.WriteAllLines(evidence, new[] { header, role + "\t1\tA\t" + id + "\tTrue\t" + moved + "\t" + animated + "\t"
            + wet + "\t" + targetOut + "\t" + controlBurning + "\t" + controlWet + "\t"
            + distance.ToString("R", CultureInfo.InvariantCulture) + "\t" + (success ? "PASS" : "FAIL")
            + "\tcontrolled native barrel and host-authored oil fire; not hidden-passage coverage" });
        CaptureProbeScreenshot(Path.Combine(output, "water-fixture-after.png"));
        yield return Barrier("water-fixture-observed");
        Check(success, "WATER-FIXTURE native rolling, animation, water and extinguishing with burning dry control");
        // Leave objects and goop to native lifetimes; no cleanup mutation can create a passing observation.
    }
}
