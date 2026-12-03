using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static T[] FindObjectsOfType<T>() { return new T[0]; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int index) { return children[index]; }
    }
    public class GameObject
    {
        public string name;
        public Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject(string value)
        {
            name = value;
            transform = Add(new Transform());
        }
        public T Add<T>(T value) where T : Component
        {
            value.gameObject = this;
            components.Add(value);
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            T component = GetComponent<T>();
            if (component != null) return component;
            foreach (Transform child in transform.children)
            {
                component = child.gameObject.GetComponentInChildren<T>(includeInactive);
                if (component != null) return component;
            }
            return null;
        }
    }
}
public class AIActor : Component { public string EnemyGuid; }
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public class BossStatuesController : Component { }
public class BossStatueController : Component { }
public class DraGunController : Component { public bool isAdvanced; public AIActor AdvancedDraGunPrefab; }
public class PlayerOrbitalItem { public Component OrbitalPrefab; }
public static class PickupObjectDatabase { public static object GetById(int id) { return null; } }
public class EnemyDatabaseEntry
{
    public string name;
    public AIActor loadedPrefab;
    public T GetPrefab<T>() where T : class { return loadedPrefab as T; }
}
public class EnemyDatabase
{
    public static bool HasInstance { get { return Instance != null; } }
    public static EnemyDatabase Instance;
    public readonly List<EnemyDatabaseEntry> Entries = new List<EnemyDatabaseEntry>();
    public static readonly Dictionary<string, AIActor> entries = new Dictionary<string, AIActor>();
    public static readonly Dictionary<string, EnemyDatabaseEntry> nativeEntries = new Dictionary<string, EnemyDatabaseEntry>();
    public static int lookups;
    public static EnemyDatabaseEntry GetEntry(string guid)
    {
        EnemyDatabaseEntry entry;
        return nativeEntries.TryGetValue(guid, out entry) ? entry : null;
    }
    public static AIActor GetOrLoadByGuid(string guid)
    {
        lookups++;
        AIActor actor;
        return entries.TryGetValue(guid, out actor) ? actor : null;
    }
}
namespace EtgMultiplayer
{
    public sealed partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = false;
        private sealed class EnemyState { public AIActor actor; }
        private sealed class PickupWireMap
        {
            public int ToWirePickupId(int id) { return id; }
            public int FromWirePickupId(int id) { return id; }
        }
        private readonly PickupWireMap pickupWireMap = new PickupWireMap();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> silentRetiredEnemyIds = new HashSet<int>();
        private void LogBoth(string message) { }
        private static int failures, checks;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        private static GameObject Root()
        {
            GameObject root = new GameObject("BossStatues");
            root.Add(new BossStatuesController());
            return root;
        }
        private static AIActor Part(GameObject root, string name, bool controller)
        {
            GameObject part = new GameObject(name);
            part.transform.parent = root.transform;
            root.transform.children.Add(part.transform);
            if (controller) part.Add(new BossStatueController());
            return part.Add(new AIActor());
        }
        public static int Main()
        {
            Check(EnemyResourceIdentity(null) == null, "null actor rejected");
            GameObject root = Root();
            GameObject template = Root();
            string[] names = { "AK47", "Shotgun", "Uzi", "DesertEagle" };
            var live = new List<AIActor>();
            var prefabs = new Dictionary<string, AIActor>();
            var identities = new HashSet<string>();
            foreach (string name in names) live.Add(Part(root, name, true));
            for (int i = names.Length - 1; i >= 0; i--) prefabs[names[i]] = Part(template, names[i], true);
            AIActorDummy dummy = new GameObject("BossStatuesDummy").Add(new AIActorDummy());
            dummy.realPrefab = template;
            dummy.EnemyGuid = StatueDatabaseGuid;
            EnemyDatabase.entries[StatueDatabaseGuid] = dummy;
            foreach (AIActor actor in live)
            {
                string identity = EnemyResourceIdentity(actor);
                identities.Add(identity);
                Check(identity == StatueResourcePrefix + actor.name, "stable identity " + actor.name);
                Check(ResolveEnemyResourcePrefab(identity) == prefabs[actor.name],
                    "exact template despite sibling order " + actor.name);
                Check(actor.EnemyGuid == null, "native guid not modified " + actor.name);
                Check(identity.Length <= 64 && System.Text.Encoding.ASCII.GetString(
                    System.Text.Encoding.ASCII.GetBytes(identity)) == identity, "catalog encoding " + actor.name);
            }
            Check(identities.Count == 4, "four distinct component identities");
            Check(EnemyDatabase.lookups == 1, "all statue parts share the database GUID lookup");
            var catalog = new List<ProjectileDescriptorWire2>();
            foreach (AIActor actor in live)
                catalog.Add(new ProjectileDescriptorWire2 { guid = EnemyResourceIdentity(actor), kind = 0 });
            uint fingerprint = ProjectileDescriptorCatalog.Fingerprint(catalog);
            byte[] packet = ProjectileDescriptorCatalog.BuildCatalogChunk(0x4554474du, 80, 4, 0, 1,
                catalog.Count, fingerprint, catalog, 0, catalog.Count);
            ushort floor;
            int part, parts, count;
            uint decodedFingerprint;
            List<ProjectileDescriptorWire2> decoded;
            ProjectileDescriptorCatalog.CatalogError error;
            bool decodedOk = ProjectileDescriptorCatalog.ValidateCatalogChunk(packet, 80, out floor, out part,
                out parts, out count, out decodedFingerprint, out decoded, out error);
            Check(decodedOk && floor == 4 && part == 0 && parts == 1 && count == 4
                && decodedFingerprint == fingerprint, "native catalog codec accepts component resources");
            for (int i = 0; i < names.Length; i++)
                Check(decodedOk && decoded.Count == 4 && decoded[i].guid == catalog[i].guid
                    && ResolveEnemyResourcePrefab(decoded[i].guid) == prefabs[names[i]],
                    "catalog round trip keeps exact part " + names[i]);
            Check(ResolveEnemyResourcePrefab(StatueDatabaseGuid) == dummy, "legacy dummy identity unchanged");
            AIActor ordinary = new GameObject("ordinary").Add(new AIActor());
            ordinary.EnemyGuid = "native-guid";
            EnemyDatabase.entries[ordinary.EnemyGuid] = ordinary;
            Check(EnemyResourceIdentity(ordinary) == ordinary.EnemyGuid
                && ResolveEnemyResourcePrefab(ordinary.EnemyGuid) == ordinary, "ordinary identity unchanged");
            int cachedLookups = EnemyDatabase.lookups;
            Check(ResolveEnemyResourcePrefab(ordinary.EnemyGuid) == ordinary && EnemyDatabase.lookups == cachedLookups,
                "live prefab resolution reuses the database result");
            ordinary.destroyed = true;
            AIActor replacement = new GameObject("replacement").Add(new AIActor());
            EnemyDatabase.entries["native-guid"] = replacement;
            Check(ResolveEnemyResourcePrefab("native-guid") == replacement && EnemyDatabase.lookups == cachedLookups + 1,
                "destroyed Unity reference is resolved again");
            Check(ResolveEnemyResourcePrefab("late-guid") == null, "missing database entry returns null");
            EnemyDatabase.entries["late-guid"] = replacement;
            Check(ResolveEnemyResourcePrefab("late-guid") == replacement, "miss does not poison a later lookup");
            EnemyDatabase.Instance = new EnemyDatabase();
            EnemyDatabase.nativeEntries["loaded-guid"] = new EnemyDatabaseEntry { loadedPrefab = replacement };
            EnemyDatabase.nativeEntries["cold-guid"] = new EnemyDatabaseEntry();
            EnemyDatabase.entries["cold-guid"] = replacement;
            int lookupsBeforeRoomClear = EnemyDatabase.lookups;
            Check(FindLoadedEnemyRoomClearPrefab("loaded-guid") == replacement
                && FindLoadedEnemyRoomClearPrefab("cold-guid") == null
                && EnemyDatabase.lookups == lookupsBeforeRoomClear, "room arrival checks loaded templates without loading a cold asset");
            Check(ResolveEnemyResourcePrefab("loaded-guid") == replacement && EnemyDatabase.lookups == lookupsBeforeRoomClear,
                "room arrival shares the resolved prefab with materialization");
            ordinary.destroyed = false;
            ordinary.EnemyGuid = null;
            Check(EnemyResourceIdentity(ordinary) == null, "unknown guidless actor rejected");
            int lookups = EnemyDatabase.lookups;
            foreach (string invalid in new[] { "", null, StatueResourcePrefix, StatueResourcePrefix + "ak47",
                StatueResourcePrefix + "../AK47", StatueResourcePrefix + "AK47/child", StatueResourcePrefix + "AK47(Clone)" })
                Check(ResolveEnemyResourcePrefab(invalid) == null, "invalid resource rejected: " + invalid);
            Check(EnemyDatabase.lookups == lookups, "invalid part never loads an asset");
            GameObject unrelated = new GameObject("unrelated");
            Check(EnemyResourceIdentity(Part(unrelated, "AK47", true)) == null, "wrong root rejected");
            Check(EnemyResourceIdentity(Part(Root(), "AK47", false)) == null, "missing native part controller rejected");
            Check(EnemyResourceIdentity(Part(Root(), "Other", true)) == null, "unknown native part rejected");
            Part(root, "AK47", true);
            Check(EnemyResourceIdentity(live[0]) == null, "duplicate live names rejected");
            Part(template, "AK47", true);
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "AK47") == null, "duplicate template names rejected");
            dummy.realPrefab = new GameObject("unrelated");
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "Uzi") == null, "wrong template root rejected");
            dummy.realPrefab = null;
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "Uzi") == null, "missing real prefab rejected");
            dummy.destroyed = true;
            EnemyDatabase.entries[StatueDatabaseGuid] = ordinary;
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "Uzi") == null, "wrong database type rejected");
            ordinary.destroyed = true;
            EnemyDatabase.entries.Clear();
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "Uzi") == null, "missing database entry rejected");
            GameObject oversized = Root();
            AIActor first = Part(oversized, "Uzi", true);
            for (int i = 0; i < 64; i++) Part(oversized, "extra" + i, true);
            Check(EnemyResourceIdentity(first) == null, "hierarchy traversal bounded");
            Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
