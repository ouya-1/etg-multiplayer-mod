using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Component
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
    }
}
public class AIActor : Component { public string EnemyGuid; }
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public class BossStatuesController : Component { }
public class BossStatueController : Component { }
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> entries = new Dictionary<string, AIActor>();
    public static int lookups;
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
            EnemyDatabase.entries[StatueDatabaseGuid] = ordinary;
            Check(ResolveEnemyResourcePrefab(StatueResourcePrefix + "Uzi") == null, "wrong database type rejected");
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
