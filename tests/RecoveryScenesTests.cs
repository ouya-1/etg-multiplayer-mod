using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    public enum LoadSceneMode { Single, Additive }
    public static class SceneManager
    {
        public static event Action<Scene, LoadSceneMode> sceneLoaded;
        public static void Loaded()
        {
            if (sceneLoaded != null) sceneLoaded(new Scene(), LoadSceneMode.Additive);
        }
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int Id;
        public List<GameObject> RootObjects;
        public bool IsValid() { return Id > 0; }
        public void GetRootGameObjects(List<GameObject> roots)
        {
            if (RootObjects != null) roots.AddRange(RootObjects);
        }
        public static bool operator ==(Scene left, Scene right) { return left.Id == right.Id; }
        public static bool operator !=(Scene left, Scene right) { return left.Id != right.Id; }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return Id; }
    }

}

namespace UnityEngine
{
    public class GameObject
    {
        public static GameObject Rooms, Doors;
        public static int Finds;
        public Scene scene;
        public string name;
        public Transform transform = new Transform();
        public readonly Dictionary<Type, object> Components = new Dictionary<Type, object>();
        public static GameObject Find(string name)
        {
            Finds++;
            return name == "_Rooms" ? Rooms : Doors;
        }
        public T GetComponent<T>() where T : class
        {
            object component;
            return Components.TryGetValue(typeof(T), out component) ? component as T : null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }
    }

    public class Component
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }
    public class Transform { public Vector2 position; }
    public struct Vector2 { public float x, y; }
    public class Renderer { }
    public static class Resources
    {
        public static readonly List<object> Objects = new List<object>();
        public static T[] FindObjectsOfTypeAll<T>()
        {
            List<T> found = new List<T>();
            foreach (object value in Objects) if (value is T) found.Add((T)value);
            return found.ToArray();
        }
    }
}

namespace Dungeonator
{
    public class Dungeon { public GameObject gameObject; }
    public class RoomHandler
    {
        public Area area = new Area();
        public class Area { public int basePosition; }
    }
}

public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon;
}
public class PlayerController { public int PlayerIDX; }
public class TalkDoerLite : Component
{
    public RoomHandler ParentRoom;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public RoomHandler GetAbsoluteParentRoom() { return ParentRoom; }
}
public class PlayMakerFSM : Component { public string FsmName; }
public class ArtfulDodgerRoomController : Component
{
    public RoomHandler Room;
    public RoomHandler GetAbsoluteParentRoom() { return Room; }
}
public class PileOfDarkSoulsPickup : Component { public int TargetPlayerID; }
public class tk2dBaseSprite : Component { }
public class SmashTentController : Component
{
    public TalkDoerLite DrGreet, DrSmash;
    public tk2dBaseSprite TableBottleSprite;
    public GameObject BottleSmashVFX;
    public Transform PlayerStandPoint = new Transform();
}
public static class ResourceCache
{
    public static GameObject Fairy;
    public static object Acquire(string name) { return Fairy; }
}

namespace EtgMultiplayer
{
    internal class GunSoulRecoveryPile
    {
        public static readonly List<PileOfDarkSoulsPickup> LiveInstances = new List<PileOfDarkSoulsPickup>();
        public int id;
    }

