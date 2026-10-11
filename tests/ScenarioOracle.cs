using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

// R1 independent oracle (plan 4.6/1): every acceptance assertion reads native
// game state here.  Product counters are diagnostics only - the fixture never
// writes a counter and then verifies it, and no helper below mutates anything.
public static class ScenarioOracle
{
    public sealed class Snapshot
    {
        public int Slot;
        public int Wallet;
        public float Health;
        public float Armor;
        public int Floor;
        public int NativeFloor;
        public int GunId;
        public Vector2 Position;
        public string RoomName = "";
        public int RoomEnemies;
        public bool RoomSealed;
        public string Text = "";

        public override string ToString() { return Text; }
    }

    public static PlayerController Player()
    {
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        return gm != null ? gm.PrimaryPlayer : null;
    }

    public static int Slot()
    {
        PlayerController player = Player();
        if (player == null) return -1;
        try { return Convert.ToInt32(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("mySlot",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(EtgMultiplayer.EtgMultiplayerPlugin.Instance)); }
        catch { return -1; }
    }

    public static int Wallet()
    {
        PlayerController player = Player();
        return player != null && player.carriedConsumables != null ? player.carriedConsumables.Currency : -1;
    }

    public static float Health()
    {
        PlayerController player = Player();
        return player != null && player.healthHaver != null ? player.healthHaver.GetCurrentHealth() : -1f;
    }

    public static float Armor()
    {
        PlayerController player = Player();
        return player != null && player.healthHaver != null ? player.healthHaver.Armor : -1f;
    }

    public static int NetworkFloor()
    {
        try
        {
            System.Reflection.FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetField(Slot() == 0 ? "hostFloorCounter" : "myFloor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field != null) return (int)field.GetValue(EtgMultiplayer.EtgMultiplayerPlugin.Instance);
        }
        catch { }
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        return gm != null ? gm.CurrentFloor : -1;
    }

    public static RoomHandler Room(string roomId)
    {
        Dictionary<string, RoomHandler> rooms = TestDungeonFactory.MapGeneratedRooms();
        RoomHandler room;
        return rooms.TryGetValue(roomId, out room) ? room : null;
    }

    public static List<AIActor> Enemies(RoomHandler room)
    {
        List<AIActor> result = new List<AIActor>();
        if (room == null) return result;
        // Client replicas are not registered in RoomHandler's native combat
        // list. That list instead contains the disabled, hidden local seed
        // actors. Use the native instance registry and physical room/body.
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.healthHaver == null) continue;
            if (actor.healthHaver.IsDead) continue;
            bool inside = room.area.Contains(((Vector2)actor.transform.position).ToIntVector2(VectorConversions.Floor));
            if (!inside) continue;
            R1BodyFacts body = EnemyBody(actor);
            if (!body.Visible && !body.Dangerous) continue;
            result.Add(actor);
        }
        return result;
    }

    public static bool RoomSealed(RoomHandler room)
    {
        return room != null && room.IsSealed;
    }

    // Grounded world coins (not meta currency) around a point: the same native
    // objects the currency scenario already asserts on.
    public static bool GroundedCoins(Vector2 center, float radius, out int pieces, out int total)
    {
        pieces = 0;
        total = 0;
        float radiusSq = radius * radius;
        foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
        {
            if (coin == null || coin.IsMetaCurrency) continue;
            if (((Vector2)coin.transform.position - center).sqrMagnitude > radiusSq) continue;
            pieces++;
            total += coin.currencyValue;
        }
        return total > 0;
    }

    public static bool NearestGroundedCoin(Vector2 center, float radius, out Vector2 position)
    {
        position = Vector2.zero;
        float best = radius * radius;
        bool found = false;
        foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
        {
            if (coin == null || coin.IsMetaCurrency) continue;
            float distance = ((Vector2)coin.transform.position - center).sqrMagnitude;
            if (distance <= best) { best = distance; position = coin.transform.position; found = true; }
        }
        return found;
    }

