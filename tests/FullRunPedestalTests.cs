using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;

namespace EtgMultiplayer { public class EtgMultiplayerPlugin { } }

public struct Vector2
{
    public float x, y;
    public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)); }
    public RoomHandler GetAbsoluteRoom() { return RoomHandler.current; }
    public string ToString(string format) { return x.ToString(format) + "," + y.ToString(format); }
}
public class Transform { public Vector2 position; }
public class Component
{
    public string name = "fixture";
    public Transform transform = new Transform();
    public int GetInstanceID() { return GetHashCode(); }
    public static implicit operator bool(Component component) { return !ReferenceEquals(component, null); }
}
public interface IPlayerInteractable { float GetDistanceToPoint(Vector2 point); float GetOverrideMaxDistance(); }
public class GameObject { public bool activeInHierarchy = true; }
public class Renderer { public bool enabled = true; }
public class Rigidbody { public bool enabled = true; }
public class tk2dBaseSprite
{
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public object Collection;
    public int spriteId;
}
public class PickupObject
{
    static int next;
    int id = ++next;
    public int PickupObjectId = 10;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public int GetInstanceID() { return id; }
}
public class Gun : PickupObject { }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController
{
    public Vector2 CenterPosition;
    public Inventory inventory = new Inventory();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
}
public class RoomHandler
{
    public static RoomHandler current = new RoomHandler();
    public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
    public List<IPlayerInteractable> interactables = new List<IPlayerInteractable>();
    public IPlayerInteractable nearest;
    public Func<Vector2, IPlayerInteractable> select;
    public bool registered = true;
    public bool IsRegistered(IPlayerInteractable view) { return registered; }
    public List<IPlayerInteractable> GetRoomInteractables() { return interactables; }
    public IPlayerInteractable GetNearestInteractable(Vector2 point, float maxDistance, PlayerController player) { return select == null ? nearest : select(point); }
}
public class RewardPedestal : Component, IPlayerInteractable
{
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public Rigidbody specRigidbody = new Rigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite(), m_itemDisplaySprite;
    public PickupObject contents;
    public bool pickedUp;
    public RoomHandler room = RoomHandler.current;
    public Func<Vector2, float> distance;
    public RoomHandler GetAbsoluteParentRoom() { return room; }
    public float GetDistanceToPoint(Vector2 point) { return distance == null ? .65f : distance(point); }
    public float GetOverrideMaxDistance() { return -1f; }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public object Dungeon = new object();
}
public class DungeonData { }
public static class Time { public static float realtimeSinceStartup; }
public partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private readonly EtgMultiplayerPlugin mod = new EtgMultiplayerPlugin();
    private string role = "B", output;
    private PlayerController combatPlayer = new PlayerController();
    private readonly Dictionary<string, object> fields = new Dictionary<string, object>();
    private readonly List<string> logs = new List<string>();
    private bool testWorldValid = true, testReady = true;
    private int stops, worldChecks, reselects, walks;
    private float observedDeadline;
    private Vector2 fullRunWalkGoal;
    private void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }
    private void CheckFullRunPedestalWorld(DungeonData data, RoomHandler room, int world)
    { worldChecks++; Check(testWorldValid, "test world changed"); }
    private void StopFullRunCoopInput() { stops++; }
    private bool FullRunInteractionReady(PlayerController player, DungeonData data, RoomHandler room, IPlayerInteractable target)
    { return testReady && FullRunNearestInteraction(room, target, player, player.CenterPosition); }
    private IEnumerator ReselectFullRunInteractionGoal(RoomHandler room, DungeonData data, IPlayerInteractable target,
        List<Vector2> candidates, float deadline, bool requireStandpoint)
    {
        reselects++; observedDeadline = deadline;
        Check(!requireStandpoint, "settle reselect cannot require exact standpoint");
        yield break;
    }
    private IEnumerator WalkFullRunInteraction(RoomHandler room, DungeonData data, IPlayerInteractable target,
        Vector2 goal, string label, List<Vector2> candidates, float deadline, bool requireStandpoint)
    {
        walks++; observedDeadline = deadline;
        Check(!requireStandpoint, "settle walk cannot require exact standpoint");
        testReady = true;
        yield break;
    }
    private void Log(string text) { logs.Add(text); }
    private T Field<T>(string name) { return (T)fields[name]; }
    private static T Member<T>(object item, string name) { return (T)item.GetType().GetField(name).GetValue(item); }
    private string Arg(string name) { return name == "-etgm-real-route" ? "Mainline" : null; }
    private sealed class State { public byte kind = 2; }
    private sealed class Entry
    {
        public int netId = 1;
        public int pickupObjectId = 10;
        public byte pedestalVariant = 1;
        public Guid owner;
        public Vector2 position = new Vector2(2, 3);
        public bool claimed;
        public RewardPedestal pedestal;
    }
    private sealed class Outcome { public Guid winner; public byte slot = 1; public object state; }
    private sealed class Receipt
    {
        public bool completed = true, consumed = true, busy, inserted = true, random;
        public PlayerController player;
        public object dungeon = GameManager.Instance.Dungeon, state;
        public int floor = 1;
        public PickupObject acquired;
    }
    private static int checks;
    private static void Assert(bool ok, string label)
    {
        checks++;
        if (!ok) throw new InvalidOperationException("FAIL: " + label);
    }
    private static void Reject(Action action, string label)
    {
        bool rejected = false;
        try { action(); } catch (InvalidDataException) { rejected = true; } catch (FormatException) { rejected = true; }
        Assert(rejected, label);
    }
    private static float RectangleDistance(Vector2 point, Vector2 min, Vector2 max)
    {
        float x = Math.Max(min.x - point.x, Math.Max(0f, point.x - max.x));
        float y = Math.Max(min.y - point.y, Math.Max(0f, point.y - max.y));
        return (float)Math.Sqrt(x * x + y * y);
    }
    private static void TestStandpoints(PlayerController player)
    {
        Vector2 min = new Vector2(140.1875f, 175.125f), max = new Vector2(141.8125f, 177.0625f);
        List<Vector2> points = FullRunPedestalStandpoints(min, max);
        Assert(points.Count <= 83 && new HashSet<Vector2>(points).Count == points.Count,
            "standpoints are unique and bounded");
        Assert(points.TrueForAll(delegate(Vector2 p) {
            float d = RectangleDistance(p, min, max); return d > 0f && d < 1f;
        }), "standpoints stay within native reach");
        Assert(FullRunPedestalStandpoints(min, new Vector2(min.x + 9f, max.y)).Count == 0,
            "oversized pedestal bounds rejected");
        Assert(FullRunPedestalStandpoints(min, new Vector2(max.x, min.y + 9f)).Count == 0,
            "oversized pedestal height rejected");
        Assert(FullRunPedestalStandpoints(max, min).Count == 0
            && FullRunPedestalStandpoints(min, min).Count == 0, "invalid pedestal extent rejected");
        Assert(FullRunPedestalStandpoints(new Vector2(float.NaN, min.y), max).Count == 0
            && FullRunPedestalStandpoints(min, new Vector2(max.x, float.PositiveInfinity)).Count == 0,
            "nonfinite pedestal bounds rejected");
        RewardPedestal target = new RewardPedestal { distance = delegate(Vector2 p) { return RectangleDistance(p, min, max); } };
        RewardPedestal other = new RewardPedestal { distance = delegate(Vector2 p) {
            return RectangleDistance(p, new Vector2(138.75f, 173.875f), new Vector2(140.375f, 175.8125f)); } };
        RewardPedestal heart = new RewardPedestal { distance = delegate(Vector2 p) {
            return RectangleDistance(p, new Vector2(143f, 175.6056f), new Vector2(144f, 176.6056f)); } };
        RoomHandler room = new RoomHandler();
        room.select = delegate(Vector2 p) {
            IPlayerInteractable best = null; float distance = 1f;
            foreach (IPlayerInteractable candidate in new IPlayerInteractable[] { other, target, heart })
            {
                float d = candidate.GetDistanceToPoint(p);
                if (d < distance) { distance = d; best = candidate; }
            }
            return best;
        };
        Assert(points.GetRange(0, 3).TrueForAll(delegate(Vector2 p) {
            return !FullRunNearestInteraction(room, target, player, p);
        }), "native competing loot is not bypassed");
        Assert(points.Exists(delegate(Vector2 p) { return FullRunNearestInteraction(room, target, player, p); }),
            "alternatives escape competing loot at legacy points");
        Assert(points.Exists(delegate(Vector2 p) { return p.y > max.y; }), "standpoints include top approach");
        room.select = delegate(Vector2 p) { return other; };
        Assert(!points.Exists(delegate(Vector2 p) { return FullRunNearestInteraction(room, target, player, p); }),
            "fully blocked target remains unavailable");
        Assert(!FullRunNearestInteraction(room, target, player, new Vector2(float.NaN, 0f)),
            "nonfinite selection point rejected");
    }
    private static bool Tick(IEnumerator routine, float time)
    {
        Time.realtimeSinceStartup = time;
        int iterations = 0;
        while (routine.MoveNext())
        {
            if (++iterations > 16) throw new InvalidOperationException("FAIL: same-frame settle retry loop");
            IEnumerator child = routine.Current as IEnumerator;
            if (child == null) return true;
            while (child.MoveNext()) throw new InvalidOperationException("unexpected stub wait");
        }
        return false;
    }
    private static RealPlayProbe SettlingProbe(out IEnumerator routine, float deadline)
    {
        RealPlayProbe probe = new RealPlayProbe();
        Guid owner = Guid.NewGuid();
        FullRunPedestalEvidence row = new FullRunPedestalEvidence {
            world = 1, netId = 1, item = 10, variant = 1, owner = owner, position = new Vector2(2, 3) };
        RewardPedestal view = new RewardPedestal { contents = new PickupObject(),
            m_itemDisplaySprite = new tk2dBaseSprite() };
        RoomHandler.current.nearest = view;
        probe.fields["netPickupsById"] = new Hashtable {
            { 1, new Entry { owner = owner, pedestal = view } } };
        Time.realtimeSinceStartup = 0f;
        routine = probe.SettleFullRunPedestal(RoomHandler.current, new DungeonData(), 1,
            row, view, new List<Vector2>(), deadline);
        return probe;
    }
    private static void ExpectSettleFailure(IEnumerator routine, float time, string message, string label)
    {
        bool failed = false;
        try { Tick(routine, time); }
        catch (Exception error) { failed = error.Message == message; }
        Assert(failed, label);
    }
    private static void TestSettling()
    {
        IEnumerator routine;
        RealPlayProbe probe = SettlingProbe(out routine, 45f);
        Assert(Tick(routine, 0f) && Tick(routine, .49f), "settle waits continuous half second");
        Assert(!Tick(routine, .5f), "settle completes after half second");
        Assert(probe.worldChecks == 3 && probe.stops == 4, "settle checks world and stops input including completion");
        Assert(probe.logs.Exists(delegate(string s) { return s.Contains("FULLRUN pedestal settled net=1"); }),
            "settle records observed completion");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        probe.combatPlayer.CenterPosition = new Vector2(.06f, 0f);
        Assert(Tick(routine, .49f) && Tick(routine, .5f), "drift resets continuous settle window");
        Assert(!Tick(routine, 1f), "drift can settle at new anchor");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        probe.combatPlayer.CenterPosition = new Vector2(.04f, 0f); Tick(routine, .25f);
        probe.combatPlayer.CenterPosition = new Vector2(.08f, 0f);
        Assert(Tick(routine, .5f), "cumulative drift is measured from stable anchor");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        probe.testReady = false;
        Assert(Tick(routine, .49f) && probe.reselects == 1 && probe.walks == 1
            && probe.observedDeadline == 45f, "lost selection reroutes within original deadline");
        Assert(Tick(routine, .5f) && !Tick(routine, 1f), "lost selection resets continuous settle window");
        probe = SettlingProbe(out routine, 45f);
        ((Entry)probe.Field<IDictionary>("netPickupsById")[1]).pedestal.distance = delegate(Vector2 p) { return 2f; };
        Assert(Tick(routine, 0f) && probe.reselects == 1 && probe.walks == 1,
            "unready retry yields a frame");
        ExpectSettleFailure(routine, 45f, "FULLRUN pedestal did not settle net=1",
            "unready retry retains deadline");
        probe = SettlingProbe(out routine, .75f);
        Tick(routine, 0f);
        probe.combatPlayer.CenterPosition = new Vector2(.06f, 0f); Tick(routine, .49f);
        int stops = probe.stops;
        ExpectSettleFailure(routine, .75f, "FULLRUN pedestal did not settle net=1", "settle deadline is bounded");
        Assert(probe.stops == stops + 1, "timeout stops input");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f); probe.testWorldValid = false; stops = probe.stops;
        ExpectSettleFailure(routine, .5f, "test world changed", "world change cannot settle");
        Assert(probe.stops == stops + 1, "world failure stops input");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        ((Entry)probe.Field<IDictionary>("netPickupsById")[1]).pedestal = new RewardPedestal();
        ExpectSettleFailure(routine, .5f, "FULLRUN settling pedestal retains native identity net=1",
            "replacement view cannot settle");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        ((Entry)probe.Field<IDictionary>("netPickupsById")[1]).claimed = true;
        ExpectSettleFailure(routine, .5f, "FULLRUN settling pedestal retains native identity net=1",
            "claimed pedestal cannot settle");
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f);
        ((Entry)probe.Field<IDictionary>("netPickupsById")[1]).pedestal.m_itemDisplaySprite.renderer.enabled = false;
        ExpectSettleFailure(routine, .5f, "FULLRUN settling pedestal retains native identity net=1",
            "lost display cannot settle");
        foreach (Vector2 invalid in new Vector2[] { new Vector2(float.NaN, 0f), new Vector2(0f, float.NaN),
            new Vector2(float.PositiveInfinity, 0f), new Vector2(0f, float.NegativeInfinity) })
        {
            probe = SettlingProbe(out routine, 45f);
            probe.combatPlayer.CenterPosition = invalid;
            ExpectSettleFailure(routine, 0f, "FULLRUN settling pedestal position is finite net=1",
                "nonfinite position cannot settle");
        }
        probe = SettlingProbe(out routine, 45f);
        Tick(routine, 0f); stops = probe.stops;
        ((IDisposable)routine).Dispose();
        Assert(probe.stops == stops + 1, "disposed settling stops input");
    }
    private static void Run(string path)
    {
        RealPlayProbe probe = new RealPlayProbe { output = path };
        TestStandpoints(probe.combatPlayer);
        RewardPedestal target = new RewardPedestal { contents = new Gun() };
        RoomHandler diagnosticRoom = new RoomHandler();
        diagnosticRoom.nearest = new RewardPedestal { pickedUp = true };
        for (int i = 0; i < 18; i++) diagnosticRoom.interactables.Add(new RewardPedestal());
        RoomHandler.unassignedInteractableObjects.AddRange(diagnosticRoom.interactables);
        probe.fields["pedestalPickups"] = new Hashtable();
        List<Vector2> points = new List<Vector2> { new Vector2(1, 2), new Vector2(3, 4), new Vector2(5, 6) };
        probe.ObserveFullRunPedestalCandidates(diagnosticRoom, target, 5, points);
        Assert(probe.logs.FindAll(delegate(string s) { return s.Contains("competitor distance="); }).Count == 48,
            "competitor diagnostics bounded per point");
        Assert(probe.logs.FindAll(delegate(string s) { return s.Contains("count=18 omitted=2"); }).Count == 3,
            "competitor diagnostics deduplicate room and unassigned");
        Assert(probe.logs.Exists(delegate(string s) { return s.Contains("selectedTarget=False") && s.Contains("pickedUp=True"); }),
            "diagnostic identifies selected retired competitor");
        Assert(probe.logs[0].Contains("net=untracked") && probe.logs[0].Contains("roomRegistered=True"),
            "diagnostic retains untracked and registration evidence");
        Assert(points.Count == 3 && !target.pickedUp && diagnosticRoom.interactables.Count == 18,
            "diagnostics preserve candidates and world state");
        Assert(probe.FullRunInteractionIdentity(null, diagnosticRoom) == "none", "missing nearest is explicit");
        RoomHandler.unassignedInteractableObjects.Clear();
        Guid owner = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        string valid = "1\t10\t1\t" + owner + "\t2\t3\t1";
        FullRunPedestalEvidence row = ReadFullRunPedestal(valid, 1);
        Assert(row.netId == 1 && row.item == 10 && row.position.y == 3 && row.owner == owner, "manifest round trip");
        Reject(delegate { ReadFullRunPedestal(valid + "\textra", 1); }, "manifest columns enforced");
        Reject(delegate { ReadFullRunPedestal(valid, 2); }, "manifest world enforced");
        Reject(delegate { ReadFullRunPedestal(valid.Replace("\t2\t3\t", "\tNaN\t3\t"), 1); }, "manifest finite position enforced");
        Reject(delegate { ReadFullRunPedestal(valid.Replace(owner.ToString(), Guid.Empty.ToString()), 1); }, "manifest owner enforced");
        Reject(delegate { ReadFullRunPedestal("0" + valid.Substring(1), 1); }, "manifest positive id enforced");
        bool complete;
        Assert(probe.FinishFullRunPedestals(out complete) && !complete && probe.fullRunPedestalEvidence.Count == 5,
            "missing worlds remain uncovered");
        probe.fullRunPedestalEvidence.Clear();
        probe.fullRunPedestalEvidence.Add(row);
        Assert(!probe.FinishFullRunPedestals(out complete) && row.status == "FAIL", "interrupted pedestal cannot pass");
        probe.fullRunPedestalEvidence.Clear();
        for (int world = 1; world <= 5; world++)
            probe.fullRunPedestalEvidence.Add(new FullRunPedestalEvidence { world=world, netId=world,
                item=10, variant=1, owner=owner, status="PASS", detail="native\tinput\n" });
        Assert(probe.FinishFullRunPedestals(out complete) && complete, "observed route can pass");
        Assert(File.ReadAllLines(Path.Combine(path, "pedestal-route.tsv"))[1].Split('\t').Length == 8, "evidence cells escaped");
        probe.fullRunPedestalEvidence[4].netId = 1; probe.fullRunPedestalEvidence[4].world = 1;
        Assert(!probe.FinishFullRunPedestals(out complete), "duplicate net cannot cover reward");
        probe.fullRunPedestalEvidence.RemoveAt(5);
        probe.fullRunPedestalEvidence[4].world = 5;
        probe.fullRunPedestalEvidence[4].status = "PASS";
        Assert(probe.FinishFullRunPedestals(out complete) && complete, "network ids may repeat in a different world");
        probe.fullRunPedestalEvidence[4].netId = 5; probe.fullRunPedestalEvidence[4].status = "PASS";
        probe.fullRunPedestalEvidence[4].world = 6;
        Assert(!probe.FinishFullRunPedestals(out complete), "out of route reward rejected");
        probe.fullRunPedestalEvidence.Clear();
        probe.fullRunPedestalEvidence.Add(new FullRunPedestalEvidence { world=1, status="PASS" });
        Assert(!probe.FinishFullRunPedestals(out complete), "empty pass rejected");
        Entry entry = new Entry { owner = owner };
        probe.fields["netPickupsById"] = new Hashtable { { 1, entry } };
        Assert(probe.FullRunPedestalEntry(row) == entry, "exact local definition matches host");
        entry.owner = Guid.NewGuid();
        Assert(probe.FullRunPedestalEntry(row) == null, "wrong owner rejected");
        row.shared = true; entry.owner = Guid.Empty;
        Assert(probe.FullRunPedestalEntry(row) == entry, "shared definition must be public");
        entry.owner = owner;
        Assert(probe.FullRunPedestalEntry(row) == null, "private definition cannot masquerade as shared");
        row.shared = false;
        entry.owner = owner; entry.pickupObjectId = 11;
        Assert(probe.FullRunPedestalEntry(row) == null, "wrong contents rejected");
        entry.pickupObjectId = 10; entry.pedestalVariant = 2;
        Assert(probe.FullRunPedestalEntry(row) == null, "wrong authored variant rejected");
        entry.pedestalVariant = 1; entry.position = new Vector2(8, 9);
        Assert(probe.FullRunPedestalEntry(row) == null, "wrong position rejected");
        entry.position = row.position; entry.claimed = true;
        Assert(probe.FullRunPedestalEntry(row) == null, "claimed definition is not available");
        entry.claimed = false;
        List<string> manifest = probe.FullRunPedestalManifest(RoomHandler.current, 1);
        Assert(manifest.Count == 1 && ReadFullRunPedestal(manifest[0], 1).owner == owner, "host manifest preserves private reward");
        object collection = new object();
        RewardPedestal view = new RewardPedestal { contents = new PickupObject() };
        view.contents.sprite.Collection = collection; view.contents.sprite.spriteId = 7;
        view.m_itemDisplaySprite = new tk2dBaseSprite { Collection=collection, spriteId=7 };
        Assert(FullRunPedestalDisplay(view, 10, RoomHandler.current), "native shell and correct display accepted");
        view.m_itemDisplaySprite.renderer.enabled = false;
        Assert(!FullRunPedestalDisplay(view, 10, RoomHandler.current), "hidden item display cannot pass");
        view.m_itemDisplaySprite.renderer.enabled = true; view.m_itemDisplaySprite.spriteId = 8;
        Assert(!FullRunPedestalDisplay(view, 10, RoomHandler.current), "wrong displayed sprite cannot pass");
        view.m_itemDisplaySprite.spriteId = 7; view.specRigidbody.enabled = false;
        Assert(!FullRunPedestalDisplay(view, 10, RoomHandler.current), "unlanded body cannot pass");
        view.specRigidbody.enabled = true;
        Assert(!FullRunPedestalDisplay(view, 10, new RoomHandler()), "other room display rejected");
        view.pickedUp = true; view.m_itemDisplaySprite = null;
        Assert(!FullRunPedestalRetired(view, RoomHandler.current), "retired interaction must deregister");
        RoomHandler.current.registered = false;
        Assert(FullRunPedestalRetired(view, RoomHandler.current), "empty native base remains after claim");
        RoomHandler.unassignedInteractableObjects.Add(view);
        Assert(!FullRunPedestalRetired(view, RoomHandler.current), "unassigned interaction must deregister");
        RoomHandler.unassignedInteractableObjects.Clear();
        State state = new State();
        Outcome outcome = new Outcome { winner=owner, state=state };
        PassiveItem item = new PassiveItem();
        Receipt receipt = new Receipt { player=probe.combatPlayer, state=state, acquired=item };
        probe.combatPlayer.passiveItems.Add(item);
        probe.fields["mySlot"] = (byte)1;
        probe.fields["pickupOutcomes"] = new Hashtable { { 1, outcome } };
        probe.fields["pickupAcquisitions"] = new Hashtable { { state, receipt } };
        object result;
        Assert(probe.FullRunPedestalReceipt(row, out result) && result == receipt, "native completed receipt and exact inventory accepted");
        outcome.winner = Guid.Empty;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "removal 255 is not a grant");
        outcome.winner = owner; outcome.slot = 0;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "wrong winner slot rejected");
        outcome.slot = 1; receipt.completed = false;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "incomplete native grant rejected");
        receipt.completed = true; receipt.consumed = false;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "unconsumed native grant rejected");
        receipt.consumed = true; receipt.floor = 2;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "wrong receipt world rejected");
        receipt.floor = 1; receipt.dungeon = new object();
        Assert(!probe.FullRunPedestalReceipt(row, out result), "old dungeon receipt rejected");
        receipt.dungeon = GameManager.Instance.Dungeon; probe.combatPlayer.passiveItems.Clear();
        Assert(!probe.FullRunPedestalReceipt(row, out result), "same item type is not exact inventory ownership");
        probe.combatPlayer.passiveItems.Add(new PassiveItem());
        Assert(!probe.FullRunPedestalReceipt(row, out result), "another instance does not satisfy acquisition");
        receipt.acquired = null; receipt.inserted = false;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "passive receipt cannot omit native instance");
        state.kind = 3;
        Assert(probe.FullRunPedestalReceipt(row, out result), "native duplicate active consumption is explicit");
        receipt.random = true;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "random receipt cannot use duplicate active exception");
        Assert(probe.FullRunInventoryInstances().Count == 1, "inventory observation counts actual instances");
        HashSet<int> before = new HashSet<int> { 1000 };
        HashSet<int> after = new HashSet<int>(before) { item.GetInstanceID() };
        Assert(FullRunPedestalInventoryDelta(before, after, true, item), "single new instance agrees with receipt");
        after.Add(2000);
        Assert(!FullRunPedestalInventoryDelta(before, after, true, item), "duplicate initial grant rejected");
        Assert(!FullRunPedestalInventoryDelta(before, after, false, null), "consumption cannot add inventory");
        Assert(FullRunPedestalInventoryDelta(before, before, false, null), "duplicate active consumption adds nothing");
        Assert(!FullRunPedestalInventoryDelta(before, before, true, item), "inserted receipt needs new instance");
        TestSettling();
    }
    private static void TestReclaimedReceipts(bool host)
    {
        RealPlayProbe probe = new RealPlayProbe { role = host ? "A" : "B" };
        instance = probe;
        Guid owner = Guid.NewGuid();
        byte slot = host ? (byte)0 : (byte)1;
        State state = new State();
        Outcome outcome = new Outcome { winner = owner, slot = slot, state = state };
        Entry entry = new Entry();
        PassiveItem item = new PassiveItem();
        Receipt receipt = new Receipt { player = probe.combatPlayer, state = state, acquired = item };
        probe.combatPlayer.passiveItems.Add(item);
        probe.fields["mySlot"] = slot;
        IDictionary outcomes = new Hashtable(), acquisitions = new Hashtable { { state, receipt } };
        HashSet<int> completed = new HashSet<int>();
        probe.fields["pickupOutcomes"] = outcomes;
        probe.fields["pickupAcquisitions"] = acquisitions;
        probe.fields["completedPickupGrants"] = completed;
        FullRunPedestalEvidence row = new FullRunPedestalEvidence { netId = 1, item = 10,
            variant = 1, world = 1, owner = owner };
        Action commit = delegate {
            if (host) FullRunPedestalHostPostfix(probe.mod, entry);
            else FullRunPedestalClientPostfix(probe.mod, entry.netId, outcomes[entry.netId]);
        };
        FullRunPedestalEquipmentPostfix(probe.mod, state, true);
        Assert(probe.fullRunObservedReceipts.Count == 0, "no acquisition observation outside pedestal check");
        probe.fullRunObservePedestalClaims = true;
        FullRunPedestalEquipmentPostfix(probe.mod, state, false);
        Assert(probe.fullRunObservedReceipts.Count == 0, "false acquisition result is not recorded");
        FullRunPedestalEquipmentPostfix(probe.mod, state, true);
        Assert(ReferenceEquals(probe.fullRunObservedReceipts[state], receipt) && ReferenceEquals(acquisitions[state], receipt),
            "successful acquisition observes the actual receipt without changing the product table");
        if (host)
        {
            commit();
            Assert(probe.fullRunObservedOutcomes.Count == 0, "host outcome must exist in the product table");
            outcomes[1] = outcome;
        }
        else
        {
            outcomes[1] = outcome;
            commit();
            Assert(probe.fullRunObservedOutcomes.Count == 0, "client grant must be complete before caching");
            completed.Add(1);
        }
        acquisitions.Clear();
        commit();
        Assert(ReferenceEquals(probe.fullRunObservedOutcomes[1], outcome) && ReferenceEquals(outcomes[1], outcome),
            "commit observes the actual outcome without changing the product table");
        object result;
        Assert(probe.FullRunPedestalReceipt(row, out result) && ReferenceEquals(result, receipt),
            "committed receipt survives acquisition reclamation");
        outcomes.Clear();
        Assert(probe.FullRunPedestalReceipt(row, out result) && ReferenceEquals(result, receipt),
            "exact committed receipt survives reclamation of both product records");
        State otherState = new State();
        Outcome live = new Outcome { winner = Guid.NewGuid(), slot = slot, state = otherState };
        outcomes[1] = live;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "conflicting live outcome takes precedence");
        live.winner = owner;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "live outcome must use the receipt for its own state");
        Receipt liveReceipt = new Receipt { completed = false, player = probe.combatPlayer, state = state, acquired = item };
        outcomes[1] = outcome;
        acquisitions[state] = liveReceipt;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "incomplete live receipt takes precedence");
        liveReceipt.completed = true;
        Assert(probe.FullRunPedestalReceipt(row, out result) && ReferenceEquals(result, liveReceipt),
            "valid live receipt is used instead of retained evidence");
        acquisitions.Clear(); outcomes.Clear();
        probe.combatPlayer.passiveItems.Clear();
        Assert(!probe.FullRunPedestalReceipt(row, out result), "reclaimed receipt still needs exact inventory ownership");
        probe.combatPlayer.passiveItems.Add(item);
        receipt.floor = 2;
        Assert(!probe.FullRunPedestalReceipt(row, out result), "reclaimed receipt still needs the correct world");
        receipt.floor = 1;

        entry.netId = 2;
        Outcome remote = new Outcome { winner = Guid.NewGuid(), slot = host ? (byte)1 : (byte)0, state = otherState };
        outcomes[2] = remote;
        completed.Add(2);
        commit();
        outcomes.Clear();
        Assert(ReferenceEquals(probe.FullRunPedestalOutcome(2), remote) && ReferenceEquals(probe.FullRunPedestalOutcome(1), outcome),
            "co-op can observe a remote outcome independently of a local receipt");
        probe.ClearFullRunPedestalObservation();
        Assert(!probe.fullRunObservePedestalClaims && probe.fullRunObservedReceipts.Count == 0
            && probe.FullRunPedestalOutcome(1) == null && probe.FullRunPedestalOutcome(2) == null,
            "cleanup releases all observed receipts and outcomes");
        instance = null;
    }
    public static int Main(string[] args)
    {
        try
        {
            Run(args[0]);
            TestReclaimedReceipts(true);
            TestReclaimedReceipts(false);
            Console.WriteLine("FULLRUN-PEDESTALS checks=" + checks + " failures=0");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