    public partial class EtgMultiplayerPlugin
    {
        private class DoctorTent
        {
            internal SmashTentController Source;
            internal Vector2 Position;
            internal tk2dBaseSprite[] Templates;
            internal List<Renderer> Renderers;
            internal List<bool> Enabled;
        }
        private Dungeon doctorDungeon;
        private readonly List<DoctorTent> doctorTents = new List<DoctorTent>();
        private static int NetworkRoomKey(int position) { return position; }
        private static int checks;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("FAIL " + name);
        }
        private static GameObject ObjectIn(int scene, string name)
        {
            return new GameObject { scene = new Scene { Id = scene }, name = name };
        }
        private static void Floor(int main, int rooms)
        {
            GameManager.Instance.Dungeon = new Dungeon { gameObject = ObjectIn(main, "dungeon") };
            GameObject.Rooms = ObjectIn(rooms, "_Rooms");
            GameObject.Doors = null;
        }
        private static PlayMakerFSM Machine(int scene, string name, int room)
        {
            GameObject owner = ObjectIn(scene, name);
            TalkDoerLite talker = new TalkDoerLite { gameObject = owner, ParentRoom = new RoomHandler() };
            talker.ParentRoom.area.basePosition = room;
            owner.Components.Add(typeof(TalkDoerLite), talker);
            PlayMakerFSM machine = new PlayMakerFSM { gameObject = owner,
                FsmName = name == "NPC_ArtfulDodger" ? "DODGER Game of Skill FSM" : "Dungeon FSM" };
            Resources.Objects.Add(machine);
            return machine;
        }
        private static SmashTentController Tent(int scene)
        {
            GameObject owner = ObjectIn(scene, "tent");
            owner.Components.Add(typeof(tk2dBaseSprite), new tk2dBaseSprite { gameObject = owner });
            SmashTentController tent = new SmashTentController { gameObject = owner,
                DrGreet = new TalkDoerLite { gameObject = owner }, DrSmash = new TalkDoerLite { gameObject = owner },
                TableBottleSprite = new tk2dBaseSprite { gameObject = owner }, BottleSmashVFX = owner };
            Resources.Objects.Add(tent);
            return tent;
        }
        private static void Consumers()
        {
            Floor(10, 20);
            Resources.Objects.Clear();
            Machine(30, "NPC_GunslingKing", 7);
            Machine(20, "NPC_GunslingKing", 8);
            PlayMakerFSM king = Machine(20, "NPC_GunslingKing", 7);
            Check(FindNpcGunslingMachine(7, "NPC_GunslingKing") == king, "gunsling additive scene with room and name match");
            Check(FindNpcGunslingMachine(7, "NPC_Manservantes") == null, "gunsling other name excluded");
            Machine(30, "NPC_ArtfulDodger", 9);
            PlayMakerFSM winchester = Machine(20, "NPC_ArtfulDodger", 9);
            Check(FindNpcWinchesterMachine(9) == winchester, "winchester additive FSM");
            ArtfulDodgerRoomController foreign = new ArtfulDodgerRoomController { gameObject = ObjectIn(30, "range"), Room = new RoomHandler() };
            foreign.Room.area.basePosition = 9;
            Resources.Objects.Add(foreign);
            ArtfulDodgerRoomController range = new ArtfulDodgerRoomController { gameObject = ObjectIn(20, "range"), Room = foreign.Room };
            Resources.Objects.Add(range);
            Check(FindNpcWinchesterController(9) == range, "winchester additive controller");
            Check(FindNpcWinchesterController(99) == null, "winchester other room excluded");

            GunSoulRecoveryPile.LiveInstances.Clear();
            PlayerController player = new PlayerController { PlayerIDX = 4 };
            GameObject pileObject = ObjectIn(20, "pile");
            pileObject.Components.Add(typeof(GunSoulRecoveryPile), new GunSoulRecoveryPile { id = 12 });
            PileOfDarkSoulsPickup pile = new PileOfDarkSoulsPickup { gameObject = pileObject, TargetPlayerID = 4 };
            GunSoulRecoveryPile.LiveInstances.Add(pile);
            Check(HasLiveGunSoulRecoveryPile(12, player), "gun soul additive live pile prevents duplication");
            Check(!HasLiveGunSoulRecoveryPile(13, player), "gun soul other pile id excluded");
            Check(!HasLiveGunSoulRecoveryPile(12, new PlayerController { PlayerIDX = 5 }), "gun soul other player excluded");
            pileObject.scene = new Scene { Id = 30 };
            Check(!HasLiveGunSoulRecoveryPile(12, player), "gun soul foreign scene excluded");

            Resources.Objects.Clear();
            Tent(30);
            SmashTentController mainTent = Tent(10), roomsTent = Tent(20);
            ResourceCache.Fairy = mainTent.BottleSmashVFX;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.BindDoctorTents();
            Check(plugin.doctorTents.Count == 2 && plugin.doctorTents[0].Source == mainTent
                && plugin.doctorTents[1].Source == roomsTent, "doctor binds both scenes and excludes unrelated tent");
            int finds = GameObject.Finds;
            plugin.BindDoctorTents();
            Check(plugin.doctorTents.Count == 2 && GameObject.Finds == finds, "doctor repeat bind does not scan or duplicate");
        }