    // Body visibility is deliberately separate from shadow/gun/outline: a ghost
    // that only shows a shadow must fail the visual assertion (R1-O03).
    public static bool GhostBodyVisible(GameObject ghost, out string detail)
    {
        detail = "ghost=null";
        if (ghost == null) return false;
        tk2dBaseSprite body = null;
        foreach (tk2dBaseSprite sprite in ghost.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            if (sprite == null) continue;
            if (sprite.gameObject.name == "PlayerSprite")
            {
                body = sprite;
                break;
            }
        }
        if (body == null) { detail = "no body sprite found"; return false; }
        R1BodyFacts facts = Body(body, ghost.GetComponent<SpeculativeRigidbody>());
        detail = DescribeBody(facts);
        return facts.Visible;
    }

    public static bool GhostHasShadow(GameObject ghost, out string detail)
    {
        detail = "ghost=null";
        if (ghost == null) return false;
        foreach (tk2dBaseSprite sprite in ghost.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            if (sprite == null) continue;
            string name = sprite.gameObject.name.ToLowerInvariant();
            if (name.IndexOf("shadow", StringComparison.Ordinal) >= 0)
            {
                MeshFilter mesh = sprite.GetComponent<MeshFilter>();
                bool visible = sprite.renderer != null && sprite.renderer.enabled && mesh != null
                    && mesh.sharedMesh != null && mesh.sharedMesh.vertexCount > 0;
                detail = "shadow=" + sprite.gameObject.name + " visible=" + visible;
                return visible;
            }
        }
        detail = "no shadow child";
        return false;
    }

    public static Snapshot Capture()
    {
        Snapshot snapshot = new Snapshot();
        PlayerController player = Player();
        snapshot.Slot = Slot();
        if (player == null)
        {
            snapshot.Text = "no player";
            return snapshot;
        }
        snapshot.Wallet = Wallet();
        snapshot.Health = Health();
        snapshot.Armor = Armor();
        snapshot.Floor = NetworkFloor();
        snapshot.NativeFloor = GameManager.Instance.CurrentFloor;
        snapshot.Position = player.CenterPosition;
        snapshot.GunId = player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId;
        RoomHandler room = player.CurrentRoom;
        if (room != null && room.area != null)
        {
            snapshot.RoomName = room.area.PrototypeRoomName;
            snapshot.RoomEnemies = Enemies(room).Count;
            snapshot.RoomSealed = room.IsSealed;
        }
        snapshot.Text = "slot=" + snapshot.Slot + " wallet=" + snapshot.Wallet + " hp="
            + snapshot.Health.ToString("0.###", CultureInfo.InvariantCulture) + " armor="
            + snapshot.Armor.ToString("0.###", CultureInfo.InvariantCulture) + " floor=" + snapshot.Floor
            + " nativeFloor=" + snapshot.NativeFloor + " x=" + snapshot.Position.x.ToString("R", CultureInfo.InvariantCulture)
            + " y=" + snapshot.Position.y.ToString("R", CultureInfo.InvariantCulture) + " gun=" + snapshot.GunId
            + " room=" + snapshot.RoomName + " enemies=" + snapshot.RoomEnemies + " sealed=" + snapshot.RoomSealed;
        return snapshot;
    }

