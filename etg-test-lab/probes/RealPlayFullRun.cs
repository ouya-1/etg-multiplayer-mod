using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using InControl;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool fullRunMode;
    private bool FullRunMode { get { return fullRunMode; } }
    private string FullRunRouteName { get { return Arg("-etgm-real-route") ?? "Mainline"; } }
    private sealed class FullRunStage
    {
        internal int world, chapter;
        internal string scene, departure;
        internal FullRunStage(int world, int chapter, string scene, string departure)
        { this.world = world; this.chapter = chapter; this.scene = scene; this.departure = departure; }
    }
    private static FullRunStage[] FullRunStages(string route)
    {
        if (route != "Mainline" && route != "Abbey" && route != "BossRush")
            throw new ArgumentException("Unknown FullRun route", "route");
        bool abbey = route == "Abbey";
        List<FullRunStage> stages = new List<FullRunStage>();
        stages.Add(new FullRunStage(1, 1, "tt_castle", abbey ? "sewer" : "elevator"));
        if (abbey) stages.Add(new FullRunStage(2, 1, "tt_sewer", "elevator"));
        stages.Add(new FullRunStage(stages.Count + 1, 2, "tt5", abbey ? "abbey" : "elevator"));
        if (abbey) stages.Add(new FullRunStage(4, 2, "tt_cathedral", "elevator"));
        stages.Add(new FullRunStage(stages.Count + 1, 3, "tt_mines", "elevator"));
        stages.Add(new FullRunStage(stages.Count + 1, 4, "tt_catacombs", "elevator"));
        stages.Add(new FullRunStage(stages.Count + 1, 5, "tt_forge",
            route == "BossRush" ? "bossrush-victory" : "ending"));
        return stages.ToArray();
    }
    private static bool FullRunBossObserved(bool newlyObserved, bool previouslyCleared, bool encounteredEnemy)
    {
        return newlyObserved || (previouslyCleared && !encounteredEnemy);
    }
    private readonly HashSet<RoomHandler> fullRunClearedBossRooms = new HashSet<RoomHandler>();
    private FullRunStage fullRunStage;
    private readonly Dictionary<int, string> fullRunStageStatus = new Dictionary<int, string>();
    private void WriteFullRunStages()
    {
        List<string> rows = new List<string> { "role\tworld\tchapter\tscene\tdeparture\tstatus" };
        foreach (FullRunStage stage in FullRunStages(FullRunRouteName))
        {
            string status;
            if (!fullRunStageStatus.TryGetValue(stage.world, out status)) status = "UNCOVERED";
            rows.Add(role + "\t" + stage.world + "\t" + stage.chapter + "\t" + stage.scene
                + "\t" + stage.departure + "\t" + status);
        }
        File.WriteAllLines(Path.Combine(output, "route-stages.tsv"), rows.ToArray());
    }
    private bool FinishFullRunStages()
    {
        bool complete = true;
        foreach (FullRunStage stage in FullRunStages(FullRunRouteName))
        {
            string status;
            if (!fullRunStageStatus.TryGetValue(stage.world, out status)) status = "UNCOVERED";
            if (status == "PENDING") fullRunStageStatus[stage.world] = status = "FAIL";
            complete &= status == "PASS";
        }
        WriteFullRunStages();
        return complete;
    }
    private sealed class FullRunPedestalEvidence
    {
        internal int world, netId, item;
        internal byte variant;
        internal Guid owner;
        internal bool shared;
        internal Vector2 position;
        internal string status = "PENDING", detail = "awaiting native reward";
    }
    private readonly List<FullRunPedestalEvidence> fullRunPedestalEvidence = new List<FullRunPedestalEvidence>();
    private readonly Dictionary<object, object> fullRunObservedReceipts = new Dictionary<object, object>();
    private readonly Dictionary<int, object> fullRunObservedOutcomes = new Dictionary<int, object>();
    private bool fullRunObservePedestalClaims;
    private void ClearFullRunPedestalObservation()
    {
        fullRunObservePedestalClaims = false;
        fullRunObservedReceipts.Clear();
        fullRunObservedOutcomes.Clear();
    }
    private static void FullRunPedestalEquipmentPostfix(EtgMultiplayerPlugin __instance, object __0, bool __result)
    {
        RealPlayProbe probe = instance;
        if (!__result || probe == null || !probe.fullRunObservePedestalClaims || !ReferenceEquals(probe.mod, __instance)) return;
        object receipt = probe.Field<IDictionary>("pickupAcquisitions")[__0];
        if (receipt != null) probe.fullRunObservedReceipts[__0] = receipt;
    }
    private static void FullRunPedestalHostPostfix(EtgMultiplayerPlugin __instance, object __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.fullRunObservePedestalClaims || !ReferenceEquals(probe.mod, __instance)) return;
        int id = Member<int>(__0, "netId");
        object outcome = probe.Field<IDictionary>("pickupOutcomes")[id];
        if (outcome != null) probe.fullRunObservedOutcomes[id] = outcome;
    }
    private static void FullRunPedestalClientPostfix(EtgMultiplayerPlugin __instance, int __0, object __1)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.fullRunObservePedestalClaims || !ReferenceEquals(probe.mod, __instance)) return;
        if (probe.Field<HashSet<int>>("completedPickupGrants").Contains(__0))
            probe.fullRunObservedOutcomes[__0] = __1;
    }
    private static FullRunPedestalEvidence ReadFullRunPedestal(string line, int world)
    {
        string[] fields = line.Split('\t');
        if (fields.Length != 7) throw new InvalidDataException("Pedestal manifest columns");
        FullRunPedestalEvidence row = new FullRunPedestalEvidence { world = world,
            netId = int.Parse(fields[0], CultureInfo.InvariantCulture),
            item = int.Parse(fields[1], CultureInfo.InvariantCulture),
            variant = byte.Parse(fields[2], CultureInfo.InvariantCulture), owner = new Guid(fields[3]),
            position = new Vector2(float.Parse(fields[4], CultureInfo.InvariantCulture),
                float.Parse(fields[5], CultureInfo.InvariantCulture)) };
        if (row.netId <= 0 || row.item < 0 || row.variant == 0 || row.owner == Guid.Empty
            || fields[6] != world.ToString(CultureInfo.InvariantCulture)
            || float.IsNaN(row.position.x) || float.IsInfinity(row.position.x)
            || float.IsNaN(row.position.y) || float.IsInfinity(row.position.y))
            throw new InvalidDataException("Pedestal manifest identity");
        return row;
    }
    private void WriteFullRunPedestals()
    {
        List<string> lines = new List<string> { "role\tworld\tnet\titem\tvariant\towner\tstatus\tdetail" };
        foreach (FullRunPedestalEvidence row in fullRunPedestalEvidence)
            lines.Add(role + "\t" + row.world + "\t" + row.netId + "\t" + row.item + "\t" + row.variant
                + "\t" + row.owner.ToString("D") + "\t" + row.status + "\t" + FullRunEvidenceCell(row.detail));
        File.WriteAllLines(Path.Combine(output, "pedestal-route.tsv"), lines.ToArray());
    }
    private bool FinishFullRunPedestals(out bool complete)
    {
        complete = true;
        bool failed = false;
        HashSet<int> worlds = new HashSet<int>();
        HashSet<string> ids = new HashSet<string>();
        int expected = FullRunStages(FullRunRouteName).Length;
        foreach (FullRunPedestalEvidence row in fullRunPedestalEvidence)
        {
            worlds.Add(row.world);
            if (row.status == "PENDING")
            { row.status = "FAIL"; row.detail = "run ended before native pedestal evidence completed"; }
            if (row.world < 1 || row.world > expected || (row.netId > 0 && !ids.Add(row.world + ":" + row.netId))
                || (row.status == "PASS" && (row.netId <= 0 || row.item < 0 || row.variant == 0 || row.owner == Guid.Empty)))
            { row.status = "FAIL"; row.detail = "duplicate or out-of-route pedestal evidence"; }
            complete &= row.status == "PASS" && row.netId > 0;
            failed |= row.status != "PASS" && row.status != "UNCOVERED";
        }
        for (int world = 1; world <= expected; world++)
            if (!worlds.Contains(world))
            {
                complete = false;
                fullRunPedestalEvidence.Add(new FullRunPedestalEvidence { world = world,
                    status = "UNCOVERED", detail = "boss reward stage not reached" });
            }
        WriteFullRunPedestals();
        return !failed;
    }
    private object FullRunPedestalEntry(FullRunPedestalEvidence row)
    {
        object entry = Field<IDictionary>("netPickupsById")[row.netId];
        if (entry == null || Member<int>(entry, "pickupObjectId") != row.item
            || Member<byte>(entry, "pedestalVariant") != row.variant
            || Member<Guid>(entry, "owner") != (row.shared ? Guid.Empty : row.owner) || Member<bool>(entry, "claimed")
            || Vector2.Distance(Member<Vector2>(entry, "position"), row.position) > .0625f) return null;
        return entry;
    }
    private static bool FullRunPedestalDisplay(RewardPedestal view, int item, RoomHandler room)
    {
        if (view == null || view.pickedUp || view.contents == null || view.contents.sprite == null || view.contents.PickupObjectId != item
            || !view.gameObject.activeInHierarchy || view.GetAbsoluteParentRoom() != room
            || view.renderer == null || !view.renderer.enabled || view.sprite == null
            || view.specRigidbody == null || !view.specRigidbody.enabled) return false;
        tk2dBaseSprite display = Member<tk2dBaseSprite>(view, "m_itemDisplaySprite");
        return display != null && display.gameObject.activeInHierarchy && display.renderer != null
            && display.renderer.enabled && display.Collection == view.contents.sprite.Collection
            && display.spriteId == view.contents.sprite.spriteId;
    }
    private static bool FullRunPedestalRetired(RewardPedestal view, RoomHandler room)
    {
        return view != null && view.gameObject.activeInHierarchy && view.pickedUp
            && Member<tk2dBaseSprite>(view, "m_itemDisplaySprite") == null
            && !room.IsRegistered(view) && !RoomHandler.unassignedInteractableObjects.Contains(view);
    }
    private object FullRunPedestalOutcome(int netId)
    {
        object outcome = Field<IDictionary>("pickupOutcomes")[netId];
        if (outcome == null) fullRunObservedOutcomes.TryGetValue(netId, out outcome);
        return outcome;
    }
    private bool FullRunPedestalReceipt(FullRunPedestalEvidence row, out object receipt)
    {
        receipt = null;
        object outcome = FullRunPedestalOutcome(row.netId);
        if (outcome == null || Member<Guid>(outcome, "winner") != row.owner
            || Member<byte>(outcome, "slot") != (role == "A" ? 0 : Field<byte>("mySlot"))) return false;
        object state = Member<object>(outcome, "state");
        receipt = Field<IDictionary>("pickupAcquisitions")[state];
        if (receipt == null) fullRunObservedReceipts.TryGetValue(state, out receipt);
        if (receipt == null || !Member<bool>(receipt, "completed") || !Member<bool>(receipt, "consumed")
            || Member<bool>(receipt, "busy") || Member<PlayerController>(receipt, "player") != combatPlayer
            || !ReferenceEquals(Member<object>(receipt, "dungeon"), GameManager.Instance.Dungeon)
            || Member<int>(receipt, "floor") != row.world) return false;
        PickupObject acquired = Member<PickupObject>(receipt, "acquired");
        if (ReferenceEquals(acquired, null))
            return !Member<bool>(receipt, "inserted") && !Member<bool>(receipt, "random")
                && Member<byte>(Member<object>(receipt, "state"), "kind") == 3;
        if (acquired == null) return false;
        Gun gun = acquired as Gun;
        if (gun != null) return combatPlayer.inventory.AllGuns.Contains(gun);
        PlayerItem active = acquired as PlayerItem;
        if (active != null) return combatPlayer.activeItems.Contains(active);
        PassiveItem passive = acquired as PassiveItem;
        return passive != null && combatPlayer.passiveItems.Contains(passive);
    }
    private HashSet<int> FullRunInventoryInstances()
    {
        HashSet<int> result = new HashSet<int>();
        foreach (Gun item in combatPlayer.inventory.AllGuns) if (item != null) result.Add(item.GetInstanceID());
        foreach (PlayerItem item in combatPlayer.activeItems) if (item != null) result.Add(item.GetInstanceID());
        foreach (PassiveItem item in combatPlayer.passiveItems) if (item != null) result.Add(item.GetInstanceID());
        return result;
    }
    private static bool FullRunPedestalInventoryDelta(HashSet<int> before, HashSet<int> after,
        bool inserted, PickupObject acquired)
    {
        HashSet<int> added = new HashSet<int>(after);
        added.ExceptWith(before);
        return inserted ? acquired != null && added.Count == 1 && added.Contains(acquired.GetInstanceID())
            : added.Count == 0;
    }
    private void CheckFullRunPedestalWorld(DungeonData data, RoomHandler room, int world)
    {
        GameManager gm = GameManager.Instance;
        Check(gm != null && gm.Dungeon != null && ReferenceEquals(gm.Dungeon.data, data) && !gm.IsLoadingLevel
            && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == world
            && !Field<bool>("localDowned") && combatPlayer != null && combatPlayer.healthHaver != null
            && !combatPlayer.healthHaver.IsDead && !combatPlayer.IsGhost
            && combatPlayer.CurrentRoom == room && FullRunPositionInRoom(combatPlayer, data, room),
            "FULLRUN pedestal observation remains in the same living native room and world");
    }
    private List<string> FullRunPedestalManifest(RoomHandler room, int world)
    {
        List<string> lines = new List<string>();
        foreach (DictionaryEntry pair in Field<IDictionary>("netPickupsById"))
        {
            object entry = pair.Value;
            byte variant = Member<byte>(entry, "pedestalVariant");
            Vector2 position = Member<Vector2>(entry, "position");
            if (variant == 0 || Member<bool>(entry, "claimed") || position.GetAbsoluteRoom() != room) continue;
            lines.Add(pair.Key + "\t" + Member<int>(entry, "pickupObjectId") + "\t" + variant
                + "\t" + Member<Guid>(entry, "owner").ToString("D")
                + "\t" + position.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + position.y.ToString("R", CultureInfo.InvariantCulture) + "\t" + world);
        }
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }
    private IEnumerator RunFullRunPedestals(RoomHandler room, int world)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        Guid owner = Field<Guid>("participantId");
        string scope = world.ToString(CultureInfo.InvariantCulture)
            + (FullRunBossRush ? "-r" + data.rooms.IndexOf(room) : "");
        string manifest = Path.Combine(root, "pedestals-f" + scope + ".tsv");
        FullRunPedestalEvidence stage = new FullRunPedestalEvidence { world = world, owner = owner };
        fullRunPedestalEvidence.Add(stage);
        WriteFullRunPedestals();
        CombatTrigger(false);
        combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
        if (role == "A")
        {
            float until = Time.realtimeSinceStartup + 20f, stableAt = Time.realtimeSinceStartup;
            string previous = "";
            List<string> lines = new List<string>();
            while (Time.realtimeSinceStartup < until)
            {
                CheckFullRunPedestalWorld(data, room, world);
                lines = FullRunPedestalManifest(room, world);
                string current = string.Join("\n", lines.ToArray());
                if (current != previous) { previous = current; stableAt = Time.realtimeSinceStartup; }
                if (lines.Count > 0 && Time.realtimeSinceStartup - stableAt >= 3f) break;
                yield return null;
            }
            File.WriteAllLines(manifest, lines.ToArray());
        }
        yield return Barrier("pedestal-definitions-f" + scope);
        List<FullRunPedestalEvidence> mine = new List<FullRunPedestalEvidence>();
        HashSet<int> manifestIds = new HashSet<int>();
        foreach (string line in File.ReadAllLines(manifest))
        {
            FullRunPedestalEvidence row = ReadFullRunPedestal(line, world);
            Check(manifestIds.Add(row.netId), "FULLRUN unique authority pedestal id");
            if (row.owner == owner) mine.Add(row);
        }
        if (manifestIds.Count == 0)
        {
            foreach (RewardPedestal native in UnityEngine.Object.FindObjectsOfType<RewardPedestal>())
                Check(native.GetAbsoluteParentRoom() != room || native.pickedUp,
                    "FULLRUN native pedestal cannot lack an authoritative reward definition");
            stage.status = "UNCOVERED"; stage.detail = "no naturally generated pedestal in this boss reward window";
            WriteFullRunPedestals();
            yield return Barrier("pedestal-complete-f" + scope);
            yield break;
        }
        Check(mine.Count > 0, "FULLRUN authority reward manifest includes this participant");
        fullRunPedestalEvidence.Remove(stage);
        fullRunPedestalEvidence.AddRange(mine);
        WriteFullRunPedestals();
        fullRunObservePedestalClaims = true;
        try
        {
            foreach (FullRunPedestalEvidence row in mine)
                yield return AcquireFullRunPedestal(room, data, world, row);
        }
        finally { ClearFullRunPedestalObservation(); }
        yield return Barrier("pedestal-complete-f" + scope);
    }
    private string FullRunInteractionIdentity(IPlayerInteractable target, RoomHandler room)
    {
        if (target == null) return "none";
        Component component = target as Component;
        string identity = target.GetType().Name;
        if (component != null)
            identity += "#" + component.GetInstanceID() + ":" + component.name
                + " position=" + component.transform.position.ToString("F4");
        RewardPedestal pedestal = target as RewardPedestal;
        if (pedestal != null)
        {
            object entry = Field<IDictionary>("pedestalPickups")[pedestal];
            identity += " net=" + (entry == null ? "untracked" : Member<int>(entry, "netId").ToString())
                + " pickedUp=" + pedestal.pickedUp
                + " item=" + (pedestal.contents == null ? -1 : pedestal.contents.PickupObjectId);
        }
        return identity + " roomRegistered=" + room.IsRegistered(target)
            + " unassigned=" + RoomHandler.unassignedInteractableObjects.Contains(target);
    }
    private void ObserveFullRunPedestalCandidates(RoomHandler room, RewardPedestal view, int net, List<Vector2> candidates)
    {
        Log("FULLRUN pedestal selection target net=" + net + " " + FullRunInteractionIdentity(view, room));
        List<IPlayerInteractable> objects = new List<IPlayerInteractable>(room.GetRoomInteractables());
        objects.AddRange(RoomHandler.unassignedInteractableObjects);
        foreach (Vector2 point in candidates)
        {
            IPlayerInteractable nearest = room.GetNearestInteractable(point, 1f, combatPlayer);
            Log("FULLRUN pedestal selection point=" + point.ToString("F4")
                + " distance=" + view.GetDistanceToPoint(point).ToString("R", CultureInfo.InvariantCulture)
                + " override=" + view.GetOverrideMaxDistance().ToString("R", CultureInfo.InvariantCulture)
                + " selectedTarget=" + ReferenceEquals(nearest, view)
                + " nearest=" + FullRunInteractionIdentity(nearest, room));
            HashSet<IPlayerInteractable> seen = new HashSet<IPlayerInteractable>();
            int nearby = 0;
            foreach (IPlayerInteractable other in objects)
            {
                if (other == null || !seen.Add(other) || !(other as Component)) continue;
                float distance = other.GetDistanceToPoint(point);
                if (!(distance >= 0f && distance < 2f)) continue;
                if (++nearby <= 16)
                    Log("FULLRUN pedestal competitor distance=" + distance.ToString("R", CultureInfo.InvariantCulture)
                        + " override=" + other.GetOverrideMaxDistance().ToString("R", CultureInfo.InvariantCulture)
                        + " " + FullRunInteractionIdentity(other, room));
            }
            Log("FULLRUN pedestal competitors count=" + nearby + " omitted=" + Math.Max(0, nearby - 16));
        }
    }
    private static List<Vector2> FullRunPedestalStandpoints(Vector2 min, Vector2 max)
    {
        List<Vector2> points = new List<Vector2>();
        if (float.IsNaN(min.x) || float.IsNaN(min.y) || float.IsNaN(max.x) || float.IsNaN(max.y)
            || float.IsInfinity(min.x) || float.IsInfinity(min.y)
            || float.IsInfinity(max.x) || float.IsInfinity(max.y)
            || !(max.x > min.x && max.y > min.y) || max.x - min.x > 8f || max.y - min.y > 8f)
            return points;
        points.Add(new Vector2((min.x + max.x) * .5f, min.y - .65f));
        points.Add(new Vector2(min.x - .65f, (min.y + max.y) * .5f));
        points.Add(new Vector2(max.x + .65f, (min.y + max.y) * .5f));
        HashSet<Vector2> seen = new HashSet<Vector2>(points);
        // Nearby loot can win all three legacy points. Native selection still decides each alternative.
        foreach (float gap in new float[] { .35f, .5f, .65f, .8f })
            for (int step = 0; step <= 4; step++)
            {
                float x = min.x + (max.x - min.x) * step / 4f;
                float y = min.y + (max.y - min.y) * step / 4f;
                foreach (Vector2 point in new Vector2[] {
                    new Vector2(x, min.y - gap), new Vector2(min.x - gap, y),
                    new Vector2(max.x + gap, y), new Vector2(x, max.y + gap) })
                    if (seen.Add(point)) points.Add(point);
            }
        return points;
    }
    private IEnumerator SettleFullRunPedestal(RoomHandler room, DungeonData data, int world,
        FullRunPedestalEvidence row, RewardPedestal view, List<Vector2> candidates, float deadline)
    {
        Vector2 anchor = Vector2.zero;
        float stableSince = -1f;
        try
        {
            while (Time.realtimeSinceStartup < deadline)
            {
                CheckFullRunPedestalWorld(data, room, world);
                object entry = FullRunPedestalEntry(row);
                Check(entry != null && Member<RewardPedestal>(entry, "pedestal") == view
                    && FullRunPedestalDisplay(view, row.item, room),
                    "FULLRUN settling pedestal retains native identity net=" + row.netId);
                StopFullRunCoopInput();
                Vector2 position = combatPlayer.CenterPosition;
                Check(!float.IsNaN(position.x) && !float.IsNaN(position.y)
                    && !float.IsInfinity(position.x) && !float.IsInfinity(position.y),
                    "FULLRUN settling pedestal position is finite net=" + row.netId);
                if (!FullRunInteractionReady(combatPlayer, data, room, view))
                {
                    stableSince = -1f;
                    yield return ReselectFullRunInteractionGoal(room, data, view, candidates, deadline, false);
                    yield return WalkFullRunInteraction(room, data, view, fullRunWalkGoal,
                        "pedestal settle net=" + row.netId, candidates, deadline, false);
                    yield return null;
                    continue;
                }
                // Native selection can become ready while the last movement is still settling.
                if (stableSince < 0f || Vector2.Distance(position, anchor) > .05f)
                { stableSince = Time.realtimeSinceStartup; anchor = position; }
                if (Time.realtimeSinceStartup - stableSince >= .5f)
                {
                    Log("FULLRUN pedestal settled net=" + row.netId + " here=" + position
                        + " stableSeconds=" + (Time.realtimeSinceStartup - stableSince)
                        + " drift=" + Vector2.Distance(position, anchor)
                        + " distance=" + view.GetDistanceToPoint(position));
                    yield break;
                }
                yield return null;
            }
            throw new TimeoutException("FULLRUN pedestal did not settle net=" + row.netId);
        }
        finally { StopFullRunCoopInput(); }
    }
    private IEnumerator AcquireFullRunPedestal(RoomHandler room, DungeonData data, int world, FullRunPedestalEvidence row)
    {
            RewardPedestal view = null;
            yield return Wait("FULLRUN pedestal definition and display net=" + row.netId, delegate {
                CheckFullRunPedestalWorld(data, room, world);
                object entry = FullRunPedestalEntry(row);
                view = entry == null ? null : Member<RewardPedestal>(entry, "pedestal");
                return FullRunPedestalDisplay(view, row.item, room);
            }, 20f);
            row.detail = "definition and native display observed";
            WriteFullRunPedestals();
            float retainUntil = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < retainUntil)
            {
                CheckFullRunPedestalWorld(data, room, world);
                Check(FullRunPedestalEntry(row) != null && FullRunPedestalDisplay(view, row.item, room),
                    "FULLRUN unclaimed pedestal remains present net=" + row.netId);
                yield return null;
            }
            // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
            yield return WaitForPhotoFrame("pedestal-f" + world + "-net" + row.netId + "-before");
            CaptureProbeScreenshot(Path.Combine(output, "pedestal-f" + world + "-net" + row.netId + "-before.png"));
            Bounds bounds = view.sprite.GetBounds();
            Vector2 min = (Vector2)bounds.min + (Vector2)view.transform.position;
            Vector2 max = (Vector2)bounds.max + (Vector2)view.transform.position;
            List<Vector2> candidates = FullRunPedestalStandpoints(min, max);
            ObserveFullRunPedestalCandidates(room, view, row.netId,
                candidates.GetRange(0, Math.Min(3, candidates.Count)));
            int sampled = candidates.Count;
            candidates.RemoveAll(delegate(Vector2 p) {
                return !FullRunNearestInteraction(room, view, combatPlayer, p);
            });
            Log("FULLRUN pedestal interaction candidates net=" + row.netId + " count=" + candidates.Count
                + " sampled=" + sampled);
            Check(candidates.Count > 0, "FULLRUN native pedestal interaction candidates net=" + row.netId);
            float walkDeadline = Time.realtimeSinceStartup + 45f;
            yield return ReselectFullRunInteractionGoal(room, data, view, candidates, walkDeadline, false);
            yield return WalkFullRunInteraction(room, data, view, fullRunWalkGoal, "pedestal net=" + row.netId, candidates, walkDeadline, false);
            yield return SettleFullRunPedestal(room, data, world, row, view, candidates, walkDeadline);
            HashSet<int> before = FullRunInventoryInstances();
            yield return PressFullRunInteract(data, room, view);
            object receipt = null;
            yield return Wait("FULLRUN authoritative pedestal acquisition net=" + row.netId,
                delegate { CheckFullRunPedestalWorld(data, room, world); return FullRunPedestalReceipt(row, out receipt); }, 20f);
            PickupObject acquired = Member<PickupObject>(receipt, "acquired");
            HashSet<int> after = FullRunInventoryInstances();
            Check(FullRunPedestalInventoryDelta(before, after, Member<bool>(receipt, "inserted"), acquired),
                "FULLRUN native inventory delta agrees with exactly one acquisition receipt");
            float settledUntil = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < settledUntil)
            {
                CheckFullRunPedestalWorld(data, room, world);
                object current;
                Check(FullRunPedestalReceipt(row, out current) && ReferenceEquals(current, receipt)
                    && after.SetEquals(FullRunInventoryInstances())
                    && FullRunPedestalRetired(view, room) && FullRunPedestalEntry(row) == null,
                    "FULLRUN claimed pedestal retires display without a repeated grant");
                yield return null;
            }
            // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
            yield return WaitForPhotoFrame("pedestal-f" + world + "-net" + row.netId + "-after");
            CaptureProbeScreenshot(Path.Combine(output, "pedestal-f" + world + "-net" + row.netId + "-after.png"));
            row.status = "PASS"; row.detail = "native display, retention, input claim, acquisition receipt, retired display; 3s stable inventory";
            WriteFullRunPedestals();
    }
    private bool fullRunVictory, fullRunNativeVictory, fullRunEndingEntered, fullRunGunVerified;
    private int fullRunEnhancements, fullRunGunId;
    private Gun fullRunBarrelCombatGun;
    private float fullRunControlLogAt, fullRunAimLogAt;
    private Vector2 fullRunRollPrePosition, fullRunRollPreviousPost;
    private int fullRunRollPhysicsRows;
    private readonly HashSet<RoomHandler> fullRunIntroRooms = new HashSet<RoomHandler>();
    private readonly Dictionary<RoomHandler, HashSet<int>> fullRunBossSnapshots =
        new Dictionary<RoomHandler, HashSet<int>>();
    private sealed class FullRunObstacle
    {
        internal SpeculativeRigidbody body;
        internal PixelCollider collider;
        internal Vector2 playerMin, playerMax;
    }
    private readonly Dictionary<PixelCollider, FullRunObstacle> fullRunObstacles =
        new Dictionary<PixelCollider, FullRunObstacle>();
    private sealed class FullRunEndingHazard
    {
        internal bool radial;
        internal Vector2 center, min, max;
        internal float radius;
    }
    private readonly List<FullRunEndingHazard> fullRunEndingHazards = new List<FullRunEndingHazard>();
    private Vector2 fullRunWalkGoal;
    private RoomHandler fullRunGoalRoom;
    private bool[,] fullRunGoalReachable;
    private bool fullRunArrivalChecked;
    private int[,] fullRunRegions;
    private readonly List<FullRunRollEdge> fullRunRollEdges = new List<FullRunRollEdge>();
    private sealed class FullRunRollEdge
    {
        internal Vector2 from, to, direction;
        internal int fromRegion, toRegion;
    }
    private GungeonActions fullRunActions;
    private int fullRunBindingGeneration;
    private readonly Dictionary<PlayerAction, List<BindingSource>> fullRunOriginal =
        new Dictionary<PlayerAction, List<BindingSource>>();
    private readonly Dictionary<PlayerAction, ResponseBinding> fullRunBindings =
        new Dictionary<PlayerAction, ResponseBinding>();
    private readonly Dictionary<RoomHandler, List<Vector2>> fullRunFloorCells =
        new Dictionary<RoomHandler, List<Vector2>>();

    private readonly string[] fullRunFireplaceCases = { "barrel-motion", "fire-extinguished", "switch", "secret-passage" };
    private readonly Dictionary<string, string> fullRunFireplaceStatus = new Dictionary<string, string>();
    private readonly Dictionary<string, string> fullRunFireplaceDetail = new Dictionary<string, string>();
    private int fullRunBranchSteps;

    private IEnumerator WalkFullRunBranch(RoomHandler target, int floor, bool secrets)
    {
        foreach (RoomHandler room in CombatRoute(combatPlayer.CurrentRoom, target, secrets))
            yield return WalkCombatRoom(room, floor, ++fullRunBranchSteps);
    }
    private IEnumerator CollectFullRunCrest(int floor)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        CathedralCrestItem crest = null;
        foreach (CathedralCrestItem candidate in UnityEngine.Object.FindObjectsOfType<CathedralCrestItem>())
            if (candidate.gameObject.activeInHierarchy && candidate.Owner == null)
            { Check(crest == null, "FULLRUN unique naturally spawned crest"); crest = candidate; }
        Check(crest != null, "FULLRUN naturally spawned crest available; no fixture item");
        RoomHandler room = data.GetAbsoluteRoomFromPosition(((Vector2)crest.transform.position).ToIntVector2(VectorConversions.Floor));
        Check(room != null, "FULLRUN crest has a native room");
        yield return WalkFullRunBranch(room, floor, false);
        if (role == "A")
        {
            yield return WalkFullRunInteraction(room, data, crest, crest.sprite.WorldCenter, "crest");
            yield return PressFullRunInteract(data, room, crest);
            yield return Wait("FULLRUN native crest pickup", delegate { return combatPlayer.healthHaver.HasCrest; }, 10f);
        }
        yield return Barrier("crest-picked-up");
    }
    private SecretFloorInteractableController FindFullRunSewerEntrance(DungeonData data)
    {
        Check(data != null && GameManager.Instance.Dungeon.data == data,
            "FULLRUN sewer lookup remains in current world");
        SecretFloorInteractableController found = null;
        foreach (RoomHandler room in data.rooms)
        {
            if (room == null || room.hierarchyParent == null) continue;
            foreach (SecretFloorInteractableController candidate in
                room.hierarchyParent.GetComponentsInChildren<SecretFloorInteractableController>(true))
            {
                if (candidate == null) continue;
                Log("FULLRUN SEWER candidate native=" + candidate.GetInstanceID() + " room=" + room.GetRoomName()
                    + " target=" + candidate.targetLevelName + " activeSelf=" + candidate.gameObject.activeSelf
                    + " activeHierarchy=" + candidate.gameObject.activeInHierarchy
                    + " pit=" + candidate.IsResourcefulRatPit + " rat=" + candidate.GoesToRatFloor
                    + " locks=" + (candidate.WorldLocks == null ? -1 : candidate.WorldLocks.Count));
                if (candidate.targetLevelName != "tt_sewer") continue;
                Check(data.GetAbsoluteRoomFromPosition(((Vector2)candidate.transform.position)
                    .ToIntVector2(VectorConversions.Floor)) == room, "FULLRUN sewer belongs to scanned native room");
                Check(found == null || found == candidate, "FULLRUN unique native sewer entrance");
                found = candidate;
            }
        }
        Check(found != null, "FULLRUN native sewer entrance exists");
        return found;
    }
    private static bool FullRunSewerPitReady(DungeonData data, RoomHandler room,
        SecretFloorInteractableController entrance)
    {
        if (data == null || GameManager.Instance.Dungeon.data != data || room == null || entrance == null
            || !entrance.gameObject.activeInHierarchy || !entrance.IsResourcefulRatPit || entrance.GoesToRatFloor
            || entrance.targetLevelName != "tt_sewer" || entrance.WorldLocks == null || entrance.WorldLocks.Count == 0
            || entrance.placeableWidth <= 0 || entrance.placeableHeight <= 0) return false;
        foreach (InteractableLock worldLock in entrance.WorldLocks)
            if (worldLock == null || worldLock.IsLocked || worldLock.spriteAnimator == null
                || worldLock.spriteAnimator.IsPlaying(worldLock.spriteAnimator.CurrentClip)) return false;
        IntVector2 origin = ((Vector2)entrance.transform.position).ToIntVector2(VectorConversions.Floor);
        for (int x = origin.x; x < origin.x + entrance.placeableWidth; x++)
            for (int y = origin.y; y < origin.y + entrance.placeableHeight; y++)
                if (!data.CheckInBoundsAndValid(x, y) || data[x, y].type != CellType.PIT
                    || data[x, y].fallingPrevented
                    || data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room) return false;
        return true;
    }
    private IEnumerator WalkFullRunSewerPit(DungeonData data, RoomHandler room,
        SecretFloorInteractableController entrance)
    {
        PlayerController player = combatPlayer;
        float until = Time.realtimeSinceStartup + 40f;
        bool atEdge = false, observedFall = false;
        try
        {
            Check(FullRunSewerPitReady(data, room, entrance), "FULLRUN sewer pit starts natively unlocked");
            Vector2 origin = ((Vector2)entrance.transform.position).ToIntVector2(VectorConversions.Floor).ToVector2();
            Vector2 center = origin + new Vector2(entrance.placeableWidth, entrance.placeableHeight) * .5f;
            Vector2 approach = FullRunRoomGoal(room, center);
            while (!GameManager.Instance.IsLoadingLevel)
            {
                ReleaseFullRunSewerInput(player);
                Check(GameManager.Instance.Dungeon.data == data && combatPlayer == player
                    && player != null && !player.healthHaver.IsDead,
                    "FULLRUN sewer walk world/player changed");
                if (Time.realtimeSinceStartup > until) throw new TimeoutException("FULLRUN native sewer pit walk");
                Check(FullRunSewerPitReady(data, room, entrance), "FULLRUN sewer pit remains natively unlocked");
                if (combatPlayer.IsFalling)
                {
                    // Native Fall caches the destination and clears the public trigger field.
                    string destination = Member<string>(combatPlayer, "m_cachedLevelToLoadOnPitfall");
                    Check(destination == entrance.targetLevelName,
                        "FULLRUN native sewer trigger assigned pitfall destination");
                    if (!observedFall) Log("FULLRUN SEWER native fall target=" + destination
                        + " triggerTarget=" + combatPlayer.LevelToLoadOnPitfall
                        + " body=" + combatPlayer.specRigidbody.UnitCenter);
                    observedFall = true;
                }
                else if (observedFall || combatPlayer.IsInputOverridden || combatPlayer.IsDodgeRolling
                    || combatPlayer.CurrentInputState != PlayerInputState.AllInput)
                {
                    // Native fall and input locks retain control after the fixture releases its commands.
                }
                else
                {
                    Check(!combatPlayer.IsFlying && FullRunPositionInRoom(combatPlayer, data, room),
                        "FULLRUN sewer approach remains grounded in native room");
                    CombatTrigger(false);
                    Vector2 here = combatPlayer.CenterPosition;
                    if (!atEdge && Vector2.Distance(here, approach) > .3f) CombatMoveTo(approach, .2f);
                    else
                    {
                        // Only the final short segment intentionally enters this unlocked native pit.
                        for (int i = 0; i <= 16; i++)
                        {
                            IntVector2 cell = Vector2.Lerp(here, center, i / 16f).ToIntVector2(VectorConversions.Floor);
                            bool ownPit = cell.x >= origin.x && cell.x < origin.x + entrance.placeableWidth
                                && cell.y >= origin.y && cell.y < origin.y + entrance.placeableHeight;
                            Check(Vector2.Distance(here, center) <= 2.5f && data.CheckInBoundsAndValid(cell)
                                && data.GetAbsoluteRoomFromPosition(cell) == room
                                && (ownPit || FullRunWalkable(data, cell.x, cell.y)),
                                "FULLRUN sewer final walk stays on floor or its native pit");
                        }
                        atEdge = true;
                        combatPlayer.usingForcedInput = true;
                        combatPlayer.forcedInput = (center - here).normalized;
                    }
                }
                yield return null;
            }
            Check(observedFall, "FULLRUN native sewer fall precedes level loading");
        }
        finally { ReleaseFullRunSewerInput(player); }
    }
    private void ReleaseFullRunSewerInput(PlayerController player)
    {
        if (player == null) return;
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        player.forceFire = player.forceFireDown = player.forceFireUp = false;
        player.forceAimPoint = null;
        combatHolding = false;
    }
    private IEnumerator DepartFullRunSewer(RoomHandler boss, int floor, int step)
    {
        bool fireplaceComplete;
        Check(FinishFullRunFireplace(out fireplaceComplete) && fireplaceComplete,
            "FULLRUN Abbey route requires actual fireplace passage");
        DungeonData data = GameManager.Instance.Dungeon.data;
        SecretFloorInteractableController entrance = FindFullRunSewerEntrance(data);
        RoomHandler room = data.GetAbsoluteRoomFromPosition(((Vector2)entrance.transform.position).ToIntVector2(VectorConversions.Floor));
        Check(room != null && room.secretRoomManager != null && room.secretRoomManager.IsOpen,
            "FULLRUN sewer room revealed by native fireplace");
        yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, room, true), floor, step);
        Check(entrance.gameObject.activeInHierarchy && entrance.IsResourcefulRatPit && !entrance.GoesToRatFloor,
            "FULLRUN native sewer pit active after walking into room");
        for (int i = 0; i < entrance.WorldLocks.Count; i++)
        {
            InteractableLock target = entrance.WorldLocks[i];
            Check(target != null, "FULLRUN native sewer lock exists");
            string locker = roles[i % roles.Length];
            if (role == locker && target.IsLocked)
            {
                yield return WalkFullRunInteraction(room, data, target, target.sprite.WorldCenter, "sewer lock");
                yield return PressFullRunInteract(data, room, target);
            }
            yield return Barrier("sewer-lock-submitted-" + i);
            yield return Wait("FULLRUN sewer lock unlocked on this peer", delegate {
                return !target.IsLocked && !target.spriteAnimator.IsPlaying(target.spriteAnimator.CurrentClip);
            }, 12f);
            yield return Barrier("sewer-lock-" + i);
        }
        yield return Wait("FULLRUN native sewer pit opened on this peer", delegate {
            return FullRunSewerPitReady(data, room, entrance);
        }, 12f);
        yield return Barrier("sewer-native-departure");
        if (role == "A") yield return WalkFullRunSewerPit(data, room, entrance);
    }
    private IEnumerator DepartFullRunAbbey(RoomHandler boss, int floor, int step)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        CrestDoorController door = null;
        foreach (CrestDoorController candidate in UnityEngine.Object.FindObjectsOfType<CrestDoorController>())
            if (candidate.gameObject.activeInHierarchy)
            { Check(door == null, "FULLRUN unique native crest altar"); door = candidate; }
        Check(door != null, "FULLRUN native crest altar exists");
        RoomHandler room = data.GetAbsoluteRoomFromPosition(((Vector2)door.transform.position).ToIntVector2(VectorConversions.Floor));
        Check(room != null, "FULLRUN crest altar has a native room");
        yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, room), floor, step);
        if (role == "A")
        {
            Check(combatPlayer.healthHaver.HasCrest, "FULLRUN crest survived normal combat damage");
            yield return WalkFullRunInteraction(room, data, door, door.AltarRigidbody.UnitCenter, "crest altar");
            yield return PressFullRunInteract(data, room, door);
            yield return Wait("FULLRUN native crest conversation options", delegate {
                return Member<bool>(GameUIRoot.Instance, "m_displayingPlayerConversationOptions");
            }, 10f);
            yield return new WaitForSecondsRealtime(.6f);
            AssertFullRunBindings(combatPlayer);
            fullRunBindings[fullRunActions.SelectUp].value = 1f;
            yield return new WaitForSecondsRealtime(.15f);
            fullRunBindings[fullRunActions.SelectUp].value = 0f;
            fullRunBindings[fullRunActions.InteractAction].value = 1f;
            yield return new WaitForSecondsRealtime(.15f);
            fullRunBindings[fullRunActions.InteractAction].value = 0f;
        }
        yield return Wait("FULLRUN native crest door opened on this peer", delegate {
            return Member<bool>(door, "m_isOpen");
        }, 15f);
        yield return new WaitForSeconds(4.5f);
        yield return Barrier("abbey-native-door-open");
        PixelCollider trigger = null;
        foreach (PixelCollider collider in door.specRigidbody.PixelColliders)
            if (collider != null && collider.Enabled && collider.IsTrigger)
            { Check(trigger == null, "FULLRUN unique crest departure trigger"); trigger = collider; }
        Check(trigger != null, "FULLRUN native crest departure trigger enabled");
        Vector2 goal = (trigger.UnitBottomLeft + trigger.UnitTopRight) * .5f;
        float until = Time.realtimeSinceStartup + 40f;
        while (!GameManager.Instance.IsLoadingLevel && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor)
        {
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("FULLRUN native crest trigger walk");
            if (combatPlayer.IsInputOverridden || combatPlayer.IsFalling) SuspendFullRunInput(combatPlayer);
            else { CombatTrigger(false); CombatMoveTo(goal); }
            yield return null;
        }
    }

    private void RecordFullRunFireplace(string item, string status, string detail)
    {
        fullRunFireplaceStatus[item] = status;
        fullRunFireplaceDetail[item] = detail;
        WriteFullRunFireplace();
    }
    private void WriteFullRunFireplace()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "fireplace-route.tsv")))
        {
            writer.WriteLine("role\tcase\tstatus\tdetail");
            foreach (string item in fullRunFireplaceCases)
            {
                string status, detail;
                if (!fullRunFireplaceStatus.TryGetValue(item, out status)) status = "UNCOVERED";
                if (!fullRunFireplaceDetail.TryGetValue(item, out detail)) detail = "not reached";
                writer.WriteLine(role + "\t" + item + "\t" + status + "\t"
                    + detail.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
            }
        }
    }
    private bool FinishFullRunFireplace(out bool complete)
    {
        complete = true;
        bool failed = false;
        foreach (string item in fullRunFireplaceCases)
        {
            string status;
            if (!fullRunFireplaceStatus.TryGetValue(item, out status)) status = "UNCOVERED";
            if (status == "PENDING")
            {
                status = "FAIL";
                fullRunFireplaceStatus[item] = status;
                fullRunFireplaceDetail[item] = "run ended before native evidence completed";
            }
            complete &= status == "PASS";
            failed |= status == "FAIL";
        }
        WriteFullRunFireplace();
        return !failed;
    }
    private static bool FullRunFireplaceExtinguished(FireplaceController fireplace)
    {
        return fireplace != null && fireplace.FireObject != null && !fireplace.FireObject.activeSelf
            && fireplace.GrateRigidbody != null && !fireplace.GrateRigidbody.enabled;
    }
    private static bool FullRunInteractionReady(PlayerController player, DungeonData expected,
        RoomHandler room, IPlayerInteractable target)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data != expected || gm.IsLoadingLevel
            || player == null || player.healthHaver == null || player.healthHaver.IsDead
            || player.IsGhost || player.IsFalling || player.IsInputOverridden || room == null || target == null
            || player.CurrentRoom != room || !FullRunPositionInRoom(player, expected, room)) return false;
        return FullRunNearestInteraction(room, target, player, player.CenterPosition);
    }
    private static bool FullRunNearestInteraction(RoomHandler room, IPlayerInteractable target,
        PlayerController player, Vector2 point)
    {
        if (room == null || target == null || player == null
            || float.IsNaN(point.x) || float.IsInfinity(point.x)
            || float.IsNaN(point.y) || float.IsInfinity(point.y)) return false;
        float distance = target.GetDistanceToPoint(point);
        return !float.IsNaN(distance) && !float.IsInfinity(distance) && distance >= 0f && distance < 1f
            && room.GetNearestInteractable(point, 1f, player) == target;
    }
    private static bool FullRunFireplaceShot(DungeonData data, RoomHandler room, Vector2 from, Vector2 fire)
    {
        if (data == null || room == null || float.IsNaN(from.x) || float.IsNaN(from.y)
            || float.IsInfinity(from.x) || float.IsInfinity(from.y)
            || float.IsNaN(fire.x) || float.IsNaN(fire.y) || float.IsInfinity(fire.x) || float.IsInfinity(fire.y)
            || Math.Abs(from.x - fire.x) > .45f || fire.y - from.y < 1f || fire.y - from.y > 40f) return false;
        // A conservative one-kick candidate, not a prediction of native collision success.
        for (float y = from.y + 1f; y <= fire.y; y += .25f)
        {
            IntVector2 cell = new Vector2(from.x, y).ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) != room) return false;
            CellData value = data[cell];
            if (value.type != CellType.FLOOR || (value.isOccupied && !value.IsFireplaceCell)) return false;
        }
        return true;
    }
    private bool FullRunBarrelSegmentClear(KickableObject barrel, Vector2 from, Vector2 to,
        SpeculativeRigidbody terminalGrate)
    {
        float length = Vector2.Distance(from, to);
        if (!FullRunIntactWaterBarrel(barrel) || float.IsNaN(length) || float.IsInfinity(length)
            || length > 40f
            || (Math.Abs(from.x - to.x) > .01f && Math.Abs(from.y - to.y) > .01f)) return false;
        SpeculativeRigidbody own = barrel.specRigidbody;
        float displacement = Vector2.Distance(from, own.UnitCenter);
        if (!own.enabled || !own.CollideWithOthers || own.PixelColliders == null
            || own.PixelColliders.Count == 0 || float.IsNaN(displacement)
            || float.IsInfinity(displacement) || displacement > 40f) return false;
        bool hasSolid = false;
        foreach (PixelCollider collider in own.PixelColliders)
            hasSolid |= collider != null && collider.Enabled && !collider.IsTrigger;
        if (!hasSolid) return false;
        IntVector2 begin = PhysicsEngine.UnitToPixel(from - own.UnitCenter);
        IntVector2 end = PhysicsEngine.UnitToPixel(to - own.UnitCenter);
        int steps = Math.Max(1, Math.Max(Math.Abs(end.x - begin.x), Math.Abs(end.y - begin.y)));
        foreach (SpeculativeRigidbody other in UnityEngine.Object.FindObjectsOfType<SpeculativeRigidbody>())
        {
            if (other == null || other == own || !other.enabled || !other.CollideWithOthers
                || !other.gameObject.activeInHierarchy || other.PixelColliders == null) continue;
            foreach (PixelCollider a in own.PixelColliders)
            {
                if (a == null || !a.Enabled || a.IsTrigger) continue;
                foreach (PixelCollider b in other.PixelColliders)
                {
                    if (b == null || !b.Enabled || b.IsTrigger
                        || (!a.CanCollideWith(b, true)
                            && !(barrel.AllowTopWallTraversal && b.CollisionLayer.ToString() == "EnemyBlocker"))) continue;
                    Vector2 low = a.UnitBottomLeft + new Vector2(Math.Min(begin.x, end.x), Math.Min(begin.y, end.y)) / 16f;
                    Vector2 high = a.UnitTopRight + new Vector2(Math.Max(begin.x, end.x), Math.Max(begin.y, end.y)) / 16f;
                    if (high.x < b.UnitBottomLeft.x || low.x > b.UnitTopRight.x
                        || high.y < b.UnitBottomLeft.y || low.y > b.UnitTopRight.y) continue;
                    // Native Kick permits escape from initial non-player overlaps.
                    // Limit this prediction to this pair until its first separation.
                    bool escaping = b.CollisionLayer.ToString() != "PlayerCollider"
                        && b.CollisionLayer.ToString() != "PlayerHitBox"
                        && a.Overlaps(b, new IntVector2(-begin.x, -begin.y));
                    for (int i = 0; i <= steps; i++)
                    {
                        IntVector2 offset = new IntVector2(begin.x + (end.x - begin.x) * i / steps,
                            begin.y + (end.y - begin.y) * i / steps);
                        Vector2 sample = own.UnitCenter + PhysicsEngine.PixelToUnit(offset);
                        // Only the target grate is an intended terminal contact.
                        if (other == terminalGrate && Vector2.Distance(sample, to) <= .75f) continue;
                        if (escaping)
                        {
                            if (a.Overlaps(b, new IntVector2(-offset.x, -offset.y))) continue;
                            escaping = false;
                        }
                        // Overlaps offsets the other collider, not the hypothetical moving barrel.
                        if (!a.Overlaps(b, new IntVector2(-offset.x, -offset.y))) continue;
                        Log("FULLRUN BARREL-ROUTE blocked=" + other.name + " from=" + from + " to=" + to
                            + " sample=" + sample + " bounds=" + b.UnitBottomLeft + "->" + b.UnitTopRight);
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private bool FullRunBarrelNorthClear(DungeonData data, RoomHandler room, KickableObject barrel,
        Vector2 from, Vector2 fire, SpeculativeRigidbody grate)
    {
        return FullRunFireplaceShot(data, room, from, fire)
            && FullRunBarrelSegmentClear(barrel, from, new Vector2(from.x, fire.y), grate);
    }

    private bool FullRunBarrelTurnClear(DungeonData data, RoomHandler room, KickableObject barrel,
        Vector2 from, Vector2 fire, SpeculativeRigidbody grate, out Vector2 turn)
    {
        return FullRunFireplaceTurn(data, room, from, fire, out turn)
            && FullRunBarrelSegmentClear(barrel, from, turn, null)
            && FullRunBarrelNorthClear(data, room, barrel, turn, fire, grate);
    }

    private static bool FullRunFireplaceTurn(DungeonData data, RoomHandler room, Vector2 from,
        Vector2 fire, out Vector2 turn)
    {
        turn = new Vector2(fire.x, from.y);
        if (!FullRunFireplaceShot(data, room, turn, fire)
            || float.IsNaN(from.x) || float.IsInfinity(from.x)
            || Math.Abs(turn.x - from.x) < 2f || Math.Abs(turn.x - from.x) > 40f) return false;
        float direction = Math.Sign(turn.x - from.x);
        for (float distance = 1f; distance <= Math.Abs(turn.x - from.x); distance += .25f)
        {
            IntVector2 cell = (from + new Vector2(direction * distance, 0f)).ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) != room
                || data[cell].type != CellType.FLOOR || data[cell].isOccupied) return false;
        }
        return true;
    }
    private static Vector2 FullRunBarrelBlockGoal(Vector2 turn, float direction, Vector2 barrelCenter,
        Vector2 barrelMin, Vector2 barrelMax, Vector2 playerCenter, Vector2 playerMin, Vector2 playerMax)
    {
        float edge = direction > 0f ? barrelMax.x - barrelCenter.x : barrelMin.x - barrelCenter.x;
        float ownEdge = direction > 0f ? playerMin.x - playerCenter.x : playerMax.x - playerCenter.x;
        // Max is inclusive; native LinearCast stops one pixel before overlap.
        return new Vector2(turn.x + edge - ownEdge + direction / 16f,
            turn.y + (barrelMin.y + barrelMax.y) * .5f - barrelCenter.y
                - (playerMin.y + playerMax.y) * .5f + playerCenter.y);
    }
    private static bool FullRunBarrelBlockStand(KickableObject barrel, PlayerController player,
        Vector2 turn, float direction, out Vector2 goal)
    {
        goal = Vector2.zero;
        if (barrel == null || player == null || float.IsNaN(turn.x) || float.IsNaN(turn.y)
            || float.IsInfinity(turn.x) || float.IsInfinity(turn.y)
            || (direction != -1f && direction != 1f)) return false;
        SpeculativeRigidbody body = barrel.specRigidbody, blocker = player.specRigidbody;
        if (body == null || blocker == null || !body.enabled || !blocker.enabled
            || !body.CollideWithOthers || !blocker.CollideWithOthers) return false;
        bool found = false;
        foreach (PixelCollider barrelCollider in body.PixelColliders)
        {
            if (barrelCollider == null || !barrelCollider.Enabled || barrelCollider.IsTrigger) continue;
            foreach (PixelCollider collider in blocker.PixelColliders)
            {
                if (collider == null || !collider.Enabled || collider.IsTrigger
                    || (collider.CollisionLayer != CollisionLayer.PlayerCollider
                        && collider.CollisionLayer != CollisionLayer.PlayerHitBox)
                    || !barrelCollider.CanCollideWith(collider, false)) continue;
                Vector2 candidate = FullRunBarrelBlockGoal(turn, direction, body.UnitCenter,
                    barrelCollider.UnitBottomLeft, barrelCollider.UnitTopRight, player.CenterPosition,
                    collider.UnitBottomLeft, collider.UnitTopRight);
                if (float.IsNaN(candidate.x) || float.IsNaN(candidate.y)
                    || float.IsInfinity(candidate.x) || float.IsInfinity(candidate.y)) return false;
                // The furthest required stand accounts for the earliest contacting pair.
                if (!found || direction * candidate.x > direction * goal.x)
                { goal = candidate; found = true; }
            }
        }
        return found;
    }
    private readonly List<KickableObject> fullRunRouteBarrels = new List<KickableObject>();
    private DungeonData fullRunBarrelRouteData;
    private readonly List<KickableObject> fullRunObservedBarrels = new List<KickableObject>();
    private DungeonData fullRunBarrelObservationData;
    private int fullRunBarrelMotionLogs, fullRunBarrelRequestLogs;
    private int fullRunBarrelContactLogs, fullRunBarrelBreakLogs;
    private readonly Dictionary<int, float> fullRunBarrelBlastReach = new Dictionary<int, float>();
    private readonly Dictionary<RoomHandler, float> fullRunBarrelStandClearances = new Dictionary<RoomHandler, float>();
    private float fullRunBarrelCombatLogAt;
    public static void ObserveFullRunBarrelContact(MinorBreakable __instance, SpeculativeRigidbody otherRigidbody)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunBarrelObservation(__instance, otherRigidbody, false);
    }
    public static void ObserveFullRunBarrelBreak(MinorBreakable __instance)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunBarrelObservation(__instance, null, true);
    }
    private void RecordFullRunBarrelObservation(MinorBreakable minor, SpeculativeRigidbody other, bool breaking)
    {
        try
        {
            if (minor == null || fullRunBarrelObservationData == null || GameManager.Instance == null
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data != fullRunBarrelObservationData
                || (breaking && !minor.IsBroken)
                || (breaking ? fullRunBarrelBreakLogs >= 8 : fullRunBarrelContactLogs >= 32)) return;
            KickableObject watched = null;
            foreach (KickableObject barrel in fullRunObservedBarrels)
                if (barrel != null && barrel.GetComponent<MinorBreakable>() == minor) { watched = barrel; break; }
            if (watched == null) return;
            if (breaking) fullRunBarrelBreakLogs++; else fullRunBarrelContactLogs++;
            Projectile shot = other == null ? null : other.GetComponent<Projectile>();
            PlayerController player = other == null ? null : other.GetComponent<PlayerController>();
            Log("FULLRUN BARREL-" + (breaking ? "BREAK" : "CONTACT")
                + " native=" + watched.GetInstanceID() + " frame=" + Time.frameCount
                + " active=" + watched.gameObject.activeInHierarchy + " broken=" + minor.IsBroken
                + " position=" + (watched.specRigidbody == null ? "unknown" : watched.specRigidbody.UnitCenter.ToString())
                + " other=" + (other == null ? "none" : other.name)
                + " projectile=" + (shot != null)
                + " ownerType=" + (shot == null || shot.Owner == null ? "none" : shot.Owner.GetType().Name)
                + " localOwner=" + (shot != null && shot.Owner == combatPlayer)
                + " player=" + (player != null) + " rolling=" + (player != null && player.IsDodgeRolling)
                + " onlyCode=" + minor.OnlyBrokenByCode + " onlyPlayerShots=" + minor.OnlyPlayerProjectilesCanBreak
                + " onlyGunfire=" + minor.onlyVulnerableToGunfire + " actorInvulnerable=" + minor.isInvulnerableToGameActors
                + (breaking ? " stack=" + Environment.StackTrace : ""));
        }
        catch (Exception) { /* Observation must not interrupt native damage or collision. */ }
    }
    private void ClearFullRunBarrelObservation()
    {
        fullRunBarrelObservationData = null;
        fullRunObservedBarrels.Clear();
    }
    private void RecordFullRunBarrelMotion(KickableObject barrel, string phase)
    {
        try
        {
            if (barrel == null || fullRunBarrelObservationData == null || GameManager.Instance == null
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data != fullRunBarrelObservationData
                || !fullRunObservedBarrels.Contains(barrel) || fullRunBarrelMotionLogs >= 96) return;
            fullRunBarrelMotionLogs++;
            MinorBreakable minor = barrel.GetComponent<MinorBreakable>();
            SpeculativeRigidbody body = barrel.specRigidbody;
            Log("FULLRUN BARREL-MOTION phase=" + phase + " native=" + barrel.GetInstanceID()
                + " frame=" + Time.frameCount + " active=" + barrel.gameObject.activeInHierarchy
                + " broken=" + (minor == null ? "unknown" : minor.IsBroken.ToString())
                + " bodyEnabled=" + (body != null && body.enabled)
                + " position=" + (body == null ? "unknown" : body.UnitCenter.ToString())
                + " velocity=" + (body == null ? "unknown" : body.Velocity.ToString())
                + " player=" + (combatPlayer == null || combatPlayer.specRigidbody == null
                    ? "unknown" : combatPlayer.specRigidbody.UnitCenter.ToString()));
        }
        catch (Exception) { /* Observation must not interrupt native motion. */ }
    }
    public static void ObserveFullRunBarrelKick(KickableObject __instance)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunBarrelMotion(__instance, "kick-return");
    }
    public static void ObserveFullRunBarrelStopBefore(KickableObject __instance, bool __0)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunBarrelMotion(__instance, "stop-before bounce=" + __0);
    }
    public static void ObserveFullRunBarrelStopAfter(KickableObject __instance)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunBarrelMotion(__instance, "stop-return");
    }
    public static void ObserveFullRunKickResult(byte[] __0, int __1, byte __result)
    {
        RealPlayProbe p = instance;
        if (p != null) p.RecordFullRunKickResult(__0, __1, __result);
    }
    private void RecordFullRunKickResult(byte[] packet, int slot, byte result)
    {
        try
        {
            if (packet == null || packet.Length != 40 || fullRunBarrelObservationData == null
                || GameManager.Instance == null || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data != fullRunBarrelObservationData || fullRunBarrelRequestLogs >= 16) return;
            fullRunBarrelRequestLogs++;
            Log("FULLRUN KICK-RESULT frame=" + Time.frameCount + " id=" + BitConverter.ToInt32(packet, 8)
                + " txn=" + BitConverter.ToUInt32(packet, 12) + " slot=" + slot + " result=" + result);
        }
        catch (Exception) { /* Observation must not interrupt request processing. */ }
    }
    private static bool FullRunIntactWaterBarrel(KickableObject barrel)
    {
        if (barrel == null || barrel.specRigidbody == null || !barrel.gameObject.activeInHierarchy
            || !barrel.leavesGoopTrail || barrel.goopType == null || barrel.goopType.CanBeIgnited
            || barrel.goopType.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) < 0) return false;
        MinorBreakable minor = barrel.GetComponent<MinorBreakable>();
        return minor != null && !minor.IsBroken;
    }
    private static bool FullRunBarrelActionClear(Vector2 from, Vector2 direction, float reach,
        float padding, Vector2 low, Vector2 high)
    {
        if (direction.sqrMagnitude < .001f) return false;
        Vector2 axis = direction.normalized;
        float near = 0f, far = reach;
        for (int dim = 0; dim < 2; dim++)
        {
            float start = dim == 0 ? from.x : from.y, step = dim == 0 ? axis.x : axis.y;
            float min = (dim == 0 ? low.x : low.y) - padding;
            float max = (dim == 0 ? high.x : high.y) + padding;
            if (Math.Abs(step) < .0001f)
            {
                if (start < min || start > max) return true;
                continue;
            }
            float a = (min - start) / step, b = (max - start) / step;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            if (near > far) return true;
        }
        return false;
    }
    private bool FullRunBarrelInputClear(Vector2 from, Vector2 direction, float reach, bool firing)
    {
        if (fullRunBarrelRouteData == null || GameManager.Instance.Dungeon.data != fullRunBarrelRouteData) return true;
        if (firing && (fullRunBarrelCombatGun == null || combatPlayer.CurrentGun != fullRunBarrelCombatGun))
            return false;
        foreach (KickableObject barrel in fullRunRouteBarrels)
        {
            if (!FullRunIntactWaterBarrel(barrel)) continue;
            PixelCollider collider = barrel.specRigidbody.PrimaryPixelCollider;
            if (collider == null) return false;
            float padding = .75f;
            if (firing && combatPlayer.CurrentGun != null && combatPlayer.CurrentGun.DefaultModule != null)
            {
                Gun gun = combatPlayer.CurrentGun;
                if (gun.barrelOffset == null) return false;
                padding += Vector2.Distance(from, gun.barrelOffset.position)
                    + ((Vector2)gun.DefaultModule.positionOffset).magnitude;
                padding += Vector2.Distance(from, barrel.specRigidbody.UnitCenter)
                    * (float)Math.Tan(Math.Min(80f, Math.Abs(gun.DefaultModule.angleVariance)
                        + Math.Abs(gun.DefaultModule.angleFromAim))
                        * Math.PI / 180d);
            }
            if (!FullRunBarrelActionClear(from, direction, reach, padding, collider.UnitBottomLeft, collider.UnitTopRight))
                return false;
        }
        return true;
    }
    private static float FullRunBarrelExplosionReach(ExplosionData data, ExplosionData fallback)
    {
        if (data == null) return 0f;
        if (data.useDefaultExplosion) data = fallback;
        if (data == null || float.IsNaN(data.pushRadius) || float.IsInfinity(data.pushRadius))
            return float.PositiveInfinity;
        // Native minor-breakable destruction uses squared pushRadius, even without doDamage.
        return Math.Abs(data.pushRadius);
    }
    private static float FullRunBarrelEnemyReach(AIActor enemy, ExplosionData fallback)
    {
        float reach = 0f;
        foreach (ExplodeOnDeath effect in enemy.GetComponentsInChildren<ExplodeOnDeath>(true))
        {
            if (effect == null) continue;
            reach = Math.Max(reach, FullRunBarrelExplosionReach(effect.explosionData, fallback));
            if (effect.LinearChainExplosion)
            {
                float distance = Math.Abs(effect.ChainDistance);
                if (float.IsNaN(distance)) return float.PositiveInfinity;
                reach = Math.Max(reach, distance + FullRunBarrelExplosionReach(effect.LinearChainExplosionData, fallback));
            }
        }
        return reach;
    }
    private float FullRunBarrelClearance(RoomHandler room, Vector2 point)
    {
        float distance = float.PositiveInfinity;
        foreach (KickableObject barrel in fullRunRouteBarrels)
            if (FullRunIntactWaterBarrel(barrel)
                && fullRunBarrelRouteData.GetAbsoluteRoomFromPosition(barrel.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor)) == room)
                distance = Math.Min(distance, Vector2.Distance(point, barrel.GetComponent<MinorBreakable>().CenterPoint));
        return distance;
    }
    private bool FullRunBarrelThreats(List<AIActor> enemies, out float clearance)
    {
        clearance = 0f;
        if (fullRunBarrelRouteData == null || GameManager.Instance.Dungeon.data != fullRunBarrelRouteData
            || float.IsPositiveInfinity(FullRunBarrelClearance(combatPlayer.CurrentRoom, combatPlayer.CenterPosition))) return false;
        bool close = false;
        RoomHandler room = combatPlayer.CurrentRoom;
        foreach (AIActor enemy in enemies)
        {
            if (enemy == null || enemy.specRigidbody == null) continue;
            if (enemy.ParentRoom != room && fullRunBarrelRouteData.GetAbsoluteRoomFromPosition(
                enemy.CenterPosition.ToIntVector2(VectorConversions.Floor)) != room) continue;
            float reach;
            int id = enemy.GetInstanceID();
            if (!fullRunBarrelBlastReach.TryGetValue(id, out reach))
            {
                reach = FullRunBarrelEnemyReach(enemy, GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData);
                fullRunBarrelBlastReach.Add(id, reach);
            }
            if (reach <= 0f) continue;
            clearance = Math.Max(clearance, reach + 3f);
            close |= FullRunBarrelClearance(room, enemy.specRigidbody.UnitCenter) <= reach + 1.5f;
        }
        return close;
    }
    private Vector2 FullRunBarrelFightGoal(RoomHandler room, Vector2 ordinary, float clearance)
    {
        if (clearance <= 0f || fullRunBarrelRouteData == null
            || GameManager.Instance.Dungeon.data != fullRunBarrelRouteData
            || room != combatPlayer.CurrentRoom
            || FullRunBarrelClearance(room, ordinary) >= clearance) return ordinary;
        List<Vector2> cells;
        if (!fullRunFloorCells.TryGetValue(room, out cells)) return ordinary;
        FullRunRoomGoal(room, ordinary);
        Vector2 desired = ordinary;
        float best = float.NegativeInfinity;
        foreach (Vector2 point in cells)
        {
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            if ((fullRunGoalReachable != null && !fullRunGoalReachable[cell.x, cell.y])
                || fullRunBarrelRouteData[cell].isOccupied || !CombatCellAllowed(cell)) continue;
            float distance = Math.Min(clearance, FullRunBarrelClearance(room, point));
            float score = distance - .01f * Vector2.Distance(point, ordinary);
            if (score > best) { best = score; desired = point; }
        }
        return FullRunRoomGoal(room, desired);
    }
    private float FullRunBarrelStandClearance(float explosiveClearance)
    {
        RoomHandler room = combatPlayer.CurrentRoom;
        if (room == null || fullRunBarrelRouteData == null
            || GameManager.Instance.Dungeon.data != fullRunBarrelRouteData
            || float.IsPositiveInfinity(FullRunBarrelClearance(room, combatPlayer.CenterPosition))) return 0f;
        float previous;
        fullRunBarrelStandClearances.TryGetValue(room, out previous);
        // A fixture standing distance, not an enemy damage radius. Keep it through wave gaps.
        float clearance = Math.Max(8f, Math.Max(previous, explosiveClearance));
        fullRunBarrelStandClearances[room] = clearance;
        return clearance;
    }
    private IEnumerator WalkFullRunBarrelBlock(DungeonData data, RoomHandler room, Vector2 goal)
    {
        float until = Time.realtimeSinceStartup + 45f;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        while (Vector2.Distance(combatPlayer.CenterPosition, goal) > .08f)
        {
            if (GameManager.Instance.Dungeon.data != data || combatPlayer.healthHaver.IsDead
                || combatPlayer.CurrentRoom != room || Time.realtimeSinceStartup > until)
                throw new InvalidOperationException("FULLRUN barrel blocker did not reach native stand");
            CombatTrigger(false);
            if (combatPlayer.IsInputOverridden || combatPlayer.IsDodgeRolling || combatPlayer.IsFalling)
                SuspendFullRunInput(combatPlayer);
            else CombatMoveTo(goal, .04f);
            yield return null;
        }
        combatPlayer.forcedInput = Vector2.zero;
        combatPlayer.usingForcedInput = false;
    }
    private IEnumerator TurnFullRunFireplaceBarrel(DungeonData data, RoomHandler room, KickableObject barrel,
        Vector2 start, Vector2 turn, string actor)
    {
        Check(roles.Length == 2 && actor != "A", "FULLRUN barrel turn needs separate native host blocker");
        float direction = Math.Sign(turn.x - start.x);
        if (role == "A")
        {
            Vector2 goal;
            Check(FullRunBarrelBlockStand(barrel, combatPlayer, turn, direction, out goal),
                "FULLRUN native barrel/player stopping collision pair");
            yield return WalkFullRunBarrelBlock(data, room, goal);
            Vector2 here = combatPlayer.CenterPosition;
            Log("FULLRUN barrel blocker ready body=" + combatPlayer.specRigidbody.UnitCenter + " turn=" + turn
                + " center=" + here.x.ToString("R", CultureInfo.InvariantCulture) + "," + here.y.ToString("R", CultureInfo.InvariantCulture)
                + " goal=" + goal.x.ToString("R", CultureInfo.InvariantCulture) + "," + goal.y.ToString("R", CultureInfo.InvariantCulture));
        }
        if (role == actor)
            yield return WalkFullRunInteraction(room, data, barrel,
                start - new Vector2(direction * 1.1f, 0f) + (combatPlayer.CenterPosition - combatPlayer.specRigidbody.UnitCenter),
                "barrel turn");
        yield return Barrier("fullrun-fireplace-turn-ready");
        if (role == actor)
        {
            int quadrant;
            Check(barrel.GetFlipDirection(combatPlayer.specRigidbody, out quadrant) == new IntVector2((int)direction, 0),
                "FULLRUN native side kick direction");
            yield return PressFullRunInteract(data, room, barrel);
        }
        float until = Time.realtimeSinceStartup + 20f, stableAt = -1f;
        Vector2 settled = start;
        bool moved = false;
        while (true)
        {
            Check(GameManager.Instance.Dungeon.data == data && FullRunIntactWaterBarrel(barrel),
                "FULLRUN original barrel survives turn in current world");
            Vector2 position = barrel.specRigidbody.UnitCenter;
            moved |= Vector2.Distance(start, position) > .25f;
            bool stopped = moved && Vector2.Distance(position, turn) <= .35f
                && barrel.specRigidbody.Velocity.sqrMagnitude <= .01f;
            if (!stopped) stableAt = -1f;
            else if (stableAt < 0f || Vector2.Distance(position, settled) > .05f)
            { stableAt = Time.realtimeSinceStartup; settled = position; }
            if (stableAt >= 0f && Time.realtimeSinceStartup - stableAt >= .5f) break;
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("FULLRUN native barrel turn/stop not observed");
            yield return null;
        }
        Log("FULLRUN barrel turn observed start=" + start + " actual=" + barrel.specRigidbody.UnitCenter);
        yield return Barrier("fullrun-fireplace-turn-stopped");
        // The host stays to the side; the next kick independently passes native interaction admission.
    }
    private bool FullRunInteractionGoalAllowed(RoomHandler room, DungeonData data,
        IPlayerInteractable target, Vector2 goal)
    {
        if (GameManager.Instance.Dungeon.data != data
            || !FullRunNearestInteraction(room, target, combatPlayer, goal)) return false;
        IntVector2 cell = goal.ToIntVector2(VectorConversions.Floor);
        return FullRunWalkable(data, cell.x, cell.y)
            && data.GetAbsoluteRoomFromPosition(cell) == room && FullRunCellAllowed(cell);
    }
    private void ObserveFullRunInteractionRoute(RoomHandler room, DungeonData data,
        IPlayerInteractable target, List<Vector2> candidates, int admitted, int failedPaths)
    {
        try
        {
            if (combatPlayer == null || GameManager.Instance == null || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data != data) return;
            Vector2 here = combatPlayer.CenterPosition;
            IntVector2 cell = here.ToIntVector2(VectorConversions.Floor);
            UnityEngine.Object obj = target as UnityEngine.Object;
            Log("FULLRUN ROUTE-DIAG target=" + (obj == null ? target.GetType().Name : obj.name + "#" + obj.GetInstanceID())
                + " here=" + here.x.ToString("R", CultureInfo.InvariantCulture) + "," + here.y.ToString("R", CultureInfo.InvariantCulture)
                + " start=" + combatPathStart.x + "," + combatPathStart.y
                + " candidates=" + candidates.Count + " admitted=" + admitted + " failedPaths=" + failedPaths
                + " nativeReady=" + FullRunInteractionReady(combatPlayer, data, room, target));
            System.Text.StringBuilder grid = new System.Text.StringBuilder();
            for (int y = cell.y - 2; y <= cell.y + 2; y++)
                for (int x = cell.x - 2; x <= cell.x + 2; x++)
                {
                    IntVector2 point = new IntVector2(x, y);
                    bool walkable = FullRunWalkable(data, x, y);
                    grid.Append(" ").Append(x).Append(",").Append(y).Append(":")
                        .Append(walkable && Pathfinding.Pathfinder.Instance.IsPassable(point, new IntVector2(1, 1),
                            CellTypes.FLOOR | CellTypes.PIT, false)).Append("/")
                        .Append(walkable && Pathfinding.Pathfinder.Instance.IsPassable(point, new IntVector2(1, 1),
                            CellTypes.FLOOR | CellTypes.PIT, true)).Append("/")
                        .Append(FullRunCellAllowed(point)).Append("/").Append(CombatCellAllowed(point));
                }
            Log("FULLRUN ROUTE-GRID native/nativeOccupied/fixture/validator" + grid);
            int emitted = 0;
            foreach (FullRunObstacle obstacle in fullRunObstacles.Values)
            {
                SpeculativeRigidbody body = obstacle.body;
                PixelCollider collider = obstacle.collider;
                if (body == null || collider == null || collider.UnitTopRight.x < here.x - 3f
                    || collider.UnitBottomLeft.x > here.x + 3f || collider.UnitTopRight.y < here.y - 3f
                    || collider.UnitBottomLeft.y > here.y + 3f) continue;
                if (emitted++ >= 16) break;
                Log("FULLRUN ROUTE-OBSTACLE body=" + body.name + "#" + body.GetInstanceID()
                    + " colliderIndex=" + body.PixelColliders.IndexOf(collider) + " layer=" + collider.CollisionLayer
                    + " bounds=" + collider.UnitBottomLeft + "->" + collider.UnitTopRight
                    + " playerOffsets=" + obstacle.playerMin + "->" + obstacle.playerMax
                    + " enabled=" + body.enabled + "/" + collider.Enabled
                    + " active=" + body.gameObject.activeInHierarchy + " collides=" + body.CollideWithOthers
                    + " trigger=" + collider.IsTrigger);
            }
        }
        catch (Exception) { /* Diagnostics must not change route admission or its failure. */ }
    }
    private IEnumerator ReselectFullRunInteractionGoal(RoomHandler room, DungeonData data,
        IPlayerInteractable target, List<Vector2> candidates, float deadline, bool requireStandpoint = true)
    {
        CombatTrigger(false);
        combatPlayer.forcedInput = Vector2.zero;
        // Do not apply movement in the frame that performed the route search.
        yield return null;
        bool observedFailure = false;
        while (true)
        {
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FULLRUN interaction route");
            // Pedestals need native reach and selection, not a particular approach direction.
            if (!requireStandpoint && FullRunInteractionReady(combatPlayer, data, room, target))
            {
                fullRunWalkGoal = combatPlayer.CenterPosition;
                combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
                Log("FULLRUN interaction route uses current native-ready position=" + fullRunWalkGoal);
                yield break;
            }
            int admitted = 0, failedPaths = 0;
            foreach (Vector2 candidate in candidates)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FULLRUN interaction route");
                if (GameManager.Instance.Dungeon.data != data || combatPlayer.healthHaver.IsDead)
                    throw new InvalidOperationException("FULLRUN interaction route world/player changed");
                if (combatPlayer.IsInputOverridden || combatPlayer.IsFalling || combatPlayer.IsGhost)
                {
                    SuspendFullRunInput(combatPlayer);
                    break;
                }
                combatPathStart = combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor);
                if (!FullRunInteractionGoalAllowed(room, data, target, candidate)) continue;
                admitted++;
                Pathfinding.Path path = FullRunFindPath(combatPlayer.CenterPosition, candidate, false);
                if (path == null || !path.WillReachFinalGoal)
                    path = FullRunFindPath(combatPlayer.CenterPosition, candidate, true);
                if (path != null && path.WillReachFinalGoal)
                {
                    fullRunWalkGoal = candidate;
                    combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
                    Log("FULLRUN interaction route reselected goal=" + candidate);
                    yield return null;
                    yield break;
                }
                failedPaths++;
                yield return null;
            }
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FULLRUN interaction route");
            if (GameManager.Instance.Dungeon.data != data || combatPlayer.healthHaver.IsDead)
                throw new InvalidOperationException("FULLRUN interaction route world/player changed");
            if (!observedFailure)
            {
                observedFailure = true;
                ObserveFullRunInteractionRoute(room, data, target, candidates, admitted, failedPaths);
            }
            // No pit-roll fallback beside an interactable; wait for a walkable route.
            yield return new WaitForSecondsRealtime(1f);
        }
    }
    private IEnumerator WalkFullRunInteraction(RoomHandler room, DungeonData data,
        IPlayerInteractable target, Vector2 goal, string label, List<Vector2> candidates = null,
        float deadline = -1f, bool requireStandpoint = true)
    {
        float until = deadline >= 0f ? deadline : Time.realtimeSinceStartup + 45f, logAt = 0f;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        while (!FullRunInteractionReady(combatPlayer, data, room, target)
            || (requireStandpoint && Vector2.Distance(combatPlayer.CenterPosition, goal) > .3f))
        {
            if (Time.realtimeSinceStartup >= logAt)
            {
                logAt = Time.realtimeSinceStartup + 2f;
                IPlayerInteractable nearest = room.GetNearestInteractable(combatPlayer.CenterPosition, 1f, combatPlayer);
                UnityEngine.Object targetObject = target as UnityEngine.Object, nearestObject = nearest as UnityEngine.Object;
                Log("FULLRUN interaction-wait " + label + " here=" + combatPlayer.CenterPosition + " goal=" + goal
                    + " goalDistance=" + Vector2.Distance(combatPlayer.CenterPosition, goal).ToString("R", CultureInfo.InvariantCulture)
                    + " distance=" + target.GetDistanceToPoint(combatPlayer.CenterPosition).ToString("R", CultureInfo.InvariantCulture)
                    + " target=" + (targetObject == null ? "null" : targetObject.name + "#" + targetObject.GetInstanceID())
                    + " nearest=" + (nearestObject == null ? "null" : nearest.GetType().Name + ":" + nearestObject.name + "#" + nearestObject.GetInstanceID())
                    + " registered=" + room.IsRegistered(target)
                    + " unassigned=" + RoomHandler.unassignedInteractableObjects.Contains(target)
                    + " sameRoom=" + (combatPlayer.CurrentRoom == room)
                    + " bodyInRoom=" + FullRunPositionInRoom(combatPlayer, data, room)
                    + " loading=" + GameManager.Instance.IsLoadingLevel + " override=" + combatPlayer.IsInputOverridden
                    + " falling=" + combatPlayer.IsFalling + " ghost=" + combatPlayer.IsGhost);
            }
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("FULLRUN interaction walk " + label);
            if (GameManager.Instance.Dungeon.data != data || combatPlayer.healthHaver.IsDead)
                throw new InvalidOperationException("FULLRUN interaction world/player changed " + label);
            if (combatPlayer.IsInputOverridden || combatPlayer.IsFalling)
            {
                SuspendFullRunInput(combatPlayer);
                yield return null;
                continue;
            }
            // No shooting or rolling beside the water barrel.
            CombatTrigger(false);
            combatPathStart = combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor);
            if (candidates != null && !FullRunInteractionGoalAllowed(room, data, target, goal))
            {
                yield return ReselectFullRunInteractionGoal(room, data, target, candidates, until, requireStandpoint);
                goal = fullRunWalkGoal;
                continue;
            }
            CombatMoveTo(goal, .2f);
            // A newly observed obstacle can invalidate the path without covering the endpoint.
            if (candidates != null && combatPathAt >= combatPath.Count
                && Time.realtimeSinceStartup >= combatAvoidUntil
                && !CombatClearLine(combatPlayer.CenterPosition, goal))
            {
                yield return ReselectFullRunInteractionGoal(room, data, target, candidates, until, requireStandpoint);
                goal = fullRunWalkGoal;
            }
            yield return null;
        }
        combatPlayer.forcedInput = Vector2.zero;
        combatPlayer.usingForcedInput = false;
        if (!requireStandpoint)
            Log("FULLRUN interaction arrived by native selection " + label + " here=" + combatPlayer.CenterPosition
                + " distance=" + target.GetDistanceToPoint(combatPlayer.CenterPosition).ToString("R", CultureInfo.InvariantCulture));
    }
    private static List<Vector2> FullRunFireplaceSwitchCandidates(Vector2 point, Vector2 from)
    {
        List<Vector2> candidates = new List<Vector2>();
        for (int x = -3; x <= 3; x++)
            for (int y = -3; y <= 3; y++)
            {
                Vector2 offset = new Vector2(x * .25f, y * .25f);
                if (offset.sqrMagnitude <= .8f * .8f) candidates.Add(point + offset);
            }
        candidates.Sort(delegate(Vector2 a, Vector2 b) {
            return Vector2.Distance(from, a).CompareTo(Vector2.Distance(from, b));
        });
        return candidates;
    }
    private IEnumerator RunFullRunFireplaceSwitch(DungeonData data, RoomHandler room,
        FireplaceController fireplace, RoomHandler secret, string actor)
    {
        Check(GameManager.Instance.Dungeon.data == data && FullRunFireplaceExtinguished(fireplace),
            "FULLRUN current extinguished fireplace before switch");
        if (role == actor)
        {
            float deadline = Time.realtimeSinceStartup + 45f;
            List<Vector2> candidates = FullRunFireplaceSwitchCandidates(
                fireplace.InteractPoint.position, combatPlayer.CenterPosition);
            yield return ReselectFullRunInteractionGoal(room, data, fireplace, candidates, deadline);
            yield return WalkFullRunInteraction(room, data, fireplace, fullRunWalkGoal,
                "fireplace switch", candidates, deadline);
        }
        yield return Barrier("fullrun-fireplace-switch-positioned");
        if (role == actor) yield return PressFullRunInteract(data, room, fireplace);
        yield return Barrier("fullrun-fireplace-switch-submitted");
        yield return Wait("FULLRUN native fireplace secret reveal", delegate {
            Check(GameManager.Instance.Dungeon.data == data, "FULLRUN switch reveal remains in current world");
            return secret.secretRoomManager.IsOpen;
        }, 20f);
    }
    private IEnumerator PressFullRunInteract(DungeonData data, RoomHandler room, IPlayerInteractable target)
    {
        Check(FullRunInteractionReady(combatPlayer, data, room, target), "FULLRUN native nearest interaction admission");
        AssertFullRunBindings(combatPlayer);
        fullRunBindings[fullRunActions.InteractAction].value = 1f;
        yield return new WaitForSecondsRealtime(.15f);
        fullRunBindings[fullRunActions.InteractAction].value = 0f;
    }
    private static FireplaceController FindFullRunFireplace(DungeonData data, out RoomHandler room)
    {
        room = null;
        GameManager gm = GameManager.Instance;
        if (data == null || gm == null || gm.Dungeon == null || gm.Dungeon.data != data) return null;
        FireplaceController found = null;
        foreach (RoomHandler candidateRoom in data.rooms)
        {
            if (candidateRoom == null || candidateRoom.hierarchyParent == null) continue;
            foreach (FireplaceController candidate in candidateRoom.hierarchyParent.GetComponentsInChildren<FireplaceController>(true))
            {
                if (candidate == null) continue;
                IntVector2 cell = ((Vector2)candidate.transform.position).ToIntVector2(VectorConversions.Floor);
                if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) != candidateRoom) continue;
                if (found != null && found != candidate) { room = null; return null; }
                found = candidate;
                room = candidateRoom;
            }
        }
        return found;
    }
    private static string[] FullRunFireplaceCandidateRows(DungeonData data, RoomHandler room, Vector2 fireA, Vector2 fireB)
    {
        List<string> rows = new List<string>();
        if (data == null || room == null || GameManager.Instance.Dungeon.data != data)
            return new string[] { "unavailable=current-world-or-room" };
        HashSet<KickableObject> candidates = new HashSet<KickableObject>();
        if (room.hierarchyParent != null)
            foreach (KickableObject candidate in room.hierarchyParent.GetComponentsInChildren<KickableObject>(true))
                if (candidate != null) candidates.Add(candidate);
        foreach (KickableObject candidate in UnityEngine.Object.FindObjectsOfType<KickableObject>())
        {
            if (candidate == null || candidate.specRigidbody == null) continue;
            IntVector2 cell = candidate.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
            if (data.CheckInBoundsAndValid(cell) && data.GetAbsoluteRoomFromPosition(cell) == room)
                candidates.Add(candidate);
        }
        int written = 0, omitted = 0;
        foreach (KickableObject candidate in candidates)
        {
            if (written >= 64) { omitted++; continue; }
            MinorBreakable minor = candidate.GetComponent<MinorBreakable>();
            SpeculativeRigidbody body = candidate.specRigidbody;
            string position = "unknown", velocity = "unknown", routes = "unknown";
            if (body != null)
            {
                Vector2 p = body.UnitCenter, v = body.Velocity;
                position = p.x.ToString("R", CultureInfo.InvariantCulture) + "," + p.y.ToString("R", CultureInfo.InvariantCulture);
                velocity = v.x.ToString("R", CultureInfo.InvariantCulture) + "," + v.y.ToString("R", CultureInfo.InvariantCulture);
                routes = FullRunFireplaceShot(data, room, p, fireA) + "," + FullRunFireplaceShot(data, room, p, fireB);
            }
            rows.Add("native=" + candidate.GetInstanceID() + " name=" + candidate.name
                + " active=" + candidate.gameObject.activeInHierarchy
                + " minor=" + (minor != null) + " broken=" + (minor == null ? "unknown" : minor.IsBroken.ToString())
                + " body=" + (body != null) + " position=" + position + " velocity=" + velocity
                + " trail=" + candidate.leavesGoopTrail
                + " goop=" + (candidate.goopType == null ? "unknown" : candidate.goopType.name)
                + " ignitable=" + (candidate.goopType == null ? "unknown" : candidate.goopType.CanBeIgnited.ToString())
                + " northRoutes=" + routes);
            written++;
        }
        rows.Add("written=" + written + " omitted=" + omitted + " candidates=" + candidates.Count);
        return rows.ToArray();
    }
    private void ObserveFullRunFireplaceCandidates(DungeonData data, RoomHandler room, FireplaceController fireplace, string phase)
    {
        try
        {
            IntVector2 cell = fireplace.transform.position.IntXY(VectorConversions.Floor);
            foreach (string row in FullRunFireplaceCandidateRows(data, room,
                (cell + new IntVector2(3, 2)).ToCenterVector2(), (cell + new IntVector2(4, 2)).ToCenterVector2()))
                Log("FULLRUN FIREPLACE-CANDIDATE phase=" + phase + " " + row);
        }
        catch (Exception e) { Log("FULLRUN FIREPLACE-CANDIDATE phase=" + phase + " unavailable=" + e.GetType().Name); }
    }
    private IEnumerator RunFullRunFireplace(int floor)
    {
        IEnumerator route = RunFullRunFireplaceObserved(floor);
        try
        {
            while (route.MoveNext()) yield return route.Current;
        }
        finally
        {
            try { if (route is IDisposable) ((IDisposable)route).Dispose(); }
            finally { ClearFullRunBarrelObservation(); }
        }
    }
    private IEnumerator RunFullRunFireplaceObserved(int floor)
    {
        fullRunBranchSteps = 0;
        if (!FullRunMode || FullRunRouteName != "Abbey" || floor != 1) yield break;
        WriteFullRunFireplace();
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler room;
        FireplaceController fireplace = FindFullRunFireplace(data, out room);
        if (fireplace == null)
        {
            RecordFullRunFireplace("barrel-motion", "UNCOVERED", "no unique native fireplace in current room hierarchies");
            yield break;
        }
        Log("FULLRUN fireplace found room=" + room.GetRoomName()
            + " active=" + fireplace.gameObject.activeInHierarchy + " position=" + fireplace.transform.position);
        RoomHandler secret = null;
        foreach (RoomHandler candidate in data.rooms)
            if (candidate.IsSecretRoom && candidate.secretRoomManager != null
                && candidate.secretRoomManager.revealStyle == SecretRoomManager.SecretRoomRevealStyle.FireplacePuzzle)
            {
                if (secret != null) { secret = null; break; }
                secret = candidate;
            }
        if (room == null || secret == null)
        {
            RecordFullRunFireplace("barrel-motion", "UNCOVERED", "missing or ambiguous native fireplace rooms");
            yield break;
        }
        ObserveFullRunFireplaceCandidates(data, room, fireplace, "before-route");
        fullRunRouteBarrels.Clear();
        foreach (KickableObject candidate in UnityEngine.Object.FindObjectsOfType<KickableObject>())
            if (FullRunIntactWaterBarrel(candidate)
                && data.GetAbsoluteRoomFromPosition(candidate.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor)) == room)
                fullRunRouteBarrels.Add(candidate);
        fullRunBarrelRouteData = data;
        fullRunBarrelObservationData = data;
        fullRunObservedBarrels.Clear();
        fullRunObservedBarrels.AddRange(fullRunRouteBarrels);
        fullRunBarrelMotionLogs = 0; fullRunBarrelRequestLogs = 0;
        fullRunBarrelBlastReach.Clear();
        fullRunBarrelStandClearances.Clear();
        fullRunBarrelCombatLogAt = 0f;
        fullRunBarrelContactLogs = 0; fullRunBarrelBreakLogs = 0;
        try
        {
            Check(FullRunBarrelGunEligible(fullRunBarrelCombatGun), "FULLRUN retained native starter gun for barrel route");
            CombatTrigger(false);
            yield return SelectFullRunOwnedGun(fullRunBarrelCombatGun);
            yield return Barrier("fullrun-fireplace-combat-gun");
            foreach (RoomHandler next in CombatRoute(combatPlayer.CurrentRoom, room))
                yield return WalkCombatRoom(next, floor, ++fullRunBranchSteps);
        }
        finally
        {
            fullRunBarrelRouteData = null; fullRunRouteBarrels.Clear(); fullRunBarrelBlastReach.Clear();
            fullRunBarrelStandClearances.Clear();
        }
        CombatTrigger(false);
        yield return SelectFullRunTestGun();
        yield return Wait("FULLRUN fireplace naturally active", delegate {
            return GameManager.Instance.Dungeon.data == data && fireplace != null
                && fireplace.gameObject.activeInHierarchy && combatPlayer.CurrentRoom == room
                && FullRunPositionInRoom(combatPlayer, data, room);
        }, 20f);
        yield return Barrier("fullrun-fireplace-room");
        ObserveFullRunFireplaceCandidates(data, room, fireplace, "after-route");
        KickableObject barrel = null;
        Vector2 start = Vector2.zero, turn = Vector2.zero;
        bool needsTurn = false;
        IntVector2 baseCell = fireplace.transform.position.IntXY(VectorConversions.Floor);
        foreach (KickableObject candidate in UnityEngine.Object.FindObjectsOfType<KickableObject>())
        {
            if (!FullRunIntactWaterBarrel(candidate)
                || candidate.specRigidbody.Velocity.sqrMagnitude > .01f) continue;
            Vector2 position = candidate.specRigidbody.UnitCenter;
            Vector2 fireA = (baseCell + new IntVector2(3, 2)).ToCenterVector2();
            Vector2 fireB = (baseCell + new IntVector2(4, 2)).ToCenterVector2(), candidateTurn = position;
            bool direct = FullRunBarrelNorthClear(data, room, candidate, position, fireA, fireplace.GrateRigidbody)
                || FullRunBarrelNorthClear(data, room, candidate, position, fireB, fireplace.GrateRigidbody);
            if (!direct && (roles.Length != 2 || (!FullRunBarrelTurnClear(data, room, candidate, position, fireA, fireplace.GrateRigidbody, out candidateTurn)
                && !FullRunBarrelTurnClear(data, room, candidate, position, fireB, fireplace.GrateRigidbody, out candidateTurn)))) continue;
            if (barrel == null || (direct && needsTurn) || (direct == !needsTurn
                && (position.y > start.y || (position.y == start.y && position.x < start.x))))
            { barrel = candidate; start = position; turn = candidateTurn; needsTurn = !direct; }
        }
        string selection = barrel == null ? "none" : start.x.ToString("R", CultureInfo.InvariantCulture)
            + "," + start.y.ToString("R", CultureInfo.InvariantCulture)
            + "|" + needsTurn + "|" + turn.x.ToString("R", CultureInfo.InvariantCulture)
            + "," + turn.y.ToString("R", CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(root, role + "-fireplace-selection.txt"), selection);
        yield return Barrier("fullrun-fireplace-selection");
        foreach (string participant in roles)
            Check(File.ReadAllText(Path.Combine(root, participant + "-fireplace-selection.txt")) == selection,
                "FULLRUN fireplace candidate agrees " + participant);
        if (barrel == null || FullRunFireplaceExtinguished(fireplace))
        {
            RecordFullRunFireplace("barrel-motion", "UNCOVERED",
                "no intact water barrel with admitted native kick route, or fire already extinguished");
            yield break;
        }
        RecordFullRunFireplace("barrel-motion", "PENDING", "start=" + start);
        // Reserve independent budgets for the native kick sequence after room combat.
        fullRunBarrelContactLogs = 0; fullRunBarrelBreakLogs = 0;
        fullRunBarrelMotionLogs = 0; fullRunBarrelRequestLogs = 0;
        RecordFullRunBarrelMotion(barrel, "selected");
        string actor = roles[roles.Length - 1];
        if (needsTurn)
        {
            yield return TurnFullRunFireplaceBarrel(data, room, barrel, start, turn, actor);
            start = barrel.specRigidbody.UnitCenter;
            Check(FullRunBarrelNorthClear(data, room, barrel, start, (baseCell + new IntVector2(3, 2)).ToCenterVector2(), fireplace.GrateRigidbody)
                || FullRunBarrelNorthClear(data, room, barrel, start, (baseCell + new IntVector2(4, 2)).ToCenterVector2(), fireplace.GrateRigidbody),
                "FULLRUN actual stopped barrel admits north kick");
        }
        if (role == actor)
            yield return WalkFullRunInteraction(room, data, barrel, start + Vector2.down * 1.1f, "barrel");
        yield return Barrier("fullrun-fireplace-kick-ready");
        RecordFullRunBarrelMotion(barrel, "north-ready");
        if (role == actor)
        {
            Check(barrel.specRigidbody.UnitCenter.y - combatPlayer.specRigidbody.UnitCenter.y
                > Math.Abs(barrel.specRigidbody.UnitCenter.x - combatPlayer.specRigidbody.UnitCenter.x),
                "FULLRUN native kick points toward fireplace");
            yield return PressFullRunInteract(data, room, barrel);
        }
        float until = Time.realtimeSinceStartup + 20f, sampleAt = 0f;
        bool moved = false;
        while (!FullRunFireplaceExtinguished(fireplace))
        {
            if (barrel != null && barrel.specRigidbody != null)
                moved |= Vector2.Distance(start, barrel.specRigidbody.UnitCenter) > .25f;
            if (Time.realtimeSinceStartup >= sampleAt)
            {
                RecordFullRunBarrelMotion(barrel, "north-wait moved=" + moved);
                sampleAt = Time.realtimeSinceStartup + .5f;
            }
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("FULLRUN barrel did not extinguish native fireplace");
            yield return null;
        }
        Check(moved, "FULLRUN local barrel movement observed before extinguish");
        RecordFullRunFireplace("barrel-motion", "PASS", "native displacement observed; actor=" + actor);
        RecordFullRunFireplace("fire-extinguished", "PASS", "local fire inactive and grate disabled");
        yield return Barrier("fullrun-fireplace-extinguished");
        RecordFullRunFireplace("switch", "PENDING", "native interaction not yet observed");
        yield return RunFullRunFireplaceSwitch(data, room, fireplace, secret, actor);
        RecordFullRunFireplace("switch", "PASS", "native reveal flag; not passage proof");
        yield return Barrier("fullrun-fireplace-switch");
        RecordFullRunFireplace("secret-passage", "PENDING", "native door animation and traversal");
        // Native OpenDoor sets IsOpen before its three-second animation completes.
        yield return new WaitForSeconds(3.5f);
        List<RoomHandler> passage = CombatRoute(combatPlayer.CurrentRoom, secret, true);
        Check(passage.Count > 0, "FULLRUN secret passage begins outside the target");
        RoomHandler passageSource = passage.Count > 1 ? passage[passage.Count - 2] : combatPlayer.CurrentRoom;
        foreach (RoomHandler next in passage)
            yield return WalkCombatRoom(next, floor, ++fullRunBranchSteps);
        GameManager gm = GameManager.Instance;
        Check(FullRunBossExitArrived(passageSource, secret, data,
            gm.Dungeon == null ? null : gm.Dungeon.data, combatPlayer, floor,
            Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"), gm.IsLoadingLevel, Field<bool>("localDowned")),
            "FULLRUN actual native secret room entry on foot");
        RecordFullRunFireplace("secret-passage", "PASS", "native room and body agree; body=" + combatPlayer.specRigidbody.UnitCenter);
        yield return Barrier("fullrun-fireplace-passage");
        // Hidden-floor descent is a separate coverage item, never implied by this same-floor walk.
    }

    private void ObserveFullRunObstacle(CollisionData collision)
    {
        SpeculativeRigidbody body = collision.OtherRigidbody;
        PixelCollider collider = collision.OtherPixelCollider, own = collision.MyPixelCollider;
        if (body == null || collider == null || own == null || collision.IsTriggerCollision
            || (body.aiActor != null && (body.healthHaver == null || !body.healthHaver.IsDead))
            || body.GetComponent<PlayerController>() != null || body.GetComponent<Projectile>() != null
            || body.GetComponentInParent<DungeonDoorController>() != null) return;
        Vector2 centre = combatPlayer.CenterPosition;
        Vector2 low = own.UnitBottomLeft - centre, high = own.UnitTopRight - centre;
        FullRunObstacle obstacle;
        bool added = !fullRunObstacles.TryGetValue(collider, out obstacle);
        if (added)
        {
            obstacle = new FullRunObstacle { body = body, collider = collider, playerMin = low, playerMax = high };
            fullRunObstacles.Add(collider, obstacle);
        }
        Vector2 previousMin = obstacle.playerMin, previousMax = obstacle.playerMax;
        obstacle.playerMin = new Vector2(Math.Min(previousMin.x, low.x), Math.Min(previousMin.y, low.y));
        obstacle.playerMax = new Vector2(Math.Max(previousMax.x, high.x), Math.Max(previousMax.y, high.y));
        if (!added && obstacle.playerMin == previousMin && obstacle.playerMax == previousMax) return;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        Log("FULLRUN obstacle body=" + body.name + " bounds=" + collider.UnitBottomLeft + "->" + collider.UnitTopRight
            + " playerOffsets=" + obstacle.playerMin + "->" + obstacle.playerMax);
    }
    private bool FireFullRunThroneObstacle(string phase, int enemies)
    {
        PlayerController player = combatPlayer;
        if (!FullRunMode || role != "A" || phase != "walk" || enemies != 0
            || player == null || player.IsInputOverridden || player.IsDodgeRolling
            || player.IsGhost || player.IsFalling || !player.AcceptingNonMotionInput
            || player.CurrentInputState != PlayerInputState.AllInput
            || player.healthHaver == null || player.healthHaver.IsDead || Field<bool>("localDowned")
            || !fullRunClearedBossRooms.Contains(player.CurrentRoom)
            || combatPathAt < combatPath.Count || player.CurrentGun == null
            || player.CurrentGun.DefaultModule == null) return false;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        if (data == null || GameManager.Instance.IsLoadingLevel) return false;
        foreach (FullRunObstacle obstacle in fullRunObstacles.Values)
        {
            SpeculativeRigidbody body = obstacle.body;
            PixelCollider collider = obstacle.collider;
            if (body == null || body.name != "BulletKingThrone" || body.aiActor != null
                || !body.enabled || !body.CollideWithOthers || !body.gameObject.activeInHierarchy
                || collider == null || !collider.Enabled || collider.IsTrigger) continue;
            MajorBreakable throne = body.GetComponent<MajorBreakable>();
            if (throne == null || !throne.enabled || throne.IsDestroyed || throne.IsSecretDoor
                || throne.TemporarilyInvulnerable || throne.OnlyExplosions
                || throne.MinHitPointsFromNonExplosions > 0f) continue;
            Vector2 aim = throne.CenterPoint, here = player.CenterPosition;
            if (float.IsNaN(aim.x) || float.IsInfinity(aim.x) || float.IsNaN(aim.y) || float.IsInfinity(aim.y)
                || float.IsNaN(here.x) || float.IsInfinity(here.x) || float.IsNaN(here.y) || float.IsInfinity(here.y))
                continue;
            IntVector2 cell = aim.ToIntVector2(VectorConversions.Floor);
            if (Vector2.Distance(here, aim) > 6f || !data.CheckInBoundsAndValid(cell.x, cell.y)
                || data.GetAbsoluteRoomFromPosition(cell) != player.CurrentRoom
                || !FullRunBarrelInputClear(here, aim - here, 100f, true)) continue;
            // Use ordinary gun input; native bullets and MajorBreakable own all damage.
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - here, false);
            player.CurrentGun.HandleAimRotation(aim);
            player.forcedInput = Vector2.zero;
            combatAvoidUntil = 0f;
            float now = Time.realtimeSinceStartup;
            if (now >= combatFireAt && !player.CurrentGun.IsReloading)
            {
                CombatTrigger(true); combatReleaseAt = now + .10f;
                combatFireAt = now + Math.Max(.20f, player.CurrentGun.DefaultModule.cooldownTime + .06f);
                Log("FULLRUN THRONE-INPUT aim=" + aim + " nativeHp=" + throne.HitPoints);
            }
            return true;
        }
        return false;
    }
    private static bool FullRunObstacleAllows(Vector2 point, Vector2 start, Vector2 obstacleMin,
        Vector2 obstacleMax, Vector2 playerMin, Vector2 playerMax)
    {
        // Expand in player-centre space; the player's collision box need not be centred on its hitbox.
        Vector2 low = obstacleMin - playerMax - new Vector2(.1f, .1f);
        Vector2 high = obstacleMax - playerMin + new Vector2(.1f, .1f);
        if (point.x <= low.x || point.x >= high.x || point.y <= low.y || point.y >= high.y) return true;
        float depth = Math.Min(Math.Min(point.x - low.x, high.x - point.x), Math.Min(point.y - low.y, high.y - point.y));
        float startDepth = Math.Min(Math.Min(start.x - low.x, high.x - start.x), Math.Min(start.y - low.y, high.y - start.y));
        return startDepth > 0f && depth < startDepth - .01f;
    }
    private bool FullRunCellAllowed(IntVector2 cell)
    {
        if (!FullRunEndingCellAllowed(cell)) return false;
        Vector2 point = cell.ToVector2() + new Vector2(.5f, .5f);
        Vector2 start = combatPathStart.ToVector2() + new Vector2(.5f, .5f);
        foreach (FullRunObstacle obstacle in fullRunObstacles.Values)
        {
            SpeculativeRigidbody body = obstacle.body;
            PixelCollider collider = obstacle.collider;
            if (body == null || !body.enabled || !body.CollideWithOthers || !body.gameObject.activeInHierarchy
                || !collider.Enabled || collider.IsTrigger
                || (body.aiActor != null && body.healthHaver != null && !body.healthHaver.IsDead)) continue;
            // Native physics permits escape while either body owns this pair's ghost exception.
            SpeculativeRigidbody playerBody = combatPlayer == null ? null : combatPlayer.specRigidbody;
            if (playerBody != null && (body.IsGhostCollisionException(playerBody)
                || playerBody.IsGhostCollisionException(body))) continue;
            // Polygon bounds can enclose open stairs. Test the native solid pixels,
            // not an escape direction computed from that enclosing rectangle.
            int minX = Math.Max((int)Math.Floor(collider.UnitBottomLeft.x * 16f),
                (int)Math.Floor((point.x + obstacle.playerMin.x - .1f) * 16f));
            int maxX = Math.Min((int)Math.Ceiling(collider.UnitTopRight.x * 16f),
                (int)Math.Ceiling((point.x + obstacle.playerMax.x + .1f) * 16f));
            int minY = Math.Max((int)Math.Floor(collider.UnitBottomLeft.y * 16f),
                (int)Math.Floor((point.y + obstacle.playerMin.y - .1f) * 16f));
            int maxY = Math.Min((int)Math.Ceiling(collider.UnitTopRight.y * 16f),
                (int)Math.Ceiling((point.y + obstacle.playerMax.y + .1f) * 16f));
            for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                    if (collider.ContainsPixel(new IntVector2(x, y))
                        && !FullRunObstacleAllows(point, start, new Vector2(x / 16f, y / 16f),
                            new Vector2((x + 1) / 16f, (y + 1) / 16f),
                            obstacle.playerMin, obstacle.playerMax)) return false;
        }
        return true;
    }
    private bool FullRunEndingCellAllowed(IntVector2 cell)
    {
        if (!fullRunEndingEntered) return true;
        foreach (FullRunEndingHazard hazard in fullRunEndingHazards)
        {
            if (hazard.radial)
            {
                float x = Math.Max(cell.x, Math.Min(cell.x + 1f, hazard.center.x));
                float y = Math.Max(cell.y, Math.Min(cell.y + 1f, hazard.center.y));
                if ((new Vector2(x, y) - hazard.center).sqrMagnitude <= hazard.radius * hazard.radius) return false;
            }
            else if (cell.x + 1f >= hazard.min.x && cell.x <= hazard.max.x
                && cell.y + 1f >= hazard.min.y && cell.y <= hazard.max.y) return false;
        }
        return true;
    }
    private static bool FullRunHasTrigger(Delegate callbacks, HellDragZoneController zone, string method)
    {
        if (callbacks == null) return false;
        foreach (Delegate callback in callbacks.GetInvocationList())
            if (ReferenceEquals(callback.Target, zone)
                && callback.Method.DeclaringType == typeof(HellDragZoneController)
                && callback.Method.Name == method) return true;
        return false;
    }
    private void CaptureFullRunEndingHazards()
    {
        fullRunEndingHazards.Clear();
        Vector2 low = Vector2.zero, high = Vector2.zero;
        Check(combatPlayer.specRigidbody != null && combatPlayer.specRigidbody.PrimaryPixelCollider != null,
            "FULLRUN ending hazard scan requires native player collider");
        bool hasFootprint = false;
        foreach (PixelCollider own in combatPlayer.specRigidbody.PixelColliders)
        {
            if (own == null || !own.Enabled) continue;
            Check(!float.IsNaN(own.UnitBottomLeft.x) && !float.IsNaN(own.UnitBottomLeft.y)
                && !float.IsNaN(own.UnitTopRight.x) && !float.IsNaN(own.UnitTopRight.y)
                && !float.IsInfinity(own.UnitBottomLeft.x) && !float.IsInfinity(own.UnitBottomLeft.y)
                && !float.IsInfinity(own.UnitTopRight.x) && !float.IsInfinity(own.UnitTopRight.y)
                && own.UnitTopRight.x >= own.UnitBottomLeft.x && own.UnitTopRight.y >= own.UnitBottomLeft.y,
                "FULLRUN finite native player footprint");
            hasFootprint = true;
            low = new Vector2(Math.Min(low.x, own.UnitBottomLeft.x - combatPlayer.CenterPosition.x),
                Math.Min(low.y, own.UnitBottomLeft.y - combatPlayer.CenterPosition.y));
            high = new Vector2(Math.Max(high.x, own.UnitTopRight.x - combatPlayer.CenterPosition.x),
                Math.Max(high.y, own.UnitTopRight.y - combatPlayer.CenterPosition.y));
        }
        Check(hasFootprint, "FULLRUN ending hazard scan requires enabled player footprint");
        foreach (HellDragZoneController zone in UnityEngine.Object.FindObjectsOfType<HellDragZoneController>())
        {
            SpeculativeRigidbody body = zone.specRigidbody;
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
            if (FullRunHasTrigger(body.OnTriggerCollision, zone, "ProcessTriggerFrame")
                && Member<bool>(zone, "m_holeIsActive"))
            {
                Check(zone.HoleObject != null, "FULLRUN active hell hole has native object");
                // Native frame callback tests CenterPosition against a 2.5-unit radius.
                Vector2 center = zone.HoleObject.transform.position;
                Check(!float.IsNaN(center.x) && !float.IsNaN(center.y)
                    && !float.IsInfinity(center.x) && !float.IsInfinity(center.y),
                    "FULLRUN finite hell hole position");
                fullRunEndingHazards.Add(new FullRunEndingHazard { radial = true, center = center, radius = 2.6f });
                Log("FULLRUN ending avoid native hell hole center=" + center + " nativeRadius=2.5 margin=0.1");
            }
            if (FullRunHasTrigger(body.OnEnterTrigger, zone, "ProcessTriggerEntered"))
                foreach (PixelCollider collider in body.PixelColliders)
                {
                    if (collider == null || !collider.Enabled) continue;
                    Vector2 min = collider.UnitBottomLeft - high - new Vector2(.1f, .1f);
                    Vector2 max = collider.UnitTopRight - low + new Vector2(.1f, .1f);
                    Check(!float.IsNaN(min.x) && !float.IsNaN(min.y) && !float.IsNaN(max.x) && !float.IsNaN(max.y)
                        && !float.IsInfinity(min.x) && !float.IsInfinity(min.y)
                        && !float.IsInfinity(max.x) && !float.IsInfinity(max.y) && max.x >= min.x && max.y >= min.y,
                        "FULLRUN finite native entry trigger bounds");
                    fullRunEndingHazards.Add(new FullRunEndingHazard { min = min, max = max });
                    Log("FULLRUN ending avoid native first-entry hell trigger centerBounds=" + min + ".." + max);
                }
        }
    }
    public static void SuspendFullRunInput(PlayerController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.FullRunMode || !p.combatActive || __instance != p.combatPlayer
            || !__instance.IsInputOverridden) return;
        // Release only the driver's commands, not the native override or its velocity.
        __instance.usingForcedInput = false;
        __instance.forcedInput = Vector2.zero;
        __instance.forceFire = __instance.forceFireDown = __instance.forceFireUp = false;
        __instance.forceAimPoint = null;
        p.combatHolding = false;
    }
    private static Vector2 FullRunAimPoint(AIActor target, Vector2 origin)
    {
        Vector2 aim = target.specRigidbody.UnitCenter;
        List<PixelCollider> allowed = target.healthHaver == null ? null : target.healthHaver.DamageableColliders;
        if (allowed == null) return aim;
        float nearest = float.PositiveInfinity;
        // Native boss phases can reject every collider except an exposed weak point.
        foreach (PixelCollider collider in allowed)
        {
            if (collider == null || !collider.Enabled) continue;
            float distance = Vector2.Distance(origin, collider.UnitCenter);
            if (distance >= nearest) continue;
            nearest = distance;
            aim = collider.UnitCenter;
        }
        return aim;
    }
    private void ObserveFullRunAim(AIActor target, Vector2 aim)
    {
        HealthHaver health = target.healthHaver;
        if (health == null || !health.IsBoss || Time.realtimeSinceStartup < fullRunAimLogAt) return;
        fullRunAimLogAt = Time.realtimeSinceStartup + 2f;
        List<PixelCollider> allowed = health.DamageableColliders;
        int enabled = 0;
        if (allowed != null)
            foreach (PixelCollider collider in allowed)
                if (collider != null && collider.Enabled) enabled++;
        Log("FULLRUN aim target=" + target.name + " hp=" + health.GetCurrentHealth()
            + "/" + health.GetMaxHealth() + " vulnerable=" + health.IsVulnerable
            + " allowed=" + (allowed == null ? "all" : allowed.Count.ToString(CultureInfo.InvariantCulture))
            + " enabled=" + enabled + " bodyCentre=" + target.specRigidbody.UnitCenter + " aim=" + aim);
    }
    private Vector2 FullRunBossWalkGoal(RoomHandler room, Vector2 interior)
    {
        if (room == combatPlayer.CurrentRoom || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS)
            return interior;
        // Observe the product's published assembly; never create a gate or write readiness.
        foreach (DictionaryEntry pair in Field<IDictionary>("bossAssemblies"))
        {
            object gate = pair.Value;
            if (Member<RoomHandler>(gate, "room") != room || !Member<bool>(gate, "bound")) continue;
            byte phase = Member<byte>(gate, "phase");
            Vector2 meeting = Member<Vector2>(gate, "meeting");
            if (Time.realtimeSinceStartup >= combatMoveLogAt)
                Log("FULLRUN assembly-walk room=" + room.GetRoomName() + " phase=" + phase
                    + " meeting=" + meeting + " here=" + combatPlayer.CenterPosition);
            if (phase >= 2) return interior;
            return phase == 0 ? meeting : combatPlayer.CenterPosition;
        }
        // Wait for binding instead of racing the first seal with an interior path.
        return combatPlayer.CenterPosition;
    }
    private void ObserveFullRunControl(PlayerController player, int enemyCount)
    {
        if (Time.realtimeSinceStartup < fullRunControlLogAt) return;
        fullRunControlLogAt = Time.realtimeSinceStartup + 2f;
        RoomHandler room = player.CurrentRoom;
        if (!player.IsInputOverridden && !player.IsDodgeRolling
            && (room == null || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS)) return;
        OverridableBool input = Member<OverridableBool>(player, "m_disableInput");
        List<string> keys = new List<string>();
        foreach (object entry in Member<IList>(input, "m_overrides"))
            keys.Add(Member<string>(entry, "key"));
        Log("FULLRUN control room=" + (room == null ? "null" : room.GetRoomName())
            + " input=" + player.CurrentInputState + " overrides=" + string.Join(",", keys.ToArray())
            + " rolling=" + player.IsDodgeRolling + " forced=" + player.usingForcedInput + "/" + player.forcedInput
            + " bossIntro=" + GameManager.IsBossIntro + " preventPause=" + GameManager.Instance.PreventPausing
            + " timeScale=" + Time.timeScale + " enemies=" + enemyCount + " position=" + player.transform.position);
        ObserveFullRunBossPopulation(room, player.IsInputOverridden, enemyCount);
        foreach (DictionaryEntry pair in Field<IDictionary>("bossAssemblies"))
        {
            object gate = pair.Value;
            if (Member<RoomHandler>(gate, "room") != room) continue;
            Vector2[] landings = Member<Vector2[]>(gate, "landing");
            int slot = role == "A" ? 0 : Field<byte>("mySlot");
            Log("FULLRUN assembly phase=" + Member<byte>(gate, "phase")
                + " mask=" + Member<byte>(gate, "mask") + " ack=" + Member<byte>(gate, "acknowledgements")
                + " landing=" + landings[slot] + " distance="
                + Vector2.Distance((Vector2)player.transform.position, landings[slot]));
            if (fullRunIntroRooms.Add(room))
                foreach (GenericIntroDoer intro in room.GetComponentsAbsoluteInRoom<GenericIntroDoer>())
                    Log("FULLRUN intro name=" + intro.name + " actor=" + (intro.GetComponent<AIActor>() != null)
                        + " enabled=" + intro.enabled + " active=" + intro.gameObject.activeInHierarchy
                        + " boundToRoom=" + (Member<RoomHandler>(intro, "m_room") == room));
        }
    }
    private void ObserveFullRunBossPopulation(RoomHandler room, bool inputOverridden, int enemyCount)
    {
        if (room == null || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) return;
        int stage = (GameManager.IsBossIntro ? 1 : 0) | (inputOverridden ? 2 : 4) | (enemyCount > 0 ? 8 : 0);
        HashSet<int> stages;
        if (!fullRunBossSnapshots.TryGetValue(room, out stages))
            fullRunBossSnapshots.Add(room, stages = new HashSet<int>());
        if (!stages.Add(stage)) return;
        List<AIActor> native = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        HashSet<AIActor> actors = new HashSet<AIActor>(room.GetComponentsAbsoluteInRoom<AIActor>());
        if (native != null) foreach (AIActor actor in native) if (actor != null) actors.Add(actor);
        Dictionary<AIActor, string> registered = new Dictionary<AIActor, string>();
        foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null) continue;
            registered[actor] = entry.Key.ToString();
            if (actor.ParentRoom == room) actors.Add(actor);
        }
        Log("FULLRUN boss-population room=" + room.GetRoomName() + " stage=" + stage
            + " native=" + (native == null ? -1 : native.Count) + " union=" + actors.Count
            + " selected=" + enemyCount);
        int rows = 0;
        foreach (AIActor actor in actors)
        {
            if (actor == null) continue;
            Check(++rows <= 128, "FULLRUN boss population diagnostic bounded");
            string wireId;
            registered.TryGetValue(actor, out wireId);
            HealthHaver health = actor.healthHaver;
            Log("FULLRUN boss-actor name=" + actor.name + " guid=" + actor.EnemyGuid
                + " wireId=" + (wireId ?? "none") + " native=" + (native != null && native.Contains(actor))
                + " roomMatches=" + (actor.ParentRoom == room) + " position=" + actor.transform.position
                + " enabled=" + actor.enabled + " active=" + actor.gameObject.activeInHierarchy
                + " gone=" + actor.IsGone + " companion=" + (actor.CompanionOwner != null)
                + " health=" + (health == null ? "none" : health.GetCurrentHealth().ToString(CultureInfo.InvariantCulture))
                + " dead=" + (health != null && health.IsDead) + " boss=" + (health != null && health.IsBoss)
                + " renderer=" + (actor.sprite != null && actor.sprite.renderer.enabled));
        }
        CaptureProbeScreenshot(Path.Combine(output, "fullrun-boss-"
            + GameManager.Instance.CurrentFloor
            + (FullRunBossRush ? "-room-" + GameManager.Instance.Dungeon.data.rooms.IndexOf(room) : "")
            + "-stage-" + stage + ".png"));
    }

    private float fullRunPresentationAt;
    private readonly HashSet<string> fullRunPresentationCaptures = new HashSet<string>();
    private bool fullRunPresentationError;

    private void ObserveFullRunBossPresentation()
    {
        if (!FullRunMode || mod == null || trace == null || fullRunPresentationError
            || Time.realtimeSinceStartup < fullRunPresentationAt || !GameManager.HasInstance) return;
        fullRunPresentationAt = Time.realtimeSinceStartup + 0.1f;
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom == null
                || gm.PrimaryPlayer.CurrentRoom.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) return;
            IDictionary children = Field<IDictionary>("bossChildren");
            IDictionary retirements = Field<IDictionary>("bossChildrenRetirements");
            foreach (DictionaryEntry entry in children)
            {
                byte[] packet = Member<byte[]>(entry.Value, "packet");
                if (packet == null) continue;
                int visible = 0, rendered = 0;
                float charMax = 0f, emissionMax = 0f;
                uint frameHash = 2166136261;
                foreach (byte value in packet) frameHash = unchecked((frameHash ^ value) * 16777619);
                foreach (DictionaryEntry child in Member<IDictionary>(entry.Value, "parts"))
                {
                    tk2dBaseSprite sprite = role == "A" ? Member<tk2dBaseSprite>(child.Value, "source")
                        : Member<tk2dSprite>(child.Value, "sprite");
                    if (sprite == null || sprite.renderer == null || !sprite.renderer.enabled
                        || !sprite.gameObject.activeInHierarchy) continue;
                    visible++;
                    if (sprite.renderer.isVisible) rendered++;
                    Material material = sprite.renderer.sharedMaterial;
                    if (material == null) continue;
                    if (material.HasProperty("_CharAmount"))
                        charMax = Mathf.Max(charMax, material.GetFloat("_CharAmount"));
                    if (material.HasProperty("_CrackAmount"))
                        emissionMax = Mathf.Max(emissionMax, material.GetFloat("_CrackAmount"));
                }
                bool retiring = retirements.Contains(entry.Key);
                CameraController camera = gm.MainCameraController;
                Pixelator pixelator = Pixelator.HasInstance ? Pixelator.Instance : null;
                Log("FULLRUN boss-presentation id=" + entry.Key + " floor=" + gm.CurrentFloor
                    + " sequence=" + BitConverter.ToUInt32(packet, 8) + " hash=" + frameHash
                    + " visible=" + visible + " rendered=" + rendered + " retiring=" + retiring
                    + " char=" + charMax.ToString("R", CultureInfo.InvariantCulture)
                    + " emission=" + emissionMax.ToString("R", CultureInfo.InvariantCulture)
                    + " camera=" + (camera == null ? "null" : camera.transform.position.ToString())
                    + " fade=" + (pixelator == null ? "null" : pixelator.fade.ToString("R", CultureInfo.InvariantCulture)));
                string phase = retiring ? (emissionMax > 5000f ? "death-bright" : "death")
                    : charMax >= 0.95f ? "charred" : GameManager.IsBossIntro ? "intro" : null;
                string key = gm.CurrentFloor + "-" + entry.Key + "-" + phase;
                if (phase != null && fullRunPresentationCaptures.Add(key))
                    CaptureProbeScreenshot(Path.Combine(output, "fullrun-presentation-" + key + ".png"));
            }
        }
        catch (Exception error)
        {
            fullRunPresentationError = true;
            Log("FULLRUN boss-presentation observation failed " + error.GetType().Name + ": " + error.Message);
        }
    }
    public static void ObserveFullRunVictory(bool isDeath, bool isVictory)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.FullRunMode) return;
        p.fullRunNativeVictory = isVictory;
        p.Log("FULLRUN native result isDeath=" + isDeath + " isVictory=" + isVictory);
    }
    private void PrepareFullRunPlayer()
    {
        if (!FullRunMode) return;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(fullRunEnhancements == 0, "FULLRUN enhancements applied once to isolated character");
        player.ownerlessStatModifiers.Add(new StatModifier {
            statToBoost = PlayerStats.StatType.Health, modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 97f });
        player.stats.RecalculateStats(player, false, false);
        player.healthHaver.ApplyHealing(100f);
        Check(Mathf.Approximately(player.healthHaver.GetMaxHealth(), 100f)
            && Mathf.Approximately(player.healthHaver.GetCurrentHealth(), 100f),
            "FULLRUN initial isolated health verified");
        fullRunBarrelCombatGun = player.CurrentGun;
        Gun starter = fullRunBarrelCombatGun;
        Log("FULLRUN starter admission id=" + (starter == null ? -1 : starter.PickupObjectId)
            + " owned=" + (starter != null && player.inventory.AllGuns.Contains(starter))
            + " rawVolley=" + (starter != null && starter.RawSourceVolley != null)
            + " effectiveModules=" + (starter == null || starter.Volley == null ? -1
                : starter.Volley.projectiles == null ? -2 : starter.Volley.projectiles.Count)
            + " eligible=" + FullRunBarrelGunEligible(starter));
        Check(FullRunBarrelGunEligible(fullRunBarrelCombatGun)
            && player.inventory.AllGuns.Contains(fullRunBarrelCombatGun),
            "FULLRUN native starter gun retained before enhancement");
        // This prefab's identity and attributes were verified in the live database.
        Gun gun = null;
        int matches = 0;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate == null) continue;
            if (!candidate.InfiniteAmmo
                || (candidate.quality != PickupObject.ItemQuality.A && candidate.quality != PickupObject.ItemQuality.S)
                || candidate.DefaultModule == null || candidate.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged
                || candidate.DefaultModule.projectiles == null || candidate.DefaultModule.projectiles.Count == 0) continue;
            Log("FULLRUN eligible gun id=" + candidate.PickupObjectId + " name=" + candidate.name
                + " quality=" + candidate.quality + " infiniteAmmo=" + candidate.InfiniteAmmo);
            if (candidate.PickupObjectId != 338 || candidate.name != "Mask_Gun") continue;
            gun = candidate; matches++;
        }
        Check(matches == 1, "FULLRUN verified Mask_Gun 338 with native high-tier unlimited projectile attributes");
        Log("FULLRUN candidate=" + (gun == null ? "null" : "id=" + gun.PickupObjectId
            + " name=" + gun.name + " quality=" + gun.quality + " infiniteAmmo=" + gun.InfiniteAmmo
            + " style=" + (gun.DefaultModule == null ? "null" : gun.DefaultModule.shootStyle.ToString())));
        Check(gun != null && gun.InfiniteAmmo
            && (gun.quality == PickupObject.ItemQuality.A || gun.quality == PickupObject.ItemQuality.S)
            && gun.DefaultModule != null && gun.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged
            && gun.DefaultModule.projectiles != null && gun.DefaultModule.projectiles.Count > 0,
            "FULLRUN native A/S-tier unlimited-ammo non-charged projectile gun prefab");
        Log("FULLRUN prefab id=" + gun.PickupObjectId + " name=" + gun.name + " style=" + gun.DefaultModule.shootStyle);
        Gun acquired = player.inventory.AddGunToInventory(gun, true);
        Log("FULLRUN equip acquired=" + (acquired != null) + " forceNoGun=" + player.inventory.ForceNoGun
            + " locked=" + player.inventory.GunLocked.Value + " current="
            + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId));
        Check(acquired != null && player.CurrentGun == acquired, "FULLRUN equipped native gun");
        fullRunGunId = acquired.PickupObjectId;
        fullRunGunVerified = true;
        fullRunEnhancements++;
        EnsureFullRunBindings(player, "enhancement");
        Log("FULLRUN enhanced health=" + player.healthHaver.GetMaxHealth() + " gun=" + fullRunGunId
            + " name=" + acquired.name + " damageScale=" + player.stats.GetStatValue(PlayerStats.StatType.Damage)
            + " nativeRollDistance=" + player.rollStats.GetModifiedDistance(player));
    }
    private static bool FullRunGunSelectionReady(DungeonData data, PlayerController player, Gun gun)
    {
        GameManager gm = GameManager.Instance;
        return data != null && gm != null && gm.Dungeon != null && gm.Dungeon.data == data
            && !gm.IsLoadingLevel && player != null && gm.PrimaryPlayer == player
            && player.healthHaver != null && !player.healthHaver.IsDead && !player.IsGhost
            && !player.IsFalling && !player.IsInputOverridden && player.CurrentRoom != null
            && !player.CurrentRoom.IsSealed && player.inventory != null
            && !player.inventory.ForceNoGun && !player.inventory.GunLocked.Value
            && gun != null && player.inventory.AllGuns.Contains(gun);
    }
    private static bool FullRunBarrelGunEligible(Gun gun)
    {
        if (gun == null || !gun.StarterGunForAchievement || !gun.InfiniteAmmo || gun.AppliesHoming)
            return false;
        // Native stat recalculation wraps even a single-module starter in a modified volley.
        ProjectileVolleyData volley = gun.Volley;
        if (volley != null && (volley.ModulesAreTiers || volley.projectiles == null
            || volley.projectiles.Count != 1 || volley.projectiles[0] == null))
            return false;
        if (gun.DefaultModule == null || gun.barrelOffset == null
            || gun.DefaultModule.shootStyle != ProjectileModule.ShootStyle.SemiAutomatic
            || gun.DefaultModule.usesOptionalFinalProjectile
            || gun.DefaultModule.projectiles == null || gun.DefaultModule.projectiles.Count != 1
            || gun.GetComponent<BounceProjModifier>() != null || gun.GetComponent<HomingModifier>() != null)
            return false;
        Projectile projectile = gun.DefaultModule.projectiles[0];
        return projectile != null && projectile.GetType() == typeof(Projectile)
            && projectile.GetComponent<BounceProjModifier>() == null
            && projectile.GetComponent<HomingModifier>() == null
            && projectile.GetComponent<ExplosiveModifier>() == null;
    }
    private IEnumerator SelectFullRunTestGun()
    {
        PlayerController player = combatPlayer;
        Check(fullRunGunVerified && player != null && player.inventory != null,
            "FULLRUN test gun was initially verified");
        Gun target = null;
        int matches = 0;
        foreach (Gun gun in player.inventory.AllGuns)
            if (gun != null && gun.PickupObjectId == fullRunGunId)
            { target = gun; matches++; }
        Check(matches == 1 && target.InfiniteAmmo, "FULLRUN existing test gun uniquely retained");
        yield return SelectFullRunOwnedGun(target);
    }
    private IEnumerator SelectFullRunOwnedGun(Gun target)
    {
        PlayerController player = combatPlayer;
        DungeonData data = GameManager.Instance.Dungeon.data;
        Check(FullRunGunSelectionReady(data, player, target), "FULLRUN native gun selection admission");
        int budget = Math.Min(player.inventory.AllGuns.Count + 1, 32);
        for (int attempt = 0; ; attempt++)
        {
            Check(FullRunGunSelectionReady(data, player, target), "FULLRUN native gun selection admission");
            AssertFullRunBindings(player);
            if (player.CurrentGun == target)
            {
                Log("FULLRUN gun-selection PASS gun=" + target.PickupObjectId + " attempts=" + attempt);
                yield break;
            }
            Check(attempt < budget, "FULLRUN native gun selection bounded");
            ResponseBinding binding = fullRunBindings[fullRunActions.GunDownAction];
            try
            {
                binding.value = 1f;
                yield return new WaitForSecondsRealtime(.15f);
            }
            finally { binding.value = 0f; }
            // The native controller changes guns on release, not on press.
            yield return new WaitForSecondsRealtime(.35f);
        }
    }
    private bool FullRunBindingsCurrent(PlayerController player)
    {
        if (player == null || fullRunActions == null) return false;
        BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        if (input == null || !object.ReferenceEquals(input.ActiveActions, fullRunActions)
            || fullRunBindings.Count != fullRunActions.Actions.Count) return false;
        foreach (PlayerAction action in fullRunActions.Actions)
        {
            ResponseBinding binding;
            if (!fullRunBindings.TryGetValue(action, out binding)
                || !action.UnfilteredBindings.Contains(binding)) return false;
        }
        return true;
    }
    private void EnsureFullRunBindings(PlayerController player, string reason)
    {
        BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        GungeonActions current = input == null ? null : input.ActiveActions;
        Check(current != null, "FULLRUN current native input exists");
        bool same = object.ReferenceEquals(current, fullRunActions);
        Log("FULLRUN input identity reason=" + reason + " player=" + player.PlayerIDX
            + " generation=" + fullRunBindingGeneration + " same=" + same
            + " registered=" + FullRunBindingsCurrent(player));
        if (same)
        {
            Check(FullRunBindingsCurrent(player), "FULLRUN native bindings remain registered");
            return;
        }
        Check(!combatResponseActive, "FULLRUN cannot rebind during measured input");
        RestoreFullRunBindings();
        fullRunActions = current;
        try
        {
            foreach (PlayerAction action in current.Actions)
            {
                fullRunOriginal.Add(action, new List<BindingSource>(action.UnfilteredBindings));
                action.ClearBindings();
                ResponseBinding binding = new ResponseBinding();
                Check(action.AddBinding(binding), "FULLRUN isolated input binding " + action.Name);
                fullRunBindings.Add(action, binding);
            }
            Check(FullRunBindingsCurrent(player), "FULLRUN bindings target current native input");
            fullRunBindingGeneration++;
        }
        catch
        {
            RestoreFullRunBindings();
            throw;
        }
    }
    private void AssertFullRunBindings(PlayerController player)
    {
        if (!FullRunBindingsCurrent(player))
            throw new InvalidOperationException("Combat response native input bindings changed; generation="
                + fullRunBindingGeneration);
    }
    private void RestoreFullRunBindings()
    {
        foreach (ResponseBinding binding in fullRunBindings.Values)
        { binding.value = 0f; binding.sampled = null; }
        foreach (KeyValuePair<PlayerAction, List<BindingSource>> entry in fullRunOriginal)
        {
            entry.Key.ClearBindings();
            foreach (BindingSource binding in entry.Value) entry.Key.AddBinding(binding);
        }
        fullRunBindings.Clear(); fullRunOriginal.Clear();
        fullRunActions = null;
    }
    private void PrepareFullRunMap(int floor)
    {
        if (!FullRunMode) return;
        fullRunFloorCells.Clear();
        fullRunObstacles.Clear();
        fullRunArrivalChecked = false;
        fullRunRegions = null; fullRunRollEdges.Clear();
        fullRunGoalRoom = null; fullRunGoalReachable = null;
        DungeonData data = GameManager.Instance.Dungeon.data;
        using (StreamWriter terrain = new StreamWriter(Path.Combine(output, "fullrun-terrain-" + floor + ".tsv")))
        {
            terrain.WriteLine("x\ty\ttype\toccupied\tfallingPrevented\ttopWall\troom");
            for (int x = 0; x < data.Width; x++)
                for (int y = 0; y < data.Height; y++)
                {
                    if (!data.CheckInBoundsAndValid(x, y)) continue;
                    CellData cell = data[x, y];
                    RoomHandler room = data.GetAbsoluteRoomFromPosition(new IntVector2(x, y));
                    terrain.WriteLine(x + "\t" + y + "\t" + cell.type + "\t" + cell.isOccupied
                        + "\t" + cell.fallingPrevented + "\t" + data.isTopWall(x, y)
                        + "\t" + data.rooms.IndexOf(room));
                }
        }
        using (StreamWriter map = new StreamWriter(Path.Combine(output, "fullrun-map-" + floor + ".tsv")))
        {
            map.WriteLine("room\tx\ty");
            foreach (RoomHandler room in data.rooms)
            {
                List<Vector2> cells = new List<Vector2>();
                fullRunFloorCells.Add(room, cells);
                for (int x = room.area.basePosition.x + 2; x < room.area.basePosition.x + room.area.dimensions.x - 2; x++)
                    for (int y = room.area.basePosition.y + 2; y < room.area.basePosition.y + room.area.dimensions.y - 2; y++)
                    {
                        if (!data.CheckInBoundsAndValid(x, y) || data[x, y].type != CellType.FLOOR
                            || data.isTopWall(x, y) || data[x, y].isOccupied) continue;
                        cells.Add(new Vector2(x + 0.5f, y + 0.5f));
                        map.WriteLine(data.rooms.IndexOf(room) + "\t" + x + "\t" + y);
                    }
            }
        }
        Log("FULLRUN map known rooms=" + fullRunFloorCells.Count + " floor=" + floor);
    }
    private Vector2 FullRunRoomGoal(RoomHandler room, Vector2 desired)
    {
        List<Vector2> cells;
        if (!fullRunFloorCells.TryGetValue(room, out cells))
            throw new InvalidOperationException("Full-run map missing room");
        Vector2 best = room.area.UnitCenter;
        float distance = float.MaxValue;
        DungeonData data = GameManager.Instance.Dungeon.data;
        bool[,] reachable = null;
        if (combatPlayer != null && combatPlayer.CurrentRoom == room)
        {
            IntVector2 start = combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor);
            if (fullRunGoalRoom != room || fullRunGoalReachable == null
                || !data.CheckInBoundsAndValid(start.x, start.y) || !fullRunGoalReachable[start.x, start.y])
            {
                fullRunGoalReachable = FullRunWalkingReachable(data, start);
                fullRunGoalRoom = room;
            }
            reachable = fullRunGoalReachable;
            if (reachable != null) best = combatPlayer.CenterPosition;
        }
        foreach (Vector2 point in cells)
        {
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            // A target may stand on an island; approach from connected ground and shoot normally.
            if (reachable != null && !reachable[cell.x, cell.y]) continue;
            if (data[cell.x, cell.y].isOccupied || !CombatCellAllowed(cell)) continue;
            float candidate = (point - desired).sqrMagnitude;
            if (candidate < distance) { distance = candidate; best = point; }
        }
        return best;
    }
    private Pathfinding.Path FullRunFindPath(Vector2 from, Vector2 goal, bool allowOccupied)
    {
        int originalLimit = Pathfinding.Pathfinder.MaxSteps;
        try
        {
            // This synchronous test query can span rooms; restore before any game update.
            Pathfinding.Pathfinder.MaxSteps = Math.Max(originalLimit, 512);
            Pathfinding.Path path;
            Pathfinding.Pathfinder.Instance.GetPath(
                from.ToIntVector2(VectorConversions.Floor), goal.ToIntVector2(VectorConversions.Floor), out path,
                new IntVector2(1, 1), CellTypes.FLOOR | CellTypes.PIT,
                delegate(IntVector2 cell) {
                    return FullRunWalkable(GameManager.Instance.Dungeon.data, cell.x, cell.y)
                        && CombatCellAllowed(cell);
                }, null, allowOccupied);
            return path;
        }
        finally { Pathfinding.Pathfinder.MaxSteps = originalLimit; }
    }
    private static bool[,] FullRunWalkingReachable(DungeonData data, IntVector2 start)
    {
        if (!FullRunWalkable(data, start.x, start.y)) return null;
        bool[,] reachable = new bool[data.Width, data.Height];
        Queue<IntVector2> pending = new Queue<IntVector2>();
        IntVector2[] steps = { new IntVector2(1, 0), new IntVector2(-1, 0),
            new IntVector2(0, 1), new IntVector2(0, -1) };
        reachable[start.x, start.y] = true;
        pending.Enqueue(start);
        // Native GetPath visits four neighbours. Ignore occupancy and obstacles here:
        // connected terrain still needs the native query; disconnected terrain cannot pass it.
        while (pending.Count > 0)
        {
            IntVector2 cell = pending.Dequeue();
            foreach (IntVector2 step in steps)
            {
                IntVector2 next = cell + step;
                if (!FullRunWalkable(data, next.x, next.y) || reachable[next.x, next.y]) continue;
                reachable[next.x, next.y] = true;
                pending.Enqueue(next);
            }
        }
        return reachable;
    }
    private IEnumerator SelectFullRunWalkGoal(RoomHandler room, float deadline)
    {
        if (!fullRunArrivalChecked)
        {
            fullRunArrivalChecked = true;
            yield return FullRunLeaveArrivalElevator(deadline);
        }
        List<Vector2> candidates = new List<Vector2>(fullRunFloorCells[room]);
        Vector2 desired = room.area.UnitCenter;
        candidates.Sort(delegate(Vector2 a, Vector2 b) {
            return (a - desired).sqrMagnitude.CompareTo((b - desired).sqrMagnitude);
        });
        yield return SelectFullRunWalkCandidate(candidates, room, deadline);
    }
    private IEnumerator SelectFullRunWalkCandidate(List<Vector2> candidates, RoomHandler room, float deadline)
    {
        int tried = 0, disconnected = 0;
        int originalLimit = Pathfinding.Pathfinder.MaxSteps;
        combatPlayer.forcedInput = Vector2.zero;
        DungeonData data = GameManager.Instance.Dungeon.data;
        bool[,] reachable = FullRunWalkingReachable(data,
            combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor));
        foreach (Vector2 candidate in candidates)
        {
            if (Time.realtimeSinceStartup > deadline)
                throw new TimeoutException("Combat native room walk " + room.GetRoomName());
            combatPathStart = combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor);
            IntVector2 cell = candidate.ToIntVector2(VectorConversions.Floor);
            if (reachable != null && (!data.CheckInBoundsAndValid(cell.x, cell.y) || !reachable[cell.x, cell.y]))
            { disconnected++; continue; }
            if (!CombatCellAllowed(cell)) continue;
            Pathfinding.Path path = FullRunFindPath(combatPlayer.CenterPosition, candidate, false);
            if (path == null || !path.WillReachFinalGoal)
                path = FullRunFindPath(combatPlayer.CenterPosition, candidate, true);
            tried++;
            if (Pathfinding.Pathfinder.MaxSteps != originalLimit)
                throw new InvalidOperationException("Full-run path search limit not restored");
            if (path != null && path.WillReachFinalGoal)
            {
                fullRunWalkGoal = candidate;
                Check(Pathfinding.Pathfinder.MaxSteps == originalLimit, "FULLRUN path search limit restored");
                Log("FULLRUN reachable room goal room=" + room.GetRoomName() + " point=" + candidate
                    + " candidates=" + tried + " disconnected=" + disconnected + " nativeLimit=" + originalLimit);
                yield break;
            }
            // Test at most one candidate per frame, without blocking native input/AI.
            yield return null;
        }
        Log("FULLRUN walking search exhausted room=" + room.GetRoomName()
            + " candidates=" + tried + " disconnected=" + disconnected);
        yield return FullRunCrossPits(candidates, room, deadline);
    }
    private IEnumerator FullRunLeaveArrivalElevator(float deadline)
    {
        ElevatorArrivalController arrival = null;
        foreach (ElevatorArrivalController candidate in UnityEngine.Object.FindObjectsOfType<ElevatorArrivalController>())
            if (candidate.spawnTransform != null && candidate.elevatorFloor != null
                && candidate.elevatorFloor.activeInHierarchy
                && Vector2.Distance(candidate.spawnTransform.position, combatPlayer.CenterPosition) < 6f)
            {
                if (arrival != null) throw new InvalidOperationException("Ambiguous full-run arrival elevator");
                arrival = candidate;
            }
        if (arrival == null) yield break;
        Vector2 from = combatPlayer.CenterPosition;
        Vector2 target = new Vector2(from.x, arrival.spawnTransform.position.y - 6.5f);
        DungeonData data = GameManager.Instance.Dungeon.data;
        // The arrival cabin opens south; a cell route can otherwise select its solid side wall.
        for (float y = from.y; y >= target.y; y -= .25f)
        {
            IntVector2 cell = new Vector2(from.x, y).ToIntVector2(VectorConversions.Floor);
            Check(FullRunWalkable(data, cell.x, cell.y), "FULLRUN arrival exit uses supported terrain");
        }
        Log("FULLRUN arrival exit begin from=" + from + " target=" + target);
        CombatTrigger(false);
        try
        {
            while (combatPlayer.CenterPosition.y > target.y + .2f)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException("Full-run native arrival elevator exit");
                if (combatPlayer.healthHaver.IsDead || Field<bool>("localDowned"))
                    throw new InvalidOperationException("Combat bot downed; survival not passed");
                combatPlayer.usingForcedInput = !combatPlayer.IsInputOverridden;
                combatPlayer.forcedInput = combatPlayer.IsInputOverridden ? Vector2.zero : new Vector2(0f, -1f);
                yield return null;
            }
            Check(!combatPlayer.IsFalling, "FULLRUN arrival exit remains grounded");
            Log("FULLRUN arrival exit complete position=" + combatPlayer.CenterPosition);
        }
        finally
        {
            combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        }
    }
    private static bool FullRunWalkable(DungeonData data, int x, int y)
    {
        if (!data.CheckInBoundsAndValid(x, y)) return false;
        CellData cell = data[x, y];
        if (cell.type == CellType.FLOOR) return true;
        if (cell.type != CellType.PIT) return false;
        if (cell.fallingPrevented) return true;
        if (cell.platforms == null) return false;
        foreach (SpeculativeRigidbody body in cell.platforms)
        {
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
            if (body.PathMode || body.GetComponent<PathMover>() != null) continue;
            PixelCollider collider = body.PrimaryPixelCollider;
            if (collider == null || !collider.Enabled) continue;
            DFGentleBob bob = body.GetComponent<DFGentleBob>();
            if (bob != null)
            {
                int low, high;
                if (FullRunBobOffsets(body, bob, out low, out high)
                    && FullRunSweptPlatformCellPixels(collider, x, y, low, high)) return true;
                continue;
            }
            // Walking topology is cached; even a quantized pause is not stationary support.
            if (body.Velocity.sqrMagnitude != 0f) continue;
            // Cell registration includes edge overlaps; require support across the whole path cell.
            // Native Max is inclusive: position + dimensions - one pixel.
            Vector2 min = collider.UnitBottomLeft, max = collider.UnitTopRight + new Vector2(1f / 16f, 1f / 16f);
            if (min.x <= x && min.y <= y && max.x >= x + 1f && max.y >= y + 1f
                && FullRunPlatformCellPixels(collider, x, y)) return true;
        }
        return false;
    }
    private static bool FullRunBobOffsets(SpeculativeRigidbody body, DFGentleBob bob,
        out int low, out int high)
    {
        low = high = 0;
        bool pathDriven = body.PathMode || body.GetComponent<PathMover>() != null;
        if (pathDriven || bob.GetType() != typeof(DFGentleBob) || !bob.enabled
            || !ReferenceEquals(Member<SpeculativeRigidbody>(bob, "m_rigidbody"), body)
            || Member<object>(bob, "m_control") != null
            || !ReferenceEquals(Member<Transform>(bob, "m_transform"), bob.transform)) return false;
        if (bob.upPixels < 0 || bob.downPixels < 0 || bob.upPixels > 32 || bob.downPixels > 32
            || float.IsNaN(bob.bounceSpeed) || float.IsInfinity(bob.bounceSpeed)
            || float.IsNaN(body.Velocity.sqrMagnitude) || float.IsInfinity(body.Velocity.sqrMagnitude)
            || body.Velocity.x != 0f) return false;
        Vector2 origin = bob.AbsoluteStartPosition, current = bob.transform.position;
        Vector2 delta = current - origin;
        if (float.IsNaN(delta.sqrMagnitude) || float.IsInfinity(delta.sqrMagnitude)
            || Mathf.Abs(delta.x) > 1f / 256f
            || delta.y < -(bob.downPixels + 1f) / 16f || delta.y > (bob.upPixels + 1f) / 16f) return false;
        // Native Update translates the original pixel mask vertically. Round outward so
        // non-grid transform origins cannot lose a possible one-pixel displacement.
        low = Mathf.FloorToInt(-bob.downPixels - delta.y * 16f);
        high = Mathf.CeilToInt(bob.upPixels - delta.y * 16f);
        return true;
    }
    private static bool FullRunSweptPlatformCellPixels(PixelCollider collider, int x, int y,
        int low, int high)
    {
        Vector2 min = collider.UnitBottomLeft + new Vector2(0f, high / 16f);
        Vector2 max = collider.UnitTopRight + new Vector2(1f / 16f, (low + 1f) / 16f);
        if (min.x > x || min.y > y || max.x < x + 1f || max.y < y + 1f) return false;
        for (int px = x * 16; px < (x + 1) * 16; px++)
            for (int py = y * 16; py < (y + 1) * 16; py++)
                for (int offset = low; offset <= high; offset++)
                    if (!collider.ContainsPixel(new IntVector2(px, py - offset))) return false;
        return true;
    }
    private static bool FullRunPlatformCellPixels(PixelCollider collider, int x, int y)
    {
        // Native pit support uses ContainsPixel, not the collider's bounding rectangle.
        for (int px = x * 16; px < (x + 1) * 16; px++)
            for (int py = y * 16; py < (y + 1) * 16; py++)
                if (!collider.ContainsPixel(new IntVector2(px, py))) return false;
        return true;
    }
    private int FullRunRegionAt(Vector2 point)
    {
        IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
        if (cell.x < 0 || cell.y < 0 || cell.x >= fullRunRegions.GetLength(0)
            || cell.y >= fullRunRegions.GetLength(1)) return 0;
        return fullRunRegions[cell.x, cell.y];
    }
    private bool FullRunRollSectionClear(DungeonData data, Vector2 point, Vector2 side, int groundedRegion)
    {
        for (int offset = -1; offset <= 1; offset++)
        {
            Vector2 sample = point + side * offset;
            IntVector2 cell = sample.ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell.x, cell.y) || data[cell.x, cell.y].type == CellType.WALL)
                return false;
            if (!FullRunEndingCellAllowed(cell)) return false;
            if (groundedRegion != 0 && FullRunRegionAt(sample) != groundedRegion) return false;
        }
        return true;
    }
    private static bool FullRunStableSupportPoint(DungeonData data, Vector2 point)
    {
        IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
        if (!data.CheckInBoundsAndValid(cell.x, cell.y)) return false;
        CellData terrain = data[cell.x, cell.y];
        if (terrain.type == CellType.FLOOR) return true;
        if (terrain.type != CellType.PIT) return false;
        if (terrain.fallingPrevented) return true;
        if (terrain.platforms == null) return false;
        IntVector2 pixel = new IntVector2(Mathf.FloorToInt(point.x * 16f),
            Mathf.FloorToInt(point.y * 16f));
        foreach (SpeculativeRigidbody body in terrain.platforms)
        {
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy
                || body.PathMode || body.GetComponent<PathMover>() != null) continue;
            PixelCollider collider = body.PrimaryPixelCollider;
            if (collider == null || !collider.Enabled) continue;
            int low = 0, high = 0;
            DFGentleBob bob = body.GetComponent<DFGentleBob>();
            if (bob != null)
            {
                if (!FullRunBobOffsets(body, bob, out low, out high)) continue;
            }
            else if (body.Velocity.sqrMagnitude != 0f) continue;
            bool supported = true;
            for (int shift = low; shift <= high; shift++)
                if (!collider.ContainsPixel(new IntVector2(pixel.x, pixel.y - shift)))
                { supported = false; break; }
            if (supported) return true;
        }
        return false;
    }
    private bool FullRunGroundedRollSupported(DungeonData data, Vector2 point, Vector2 direction)
    {
        PixelCollider collider = combatPlayer.specRigidbody.PrimaryPixelCollider;
        if (collider == null || !collider.Enabled) return false;
        // HandlePitChecks samples pixel midpoints, not a whole pathfinding cell.
        Vector2 midpoint = new Vector2(1f / 32f, 1f / 32f);
        Vector2 min = point + collider.UnitBottomLeft - combatPlayer.CenterPosition + midpoint;
        Vector2 max = point + collider.UnitTopRight - combatPlayer.CenterPosition + midpoint;
        bool bottomLeft = FullRunStableSupportPoint(data, min);
        bool bottomRight = FullRunStableSupportPoint(data, new Vector2(max.x, min.y));
        bool topLeft = FullRunStableSupportPoint(data, new Vector2(min.x, max.y));
        bool topRight = FullRunStableSupportPoint(data, max);
        // Sufficient (conservative) clearance for RollPitMovementRestrictor:
        // never allow both leading corners to enter unsupported pixels.
        if (direction.x > .01f && !bottomRight && !topRight) return false;
        if (direction.x < -.01f && !bottomLeft && !topLeft) return false;
        if (direction.y > .01f && !topLeft && !topRight) return false;
        if (direction.y < -.01f && !bottomLeft && !bottomRight) return false;
        Vector2 landing = PhysicsEngine.PixelToUnit(combatPlayer.pitHelpers.Landing);
        if (direction.x > .01f) max.x += landing.x;
        if (direction.x < -.01f) min.x -= landing.x;
        if (direction.y > .01f) max.y += landing.y;
        if (direction.y < -.01f) min.y -= landing.y;
        return FullRunStableSupportPoint(data, min)
            || FullRunStableSupportPoint(data, new Vector2(max.x, min.y))
            || FullRunStableSupportPoint(data, new Vector2(min.x, max.y))
            || FullRunStableSupportPoint(data, max)
            || FullRunStableSupportPoint(data, (min + max) * .5f);
    }
    private void BuildFullRunRollGraph()
    {
        if (fullRunRegions != null) return;
        DungeonData data = GameManager.Instance.Dungeon.data;
        fullRunRegions = new int[data.Width, data.Height];
        IntVector2[] steps = { new IntVector2(1, 0), new IntVector2(-1, 0),
            new IntVector2(0, 1), new IntVector2(0, -1) };
        Queue<IntVector2> pending = new Queue<IntVector2>();
        int regions = 0;
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
            {
                if (fullRunRegions[x, y] != 0 || !FullRunWalkable(data, x, y)) continue;
                fullRunRegions[x, y] = ++regions;
                pending.Enqueue(new IntVector2(x, y));
                while (pending.Count > 0)
                {
                    IntVector2 cell = pending.Dequeue();
                    foreach (IntVector2 step in steps)
                    {
                        IntVector2 next = cell + step;
                        if (!FullRunWalkable(data, next.x, next.y) || fullRunRegions[next.x, next.y] != 0) continue;
                        fullRunRegions[next.x, next.y] = regions; pending.Enqueue(next);
                    }
                }
            }
        float distance = combatPlayer.rollStats.GetModifiedDistance(combatPlayer);
        Check(distance > 0f && distance <= 16f, "FULLRUN finite native roll planning distance");
        // QueryGroundedFrame can end flight after 5/9 of roll time. The rest of
        // GetModifiedDistance is ground travel, not additional pit clearance.
        float airDistance = distance * (Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(5f / 9f))
            - Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(0f))) - 0.2f;
        Check(airDistance > 0f && airDistance <= distance, "FULLRUN finite native airborne distance with landing margin");
        Vector2[] rollDirections = { new Vector2(1f, 0f), new Vector2(-1f, 0f),
            new Vector2(0f, 1f), new Vector2(0f, -1f),
            new Vector2(1f, 1f).normalized, new Vector2(-1f, 1f).normalized,
            new Vector2(1f, -1f).normalized, new Vector2(-1f, -1f).normalized,
            new Vector2(2f, 1f).normalized, new Vector2(-2f, 1f).normalized,
            new Vector2(2f, -1f).normalized, new Vector2(-2f, -1f).normalized,
            new Vector2(1f, 2f).normalized, new Vector2(-1f, 2f).normalized,
            new Vector2(1f, -2f).normalized, new Vector2(-1f, -2f).normalized };
        float[] offsets = { 0f, -0.3f, 0.3f };
        int samples = Mathf.CeilToInt(distance * 8f);
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
            {
                if (fullRunRegions[x, y] == 0 || data[x, y].isOccupied || data.isTopWall(x, y)) continue;
                foreach (Vector2 direction in rollDirections)
                    foreach (float offset in offsets)
                    {
                        Vector2 from = new Vector2(x + 0.5f, y + 0.5f) + direction * offset;
                        FullRunRollEdge edge = FullRunRollCandidate(data, from, direction, distance, airDistance, samples);
                        if (edge != null) fullRunRollEdges.Add(edge);
                    }
            }
        int floor = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
        using (StreamWriter trace = new StreamWriter(Path.Combine(output, "fullrun-roll-links-" + floor
            + (fullRunEndingEntered ? "-ending" : "") + ".tsv")))
        {
            trace.WriteLine("fromRegion\ttoRegion\tfromX\tfromY\ttoX\ttoY\tdistance\tsafeAirDistance");
            foreach (FullRunRollEdge edge in fullRunRollEdges)
                trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:R}\t{3:R}\t{4:R}\t{5:R}\t{6:R}\t{7:R}",
                    edge.fromRegion, edge.toRegion, edge.from.x, edge.from.y, edge.to.x, edge.to.y, distance, airDistance));
        }
        Log("FULLRUN roll graph regions=" + regions + " links=" + fullRunRollEdges.Count
            + " nativeDistance=" + distance + " safeAirDistance=" + airDistance);
    }
    private static bool FullRunSnapRollOrigin(Vector2 proposed, PixelCollider hitbox, out Vector2 origin)
    {
        origin = Vector2.zero;
        if (hitbox == null || !hitbox.Enabled) return false;
        Vector2 center = hitbox.UnitCenter;
        if (float.IsNaN(proposed.x) || float.IsInfinity(proposed.x)
            || float.IsNaN(proposed.y) || float.IsInfinity(proposed.y)
            || float.IsNaN(center.x) || float.IsInfinity(center.x)
            || float.IsNaN(center.y) || float.IsInfinity(center.y)) return false;
        // CenterPosition reads integer collider pixels, including odd-size half-pixel offsets.
        // Snap the planning point only; its entire native roll is validated afterwards.
        origin = new Vector2(
            center.x + (float)(Math.Round(((double)proposed.x - center.x) * 16d) / 16d),
            center.y + (float)(Math.Round(((double)proposed.y - center.y) * 16d) / 16d));
        return true;
    }
    private FullRunRollEdge FullRunRollCandidate(DungeonData data, Vector2 from, Vector2 direction,
        float distance, float airDistance, int samples)
    {
        if (!FullRunSnapRollOrigin(from, combatPlayer.specRigidbody.HitboxPixelCollider, out from)) return null;
        int origin = FullRunRegionAt(from);
        if (origin == 0) return null;
        IntVector2 launch = from.ToIntVector2(VectorConversions.Floor);
        Vector2 launchFraction = from - launch.ToVector2();
        if (launchFraction.x < .1f || launchFraction.x > .9f
            || launchFraction.y < .1f || launchFraction.y > .9f) return null;
        if (data[launch.x, launch.y].isOccupied || data.isTopWall(launch.x, launch.y)) return null;
        Vector2 to = from + direction * distance;
        int destination = FullRunRegionAt(to);
        if (destination == 0 || destination == origin) return null;
        if (fullRunEndingEntered
            ? !FullRunGroundedRollSupported(data, from + direction * airDistance, direction)
            : FullRunRegionAt(from + direction * airDistance) != destination) return null;
        IntVector2 landing = to.ToIntVector2(VectorConversions.Floor);
        Vector2 fraction = to - landing.ToVector2();
        if (fraction.x < 0.1f || fraction.x > 0.9f || fraction.y < 0.1f || fraction.y > 0.9f
            || data[landing.x, landing.y].isOccupied
            || data.isTopWall(landing.x, landing.y)) return null;
        // Keep body clearance perpendicular to the roll; never change collision or PIT flags.
        Vector2 side = new Vector2(-direction.y, direction.x) * 0.35f;
        if (FullRunRegionAt(from + side) != origin || FullRunRegionAt(from - side) != origin
            || FullRunRegionAt(to + side) != destination || FullRunRegionAt(to - side) != destination) return null;
        bool crossesPit = false;
        for (int i = 0; i <= samples; i++)
        {
            Vector2 point = Vector2.Lerp(from, to, (float)i / samples);
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            bool grounded = distance * i / samples >= airDistance;
            int groundedRegion = grounded && !fullRunEndingEntered ? destination : 0;
            if (!FullRunRollSectionClear(data, point, side, groundedRegion)) return null;
            if (grounded && fullRunEndingEntered
                && !FullRunGroundedRollSupported(data, point, direction)) return null;
            crossesPit |= data[cell.x, cell.y].type == CellType.PIT && !data[cell.x, cell.y].fallingPrevented;
        }
        return crossesPit ? new FullRunRollEdge { from = from, to = to, direction = direction,
            fromRegion = origin, toRegion = destination } : null;
    }
    private IEnumerator RefineFullRunEndingRollGraph(RoomHandler room, float deadline,
        Func<FullRunRollEdge, bool> acceptCandidate = null, int onlyOrigin = 0, int onlyDestination = 0)
    {
        if (!fullRunEndingEntered) yield break;
        Check(room != null, "FULLRUN ending refinement has native room");
        if (Time.realtimeSinceStartup > deadline)
            throw new TimeoutException("FullRun ending roll refinement");
        DungeonData data = GameManager.Instance.Dungeon.data;
        float distance = combatPlayer.rollStats.GetModifiedDistance(combatPlayer);
        float airDistance = distance * (Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(5f / 9f))
            - Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(0f))) - .2f;
        Check(distance > 0f && distance <= 16f && airDistance > 0f && airDistance <= distance,
            "FULLRUN finite native refined roll distance");
        Dictionary<long, int> counts = new Dictionary<long, int>();
        foreach (FullRunRollEdge edge in fullRunRollEdges)
        {
            long key = ((long)edge.fromRegion << 32) | (uint)edge.toRegion;
            int count; counts.TryGetValue(key, out count); counts[key] = count + 1;
        }
        int reach = Mathf.CeilToInt(distance) + 1;
        Dictionary<int, int> minX = new Dictionary<int, int>();
        Dictionary<int, int> maxX = new Dictionary<int, int>();
        Dictionary<int, int> minY = new Dictionary<int, int>();
        Dictionary<int, int> maxY = new Dictionary<int, int>();
        for (int rx = 0; rx < data.Width; rx++)
            for (int ry = 0; ry < data.Height; ry++)
            {
                int r = fullRunRegions[rx, ry];
                if (r == 0) continue;
                if (acceptCandidate != null && r != onlyOrigin) continue;
                int existing;
                if (!minX.TryGetValue(r, out existing) || rx < existing) minX[r] = rx;
                if (!maxX.TryGetValue(r, out existing) || rx > existing) maxX[r] = rx;
                if (!minY.TryGetValue(r, out existing) || ry < existing) minY[r] = ry;
                if (!maxY.TryGetValue(r, out existing) || ry > existing) maxY[r] = ry;
            }
        Vector2[] angleDirs = new Vector2[120];
        for (int a = 0; a < 120; a++)
        {
            double radians = (a * 3) * Math.PI / 180d;
            angleDirs[a] = new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
        }
        int before = fullRunRollEdges.Count, attempts = 0;
        long slice = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
            {
                int destination = fullRunRegions[x, y];
                if (destination == 0 || data[x, y].isOccupied || data.isTopWall(x, y)) continue;
                if (acceptCandidate != null && destination != onlyDestination) continue;
                // The Forge remains in DungeonData after the native ending warp.
                if (data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room) continue;
                bool nearbyOrigin = false;
                foreach (KeyValuePair<int, int> kvp in minX)
                {
                    int r = kvp.Key;
                    if (r == destination) continue;
                    int pairCount;
                    if (acceptCandidate == null
                        && counts.TryGetValue(((long)r << 32) | (uint)destination, out pairCount)
                        && pairCount >= 16) continue;
                    if (kvp.Value <= x + reach && maxX[r] >= x - reach
                        && minY[r] <= y + reach && maxY[r] >= y - reach)
                    {
                        nearbyOrigin = true;
                        break;
                    }
                }
                if (!nearbyOrigin) continue;
                // Landing-centred sub-cell positions cover narrow curved platforms that
                // a cell-centre launch plus three longitudinal offsets can miss.
                for (int px = 2; px <= 14; px += 2)
                    for (int py = 2; py <= 14; py += 2)
                        for (int angle = 0; angle < 360; angle += 3)
                        {
                            if ((attempts++ & 63) == 0)
                            {
                                if (Time.realtimeSinceStartup > deadline)
                                    throw new TimeoutException("FullRun ending roll refinement");
                                if ((System.Diagnostics.Stopwatch.GetTimestamp() - slice) * 1000d
                                    / System.Diagnostics.Stopwatch.Frequency >= 2d)
                                {
                                    yield return null;
                                    slice = System.Diagnostics.Stopwatch.GetTimestamp();
                                }
                            }
                            Vector2 direction = angleDirs[angle / 3];
                            Vector2 to = new Vector2(x + px / 16f, y + py / 16f);
                            Vector2 from = to - direction * distance;
                            int origin = FullRunRegionAt(from);
                            if (origin == 0 || origin == destination) continue;
                            if (acceptCandidate != null && origin != onlyOrigin) continue;
                            if (data.GetAbsoluteRoomFromPosition(from.ToIntVector2(VectorConversions.Floor)) != room)
                                continue;
                            long key = ((long)origin << 32) | (uint)destination;
                            int count; counts.TryGetValue(key, out count);
                            if (acceptCandidate == null)
                            {
                                if (count >= 16) continue;
                            }
                            FullRunRollEdge edge = FullRunRollCandidate(data, from, direction, distance,
                                airDistance, Mathf.CeilToInt(distance * 16f));
                            if (edge == null) continue;
                            // Stream further candidates without growing the cached graph.
                            // The caller still checks native walking and the current envelope.
                            if (acceptCandidate != null)
                            {
                                if (acceptCandidate(edge)) yield break;
                                yield return null;
                                slice = System.Diagnostics.Stopwatch.GetTimestamp();
                                continue;
                            }
                            bool duplicate = false;
                            foreach (FullRunRollEdge existing in fullRunRollEdges)
                                if (existing.from == edge.from && existing.to == edge.to)
                                { duplicate = true; break; }
                            if (duplicate) continue;
                            fullRunRollEdges.Add(edge); counts[key] = count + 1;
                        }
            }
        if (acceptCandidate != null) yield break;
        using (StreamWriter trace = new StreamWriter(Path.Combine(output, "fullrun-roll-refined-ending.tsv")))
        {
            trace.WriteLine("fromRegion\ttoRegion\tfromX\tfromY\ttoX\ttoY");
            for (int i = before; i < fullRunRollEdges.Count; i++)
            {
                FullRunRollEdge edge = fullRunRollEdges[i];
                trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:R}\t{3:R}\t{4:R}\t{5:R}",
                    edge.fromRegion, edge.toRegion, edge.from.x, edge.from.y, edge.to.x, edge.to.y));
            }
        }
        Log("FULLRUN ending roll refinement attempts=" + attempts + " added=" + (fullRunRollEdges.Count - before));
    }
    private static bool FullRunPlatformEnvelopeClear(Vector2 from, Vector2 to, Vector2 playerMin,
        Vector2 playerMax, Vector2 platformMin, Vector2 platformMax, float speed, float duration)
    {
        if (float.IsNaN(speed) || float.IsInfinity(speed) || speed < 0f
            || float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f) return false;
        // A direction-independent bound also covers a platform reversing during the roll.
        float travel = speed * duration + 0.15f;
        return Math.Max(from.x, to.x) + playerMax.x < platformMin.x - travel
            || Math.Min(from.x, to.x) + playerMin.x > platformMax.x + travel
            || Math.Max(from.y, to.y) + playerMax.y < platformMin.y - travel
            || Math.Min(from.y, to.y) + playerMin.y > platformMax.y + travel;
    }
    private static int FullRunBobTargetPixels(DFGentleBob bob, float phase)
    {
        return Mathf.RoundToInt(Mathf.Lerp(bob.upPixels, -bob.downPixels,
            Mathf.SmoothStep(0f, 1f, Mathf.PingPong(phase, 1f))));
    }
    private static bool FullRunBobCarryPixels(SpeculativeRigidbody body, DFGentleBob bob,
        float duration, out int down, out int up)
    {
        down = up = 0;
        int low, high;
        if (!FullRunBobOffsets(body, bob, out low, out high)
            || float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f
            || duration > 4f || bob.bounceSpeed < 0f || bob.BobDuringBossIntros) return false;
        float phase = Member<float>(bob, "t");
        float end = phase + duration * bob.bounceSpeed;
        // Native t==0 randomizes on the next Update. Large/unknown phases cannot
        // support a useful floating-point forecast; leave the roll unapproved.
        if (float.IsNaN(phase) || float.IsInfinity(phase) || phase <= 0f
            || end >= 65536f || end < phase || end - phase > 8f) return false;
        float current = (bob.transform.position.y - bob.AbsoluteStartPosition.y) * 16f;
        float positive = 0f, negative = 0f;
        float target = FullRunBobTargetPixels(bob, phase);
        positive += Math.Max(0f, target - current);
        negative += Math.Max(0f, current - target);
        float previous = target;
        // Sum signed variation, not endpoint displacement: native contacts may
        // carry only part of either half-cycle, including across a reversal.
        for (int turn = Mathf.FloorToInt(phase) + 1; turn < end; turn++)
        {
            target = FullRunBobTargetPixels(bob, turn);
            positive += Math.Max(0f, target - previous);
            negative += Math.Max(0f, previous - target);
            previous = target;
        }
        target = FullRunBobTargetPixels(bob, end);
        positive += Math.Max(0f, target - previous);
        negative += Math.Max(0f, previous - target);
        // Retain a pixel on each side for native quantization/phase rounding.
        down = Mathf.CeilToInt(negative) + 1;
        up = Mathf.CeilToInt(positive) + 1;
        return true;
    }
    private bool FullRunCarriedRollPathClear(Vector2 from, Vector2 to, int down, int up)
    {
        // Keep the unchanged .65 native landing assertion, .04 launch tolerance,
        // and one pixel of rounding within the predicted error budget.
        fullRunRollRejection = "carried-bounds-or-regions";
        if (down < 0 || up < 0 || down > 8 || up > 8 || fullRunRegions == null) return false;
        DungeonData data = GameManager.Instance.Dungeon.data;
        int destination = FullRunRegionAt(to), origin = FullRunRegionAt(from);
        fullRunRollRejection = "carried-endpoint-region";
        if (origin == 0 || destination == 0) return false;
        float distance = combatPlayer.rollStats.GetModifiedDistance(combatPlayer);
        fullRunRollRejection = "carried-roll-distance";
        if (float.IsNaN(distance) || float.IsInfinity(distance) || distance <= 0f
            || Math.Abs(Vector2.Distance(from, to) - distance) > .04f) return false;
        Vector2 direction = (to - from).normalized;
        Vector2 side = new Vector2(-direction.y, direction.x) * .35f;
        float airDistance = distance * (Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(5f / 9f))
            - Mathf.Clamp01(combatPlayer.rollStats.speed.Evaluate(0f))) - .2f;
        fullRunRollRejection = "carried-air-distance";
        if (float.IsNaN(airDistance) || airDistance <= 0f || airDistance > distance) return false;
        int samples = Mathf.CeilToInt(distance * 16f);
        for (int i = 0; i <= samples; i++)
            for (int shift = -down; shift <= up; shift++)
            {
                Vector2 point = Vector2.Lerp(from, to, (float)i / samples) + new Vector2(0f, shift / 16f);
                bool landing = distance * i / samples >= airDistance;
                int grounded = i == 0 ? origin : landing && !fullRunEndingEntered ? destination : 0;
                fullRunRollRejection = "carried-section-clearance";
                if (!FullRunRollSectionClear(data, point, side, grounded)) return false;
                fullRunRollRejection = "carried-ending-support";
                if (landing && fullRunEndingEntered
                    && !FullRunGroundedRollSupported(data, point, direction)) return false;
                if (grounded != 0)
                {
                    IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
                    fullRunRollRejection = "carried-grounded-occupied";
                    if (data[cell.x, cell.y].isOccupied || data.isTopWall(cell.x, cell.y)) return false;
                }
            }
        return true;
    }
    private static bool FullRunTrapPathBounds(SpeculativeRigidbody body, PathMover mover,
        out Vector2 min, out Vector2 max)
    {
        min = max = Vector2.zero;
        if (mover == null || mover.GetType() != typeof(PathMover) || mover.Path == null
            || mover.Path.nodes == null || mover.Path.nodes.Count < 2 || mover.RoomHandler == null
            || mover.IsUsingAlternateTargets || mover.OnNodeReached != null
            || (!body.PathMode && body.Velocity.sqrMagnitude != 0f)) return false;
        Vector2 origin = body.Position.UnitPosition;
        // Include the current origin/target and every node, not just the current velocity.
        // This retains reversals and corners; alternate/custom paths keep the broad bound.
        for (int i = -1; i < mover.Path.nodes.Count; i++)
        {
            if (i >= 0 && mover.Path.nodes[i].UsesAlternateTarget) return false;
            Vector2 point = i < 0 ? (body.PathMode ? PhysicsEngine.PixelToUnit(body.PathTarget) : origin)
                : mover.GetPositionOfNode(i);
            Vector2 delta = point - origin;
            if (float.IsNaN(delta.sqrMagnitude) || float.IsInfinity(delta.sqrMagnitude)) return false;
            min = new Vector2(Math.Min(min.x, delta.x), Math.Min(min.y, delta.y));
            max = new Vector2(Math.Max(max.x, delta.x), Math.Max(max.y, delta.y));
        }
        Vector2 pixel = new Vector2(1f / 16f, 1f / 16f);
        min -= pixel; max += pixel;
        return true;
    }
    private float fullRunTrapLogAt;
    private string fullRunRollRejection;
    private bool FullRunSolidBodyRollClear(Vector2 from, Vector2 to, int carryDown, int carryUp, float duration)
    {
        // Candidate positions need not equal the player's current position. A native
        // RigidbodyCast here would cast from the WRONG origin. Read native collider
        // bounds/masks instead and conservatively sweep each eligible body's bounds;
        // never move the player or a collider just to perform a planning query.
        SpeculativeRigidbody player = combatPlayer.specRigidbody;
        foreach (SpeculativeRigidbody body in UnityEngine.Object.FindObjectsOfType<SpeculativeRigidbody>())
        {
            if (body == null || body == player || !body.enabled || !body.gameObject.activeInHierarchy
                || !body.CollideWithOthers || body.PixelColliders == null) continue;
            float speed = Mathf.Max(body.Velocity.magnitude, body.PathMode ? Mathf.Abs(body.PathSpeed) : 0f);
            PathMover mover = body.GetComponent<PathMover>();
            if (mover != null) speed = Mathf.Max(speed, mover.AbsPathSpeed);
            foreach (PixelCollider mine in player.PixelColliders)
            {
                if (mine == null || !mine.Enabled || mine.IsTrigger) continue;
                Vector2 min = mine.UnitBottomLeft - combatPlayer.CenterPosition - new Vector2(0f, carryDown / 16f);
                Vector2 max = mine.UnitTopRight - combatPlayer.CenterPosition + new Vector2(0f, carryUp / 16f);
                foreach (PixelCollider other in body.PixelColliders)
                {
                    if (other == null || !other.Enabled || other.IsTrigger
                        || !mine.CanCollideWith(other, true)) continue;
                    if (FullRunPlatformEnvelopeClear(from, to, min, max,
                        other.UnitBottomLeft, other.UnitTopRight, speed, duration)) continue;
                    fullRunRollRejection = "solid-body-envelope";
                    if (Time.realtimeSinceStartup >= fullRunTrapLogAt)
                    {
                        fullRunTrapLogAt = Time.realtimeSinceStartup + 1f;
                        Log("FULLRUN solid body blocks roll name=" + body.name + " layer=" + other.CollisionLayer
                            + " min=" + other.UnitBottomLeft + " max=" + other.UnitTopRight
                            + " from=" + from + " to=" + to + " speedBound=" + speed);
                    }
                    return false;
                }
            }
        }
        return true;
    }
    private bool FullRunRollPlatformsClear(Vector2 from, Vector2 to)
    {
        fullRunRollRejection = "no-primary-collider";
        PixelCollider playerCollider = combatPlayer.specRigidbody.PrimaryPixelCollider;
        if (playerCollider == null) return false;
        Vector2 playerMin = playerCollider.UnitBottomLeft - combatPlayer.CenterPosition;
        Vector2 playerMax = playerCollider.UnitTopRight - combatPlayer.CenterPosition;
        float duration = combatPlayer.rollStats.GetModifiedTime(combatPlayer) + 0.1f;
        MovingPlatform[] platforms = UnityEngine.Object.FindObjectsOfType<MovingPlatform>();
        HashSet<SpeculativeRigidbody> carriers = new HashSet<SpeculativeRigidbody>();
        int carryDown = 0, carryUp = 0;
        // Expand to a fixed point: one carrier can shift the player into another
        // platform which did not intersect the nominal roll.
        bool changed;
        do
        {
            changed = false;
            foreach (MovingPlatform platform in platforms)
            {
                SpeculativeRigidbody body = platform.specRigidbody;
                if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
                PixelCollider collider = body.PrimaryPixelCollider;
                if (collider == null || !collider.Enabled) continue;
                DFGentleBob bob = body.GetComponent<DFGentleBob>();
                if (bob == null) continue;
                int low, high;
                fullRunRollRejection = "bob-offsets";
                if (!FullRunBobOffsets(body, bob, out low, out high)) return false;
                if (carriers.Contains(body) || FullRunPlatformEnvelopeClear(from, to,
                    playerMin - new Vector2(0f, carryDown / 16f),
                    playerMax + new Vector2(0f, carryUp / 16f),
                    collider.UnitBottomLeft + new Vector2(0f, low / 16f),
                    collider.UnitTopRight + new Vector2(0f, high / 16f), 0f, duration)) continue;
                int down, up;
                fullRunRollRejection = "bob-carry";
                if (!FullRunBobCarryPixels(body, bob, duration, out down, out up)) return false;
                carryDown += down; carryUp += up; carriers.Add(body); changed = true;
                fullRunRollRejection = "carry-range";
                if (carryDown > 8 || carryUp > 8) return false;
            }
        } while (changed);
        if (carriers.Count != 0)
        {
            fullRunRollRejection = combatPlayer.specRigidbody.ImpartedPixelsToMove != IntVector2.Zero
                ? "carried-pending-pixels" : combatPlayer.DodgeRollIsBlink ? "carried-blink"
                : combatPlayer.IsSlidingOverSurface ? "carried-sliding" : "carried-predodge-delay";
            if (combatPlayer.specRigidbody.ImpartedPixelsToMove != IntVector2.Zero
                || combatPlayer.DodgeRollIsBlink || combatPlayer.IsSlidingOverSurface
                || combatPlayer.rollStats.hasPreDodgeDelay
                || !FullRunCarriedRollPathClear(from, to, carryDown, carryUp)) return false;
            playerMin -= new Vector2(0f, carryDown / 16f);
            playerMax += new Vector2(0f, carryUp / 16f);
        }
        foreach (MovingPlatform platform in platforms)
        {
            SpeculativeRigidbody body = platform.specRigidbody;
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
            PixelCollider collider = body.PrimaryPixelCollider;
            if (collider == null || !collider.Enabled) continue;
            PathMover mover = platform.GetComponent<PathMover>();
            DFGentleBob bob = body.GetComponent<DFGentleBob>();
            if (bob != null)
            {
                // The fixed-point pass checked every bob against the expanded path.
                continue;
            }
            // An undriven stationary bridge cannot carry the player away from the planned landing.
            if (!body.PathMode && mover == null && body.Velocity.sqrMagnitude == 0f) continue;
            float speed = Mathf.Max(body.Velocity.magnitude, body.PathMode ? Mathf.Abs(body.PathSpeed) : 0f);
            if (mover != null) speed = Mathf.Max(speed, mover.AbsPathSpeed);
            fullRunRollRejection = "moving-platform-envelope";
            if (!FullRunPlatformEnvelopeClear(from, to, playerMin, playerMax,
                collider.UnitBottomLeft, collider.UnitTopRight, speed, duration)) return false;
        }
        foreach (PixelCollider collider in combatPlayer.specRigidbody.PixelColliders)
        {
            if (collider == null || !collider.Enabled) continue;
            Vector2 min = collider.UnitBottomLeft - combatPlayer.CenterPosition - new Vector2(0f, carryDown / 16f);
            Vector2 max = collider.UnitTopRight - combatPlayer.CenterPosition + new Vector2(0f, carryUp / 16f);
            playerMin = new Vector2(Math.Min(playerMin.x, min.x), Math.Min(playerMin.y, min.y));
            playerMax = new Vector2(Math.Max(playerMax.x, max.x), Math.Max(playerMax.y, max.y));
        }
        // Native pathing traps apply knockback before checking the player's invulnerability.
        foreach (PathingTrapController trap in UnityEngine.Object.FindObjectsOfType<PathingTrapController>())
        {
            SpeculativeRigidbody body = trap.specRigidbody;
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy || trap.damage <= 0f) continue;
            fullRunRollRejection = "trap-colliders";
            if (body.PixelColliders == null || body.PixelColliders.Count == 0) return false;
            PathMover mover = trap.GetComponent<PathMover>();
            float speed = Math.Max(body.Velocity.magnitude, body.PathMode ? Math.Abs(body.PathSpeed) : 0f);
            if (mover != null) speed = Math.Max(speed, mover.AbsPathSpeed);
            Vector2 pathMin = Vector2.zero, pathMax = Vector2.zero;
            float travel = speed * duration;
            bool boundedPath = !float.IsNaN(travel) && !float.IsInfinity(travel) && travel >= 0f
                && FullRunTrapPathBounds(body, mover, out pathMin, out pathMax);
            foreach (PixelCollider collider in body.PixelColliders)
            {
                if (collider == null || !collider.Enabled) continue;
                Vector2 min = collider.UnitBottomLeft, max = collider.UnitTopRight;
                if (boundedPath)
                {
                    min += new Vector2(Math.Max(-travel, pathMin.x), Math.Max(-travel, pathMin.y));
                    max += new Vector2(Math.Min(travel, pathMax.x), Math.Min(travel, pathMax.y));
                }
                if (!FullRunPlatformEnvelopeClear(from, to, playerMin, playerMax,
                    min, max, boundedPath ? 0f : speed, duration))
                {
                    fullRunRollRejection = "trap-envelope";
                    if (Time.realtimeSinceStartup >= fullRunTrapLogAt)
                    {
                        fullRunTrapLogAt = Time.realtimeSinceStartup + 1f;
                        Log("FULLRUN trap blocks roll name=" + body.name + " min=" + collider.UnitBottomLeft
                            + " max=" + collider.UnitTopRight + " velocity=" + body.Velocity
                            + " speedBound=" + speed + " duration=" + duration + " from=" + from + " to=" + to
                            + " boundedPath=" + boundedPath + " pathMin=" + pathMin + " pathMax=" + pathMax);
                    }
                    return false;
                }
            }
        }
        if (carriers.Count != 0)
        {
            Log("FULLRUN carry forecast from=" + from + " to=" + to
                + " duration=" + duration + " downPixels=" + carryDown + " upPixels=" + carryUp
                + " carriers=" + carriers.Count);
            foreach (SpeculativeRigidbody body in carriers)
            {
                DFGentleBob bob = body.GetComponent<DFGentleBob>();
                Log("FULLRUN carry source name=" + body.name + " phase=" + Member<float>(bob, "t")
                    + " speed=" + bob.bounceSpeed + " upPixels=" + bob.upPixels + " downPixels=" + bob.downPixels
                    + " origin=" + bob.AbsoluteStartPosition + " current=" + bob.transform.position
                    + " velocity=" + body.Velocity);
            }
        }
        if (fullRunEndingEntered && !FullRunSolidBodyRollClear(from, to, carryDown, carryUp, duration)) return false;
        fullRunRollRejection = null;
        return true;
    }
    private IEnumerator SelectFullRunRollLaunch(Vector2 here, List<FullRunRollEdge> options,
        float deadline, Action<FullRunRollEdge> accept)
    {
        Dictionary<string, int> rejections = new Dictionary<string, int>();
        int samples = 0;
        while (true)
        {
            bool reachable = false;
            foreach (FullRunRollEdge option in options)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    foreach (KeyValuePair<string, int> rejected in rejections)
                        Log("FULLRUN roll rejection summary reason=" + rejected.Key + " count=" + rejected.Value);
                    throw new TimeoutException("FullRun roll route selection");
                }
                string reason = "walk-unreachable";
                Pathfinding.Path path = FullRunFindPath(here, option.from, true);
                if (path != null && path.WillReachFinalGoal)
                {
                    reachable = true;
                    // A geometric edge is not yet a launch: reject its current carried
                    // trajectory before committing to it. Try the other exact native
                    // candidates rather than waiting out the deadline on the nearest one.
                    if (FullRunRollPlatformsClear(option.from, option.to))
                    {
                        accept(option);
                        yield break;
                    }
                    reason = fullRunRollRejection ?? "unknown-envelope";
                }
                int count;
                rejections.TryGetValue(reason, out count);
                rejections[reason] = count + 1;
                // Capture each reason's first candidate, with a hard per-selection log bound.
                if (count == 0 && samples++ < 8)
                    Log("FULLRUN roll rejected reason=" + reason + " here=" + here
                        + " from=" + option.from + " to=" + option.to
                        + " preDelayEnabled=" + combatPlayer.rollStats.hasPreDodgeDelay
                        + " preDelaySeconds=" + combatPlayer.rollStats.preDodgeDelay);
                // Bound native path/envelope queries to one rejected candidate per frame.
                yield return null;
            }
            if (fullRunEndingEntered && options.Count > 0)
            {
                bool found = false;
                RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    here.ToIntVector2(VectorConversions.Floor));
                yield return RefineFullRunEndingRollGraph(room, deadline,
                    delegate(FullRunRollEdge option)
                    {
                        var path = FullRunFindPath(here, option.from, true);
                        if (path == null || !path.WillReachFinalGoal) return false;
                        reachable = true;
                        if (!FullRunRollPlatformsClear(option.from, option.to)) return false;
                        accept(option);
                        found = true;
                        return true;
                    }, options[0].fromRegion, options[0].toRegion);
                if (found) yield break;
            }
            if (!reachable) throw new InvalidOperationException("Native walking cannot reach roll launch");
            // The bob phase can change. No safe candidate means wait/retry, never relax
            // the envelope, extend the deadline or manufacture a roll.
            yield return null;
        }
    }

    private float fullRunRollWalkLogAt;
    private void ObserveFullRunRollWalk(Vector2 goal, string phase)
    {
        float now = Time.realtimeSinceStartup;
        if (now < fullRunRollWalkLogAt) return;
        fullRunRollWalkLogAt = now + 1f;
        Vector2 here = combatPlayer.CenterPosition, input = combatPlayer.forcedInput;
        SpeculativeRigidbody body = combatPlayer.specRigidbody;
        Log(string.Format(CultureInfo.InvariantCulture,
            "FULLRUN roll-walk phase={0} here={1:R},{2:R} goal={3:R},{4:R} distance={5:R}"
            + " forced={6} input={7:R},{8:R} override={9} falling={10} ghost={11} rejection={12}"
            + " nativeInput={13} accepting={14} rolling={15} clip={16}",
            phase, here.x, here.y, goal.x, goal.y, Vector2.Distance(here, goal),
            combatPlayer.usingForcedInput, input.x, input.y, combatPlayer.IsInputOverridden,
            combatPlayer.IsFalling, combatPlayer.IsGhost, fullRunRollRejection ?? "none",
            combatPlayer.CurrentInputState, combatPlayer.AcceptingNonMotionInput, combatPlayer.IsDodgeRolling,
            combatPlayer.spriteAnimator == null || combatPlayer.spriteAnimator.CurrentClip == null
                ? "missing" : combatPlayer.spriteAnimator.CurrentClip.name));
        if (body == null) { Log("FULLRUN roll-walk body=missing"); return; }
        Vector2 position = body.Position.UnitPosition, velocity = body.Velocity;
        Log(string.Format(CultureInfo.InvariantCulture,
            "FULLRUN roll-walk body enabled={0} position={1:R},{2:R} velocity={3:R},{4:R}"
            + " imparted={5},{6} hitbox={7}",
            body.enabled, position.x, position.y, velocity.x, velocity.y,
            body.ImpartedPixelsToMove.x, body.ImpartedPixelsToMove.y,
            body.HitboxPixelCollider == null ? "missing" : body.HitboxPixelCollider.Enabled.ToString()));
    }
    private static bool FullRunRollControlReady(PlayerController player, DungeonData data)
    {
        return player != null && data != null && GameManager.Instance != null
            && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data == data
            && !GameManager.Instance.IsLoadingLevel && player.healthHaver != null
            && !player.healthHaver.IsDead && !player.IsFalling && !player.IsGhost
            && !player.IsInputOverridden && !player.IsDodgeRolling
            && ((player.CurrentInputState == PlayerInputState.AllInput && player.AcceptingNonMotionInput)
                || (player.CurrentInputState == PlayerInputState.FoyerInputOnly
                    && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES
                    && !GameManager.Instance.PreventPausing))
            && player.specRigidbody != null && player.specRigidbody.enabled;
    }
    private IEnumerator WalkFullRunRollLaunch(Vector2 origin, Vector2 destination, float deadline)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        CombatTrigger(false); combatPlayer.usingForcedInput = true;
        combatPlayer.forcedInput = Vector2.zero;
        // Leave the potentially expensive planning frame before applying walking input.
        yield return null;
        float nextPlatformWaitLog = 0f;
        float prevStepAt = Time.realtimeSinceStartup, smoothedDt = 0f, estSpeed = 11f;
        while (true)
        {
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FullRun walk to roll launch");
            float nowStep = Time.realtimeSinceStartup;
            float stepDt = nowStep - prevStepAt;
            prevStepAt = nowStep;
            if (stepDt > 0f && stepDt < 0.5f)
                smoothedDt = smoothedDt <= 0f ? stepDt : Mathf.Max(stepDt, smoothedDt * 0.7f);
            if (combatPlayer.specRigidbody != null && combatPlayer.forcedInput.sqrMagnitude > 0.25f)
            {
                float measured = combatPlayer.specRigidbody.Velocity.magnitude / combatPlayer.forcedInput.magnitude;
                if (!float.IsNaN(measured) && !float.IsInfinity(measured) && measured > estSpeed && measured <= 25f)
                    estSpeed = measured;
            }
            if (!FullRunRollControlReady(combatPlayer, data))
            {
                CombatTrigger(false); combatPlayer.usingForcedInput = true;
                combatPlayer.forcedInput = Vector2.zero;
                ObserveFullRunRollWalk(origin, "native-recovery");
                yield return null;
                continue;
            }
            Vector2 here = combatPlayer.CenterPosition;
            if (Vector2.Distance(here, origin) <= 0.04f)
            {
                CombatTrigger(false); combatPlayer.usingForcedInput = true;
                combatPlayer.forcedInput = Vector2.zero;
                if (FullRunRollPlatformsClear(here, destination)) yield break;
                ObserveFullRunRollWalk(origin, "clearance");
                if (Time.realtimeSinceStartup >= nextPlatformWaitLog)
                {
                    nextPlatformWaitLog = Time.realtimeSinceStartup + 1f;
                    Log("FULLRUN waiting for platform/trap roll clearance from=" + here + " to=" + destination);
                }
                yield return null;
                continue;
            }
            float rampRadius = Mathf.Max(0.3f, estSpeed * smoothedDt * 1.4f);
            if (Vector2.Distance(here, origin) < Mathf.Max(0.9f, rampRadius) && CombatClearLine(here, origin))
            {
                CombatTrigger(false); combatPlayer.usingForcedInput = true;
                Vector2 delta = origin - here;
                combatPlayer.forcedInput = delta.normalized * Mathf.Min(1f, delta.magnitude / rampRadius);
            }
            else CombatTick("walk-to-roll", origin);
            ObserveFullRunRollWalk(origin, "approach");
            yield return null;
        }
    }
    private IEnumerator FullRunCrossPits(List<Vector2> candidates, RoomHandler room, float deadline)
    {
        CombatTrigger(false); combatPlayer.usingForcedInput = true;
        combatPlayer.forcedInput = Vector2.zero;
        yield return null;
        foreach (MovingPlatform platform in UnityEngine.Object.FindObjectsOfType<MovingPlatform>())
        {
            SpeculativeRigidbody body = platform.specRigidbody;
            if (body == null) continue;
            PixelCollider collider = body.PrimaryPixelCollider;
            PathMover mover = platform.GetComponent<PathMover>();
            DFGentleBob bob = platform.GetComponent<DFGentleBob>();
            Log("FULLRUN platform name=" + body.name + " enabled=" + body.enabled
                + " active=" + body.gameObject.activeInHierarchy + " velocity=" + body.Velocity
                + " pathMode=" + body.PathMode + " pathSpeed=" + body.PathSpeed
                + " mover=" + (mover != null) + " moverSpeed=" + (mover == null ? 0f : mover.AbsPathSpeed)
                + " bob=" + (bob == null ? "none" : bob.GetType().FullName
                    + " enabled=" + bob.enabled + " upPixels=" + bob.upPixels
                    + " downPixels=" + bob.downPixels + " speed=" + bob.bounceSpeed
                    + " origin=" + bob.AbsoluteStartPosition + " current=" + bob.transform.position)
                + " staticForPitfall=" + platform.StaticForPitfall
                + " collider=" + (collider == null ? "none" : "enabled=" + collider.Enabled
                    + " min=" + collider.UnitBottomLeft + " max=" + collider.UnitTopRight));
        }
        BuildFullRunRollGraph();
        yield return RefineFullRunEndingRollGraph(room, deadline);
        int start = FullRunRegionAt(combatPlayer.CenterPosition);
        Dictionary<int, int> previous = new Dictionary<int, int>();
        Queue<int> pending = new Queue<int>();
        previous[start] = -1; pending.Enqueue(start);
        while (pending.Count > 0)
        {
            int region = pending.Dequeue();
            foreach (FullRunRollEdge edge in fullRunRollEdges)
                if (edge.fromRegion == region && !previous.ContainsKey(edge.toRegion))
                { previous[edge.toRegion] = region; pending.Enqueue(edge.toRegion); }
        }
        int destination = 0;
        foreach (Vector2 candidate in candidates)
        {
            int region = FullRunRegionAt(candidate);
            if (region == 0 || region == start || !previous.ContainsKey(region)) continue;
            destination = region; fullRunWalkGoal = candidate; break;
        }
        if (destination == 0) throw new InvalidOperationException("No walking or native-roll route: " + room.GetRoomName());
        Log("FULLRUN roll route room=" + room.GetRoomName() + " from=" + combatPlayer.CenterPosition
            + " startRegion=" + start + " goal=" + fullRunWalkGoal + " destinationRegion=" + destination);
        List<int> route = new List<int>();
        for (int region = destination; region != start; region = previous[region]) route.Add(region);
        route.Reverse();
        foreach (int next in route)
        {
            Vector2 here = combatPlayer.CenterPosition;
            int region = FullRunRegionAt(here);
            List<FullRunRollEdge> options = fullRunRollEdges.FindAll(delegate(FullRunRollEdge edge) {
                return edge.fromRegion == region && edge.toRegion == next;
            });
            options.Sort(delegate(FullRunRollEdge a, FullRunRollEdge b) {
                return (a.from - here).sqrMagnitude.CompareTo((b.from - here).sqrMagnitude);
            });
            FullRunRollEdge selected = null;
            combatPathStart = here.ToIntVector2(VectorConversions.Floor);
            yield return SelectFullRunRollLaunch(here, options, deadline,
                delegate(FullRunRollEdge option) { selected = option; });
            Log("FULLRUN ready roll candidate from=" + selected.from + " to=" + selected.to
                + " alternatives=" + options.Count);
            combatPath.Clear(); combatPathAt = 0; combatAvoidUntil = 0;
            combatProgressAt = Time.realtimeSinceStartup;
            IEnumerator approach = WalkFullRunRollLaunch(selected.from, selected.to, deadline);
            while (approach.MoveNext()) yield return approach.Current;
            CombatTrigger(false); combatPlayer.forcedInput = Vector2.zero;
            // The engine otherwise multiplies roll speed by the forced-input vector.
            combatPlayer.usingForcedInput = false;
            Vector2 launch = combatPlayer.CenterPosition;
            Vector2 launchTransform = combatPlayer.transform.position;
            Check(combatPlayer.ForceStartDodgeRoll(selected.direction), "FULLRUN native pit roll started");
            combatRolls++;
            float nextRollTrace = 0f;
            SpeculativeRigidbody rollBody = combatPlayer.specRigidbody;
            fullRunRollPhysicsRows = 0;
            fullRunRollPositionWrites = 0;
            fullRunRollCarrierWrites = 0;
            fullRunRollKnockbacks = 0;
            fullRunRollRestrictions = 0;
            fullRunRollCollisions = 0;
            fullRunRollObservedBody = rollBody;
            Log("FULLRUN roll native-state state=" + Member<object>(combatPlayer, "m_dodgeRollState")
                + " timer=" + Member<float>(combatPlayer, "m_dodgeRollTimer")
                + " duration=" + combatPlayer.rollStats.GetModifiedTime(combatPlayer)
                + " primary=" + rollBody.PrimaryPixelCollider.UnitBottomLeft + "->" + rollBody.PrimaryPixelCollider.UnitTopRight);
            if (rollBody.MovementRestrictor != null)
                foreach (Delegate restriction in rollBody.MovementRestrictor.GetInvocationList())
                    Log("FULLRUN roll restrictor=" + restriction.Method.DeclaringType.FullName + "." + restriction.Method.Name);
            fullRunRollPreviousPost = rollBody.Position.UnitPosition;
            rollBody.OnPreMovement += ObserveFullRunPreMovement;
            rollBody.OnPostRigidbodyMovement += ObserveFullRunPostMovement;
            // ReleaseCombatInput intentionally removes the combat observer on entering
            // EndTimes. Own this read-only observer for each roll, not for combat input.
            rollBody.OnCollision += ObserveFullRunRollCollision;
            try
            {
                while (combatPlayer.IsDodgeRolling)
                {
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FullRun native pit roll");
                    if (Time.realtimeSinceStartup >= nextRollTrace)
                    {
                        nextRollTrace = Time.realtimeSinceStartup + 0.1f;
                        Log("FULLRUN roll trace center=" + combatPlayer.CenterPosition
                            + " transform=" + combatPlayer.transform.position
                            + " velocity=" + combatPlayer.specRigidbody.Velocity
                            + " knockback=" + combatPlayer.knockbackComponent
                            + " immutable=" + combatPlayer.immutableKnockbackComponent
                            + " falling=" + combatPlayer.IsFalling
                            + " state=" + Member<object>(combatPlayer, "m_dodgeRollState")
                            + " timer=" + Member<float>(combatPlayer, "m_dodgeRollTimer")
                            + " forced=" + combatPlayer.usingForcedInput + "/" + combatPlayer.forcedInput);
                    }
                    CombatTick("cross-pit", selected.to); yield return null;
                }
            }
            finally
            {
                fullRunRollObservedBody = null;
                if (rollBody != null)
                {
                    rollBody.OnPreMovement -= ObserveFullRunPreMovement;
                    rollBody.OnPostRigidbodyMovement -= ObserveFullRunPostMovement;
                    rollBody.OnCollision -= ObserveFullRunRollCollision;
                }
            }
            Vector2 landed = combatPlayer.CenterPosition;
            Log("FULLRUN rolled from=" + launch + " expected=" + selected.to + " landed=" + landed
                + " region=" + FullRunRegionAt(landed) + " expectedRegion=" + next
                + " transformDelta=" + ((Vector2)combatPlayer.transform.position - launchTransform)
                + " centerDelta=" + (landed - launch) + " falling=" + combatPlayer.IsFalling);
            Check(FullRunRegionAt(landed) == next && Vector2.Distance(landed, selected.to) < 0.65f,
                "FULLRUN native pit roll landed on planned floor region");
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        }
        Pathfinding.Path final = FullRunFindPath(combatPlayer.CenterPosition, fullRunWalkGoal, true);
        Log("FULLRUN post-roll path from=" + combatPlayer.CenterPosition + " goal=" + fullRunWalkGoal
            + " fromRegion=" + FullRunRegionAt(combatPlayer.CenterPosition)
            + " goalRegion=" + FullRunRegionAt(fullRunWalkGoal)
            + " complete=" + (final != null && final.WillReachFinalGoal));
        Check(final != null && final.WillReachFinalGoal, "FULLRUN native path reaches room after rolls");
    }
    private int fullRunRollKnockbacks;
    private int fullRunRollCollisions;
    private void ObserveFullRunRollCollision(CollisionData collision)
    {
        if (collision == null || fullRunRollObservedBody == null
            || collision.MyRigidbody != fullRunRollObservedBody || fullRunRollCollisions >= 12) return;
        fullRunRollCollisions++;
        try
        {
            SpeculativeRigidbody other = collision.OtherRigidbody;
            PixelCollider collider = collision.OtherPixelCollider;
            Log("FULLRUN roll collision type=" + collision.collisionType
                + " body=" + (other == null ? "none" : other.gameObject.name)
                + " bounds=" + (collider == null ? "none" : collider.UnitBottomLeft + "->" + collider.UnitTopRight)
                + " colliderLayer=" + (collider == null ? "none" : collider.CollisionLayer.ToString())
                + " trigger=" + collision.IsTriggerCollision
                + " tile=" + (collision.collisionType == CollisionData.CollisionType.TileMap ? collision.TilePosition.ToString() : "n/a")
                + " layer=" + collision.TileLayerName
                + " contact=" + collision.Contact + " normal=" + collision.Normal
                + " movePixels=" + collision.NewPixelsToMove + " overlap=" + collision.Overlap
                + " center=" + combatPlayer.CenterPosition
                + " state=" + Member<object>(combatPlayer, "m_dodgeRollState")
                + " timer=" + Member<float>(combatPlayer, "m_dodgeRollTimer"));
        }
        catch (Exception) { /* Never change collision flow or native physics flags. */ }
    }
    private int fullRunRollRestrictions;
    public static void BeforeFullRunRestriction(bool validLocation, out bool __state)
    {
        // Observe the input by value. Never replace the native delegate or write its result.
        __state = validLocation;
    }
    public static void AfterFullRunRestriction(PlayerController __instance, SpeculativeRigidbody specRigidbody,
        IntVector2 prevPixelOffset, IntVector2 pixelOffset, bool validLocation, bool __state,
        System.Reflection.MethodBase __originalMethod)
    {
        RealPlayProbe p = instance;
        if (p == null || p.fullRunRollObservedBody != specRigidbody || specRigidbody == null
            || __instance != p.combatPlayer || !__state || validLocation || p.fullRunRollRestrictions >= 12) return;
        p.fullRunRollRestrictions++;
        try
        {
            PixelCollider collider = specRigidbody.PrimaryPixelCollider;
            p.Log("FULLRUN roll restricted method=" + __originalMethod.Name
                + " previous=" + prevPixelOffset + " proposed=" + pixelOffset
                + " center=" + __instance.CenterPosition
                + " primary=" + collider.UnitBottomLeft + "->" + collider.UnitTopRight
                + " state=" + Member<object>(__instance, "m_dodgeRollState")
                + " timer=" + Member<float>(__instance, "m_dodgeRollTimer")
                + " velocity=" + specRigidbody.Velocity);
        }
        catch (Exception) { /* Diagnostics must never interrupt native physics. */ }
    }
    public static void ObserveFullRunKnockback(KnockbackDoer __instance, Vector2 direction,
        float force, float time, bool immutable, ActiveKnockbackData __result)
    {
        RealPlayProbe p = instance;
        if (p == null || (!p.FullRunMode && !pairMiddlePhysics) || p.fullRunRollObservedBody == null
            || __instance.specRigidbody != p.fullRunRollObservedBody || p.fullRunRollKnockbacks >= 12) return;
        p.fullRunRollKnockbacks++;
        p.Log("FULLRUN knockback-call accepted=" + (__result != null) + " direction=" + direction
            + " force=" + force + " duration=" + time + " immutable=" + immutable
            + " center=" + p.combatPlayer.CenterPosition + " stack=" + Environment.StackTrace);
    }
    private SpeculativeRigidbody fullRunRollObservedBody;
    private int fullRunRollPositionWrites;
    private int fullRunRollCarrierWrites;
    public static void ObserveFullRunPositionWrite(SpeculativeRigidbody __instance, Position value)
    {
        RealPlayProbe p = instance;
        if (p == null || p.fullRunRollObservedBody == null) return;
        if (__instance != p.fullRunRollObservedBody)
        {
            if (p.fullRunRollCarrierWrites < 6 && __instance.CarriedRigidbodies != null
                && __instance.CarriedRigidbodies.Contains(p.fullRunRollObservedBody)
                && (__instance.PixelsToMove.x != 0 || __instance.PixelsToMove.y != 0))
            {
                p.fullRunRollCarrierWrites++;
                p.Log("FULLRUN carrier name=" + __instance.name + " before=" + __instance.Position.UnitPosition
                    + " after=" + value.UnitPosition + " pixels=" + __instance.PixelsToMove
                    + " forceCarries=" + __instance.ForceCarriesRigidbodies
                    + " canBeCarried=" + p.fullRunRollObservedBody.CanBeCarried
                    + " stack=" + Environment.StackTrace);
            }
            return;
        }
        if (p.fullRunRollPositionWrites >= 6) return;
        Vector2 before = __instance.Position.UnitPosition;
        Vector2 delta = value.UnitPosition - before;
        if (Mathf.Abs(delta.y) <= 0.025f) return;
        p.fullRunRollPositionWrites++;
        p.Log("FULLRUN position-write before=" + before + " after=" + value.UnitPosition
            + " delta=" + delta + " velocity=" + __instance.Velocity
            + " imparted=" + __instance.ImpartedPixelsToMove
            + " colliding=" + __instance.CollidedX + "/" + __instance.CollidedY
            + " pathMode=" + __instance.PathMode + " pixels=" + __instance.PixelsToMove
            + " stack=" + Environment.StackTrace);
    }
    private void ObserveFullRunPreMovement(SpeculativeRigidbody body)
    {
        fullRunRollPrePosition = body.Position.UnitPosition;
        if (fullRunRollPhysicsRows >= 90) return;
        Log("FULLRUN roll physics-before body=" + fullRunRollPrePosition
            + " transform=" + body.transform.position + " betweenDelta=" + (fullRunRollPrePosition - fullRunRollPreviousPost)
            + " velocity=" + body.Velocity + " imparted=" + body.ImpartedPixelsToMove);
    }
    private void ObserveFullRunPostMovement(SpeculativeRigidbody body, Vector2 movement, IntVector2 pixels)
    {
        fullRunRollPreviousPost = body.Position.UnitPosition;
        if (fullRunRollPhysicsRows++ >= 90) return;
        Log("FULLRUN roll physics-after body=" + fullRunRollPreviousPost
            + " transform=" + body.transform.position + " movement=" + movement + " pixels=" + pixels
            + " measuredDelta=" + (fullRunRollPreviousPost - fullRunRollPrePosition)
            + " velocity=" + body.Velocity + " imparted=" + body.ImpartedPixelsToMove);
    }
    private IEnumerator FullRunBoardElevator(ElevatorDepartureController elevator, int floor)
    {
        Vector2 boarding = (Vector2)elevator.spawnTransform.position
            + Vector2.right * (role == "A" ? -0.3f : 0.3f);
        float deadline = Time.realtimeSinceStartup + 35f;
        float nextLog = 0;
        try
        {
            while (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor
                && !GameManager.Instance.IsLoadingLevel)
            {
                if (combatPlayer.CurrentInputState == PlayerInputState.NoInput) break;
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException("FullRun elevator boarding on foot");
                Vector2 here = combatPlayer.CenterPosition;
                bool platformOpen = elevator.elevatorFloor != null && elevator.elevatorFloor.activeInHierarchy;
                // The native elevator occupies PIT cells; ordinary FLOOR-only pathfinding stops outside.
                if (platformOpen && Vector2.Distance(here, boarding) < 6f)
                {
                    CombatTrigger(false);
                    combatPlayer.usingForcedInput = true;
                    combatPlayer.forcedInput = (boarding - here).normalized;
                }
                else CombatTick("board-elevator", boarding);
                if (Time.realtimeSinceStartup >= nextLog)
                {
                    nextLog = Time.realtimeSinceStartup + 2f;
                    Log("FULLRUN boarding here=" + here + " target=" + boarding
                        + " platformOpen=" + platformOpen + " input=" + combatPlayer.CurrentInputState);
                }
                yield return null;
            }
        }
        finally
        {
            if (combatPlayer != null)
            {
                combatPlayer.usingForcedInput = false;
                combatPlayer.forcedInput = Vector2.zero;
            }
        }
    }
    private static bool FullRunRoomClear(int enemies, bool sealedRoom, bool bossRoom, bool bossSeen,
        bool inputOverridden, bool bossIntro)
    {
        return enemies == 0 && !sealedRoom && (!bossRoom || bossSeen) && !inputOverridden && !bossIntro;
    }

    private sealed class FullRunBossExit
    {
        public int floor;
        public RoomHandler source, target;
        public DungeonData data;
        public string sourceName, targetName, sourcePosition, targetPosition;
        public string status = "PENDING";
        public string startPosition, endPosition = "";
        public string detail = "normal walk has not reached the adjacent room";
        public int snapshots;
        public float logAt;
    }
    private readonly List<FullRunBossExit> fullRunBossExits = new List<FullRunBossExit>();
    private FullRunBossExit fullRunBossExit;

    private static bool FullRunPositionInRoom(PlayerController player, DungeonData data, RoomHandler room)
    {
        if (player == null || player.specRigidbody == null || data == null || room == null) return false;
        Vector2 center = player.specRigidbody.UnitCenter;
        if (float.IsNaN(center.x) || float.IsInfinity(center.x)
            || float.IsNaN(center.y) || float.IsInfinity(center.y)) return false;
        IntVector2 cell = center.ToIntVector2(VectorConversions.Floor);
        return data.CheckInBoundsAndValid(cell.x, cell.y) && data.GetAbsoluteRoomFromPosition(cell) == room;
    }

    private static bool FullRunBossExitArrived(RoomHandler source, RoomHandler target, DungeonData expectedData,
        DungeonData actualData, PlayerController player, int expectedFloor, int actualFloor, bool loading, bool downed)
    {
        return !loading && !downed && expectedFloor == actualFloor
            && source != null && target != null && source != target && source.connectedRooms.Contains(target)
            && expectedData != null && expectedData == actualData
            && player != null && player.healthHaver != null && !player.healthHaver.IsDead
            && !player.IsGhost && !player.IsFalling && !player.IsInputOverridden
            && player.CurrentRoom == target && FullRunPositionInRoom(player, actualData, target);
    }

    // Keep the native seal, population, and adjacency gates independently testable.
    private static bool FullRunBossExitConnectionReady(RoomHandler boss, RoomHandler target, int enemiesInBoss)
    {
        return boss != null && target != null && !boss.IsSealed && enemiesInBoss == 0
            && boss.connectedRooms.Contains(target);
    }

    // Names the first unsatisfied egress-entry condition so a failure is attributable instead of a
    // single opaque boolean. Returns null when the egress entry is ready.
    private static string FullRunBossExitConnectionBlocker(RoomHandler boss, RoomHandler target, int enemiesInBoss)
    {
        if (boss == null) return "boss-room-missing";
        if (target == null) return "route-target-missing";
        if (boss.IsSealed) return "boss-room-still-sealed";
        if (enemiesInBoss != 0) return "combat-enemies-remain";
        if (boss.connectedRooms == null || !boss.connectedRooms.Contains(target)) return "no-native-connection";
        return null;
    }

    private IEnumerator WalkFullRunBossExitRoute(RoomHandler boss, List<RoomHandler> route, int floor, int step)
    {
        Check(fullRunBossExit == null && route.Count > 0, "FULLRUN boss exit has an unconsumed native route");
        DungeonData data = GameManager.Instance.Dungeon.data;
        // #91 pilot whitelist: the floor-progression instance is only the floor ADVANCE driver here; the
        // pilot owns boss-room pinning/entry/combat, so the FULLRUN egress precondition (player standing
        // inside the defeated boss room) is not part of this mode and must not kill the window.
        if (!BossPresentationWallmongerRoomMode)
        {
            Check(combatPlayer.CurrentRoom == boss && FullRunPositionInRoom(combatPlayer, data, boss),
                "FULLRUN boss exit starts physically inside the defeated boss room");
        }
        List<AIActor> egressEnemies = CombatEnemies(boss);
        string egressBlocker = FullRunBossExitConnectionBlocker(boss, route[0], egressEnemies.Count);
        Log("FULLRUN boss-egress ENTRY from=" + boss.GetRoomName() + " to=" + route[0].GetRoomName()
            + " sourceBase=" + boss.area.basePosition + " targetBase=" + route[0].area.basePosition
            + " sourceIndex=" + data.rooms.IndexOf(boss) + " targetIndex=" + data.rooms.IndexOf(route[0])
            + " dataId=" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(data)
            + " world=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + " sealed=" + boss.IsSealed + " enemies=" + egressEnemies.Count
            + " connected=" + boss.connectedRooms.Contains(route[0])
            + " blocker=" + (egressBlocker == null ? "none" : egressBlocker));
        for (int i = 0; i < Math.Min(32, egressEnemies.Count); i++)
        {
            AIActor actor = egressEnemies[i];
            if (actor == null) continue;
            HealthHaver health = actor.healthHaver;
            Log("FULLRUN boss-egress ACTOR instance=" + actor.GetInstanceID() + " name=" + actor.name
                + " guid=" + actor.EnemyGuid + " position=" + actor.transform.position
                + " roomMatches=" + (actor.ParentRoom == boss)
                + " active=" + actor.gameObject.activeInHierarchy + " enabled=" + actor.enabled
                + " gone=" + actor.IsGone + " companion=" + (actor.CompanionOwner != null)
                + " health=" + (health == null ? "none" : health.GetCurrentHealth().ToString(CultureInfo.InvariantCulture))
                + " dead=" + (health != null && health.IsDead));
        }
        Check(FullRunBossExitConnectionReady(boss, route[0], egressEnemies.Count),
            "FULLRUN boss exit follows the cleared room's native connection"
            + (egressBlocker == null ? string.Empty : " [" + egressBlocker + "]"));
        fullRunBossExit = new FullRunBossExit { floor = floor, source = boss, target = route[0], data = data,
            sourceName = boss.GetRoomName(), targetName = route[0].GetRoomName(),
            sourcePosition = boss.area.basePosition.ToString(), targetPosition = route[0].area.basePosition.ToString(),
            startPosition = Vec(combatPlayer.specRigidbody.UnitCenter) };
        fullRunBossExits.Add(fullRunBossExit);
        WriteFullRunBossExits();
        foreach (RoomHandler room in route)
        {
            yield return WalkCombatRoom(room, floor, ++step);
            if (fullRunBossExit != null)
            {
                FullRunBossExit exit = fullRunBossExit;
                GameManager gm = GameManager.Instance;
                bool arrived = FullRunBossExitArrived(exit.source, exit.target, exit.data,
                    gm.Dungeon == null ? null : gm.Dungeon.data, combatPlayer, floor,
                    Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"), gm.IsLoadingLevel, Field<bool>("localDowned"));
                Check(arrived, "FULLRUN native boss egress reached the adjacent room on foot");
                exit.endPosition = Vec(combatPlayer.specRigidbody.UnitCenter);
                exit.status = "PASS";
                exit.detail = "same-floor native room and rigidbody position agree after normal navigation";
                Log("FULLRUN boss-egress PASS floor=" + floor + " from=" + exit.sourceName + " to=" + exit.targetName);
                fullRunBossExit = null;
                if (!FullRunBossRush)
                {
                    exit.source = null;
                    exit.target = null;
                    exit.data = null;
                }
                WriteFullRunBossExits();
            }
        }
    }

    private static string FullRunBodyState(SpeculativeRigidbody body)
    {
        if (body == null) return "none";
        int solid = 0;
        if (body.PixelColliders != null)
            foreach (PixelCollider collider in body.PixelColliders)
                if (collider != null && collider.Enabled && !collider.IsTrigger) solid++;
        return "enabled:" + body.enabled + ",active:" + body.gameObject.activeInHierarchy
            + ",collides:" + body.CollideWithOthers + ",solid:" + solid + ",position:" + body.UnitCenter;
    }

    private void ObserveFullRunBossExit()
    {
        FullRunBossExit exit = fullRunBossExit;
        if (!FullRunMode || exit == null || trace == null || exit.snapshots >= 40
            || Time.realtimeSinceStartup < exit.logAt) return;
        exit.logAt = Time.realtimeSinceStartup + 2f;
        exit.snapshots++;
        try
        {
            Log("FULLRUN boss-egress WAIT floor=" + exit.floor + " from=" + exit.sourceName + " to=" + exit.targetName
                + " sealed=" + exit.source.IsSealed + " npcSeal=" + exit.source.npcSealState
                + " room=" + (combatPlayer.CurrentRoom == null ? "none" : combatPlayer.CurrentRoom.GetRoomName())
                + " player=" + FullRunBodyState(combatPlayer.specRigidbody)
                + " input=" + combatPlayer.IsInputOverridden + " timeScale=" + Time.timeScale);
            int count = 0;
            foreach (DungeonDoorController door in exit.source.connectedDoors)
            {
                if (door == null || ++count > 16) continue;
                Log("FULLRUN boss-egress DOOR name=" + door.name + " mode=" + door.Mode + " sealed=" + door.IsSealed
                    + " body=" + FullRunBodyState(door.GetComponent<SpeculativeRigidbody>())
                    + " subDoor=" + (door.subsidiaryDoor == null ? "none"
                        : door.subsidiaryDoor.IsSealed + "/" + FullRunBodyState(door.subsidiaryDoor.GetComponent<SpeculativeRigidbody>()))
                    + " subBlocker=" + (door.subsidiaryBlocker == null ? "none"
                        : door.subsidiaryBlocker.isSealed + "/" + FullRunBodyState(door.subsidiaryBlocker.GetComponent<SpeculativeRigidbody>())));
            }
            count = 0;
            foreach (var blocker in exit.source.standaloneBlockers)
            {
                if (blocker == null || ++count > 16) continue;
                Log("FULLRUN boss-egress BLOCKER name=" + blocker.name + " sealed=" + blocker.isSealed
                    + " body=" + FullRunBodyState(blocker.GetComponent<SpeculativeRigidbody>()));
            }
        }
        catch (Exception error) { Log("FULLRUN boss-egress observation unavailable " + error.GetType().Name + ": " + error.Message); }
    }

    private static string FullRunEvidenceCell(string value)
    {
        return (value ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    private void WriteFullRunBossExits()
    {
        List<string> rows = new List<string> {
            "role\tfloor\tsource\tsourceBase\ttarget\ttargetBase\tstatus\tstartBody\tendBody\tdetail" };
        foreach (FullRunBossExit exit in fullRunBossExits)
            rows.Add(string.Join("\t", new string[] { role, exit.floor.ToString(CultureInfo.InvariantCulture),
                FullRunEvidenceCell(exit.sourceName), FullRunEvidenceCell(exit.sourcePosition),
                FullRunEvidenceCell(exit.targetName), FullRunEvidenceCell(exit.targetPosition), exit.status,
                exit.startPosition, exit.endPosition, FullRunEvidenceCell(exit.detail) }));
        File.WriteAllLines(Path.Combine(output, "boss-egress.tsv"), rows.ToArray());
    }

    private bool FinishFullRunBossExits(int expectedFloors)
    {
        fullRunBossExit = null;
        HashSet<int> passed = new HashSet<int>();
        FullRunStage[] stages = FullRunStages(FullRunRouteName);
        bool complete = expectedFloors == stages.Length && fullRunBossExits.Count == expectedFloors;
        bool oldKingSeen = false;
        foreach (FullRunBossExit exit in fullRunBossExits)
        {
            if (exit.status == "PENDING")
            {
                exit.status = "FAIL";
                exit.detail = "probe ended before native boss egress completed; see realplay.log";
            }
            if (exit.status != "PASS" || exit.floor < 1 || exit.floor > expectedFloors || !passed.Add(exit.floor))
                complete = false;
            if (exit.floor > 0 && exit.floor <= stages.Length && stages[exit.floor - 1].scene == "tt_cathedral"
                && exit.sourceName != "OldBulletKing_Room_01")
                complete = false;
            oldKingSeen |= exit.sourceName == "OldBulletKing_Room_01";
        }
        WriteFullRunBossExits();
        // An ordinary five-floor pass is not evidence for the hidden Old King encounter.
        Log("FULLRUN OldKing-egress " + (oldKingSeen ? "see boss-egress.tsv" : "UNCOVERED: no Old King exit observed"));
        return complete && passed.Count == expectedFloors;
    }

    private static bool FullRunBridgeReady(bool killed, SpeculativeRigidbody body)
    {
        return killed && body != null && body.enabled && body.gameObject.activeInHierarchy
            && body.PrimaryPixelCollider != null && body.PrimaryPixelCollider.Enabled;
    }

    private static PixelCollider FullRunEndingTrigger(BulletVeilController veil, RoomHandler room)
    {
        if (veil == null || room == null || !veil.enabled || !veil.gameObject.activeInHierarchy) return null;
        WarpPointHandler warp = veil.GetComponent<WarpPointHandler>();
        SpeculativeRigidbody body = veil.specRigidbody;
        if (warp == null || !warp.enabled || warp.OnlyReceiver || warp.DISABLED_TEMPORARILY
            || warp.OnPreWarp == null || warp.OnWarping == null || warp.OnWarpDone == null
            || body == null || !body.enabled || !body.gameObject.activeInHierarchy || !body.CollideWithOthers)
            return null;
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 cell = body.UnitCenter.ToIntVector2(VectorConversions.Floor);
        if (!data.CheckInBoundsAndValid(cell.x, cell.y) || data.GetAbsoluteRoomFromPosition(cell) != room)
            return null;
        if (body.PixelColliders != null)
            foreach (PixelCollider collider in body.PixelColliders)
                if (collider != null && collider.Enabled && collider.IsTrigger) return collider;
        return null;
    }

    private static BulletVeilController SelectFullRunEndingVeil(BulletVeilController[] candidates, RoomHandler room)
    {
        BulletVeilController selected = null;
        foreach (BulletVeilController veil in candidates)
        {
            if (FullRunEndingTrigger(veil, room) == null) continue;
            if (selected != null) return null; // Ambiguous native entrance must not pass by array order.
            selected = veil;
        }
        return selected;
    }

    private static Vector2 FullRunEndingGoal(PlayerController player, PixelCollider trigger)
    {
        if (player == null || player.specRigidbody == null
            || player.specRigidbody.PrimaryPixelCollider == null || trigger == null)
            throw new InvalidOperationException("Ending walk requires native primary and trigger colliders");
        return player.CenterPosition + (trigger.UnitCenter - player.specRigidbody.PrimaryPixelCollider.UnitCenter);
    }

    private void DriveFullRunEndingEntry(PixelCollider trigger)
    {
        PlayerController player = combatPlayer;
        if (player.IsInputOverridden || player.IsDodgeRolling) return;
        Vector2 remaining = FullRunEndingGoal(player, trigger) - player.CenterPosition;
        // Keep ordinary pathfinding until the final leg, where its 0.55 waypoint radius is too coarse.
        if (remaining.sqrMagnitude > 1.25f * 1.25f) return;
        player.usingForcedInput = true;
        player.forcedInput = remaining.sqrMagnitude > 0.0625f * 0.0625f ? remaining.normalized : Vector2.zero;
    }

    private void TraceFullRunEndingEntry(PixelCollider trigger)
    {
        PixelCollider primary = combatPlayer.specRigidbody.PrimaryPixelCollider;
        PixelCollider hitbox = combatPlayer.specRigidbody.HitboxPixelCollider;
        Log("FULLRUN ending geometry trigger=" + trigger.UnitBottomLeft + ".." + trigger.UnitTopRight
            + " primary=" + primary.UnitBottomLeft + ".." + primary.UnitTopRight
            + " hitbox=" + (hitbox == null ? "none" : hitbox.UnitBottomLeft + ".." + hitbox.UnitTopRight)
            + " spriteCenter=" + combatPlayer.CenterPosition + " input=" + combatPlayer.forcedInput
            + " override=" + combatPlayer.IsInputOverridden + " rolling=" + combatPlayer.IsDodgeRolling);
    }

    private List<Vector2> FullRunEndingChestCandidates(ArkController ark, RoomHandler room)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        Vector2 target = ark.specRigidbody.UnitCenter;
        IntVector2 center = target.ToIntVector2(VectorConversions.Floor);
        List<Vector2> candidates = new List<Vector2>();
        for (int x = center.x - 4; x <= center.x + 4; x++)
            for (int y = center.y - 4; y <= center.y + 4; y++)
            {
                if (!FullRunWalkable(data, x, y) || data[x, y].isOccupied || data.isTopWall(x, y)
                    || data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room) continue;
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                // Leave margin for the native waypoint arrival radius; do not target the chest collider.
                if (ark.GetDistanceToPoint(point) <= 1f && CombatCellAllowed(new IntVector2(x, y)))
                    candidates.Add(point);
            }
        candidates.Sort(delegate(Vector2 a, Vector2 b) {
            return (a - target).sqrMagnitude.CompareTo((b - target).sqrMagnitude);
        });
        return candidates;
    }

    private IEnumerator SelectFullRunEndingChestGoal(ArkController ark, float deadline)
    {
        // END_TIMES has new terrain and static platforms, not the Forge's cached walking regions.
        fullRunRegions = null; fullRunRollEdges.Clear();
        fullRunGoalRoom = null; fullRunGoalReachable = null;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        combatAvoidUntil = 0; combatProgressAt = Time.realtimeSinceStartup;
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 center = ark.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
        Check(data.CheckInBoundsAndValid(center.x, center.y), "FULLRUN final chest is inside native map");
        RoomHandler room = data.GetAbsoluteRoomFromPosition(center);
        Check(room != null, "FULLRUN final chest has native room");
        combatPathStart = combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor);
        List<Vector2> candidates = FullRunEndingChestCandidates(ark, room);
        Check(candidates.Count > 0, "FULLRUN supported final chest interaction positions exist");
        Log("FULLRUN final chest route from=" + combatPlayer.CenterPosition + " target="
            + ark.specRigidbody.UnitCenter + " candidates=" + candidates.Count + " room=" + room.GetRoomName());
        yield return SelectFullRunWalkCandidate(candidates, room, deadline);
    }

    private IEnumerator WalkFullRunEndingChest(ArkController ark, float deadline)
    {
        // Scene entry released the old body's observer. Learn solid scenery on
        // the current body so the native pathfinder can route around it.
        SpeculativeRigidbody observedBody = combatPlayer.specRigidbody;
        Check(observedBody != null, "FULLRUN ending walk requires native collision body");
        observedBody.OnCollision += ObserveFullRunObstacle;
        try
        {
            yield return SelectFullRunEndingChestGoal(ark, deadline);
            while (combatPlayer.CurrentRoom == null
                || combatPlayer.CurrentRoom.GetNearestInteractable(combatPlayer.CenterPosition, 1f, combatPlayer) != ark)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Full-run walk to final chest");
                CombatTick("ending-chest", fullRunWalkGoal); yield return null;
            }
        }
        finally
        {
            if (observedBody != null) observedBody.OnCollision -= ObserveFullRunObstacle;
        }
    }

    private static string[] FullRunSettlementRows(IDictionary stats)
    {
        if (stats == null) throw new InvalidOperationException("FULLRUN missing frozen settlement stats");
        List<string> rows = new List<string>();
        foreach (DictionaryEntry entry in stats)
        {
            object record = entry.Value;
            if (record == null || Member<Guid>(record, "participantId") == Guid.Empty) continue;
            double roomDamage = 0d, bossDamage = 0d;
            int roomKills = 0, bossKills = 0;
            IEnumerable shares = Member<IEnumerable>(record, "rooms");
            foreach (object share in shares)
            {
                if (share == null) continue;
                roomDamage += Member<double>(share, "damage");
                bossDamage += Member<double>(share, "bossDamage");
                roomKills += Member<int>(share, "kills");
                bossKills += Member<int>(share, "bosses");
            }
            rows.Add(string.Join("\t", new string[] {
                entry.Key.ToString(), Member<Guid>(record, "participantId").ToString("N"),
                Member<double>(record, "damageDealt").ToString("R", CultureInfo.InvariantCulture),
                roomDamage.ToString("R", CultureInfo.InvariantCulture),
                bossDamage.ToString("R", CultureInfo.InvariantCulture),
                Member<int>(record, "kills").ToString(CultureInfo.InvariantCulture),
                roomKills.ToString(CultureInfo.InvariantCulture), bossKills.ToString(CultureInfo.InvariantCulture),
                Member<double>(record, "damageTaken").ToString("R", CultureInfo.InvariantCulture),
                Member<int>(record, "deaths").ToString(CultureInfo.InvariantCulture),
                Member<int>(record, "revives").ToString(CultureInfo.InvariantCulture)
            }));
        }
        rows.Sort(StringComparer.Ordinal);
        rows.Insert(0, "slot\tparticipant\tdamage\troomDamage\tbossDamage\tkills\troomKills\tbossKills\ttaken\tdeaths\trevives");
        return rows.ToArray();
    }

    private IEnumerator RunFullRunEnding(RoomHandler boss)
    {
        yield return Wait("FULLRUN native Dragun death bridge", delegate {
            foreach (DraGunRoomPlaceable placeable in boss.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>())
            {
                MovingPlatform bridge = typeof(DraGunRoomPlaceable).GetField("m_deathBridge", Hidden)
                    .GetValue(placeable) as MovingPlatform;
                if (FullRunBridgeReady(placeable.DraGunKilled, bridge == null ? null : bridge.specRigidbody))
                    return true;
            }
            return false;
        }, 45f);
        // The native death bridge changes pit support after the floor graph was built.
        fullRunRegions = null; fullRunRollEdges.Clear();
        fullRunGoalRoom = null; fullRunGoalReachable = null;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        DungeonData dungeon = GameManager.Instance.Dungeon.data;
        yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, dungeon.Exit), fullRunStage.world, 100);
        // Forge's native entrance is a bullet veil, not a next-floor ExitController.
        // Only walk into its registered trigger: never invoke its warp callbacks ourselves.
        BulletVeilController[] veils = UnityEngine.Object.FindObjectsOfType<BulletVeilController>();
        foreach (BulletVeilController veil in veils)
        {
            WarpPointHandler warp = veil.GetComponent<WarpPointHandler>();
            Log("FULLRUN ending veil candidate name=" + veil.name + " position=" + veil.transform.position
                + " active=" + veil.gameObject.activeInHierarchy + " enabled=" + veil.enabled
                + " warp=" + (warp != null) + " receiver=" + (warp != null && warp.OnlyReceiver)
                + " ready=" + (FullRunEndingTrigger(veil, dungeon.Exit) != null));
        }
        BulletVeilController exit = SelectFullRunEndingVeil(veils, dungeon.Exit);
        Check(exit != null, "FULLRUN native ending exit exists");
        PixelCollider trigger = FullRunEndingTrigger(exit, dungeon.Exit);
        Check(trigger != null, "FULLRUN native ending exit trigger exists");
        float until = Time.realtimeSinceStartup + 90f;
        float traceAt = 0f;
        while (!GameManager.Instance.IsLoadingLevel
            && GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.END_TIMES)
        {
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Full-run ending exit on foot");
            Vector2 goal = FullRunEndingGoal(combatPlayer, trigger);
            CombatTick("ending-exit", goal);
            DriveFullRunEndingEntry(trigger);
            if (Time.realtimeSinceStartup >= traceAt)
            {
                traceAt = Time.realtimeSinceStartup + 1f;
                TraceFullRunEndingEntry(trigger);
            }
            yield return null;
        }
        ReleaseCombatInput();
        yield return Wait("FULLRUN native ending scene", delegate {
            return !GameManager.Instance.IsLoadingLevel
                && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES
                && GameManager.Instance.PrimaryPlayer != null
                && !GameManager.Instance.PrimaryPlayer.IsInputOverridden
                && UnityEngine.Object.FindObjectOfType<ArkController>() != null;
        }, 150f);
        fullRunEndingEntered = true;
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        EnsureFullRunBindings(combatPlayer, "ending scene");
        CaptureFullRunEndingHazards();
        ArkController ark = UnityEngine.Object.FindObjectOfType<ArkController>();
        float walkUntil = Time.realtimeSinceStartup + 90f;
        yield return WalkFullRunEndingChest(ark, walkUntil);
        combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
        // Each peer must finish its own route before the host's interaction freezes the team.
        yield return Barrier("fullrun-chest-ready");
        fullRunBindings[fullRunActions.InteractAction].value = 1f;
        yield return new WaitForSecondsRealtime(0.15f);
        fullRunBindings[fullRunActions.InteractAction].value = 0f;
        yield return Wait("FULLRUN chest victory settlement", delegate {
            Check(UnityEngine.Object.FindObjectOfType<ClockhairController>() == null && !fullRunNativeVictory,
                "FULLRUN chest bypasses native ending animation");
            return Field<bool>("settlementFinalized") && Field<byte>("settlementReason") == 2
                && !Field<bool>("settlementVisible") && Field<bool>("nativeDeathPageOwnsSettlement");
        }, 150f);
        File.WriteAllLines(Path.Combine(output, "settlement-stats.tsv"),
            FullRunSettlementRows(Field<IDictionary>("settlementStats")));
        fullRunVictory = true;
        // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
        yield return WaitForPhotoFrame("fullrun-chest-settlement");
        CaptureProbeScreenshot(Path.Combine(output, "fullrun-chest-settlement.png"));
        yield return Barrier("fullrun-victory");
    }
}