        public static void Run()
        {
            Floor(1, 2);
            GameObject main = ObjectIn(1, "main"), rooms = ObjectIn(2, "additive"), foreign = ObjectIn(3, "other"), prefab = ObjectIn(0, "prefab");
            for (int index = 0; index < CurrentFilters.Length; index++)
            {
                Check(CurrentFilters[index](main), "main scene " + FilterNames[index]);
                Check(CurrentFilters[index](rooms), "additive scene " + FilterNames[index]);
                Check(!CurrentFilters[index](foreign) && !CurrentFilters[index](prefab), "unrelated scene " + FilterNames[index]);
                Check(BaselineFilters[index](main) && !BaselineFilters[index](rooms), "baseline rejects additive " + FilterNames[index]);
            }
            Consumers();
            GameObject oldRooms = ObjectIn(20, "old");
            Floor(40, 50);
            Check(CurrentRecoveryScenes().Contains(ObjectIn(50, "new")) && !CurrentRecoveryScenes().Contains(oldRooms), "new dungeon retires old scenes");
            Floor(60, 60);
            GameObject.Doors = ObjectIn(70, "_Doors");
            Check(CurrentRecoveryScenes().Contains(ObjectIn(70, "doors")), "same-scene rooms falls back to doors");
            Floor(80, 90);
            GameObject.Rooms = null;
            Check(CurrentRecoveryScenes().Contains(ObjectIn(80, "main")) && !CurrentRecoveryScenes().Contains(ObjectIn(90, "absent")), "single scene floor");
            GameObject.Rooms = ObjectIn(90, "_Rooms");
            UnityEngine.SceneManagement.SceneManager.Loaded();
            Check(CurrentRecoveryScenes().Contains(ObjectIn(90, "late")), "same dungeon discovers additive scene load");
            GameObject.Rooms = null;
            UnityEngine.SceneManagement.SceneManager.Loaded();
            Check(!CurrentRecoveryScenes().Contains(ObjectIn(90, "unloaded")), "same dungeon forgets unloaded scene");
            GameObject target = ObjectIn(80, "steady");
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int index = 0; index < 10000; index++) CurrentRecoveryScenes().Contains(target);
            int findsBefore = GameObject.Finds;
            long bytesBefore = allocated();
            bool accepted = true;
            for (int index = 0; index < 100000; index++) accepted &= CurrentRecoveryScenes().Contains(target);
            long bytes = allocated() - bytesBefore;
            Check(accepted && GameObject.Finds == findsBefore && bytes == 0, "steady cache has no Find or allocation");
            // M5: FloorScenes.ReadRoots must clear the caller's list before populating each pass.
            GameObject r1 = new GameObject { name = "dungeon-root" };
            GameObject r2 = new GameObject { name = "rooms-root" };
            GameObject garbage = new GameObject { name = "stale-garbage" };
            Dungeon d = new Dungeon { gameObject = new GameObject { scene = new Scene { Id = 101, RootObjects = new List<GameObject> { r1 } } } };
            GameObject.Rooms = new GameObject { scene = new Scene { Id = 102, RootObjects = new List<GameObject> { r2 } } };
            FloorScenes fs = new FloorScenes(d);
            List<GameObject> roots = new List<GameObject> { garbage };
            Check(fs.ReadRoots(0, roots) && roots.Count == 1 && ReferenceEquals(roots[0], r1), "read-roots-pass0-clears-prior-items");
            Check(fs.ReadRoots(1, roots) && roots.Count == 1 && ReferenceEquals(roots[0], r2), "read-roots-pass1-clears-pass0-items");
            Check(!fs.ReadRoots(2, roots) && roots.Count == 0, "read-roots-pass2-clears-and-ends");
            Console.WriteLine("RECOVERY_SCENES checks={0} filters={1} baselineFailures={1} steadyFinds=0 steadyBytes={2}", checks, CurrentFilters.Length, bytes);
        }
    }
}