    public static R1BodyFacts Body(tk2dBaseSprite body, SpeculativeRigidbody rigidbody)
    {
        R1BodyFacts f = new R1BodyFacts();
        if (body == null) return f;
        f.exactBody = true;
        f.instanceId = body.GetInstanceID();
        f.path = PathOf(body.transform);
        f.active = body.gameObject.activeInHierarchy;
        f.rendererEnabled = body.renderer != null && body.renderer.enabled;
        Material material = body.renderer != null ? body.renderer.sharedMaterial : null;
        f.materialPresent = material != null && material.shader != null;
        f.texturePresent = material != null && material.mainTexture != null;
        f.validSprite = body.Collection != null && body.Collection.spriteDefinitions != null
            && body.spriteId >= 0 && body.spriteId < body.Collection.spriteDefinitions.Length
            && body.Collection.spriteDefinitions[body.spriteId] != null;
        MeshFilter mesh = body.GetComponent<MeshFilter>();
        f.vertices = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.vertexCount : 0;
        f.alpha = body.color.a;
        f.rigidbodyEnabled = rigidbody != null && rigidbody.enabled;
        f.collisionEnabled = rigidbody != null && rigidbody.CollideWithOthers;
        if (rigidbody != null && rigidbody.PixelColliders != null)
            foreach (PixelCollider collider in rigidbody.PixelColliders)
                if (collider != null && collider.Enabled && collider.Width > 0 && collider.Height > 0)
                    f.pixelColliders++;
        return f;
    }
    public static string PathOf(Transform obj)
    {
        string path = obj.name;
        for (Transform parent = obj.parent; parent != null; parent = parent.parent) path = parent.name + "/" + path;
        return path;
    }
    public static R1BodyFacts ProjectileBody(Projectile shot)
    {
        return shot == null ? new R1BodyFacts() : Body(shot.sprite, shot.specRigidbody);
    }
    public static R1BodyFacts EnemyBody(AIActor actor)
    {
        return actor == null ? new R1BodyFacts() : Body(actor.sprite, actor.specRigidbody);
    }
    public static string DescribeBody(R1BodyFacts f)
    {
        return "path=" + f.path + " instance=" + f.instanceId + " visible=" + f.Visible + " dangerous=" + f.Dangerous
            + " sprite=" + f.validSprite + " renderer=" + f.rendererEnabled + " texture=" + f.texturePresent
            + " vertices=" + f.vertices + " pixels=" + f.pixelColliders;
    }
    public static string Inventory()
    {
        PlayerController player = Player();
        if (player == null) throw new InvalidOperationException("Native player absent");
        List<string> items = new List<string>();
        foreach (Gun gun in player.inventory.AllGuns)
            items.Add("gun:" + gun.PickupObjectId + ":" + gun.CurrentAmmo);
        foreach (PassiveItem item in player.passiveItems) items.Add("passive:" + item.PickupObjectId);
        foreach (PlayerItem item in player.activeItems) items.Add("active:" + item.PickupObjectId);
        items.Sort(StringComparer.Ordinal);
        return string.Join(",", items.ToArray());
    }
    // R4-C: the fields the native rules read next frame, so a rebuild can be
    // compared field by field instead of "the puddle looks the same".
    private static readonly BindingFlags GoopFieldFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static List<string> GoopDetailCells(RoomHandler room)
    {
        return GoopDetailCells(room, null);
    }

