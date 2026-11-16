using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public partial class GameObject { public bool activeSelf { get { return activeInHierarchy; } } }
    public partial class Transform : Object { public Vector3 localScale = Vector3.one; }
    public partial struct Vector2
    {
        public static Vector2 right { get { return new Vector2(1, 0); } }
        public static Vector2 operator /(Vector2 value, float amount) { return new Vector2(value.x / amount, value.y / amount); }
        public static float Distance(Vector2 first, Vector2 second)
        {
            float horizontal = first.x - second.x, vertical = first.y - second.y;
            return (float)Math.Sqrt(horizontal * horizontal + vertical * vertical);
        }
    }
    public partial struct Vector3
    {
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 Lerp(Vector3 first, Vector3 second, float fraction)
        {
            return first + (second - first) * Math.Min(1, Math.Max(0, fraction));
        }
        public static bool operator ==(Vector3 first, Vector3 second) { return first.x == second.x && first.y == second.y && first.z == second.z; }
        public static bool operator !=(Vector3 first, Vector3 second) { return !(first == second); }
        public override bool Equals(object value) { return value is Vector3 && this == (Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { } }
}
public static class BraveTime { public static float DeltaTime { get { return 0.1f; } } }
public partial struct IntVector2
{
    public static IntVector2 operator -(IntVector2 first, IntVector2 second) { return new IntVector2(first.x - second.x, first.y - second.y); }
}
public static partial class FixtureExtensions
{
    public static IntVector2 IntXY(this Vector3 position) { return position.IntXY(VectorConversions.Floor); }
}
public partial class PickupObject
{
    public ItemQuality quality;
    public static bool RatBeatenAtPunchout, ItemIsBeingTakenByRat;
    protected int m_numberTimesRatTheftAttempted;
    public bool RatEligible() { return ShouldBeTakenByRat(sprite.WorldCenter); }
    public IEnumerator BeginRatTheft() { return HandleRatTheft(); }
}
public partial class PlayerController { public bool PlayerIsRatTransformed; }
public partial class PassiveItem
{
    public static Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
}
public class RingOfResourcefulRatItem : PassiveItem { }
public class NotePassiveItem : PassiveItem { }
public partial class EncounterTrackable
{
    public bool UsesPurpleNotifications;
    public string GetModifiedDisplayName() { return "fixture rat target"; }
}
public partial class GameStatsManager { public float ratThefts; }
public partial class RewardManager
{
    public GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
}
public static partial class LootEngine
{
    public static int ratSelections;
    public static T GetItemOfTypeAndQuality<T>(PickupObject.ItemQuality quality, GenericLootTable table) where T : PickupObject
    {
        ratSelections++;
        T selected = table.item.GetComponent<T>();
        if (selected == null || selected.quality != quality) throw new InvalidOperationException("Rat fixture pool type/quality mismatch");
        return selected;
    }
}
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, RATGEON } }
public class RatTileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
namespace Dungeonator
{
    public partial class Dungeon { public static bool IsGenerating; public RatTileIndices tileIndices = new RatTileIndices(); }
    public partial class RoomHandler
    {
        public bool IsSecretRoom;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public partial class Area { public IntVector2 basePosition; }
        public void RegisterInteractable(NoteDoer note) { Fixture.ratNotes++; }
    }
}
public partial class GameManager
{
    public PlayerController[] AllPlayers { get { return SecondaryPlayer == null ? new[] { PrimaryPlayer } : new[] { PrimaryPlayer, SecondaryPlayer }; } }
    public PlayerController GetPlayerClosestToPoint(Vector2 point) { return AllPlayers.OrderBy(player => Vector2.Distance(point, player.CenterPosition)).First(); }
}
public interface IPlayerInteractable { }
public partial class Gun : IPlayerInteractable { }
public partial class PlayerItem : IPlayerInteractable { }
public class RatAnimator { public void PlayUntilFinished(string clip, bool suppressHitStates = false) { } }
public partial class TalkDoerLite
{
    public object CurrentPath;
    public RatAnimator aiAnimator = new RatAnimator();
    public RoomHandler GetAbsoluteParentRoom() { return GameManager.Instance.Dungeon.data.Entrance; }
    public void StartCoroutine(IEnumerator routine) { Fixture.ratGrabRoutine = routine; }
}
public class NoteDoer : Component
{
    public string stringKey;
    public bool alreadyLocalized;
    public GameObject InstantiateObject(RoomHandler room, IntVector2 position) { return new GameObject().AddComponent<NoteDoer>().gameObject; }
}
public static class StringTableManager { public static string GetLongString(string key) { return "rat stole %ITEM"; } }
public class PrefabDatabase
{
    public static PrefabDatabase Instance = new PrefabDatabase();
    public GameObject ResourcefulRatThief;
}
public class PlayMakerFSM : Component
{
    public Fsm Fsm;
    public FsmState[] FsmStates;
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class Fsm { public FsmState ActiveState; public bool SuppressGlobalTransitions; }
    public partial class FsmState { public FsmStateAction[] Actions; }
    public partial class ThievingRatGrabby
    {
        public NoteDoer notePrefab;
        private Vector2 m_lastPosition;
        private TalkDoerLite m_talkDoer;
        private bool m_grabby;
    }
}
public static partial class Fixture
{
    public static IEnumerator ratGrabRoutine;
    public static int ratNotes;
    private static int ratCases;
    public static void CloneRatFsm(GameObject clone)
    {
        PlayMakerFSM machine = clone.GetComponent<PlayMakerFSM>();
        if (machine == null) return;
        FsmState state = new FsmState { Name = "Grabby" };
        Fsm fsm = new Fsm { Name = "Rat fixture", ActiveState = state };
        ThievingRatGrabby grab = new ThievingRatGrabby {
            Owner = clone, Fsm = fsm, State = state, notePrefab = new GameObject().AddComponent<NoteDoer>() };
        state.Actions = new FsmStateAction[] { grab };
        machine.Fsm = fsm; machine.FsmStates = new[] { state };
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin RatReset(bool client, bool ring, bool session)
    {
        ratCases++;
        Console.WriteLine("RAT_CASE index=" + ratCases + " client=" + client + " ring=" + ring + " session=" + session);
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        plugin.sessionStarted = session;
        PickupObject.ItemIsBeingTakenByRat = PickupObject.RatBeatenAtPunchout = Dungeon.IsGenerating = false;
        PassiveItem.ActiveFlagItems.Clear(); RoomHandler.unassignedInteractableObjects.Clear();
        GameStatsManager.Instance.ratThefts = 0; LootEngine.ratSelections = ratNotes = 0; ratGrabRoutine = null;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.specRigidbody.UnitCenter = new Vector2(24, 20);
        player.CenterPosition = new Vector2(50, 50);
        player.CurrentRoom = new RoomHandler();
        if (ring) PassiveItem.IncrementFlag(player, typeof(RingOfResourcefulRatItem));
        GameObject prefab = new GameObject { name = "ResourcefulRatThief_fixture" };
        prefab.AddComponent<TalkDoerLite>(); prefab.AddComponent<PlayMakerFSM>();
        CloneRatFsm(prefab); PrefabDatabase.Instance.ResourcefulRatThief = prefab;
        GameManager.Instance.RewardManager.GunsLootTable.item = PickupObjectDatabase.GetById(47).gameObject;
        GameManager.Instance.RewardManager.ItemsLootTable.item = PickupObjectDatabase.GetById(109).gameObject;
        return plugin;
    }
    private static PickupObject RatGift(bool gun, string owner)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.inventory.maxGuns = 1;
        bool filled = LootEngine.TryGivePrefabToPlayer(PickupObjectDatabase.GetById(gun ? 100 : 102).gameObject, player);
        bool full = filled && (gun ? player.inventory.AllGuns.Count == player.inventory.maxGuns : player.activeItems.Count == player.maxActiveItemsHeld);
        Check(full,
            "rat gift starts at natively acquired capacity");
        if (!full) return null;
        GameManager.Instance.RewardManager.daveReward = gun ? 14 : 108;
        Console.WriteLine("RAT_GIFT owner=" + owner + " pickup=" + GameManager.Instance.RewardManager.daveReward);
        SpawnPickup action = new SpawnPickup { Owner = Talker(owner), Fsm = new Fsm { Name = "Dungeon FSM" },
            State = new FsmState { Name = "Gift" }, mode = SpawnPickup.Mode.DaveStyleFloorReward,
            spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer };
        action.OnEnter();
        PickupObject gift = spawnedObjects.Select(value => value.GetComponent<PickupObject>())
            .LastOrDefault(value => value != null && value.PickupObjectId == (gun ? 14 : 108));
        Check(action.finished && gift != null, "rat target comes from native NPC overflow spawn");
        if (gift != null) gift.sprite.WorldCenter = gift.transform.position;
        return gift;
    }
    private static PickupObject RatSteal(PickupObject target)
    {
        Check(target.RatEligible(), "rat native eligibility admits distant abandoned target");
        if (!target.RatEligible()) return null;
        RoomHandler.unassignedInteractableObjects.Add(target);
        int spawnedBefore = LootEngine.spawned.Count;
        IEnumerator theft = target.BeginRatTheft();
        PlayMakerFSM machine = null;
        for (int frame = 0; frame < 100 && machine == null; frame++)
        {
            if (!theft.MoveNext()) break;
            machine = spawnedObjects.Select(value => value.GetComponent<PlayMakerFSM>()).LastOrDefault(value => value != null);
        }
        Check(machine != null, "rat native theft instantiates configured prefab");
        if (machine == null) return null;
        ThievingRatGrabby action = machine.FsmStates.SelectMany(state => state.Actions).OfType<ThievingRatGrabby>().Single();
        Check(ReferenceEquals(action.TargetObject, target) && PickupObject.ItemIsBeingTakenByRat,
            "rat native theft binds actual TargetObject through prefab FSM actions");
        action.Awake(); action.OnEnter(); action.OnLateUpdate();
        Check(ratGrabRoutine != null, "rat native OnLateUpdate schedules actual HandleGrabby iterator");
        if (ratGrabRoutine == null) return null;
        int steps = 0;
        while (steps++ < 100 && ratGrabRoutine.MoveNext()) { }
        Check(action.finished && !action.Fsm.SuppressGlobalTransitions && steps < 100, "rat native grab finishes and releases transition suppression");
        UnityEngine.Object.Destroy(machine.gameObject);
        Check(!theft.MoveNext() && !PickupObject.ItemIsBeingTakenByRat, "rat theft clears global latch after modeled departure");
        Check(target.gameObject.destroyed && !RoomHandler.unassignedInteractableObjects.Contains(target)
            && GameStatsManager.Instance.ratThefts == 1 && ratNotes == 1, "rat native removal note and statistic execute once");
        return LootEngine.spawned.Skip(spawnedBefore).LastOrDefault();
    }
    private static void RatPersonal(bool client, bool gun)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = RatReset(client, true, true);
        PickupObject gift = RatGift(gun, "NPC_LostAdventurer");
        if (gift == null) return;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        EtgMultiplayer.NpcPersonalRewardSource original = gift.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>();
        bool personal = original != null && original.player == player && original.owner == Guid.Empty && !gift.IgnoredByRat;
        Check(personal,
            "rat real NPC source remains untracked and rat eligible");
        if (!personal) return;
        plugin.Scan(gift);
        Check(!gift.gameObject.destroyed && !gift.IgnoredByRat && plugin.shared == 0 && plugin.Pending == 0,
            "rat original personal reward survives first observation without TrackPickup immunity");
        PickupObject replacement = RatSteal(gift);
        Check(replacement != null, "rat ring produces same-kind quality replacement through native SpawnItem");
        if (replacement == null) return;
        EtgMultiplayer.NpcPersonalRewardSource inherited = replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>();
        Console.WriteLine("RAT_REPLACEMENT client=" + client + " gun=" + gun + " destroyed=" + replacement.gameObject.destroyed
            + " source=" + (inherited != null) + " shared=" + plugin.shared + " requests=" + plugin.requests);
        Check(inherited != null && original != null && inherited.player == original.player && inherited.owner == original.owner,
            "rat replacement retains real gift source before first observation");
        Check(!replacement.gameObject.destroyed && plugin.shared == 0 && plugin.requests == 0,
            gun ? "rat unclaimed gun survives synchronous DropGun observation without shared registration" : "rat active replacement has no immediate gun observation");
        Check(replacement.quality == gift.quality && replacement.GetType() == gift.GetType() && LootEngine.ratSelections == 1
            && !PassiveItem.IsFlagSetAtAll(typeof(RingOfResourcefulRatItem)), "rat native replacement keeps kind quality and consumes ring once");
        if (replacement.gameObject.destroyed) return;
        Check(replacement.IgnoredByRat && replacement.ClearIgnoredByRatFlagOnPickup, "rat native replacement immunity lasts until pickup");
        plugin.Scan(replacement);
        Check(!replacement.gameObject.destroyed && plugin.shared == 0 && plugin.requests == 0 && plugin.Pending == 0,
            "rat replacement stays personal at first sweep or client observation");
        if (replacement.gameObject.destroyed || inherited == null) return;
        PlayerController stranger = new GameObject().AddComponent<PlayerController>();
        replacement.Pickup(stranger);
        Check(Inventory(stranger).Count == 0, "rat replacement rejects wrong local player");
        if (gun)
        {
            Gun held = player.inventory.AllGuns[0];
            player.inventory.RemoveGunFromInventory(held); held.DropGun();
        }
        else player.DropActiveItem(player.activeItems[0]);
        replacement.Pickup(player);
        PickupObject claimed = Inventory(player).SingleOrDefault(value => value.PickupObjectId == replacement.PickupObjectId);
        Check(claimed != null && !claimed.IgnoredByRat && (plugin.CapturedFlags(claimed) & 1) != 0,
            "rat recipient native pickup clears immunity and records acquisition");
        if (claimed == null) return;
        int shares = plugin.shared, requests = plugin.requests;
        if (gun) { player.inventory.RemoveGunFromInventory((Gun)claimed); ((Gun)claimed).DropGun(); }
        else player.DropActiveItem((PlayerItem)claimed);
        Check(client ? plugin.requests == requests + 1 : plugin.shared == shares + 1, "rat claimed reward native Drop rejoins sharing");
        DebrisObject ordinary = LootEngine.SpawnItem(PickupObjectDatabase.GetById(109).gameObject, new Vector3(24, 20, 0), Vector2.zero, 0);
        Check(ordinary.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null, "rat source scope does not pollute following ordinary spawn");
    }
    private static void RatBoundaries(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = RatReset(client, false, true);
        PickupObject gift = RatGift(false, "NPC_LostAdventurer");
        if (gift == null) return;
        PickupObject replacement = RatSteal(gift);
        Check(replacement == null && LootEngine.ratSelections == 0 && plugin.requests == 0 && plugin.shared == 0,
            "rat no-ring theft removes personal gift without inventing replacement");

        plugin = RatReset(client, true, false);
        gift = RatGift(false, "NPC_LostAdventurer");
        if (gift == null) return;
        replacement = RatSteal(gift);
        Check(replacement != null && !replacement.gameObject.destroyed && replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null,
            "rat offline gift keeps native replacement without multiplayer source");
        if (replacement != null) plugin.Scan(replacement);
        Check(plugin.shared == 0 && plugin.requests == 0, "rat offline replacement is not shared");

        plugin = RatReset(client, true, true);
        PickupObject ordinary = LootEngine.SpawnItem(PickupObjectDatabase.GetById(108).gameObject,
            new Vector3(24, 20, 0), Vector2.zero, 0).GetComponent<PickupObject>();
        ordinary.sprite.WorldCenter = ordinary.transform.position;
        replacement = RatSteal(ordinary);
        Check(replacement != null && replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null,
            "rat nonpersonal target stays outside source inheritance");
        if (replacement != null)
        {
            plugin.Scan(replacement);
            Check(client ? replacement.gameObject.destroyed && plugin.requests == 0 : plugin.shared > 0,
                "rat ordinary replacement preserves client unclaimed discard or host shared route");
        }

        plugin = RatReset(client, true, true);
        gift = RatGift(false, "NPC_LostAdventurer");
        if (gift == null) return;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.DropActiveItem(player.activeItems[0]); gift.Pickup(player);
        Check(player.activeItems.Contains((PlayerItem)gift) && (plugin.CapturedFlags(gift) & 1) != 0,
            "rat acquired boundary uses native pickup instead of setting bit");
        if (!player.activeItems.Contains((PlayerItem)gift)) return;
        DebrisObject dropped = player.DropActiveItem((PlayerItem)gift);
        PickupObject acquired = dropped.GetComponent<PickupObject>();
        MethodInfo sourceMethod = AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "NpcPersonalSource");
        Check(sourceMethod.Invoke(null, new object[] { acquired }) == null,
            "rat acquired source is inactive after real native drop");
        if (!client) Check(acquired.IgnoredByRat && !acquired.RatEligible(), "rat tracked acquired drop retains ordinary host immunity");

        plugin = RatReset(client, true, true);
        gift = RatGift(false, "NPC_LostAdventurer");
        if (gift == null) return;
        player = GameManager.Instance.PrimaryPlayer;
        player.DropActiveItem(player.activeItems[0]); gift.Pickup(player);
        Check(player.activeItems.Contains((PlayerItem)gift), "rat disconnected-drop precondition uses actual acquired gift");
        if (!player.activeItems.Contains((PlayerItem)gift)) return;
        plugin.sessionStarted = false;
        dropped = player.DropActiveItem((PlayerItem)gift);
        acquired = dropped.GetComponent<PickupObject>();
        acquired.transform.position = new Vector3(24, 20, 0); acquired.sprite.WorldCenter = acquired.transform.position;
        Check(acquired.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() != null && sourceMethod.Invoke(null, new object[] { acquired }) == null,
            "rat offline native drop retains component but retires personal acquisition source");
        replacement = RatSteal(acquired);
        Check(replacement != null && replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null,
            "rat acquired target replacement does not reactivate stale personal source");
    }
    private static void RatOwnerBoundary()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = RatReset(false, true, true);
        PickupObject gift = RatGift(false, "NPC_LostAdventurer");
        if (gift == null) return;
        EtgMultiplayer.NpcPersonalRewardSource source = gift.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>();
        Check(source != null, "rat owner probe starts with real gift source");
        if (source == null) return;
        Guid remoteOwner = Guid.NewGuid(); source.owner = remoteOwner;
        PickupObject replacement = RatSteal(gift);
        Check(replacement != null && replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() != null
            && replacement.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>().owner == remoteOwner,
            "rat replacement inherits nonempty owner without changing participant");
        if (replacement == null) return;
        plugin.Scan(replacement);
        Check(plugin.rewardOwners.SequenceEqual(new[] { remoteOwner }), "rat owned replacement registers only original owner");
        if (!plugin.rewardOwners.Contains(remoteOwner)) return;
        int held = Inventory(GameManager.Instance.PrimaryPlayer).Count;
        replacement.Pickup(GameManager.Instance.PrimaryPlayer);
        Check(Inventory(GameManager.Instance.PrimaryPlayer).Count == held, "rat foreign owner cannot leak reward into local inventory");
        DebrisObject later = LootEngine.SpawnItem(PickupObjectDatabase.GetById(109).gameObject, new Vector3(24, 20, 0), Vector2.zero, 0);
        Check(later.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null, "rat nonempty owner scope is restored after spawn");
    }
    private static void RatEligibility()
    {
        RatReset(false, true, true);
        PickupObject target = RatGift(true, "NPC_LostAdventurer");
        if (target == null) return;
        Check(PickupObjectDatabase.GetById(463).IgnoredByRat && !target.IgnoredByRat && target.RatEligible(),
            "rat ring prefab immunity does not protect separate ordinary reward");
        target.IgnoredByRat = true; Check(!target.RatEligible(), "rat tracked ignored flag retains native exclusion"); target.IgnoredByRat = false;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.CenterPosition = target.sprite.WorldCenter; Check(!target.RatEligible(), "rat nearby player retains native exclusion"); player.CenterPosition = new Vector2(50, 50);
        RoomHandler away = player.CurrentRoom;
        player.CurrentRoom = GameManager.Instance.Dungeon.data.Entrance; Check(!target.RatEligible(), "rat same room retains native exclusion"); player.CurrentRoom = away;
        GameManager.Instance.IsLoadingLevel = true; Check(!target.RatEligible(), "rat loading retains native exclusion"); GameManager.Instance.IsLoadingLevel = false;
        player.healthHaver.IsDead = true; Check(!target.RatEligible(), "rat dead player retains native exclusion"); player.healthHaver.IsDead = false;
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.TUTORIAL;
        Check(!target.RatEligible(), "rat tutorial retains native exclusion");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        Check(target.RatEligible(), "rat ordinary eligibility restored after exclusions");
    }
    private static void RatNativeEdges(string path)
    {
        using (Mono.Cecil.AssemblyDefinition assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
        {
            Mono.Cecil.TypeDefinition action = assembly.MainModule.Types.Single(type => type.FullName == "HutongGames.PlayMaker.Actions.ThievingRatGrabby");
            Mono.Cecil.TypeDefinition iterator = action.NestedTypes.Single(type => type.Name.StartsWith("<HandleGrabby>"));
            Mono.Cecil.MethodDefinition move = iterator.Methods.Single(method => method.Name == "MoveNext");
            Check(iterator.Fields.Count(field => field.FieldType.FullName == action.FullName) == 1,
                "rat installed iterator has one actual action owner field");
            Check(move.Body.Instructions.Count(instruction => {
                Mono.Cecil.MethodReference call = instruction.Operand as Mono.Cecil.MethodReference;
                return call != null && call.DeclaringType.FullName == "LootEngine" && call.Name == "SpawnItem" && call.Parameters.Count == 7;
            }) == 1, "rat installed HandleGrabby contains actual seven-argument SpawnItem site");
            Mono.Cecil.TypeDefinition loot = assembly.MainModule.Types.Single(type => type.Name == "LootEngine");
            Check(loot.Methods.Single(method => method.Name == "SpawnInternal").Body.Instructions.Any(instruction => {
                Mono.Cecil.MethodReference call = instruction.Operand as Mono.Cecil.MethodReference;
                return call != null && call.DeclaringType.Name == "Gun" && call.Name == "DropGun";
            }), "rat installed SpawnInternal has immediate native gun DropGun edge");
        }
    }
    private static void RatRewards(string assembly)
    {
        Item<Gun>(14).quality = PickupObject.ItemQuality.B; Item<Gun>(47).quality = PickupObject.ItemQuality.B;
        Item<PlayerItem>(108).quality = PickupObject.ItemQuality.C; Item<PlayerItem>(109).quality = PickupObject.ItemQuality.C;
        RingOfResourcefulRatItem ring = Item<RingOfResourcefulRatItem>(463); ring.quality = PickupObject.ItemQuality.B; ring.IgnoredByRat = true;
        RatEligibility();
        foreach (bool client in new[] { false, true })
        {
            RatPersonal(client, true); RatPersonal(client, false); RatBoundaries(client);
        }
        RatOwnerBoundary(); RatNativeEdges(assembly);
        Console.WriteLine("NPC-RAT cases=" + ratCases);
    }
}