    // A filtered variant: the native adapter check has to compare like with like, so
    // it enumerates exactly the managers the case created.  The room-wide call above
    // also sees cells of managers that other code created indirectly (a transform
    // replaces cells across managers), and comparing those against a rebuild of the
    // case's own managers would be measuring two different things.
    public static List<string> GoopDetailCells(RoomHandler room, IEnumerable<DeadlyDeadlyGoopManager> only)
    {
        List<string> cells = new List<string>();
        IEnumerable<DeadlyDeadlyGoopManager> managers = only != null
            ? only : UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>();
        foreach (DeadlyDeadlyGoopManager manager in managers)
        {
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            if (map == null) continue;
            foreach (DictionaryEntry pair in map)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                Type t = pair.Value.GetType();
                cells.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0},{1}|{2}|fire={3}|elec={4}|frozen={5}|eternal={6}|self={7}|intro={8}"
                    + "|life={9:F3}|fireT={10:F3}|freezeT={11:F3}|elecT={12:F3}|selfT={13:F3}"
                    + "|neigh={14}|src={15}",
                    cell.x, cell.y, manager.goopDefinition.name,
                    t.GetField("IsOnFire", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("IsElectrified", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("IsFrozen", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("eternal", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("selfIgnites", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("HasPlayedFireIntro", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("remainingLifespan", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("remainingFireTimer", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("remainingFreezeTimer", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("remainingElectrifiedTime", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("remainingTimeTilSelfIgnition", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("NeighborsAsInt", GoopFieldFlags).GetValue(pair.Value),
                    t.GetField("lastSourceID", GoopFieldFlags).GetValue(pair.Value)));
            }
        }
        cells.Sort(StringComparer.Ordinal);
        return cells;
    }

    // R6-P12: the install check compares an independent enumeration of the room's
    // managers against the host's snapshot.  When that enumeration comes back empty
    // while the product's own lens read the cells back, the interesting value is not
    // "0 cells" but *which* managers exist: each one is reported with its instance id,
    // its definition, whether its GameObject is active (FindObjectsOfType skips
    // inactive ones), the raw map size, and how many of those cells fall inside the
    // room's area - so "the cells are in a manager nobody enumerated" and "the cells
    // sit at positions outside room.area" are different rows instead of one zero.
    public static string GoopManagerInventory(RoomHandler room)
    {
        List<string> rows = new List<string>();
        foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
        {
            if (manager == null)
            {
                rows.Add("null");
                continue;
            }
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            int raw = map == null ? -1 : map.Count;
            int inRoom = 0;
            if (map != null && room != null && room.area != null)
                foreach (DictionaryEntry pair in map)
                {
                    Vector2 world = ((IntVector2)pair.Key).ToVector2() * 0.25f;
                    if (room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) inRoom++;
                }
            rows.Add("#" + manager.GetInstanceID()
                + " def=" + (manager.goopDefinition != null ? manager.goopDefinition.name : "-")
                + " active=" + (manager.gameObject != null && manager.gameObject.activeInHierarchy)
                + " raw=" + raw + " inRoom=" + inRoom);
        }
        rows.Sort(StringComparer.Ordinal);
        return rows.Count == 0 ? "none" : string.Join(";", rows.ToArray());
    }

    // The count alone, with no per-cell string building: a wait predicate that runs every frame
    // cannot afford GoopCells' thousands of allocations (measured: the same list rebuilt per frame
    // slowed a peer's stage past the coordinator's own window, so a *successful* convergence
    // reported "not all roles completed their predicate").
    public static int GoopCellCount(RoomHandler room)
    {
        int count = 0;
        foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
        {
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            foreach (DictionaryEntry pair in map)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                count++;
            }
        }
        return count;
    }

    public static List<string> GoopCells(RoomHandler room)
    {
        List<string> cells = new List<string>();
        foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
        {
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            foreach (DictionaryEntry pair in map)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                Type t = pair.Value.GetType();
                cells.Add(cell.x + "," + cell.y + "|" + manager.goopDefinition.name
                    + "|fire=" + t.GetField("IsOnFire").GetValue(pair.Value)
                    + "|electric=" + t.GetField("IsElectrified").GetValue(pair.Value)
                    + "|frozen=" + t.GetField("IsFrozen").GetValue(pair.Value));
            }
        }
        cells.Sort(StringComparer.Ordinal);
        return cells;
    }

    // 真正作用于角色的格子。`DeadlyDeadlyGoopManager.IsPositionInGoop` 要求
    // `m_goopedCells[cell].remainingLifespan > goopDefinition.fadePeriod`——不满足时格子还在画，
    // 但不会给任何站在里面的角色上效果（毒/火/冻/电流都一样）。`GoopCells` 不带寿命，
    // 所以"脚下有没有毒水"这件事必须用这个口径量，并把寿命数值一起带出来当证据。
    public static List<string> LiveGoopCells(RoomHandler room)
    {
        List<string> cells = new List<string>();
        foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
        {
            if (manager.goopDefinition == null) continue;
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            foreach (DictionaryEntry pair in map)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                Type t = pair.Value.GetType();
                float life = (float)t.GetField("remainingLifespan").GetValue(pair.Value);
                if (life <= manager.goopDefinition.fadePeriod) continue;
                cells.Add(cell.x + "," + cell.y + "|" + manager.goopDefinition.name
                    + "|life=" + life.ToString("F1", CultureInfo.InvariantCulture)
                    + "|fire=" + t.GetField("IsOnFire").GetValue(pair.Value)
                    + "|electric=" + t.GetField("IsElectrified").GetValue(pair.Value)
                    + "|frozen=" + t.GetField("IsFrozen").GetValue(pair.Value));
            }
        }
        cells.Sort(StringComparer.Ordinal);
        return cells;
    }

    public static bool TryAnchor(string roomId, string anchorName, out Vector2 world, out string problem)
    {
        world = Vector2.zero;
        problem = null;
        RoomHandler room = Room(roomId);
        if (room == null) { problem = "room " + roomId + " is not loaded"; return false; }
        TestDungeonFactory.TestRoomSpec spec = null;
        foreach (TestDungeonFactory.TestRoomSpec candidate in TestDungeonFactory.CurrentSpecs())
            if (string.Equals(candidate.Id, roomId, StringComparison.Ordinal)) spec = candidate;
        if (spec == null) { problem = "room " + roomId + " has no spec"; return false; }
        foreach (TestDungeonFactory.Anchor anchor in spec.Anchors)
            if (string.Equals(anchor.Name, anchorName, StringComparison.Ordinal))
                return TestRoomManifest.TryResolveAnchor(room, anchor, out world, out problem);
        problem = "room " + roomId + " has no anchor '" + anchorName + "'";
        return false;
    }
}
