using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dungeonator;
using UnityEngine;

public static partial class TestDungeonAssets
{
    public static string DirectoryPath;
    public static Dungeon NativeDungeon;
    public static readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
    public static readonly List<string> ResourceBindings = new List<string>();

    public static string Sha256(byte[] bytes)
    {
        using (SHA256 hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
    }

    // 夹具落地的每一件物件在 `ResolvePlaceable` 里会写下一条 `provider/<kind> ...` 的**给源读数**
    // （包括诅咒罐那五路取源各自的计数）。用例把它附在观测里 ⇒ "prefab 从哪来的"有逐条证据。
    public static string BindingFor(string prefix)
    {
        foreach (string binding in ResourceBindings)
            if (binding != null && binding.StartsWith(prefix, StringComparison.Ordinal))
                return binding.Replace('\t', '|');
        return "none";
    }

    public static List<TestDungeonFactory.TestRoomSpec> LoadSpecs(string layout)
    {
        if (string.IsNullOrEmpty(DirectoryPath)) throw new InvalidDataException("R1 asset directory not supplied");
        Manifest manifest = ReadJson<Manifest>(File.ReadAllText(Path.Combine(DirectoryPath, "rooms.manifest.json")));
        if (manifest == null || manifest.schemaVersion != 1 || manifest.rooms == null)
            throw new InvalidDataException("R1 rooms.manifest.json schemaVersion/rooms");
        List<TestDungeonFactory.TestRoomSpec> result = new List<TestDungeonFactory.TestRoomSpec>();
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (Asset asset in manifest.rooms)
        {
            string path = Path.GetFullPath(Path.Combine(DirectoryPath, asset.file));
            if (!path.StartsWith(Path.GetFullPath(DirectoryPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("R1 asset path escapes fixture: " + asset.file);
            byte[] bytes = File.ReadAllBytes(path);
            string hash = Sha256(bytes);
            if (hash != asset.sha256) throw new InvalidDataException("R1 room hash: " + asset.id + " expected=" + asset.sha256 + " actual=" + hash);
            Room room = ReadJson<Room>(Encoding.UTF8.GetString(bytes));
            Validate(room);
            if (room.id != asset.id || !ids.Add(asset.id)) throw new InvalidDataException("R1 duplicate/mismatched room id " + asset.id);
            if (layout == "probe" && room.id != "T00HUB" && room.id != "T01") continue;
            if (room.id == "GROUP")
            {
                for (int i = 1; i <= 3; i++) result.Add(ToSpec(room, "T00G" + i, hash));
            }
            else result.Add(ToSpec(room, room.id, hash));
        }
        result.Sort(delegate(TestDungeonFactory.TestRoomSpec a, TestDungeonFactory.TestRoomSpec b)
        { return string.CompareOrdinal(a.Id, b.Id); });
        if (result.Count != (layout == "probe" ? 2 : 14))
            throw new InvalidDataException("R1 room count " + result.Count + " does not match " + layout);
        return result;
    }

    public static T ReadJson<T>(string text)
    {
        T value = default(T);
        FullSerializer.fsData data = FullSerializer.fsJsonParser.Parse(text.TrimStart('\uFEFF'));
        new FullSerializer.fsSerializer().TryDeserialize<T>(data, ref value).AssertSuccess();
        return value;
    }

    private static TestDungeonFactory.TestRoomSpec ToSpec(Room doc, string id, string hash)
    {
        TestDungeonFactory.TestRoomSpec spec = new TestDungeonFactory.TestRoomSpec
        {
            Id = id, Width = doc.width, Height = doc.height, Combat = doc.combat,
            Category = (PrototypeDungeonRoom.RoomCategory)Enum.Parse(typeof(PrototypeDungeonRoom.RoomCategory), doc.category),
            Source = doc.id + ".room.json/v1", ContentHash = hash, Document = doc
        };
        foreach (Anchor anchor in doc.anchors)
            spec.Anchors.Add(new TestDungeonFactory.Anchor(anchor.name, anchor.x, anchor.y) { CellCoordinates = true });
        foreach (Enemy enemy in doc.enemies ?? new Enemy[0])
            spec.Enemies.Add(new TestDungeonFactory.EnemyPlacement(enemy.guid, new IntVector2(enemy.x, enemy.y)));
        return spec;
    }

    public static void Populate(PrototypeDungeonRoom room, TestDungeonFactory.TestRoomSpec spec)
    {
        Room doc = spec.Document;
        foreach (Exit data in doc.exits)
        {
            DungeonData.Direction direction = (DungeonData.Direction)Enum.Parse(typeof(DungeonData.Direction), data.direction);
            Vector2 point = new Vector2(data.x, data.y);
            PrototypeRoomExit exit = new PrototypeRoomExit(direction, point);
            exit.containedCells.Add(point + ((direction == DungeonData.Direction.NORTH || direction == DungeonData.Direction.SOUTH)
                ? Vector2.right : Vector2.up));
            exit.containsDoor = true;
            room.exitData.exits.Add(exit);
        }
        foreach (Wave wave in doc.reinforcements ?? new Wave[0])
        {
            PrototypeRoomObjectLayer layer = new PrototypeRoomObjectLayer
            {
                layerIsReinforcementLayer = true, shuffle = false, randomize = 0, delayTime = wave.delay,
                reinforcementTriggerCondition = RoomEventTriggerCondition.ON_ENEMIES_CLEARED,
                placedObjects = new List<PrototypePlacedObjectData>(),
                placedObjectBasePositions = new List<Vector2>()
            };
            foreach (Enemy enemy in wave.enemies)
            {
                layer.placedObjects.Add(EnemyObject(enemy.guid, enemy.x, enemy.y));
                layer.placedObjectBasePositions.Add(new Vector2(enemy.x, enemy.y));
            }
            room.additionalObjectLayers.Add(layer);
        }
        foreach (Placeable item in doc.placeables ?? new Placeable[0])
        {
            // `pickup` **不走** placedObjects：那条实例化路径只认 `DungeonPlaceableBehaviour`
            // （宝箱有、拾取物没有），实测物化后场景里查不到该物件。拾取物改由
            // `TestDungeonFactory.MaterializeDeferredPlaceables` 用原生投放路径生成。
            if (item.kind == "pickup") continue;
            // F.59/F.60：这四类经原型放置会 `NullReferenceException`（补了 `NumTiles` 仍复现）⇒
            // 与拾取物同样走**延迟物化**，由 `TestDungeonFactory.MaterializeDeferredTrapFamilies` 生成。
            if (IsDeferredPlaceable(item.kind)) continue;
            Anchor location = Array.Find(doc.anchors, delegate(Anchor a) { return a.name == item.anchor; });
            GameObject prefab = ResolvePlaceable(item);
            // 拾取物是 1x1（宝箱 2x2）：占格尺寸参与房间内的落点求解，用错会静默落空。
            PrototypePlacedObjectData placed = PlaceableObject(prefab, location.x, location.y,
                item.kind == "pickup" ? 1 : 2);
            if (item.fields != null)
                foreach (TestDungeonAssets.PlacedField field in item.fields)
                    if (field != null && !string.IsNullOrEmpty(field.name))
                        placed.fieldData.Add(new PrototypePlacedObjectFieldData
                        {
                            fieldName = field.name,
                            fieldType = PrototypePlacedObjectFieldData.FieldType.FLOAT,
                            floatValue = field.value
                        });
            room.placedObjects.Add(placed);
            room.placedObjectPositions.Add(new Vector2(location.x, location.y));
            ResourceBindings.Add(spec.Id + "/" + item.id + "\t" + item.kind + "\t" + prefab.name
                + "\t" + ResourceFingerprint(prefab));
        }
    }

    // 反射遍历 flow 对象图收集房间原型：只走"房间/房表/flow 节点/ScriptableObject"，
    // 带 seen 去环与深度上限，避免把 Unity 的 Transform/贴图图也拖进来。
    private static void CollectRoomPrototypes(object node, List<PrototypeDungeonRoom> into, HashSet<object> seen, int depth)
    {
        if (node == null || depth > 5) return;
        PrototypeDungeonRoom room = node as PrototypeDungeonRoom;
        if (room != null) { into.Add(room); return; }
        GenericRoomTable table = node as GenericRoomTable;
        if (table != null)
        {
            ScanRoomTable(table, into);
            return;
        }
        bool walkable = node is DungeonFlow || node is DungeonFlowNode || node is WeightedRoom
            || node is WeightedRoomCollection || (node is ScriptableObject && !(node is MonoBehaviour));
        if (!walkable) return;
        if (!seen.Add(node)) return;
        System.Collections.IEnumerable sequence = node as System.Collections.IEnumerable;
        if (sequence != null && !(node is string))
        {
            foreach (object item in sequence) CollectRoomPrototypes(item, into, seen, depth + 1);
            return;
        }
        foreach (System.Reflection.FieldInfo field in node.GetType().GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic))
        {
            object value = null;
            try { value = field.GetValue(node); }
            catch (Exception) { continue; }
            CollectRoomPrototypes(value, into, seen, depth + 1);
        }
    }

    // 房表里的房间也是原生原型（`GenericRoomTable.includedRooms.elements[*].room`）。
    private static void ScanRoomTable(GenericRoomTable table, List<PrototypeDungeonRoom> into)
    {
        if (table == null || table.includedRooms == null || table.includedRooms.elements == null) return;
        foreach (WeightedRoom entry in table.includedRooms.elements)
            if (entry != null && entry.room != null) into.Add(entry.room);
    }

    // 房间 JSON 里声明、但**不能**经 `room.placedObjects` 落地的物件种类（走延迟物化）。
    // `cursepot`/`fireplace` 是 P5-22 的可交互物件；`turret`/`muncher`/`flamepipe`/`spinfire`/`turretcart`
    // 是 P5-23 剩余的陷阱种类（先落地 + 探类型，能否在此拓扑下布防由用例如实记录）。
    private static readonly string[] DeferredKinds = new string[]
    {
        "chandelier", "sawblade", "log", "cavein",
        "cursepot", "fireplace", "turret", "muncher", "flamepipe", "spinfire", "turretcart",
        // P5-23 第二批（2026-09-20）：`ConveyorBelt`（tier9）与 `CartTurretController`（tier11 车的炮塔货物）
        // 同样有确定性给源（`RobotDaveTraps` 的 variantTier），但它们不是 `room.placedObjects` 能放置的形状
        // ⇒ 走延迟物化。
        "conveyor", "cartturret", "simpleturret"
    };
    // 前四类有既有的硬判据（F.61/F.66），缺 prefab 必须让设施判红；
    // 其余是 P5-22/P5-23 的新增探针，prefab 不可得时**降级记录**而不是让整跑变红
    // （纪律：构造不出来的写 PHASE-DEGRADED + 原因，不伪造 VERIFIED）。
    private static readonly string[] SoftKinds = new string[]
    {
        "cursepot", "fireplace", "turret", "muncher", "flamepipe", "spinfire", "turretcart",
        "conveyor", "cartturret", "simpleturret"
    };
    public static bool IsDeferredPlaceable(string kind)
    {
        return Array.IndexOf(DeferredKinds, kind) >= 0;
    }
    public static bool IsSoftPlaceable(string kind)
    {
        return Array.IndexOf(SoftKinds, kind) >= 0;
    }

    // P5-22/P5-23 夹具扩展：`FireplaceController` / `CursePotController` / `SimpleTurretController` /
    // `CartTurretController` / `GunberMuncherController` / `ForgeFlamePipeController` /
    // `SpinningTrapController` 在 dump 里**没有任何静态 prefab 给源**（grep 只命中自身定义）。
    // 唯一确定性来源是**原生房间原型**：`placedObjects[].placeableContents.variantTiers[].nonDatabasePlaceable`
    // （与 F.56 的 shrine 同一条路径，仍按"名字 + 指纹"排序取第一件 ⇒ 确定性成立）。
    private static List<PrototypeDungeonRoom> NativePrototypeCache;
    private static List<GameObject> NativePlaceableCache;

    public static List<PrototypeDungeonRoom> CollectNativePrototypes()
    {
        List<PrototypeDungeonRoom> prototypes = new List<PrototypeDungeonRoom>();
        HashSet<object> seen = new HashSet<object>();
        if (NativeDungeon != null && NativeDungeon.PatternSettings != null
            && NativeDungeon.PatternSettings.flows != null)
            foreach (DungeonFlow flow in NativeDungeon.PatternSettings.flows)
                CollectRoomPrototypes(flow, prototypes, seen, 0);
        return prototypes;
    }

    // 原型里所有原生 prefab（名字去重后按字典序排序 ⇒ 四端选同一件）。
    // 三条来源都走（第一版只走 `placedObjects[].placeableContents`，实测 `prototypes=1788 prefabs=42`，
    // 连 `CursePotController`/`FireplaceController` 都没有）：
    //   ① `placedObjects[]`：`unspecifiedContents`（裸 GameObject）/ `nonenemyBehaviour` /
    //      `placeableContents.variantTiers[].nonDatabasePlaceable`；
    //   ② `additionalObjectLayers[].placedObjects[]`（**装饰层**）；
    //   ③ `Dungeon.stampData.objectStamps[].objectReference`（F.56 记的第三种来源，`minor` kind 用它）。
    // 去重键只用**名字**：`ResourceFingerprint` 要对整棵子层级取指纹，几千件 prefab 会把用例卡住；
    // 同一份资产在四个同样的进程里枚举顺序一致，因此"名字首次出现者胜"仍然是确定性的。
    public static List<GameObject> NativePlaceablePrefabs()
    {
        if (NativePlaceableCache != null) return NativePlaceableCache;
        SortedDictionary<string, GameObject> distinct = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
        List<PrototypeDungeonRoom> prototypes = CollectNativePrototypes();
        foreach (PrototypeDungeonRoom prototype in prototypes)
        {
            if (prototype == null) continue;
            CollectPlaceablePrefabs(prototype.placedObjects, distinct);
            if (prototype.additionalObjectLayers == null) continue;
            foreach (PrototypeRoomObjectLayer layer in prototype.additionalObjectLayers)
                if (layer != null) CollectPlaceablePrefabs(layer.placedObjects, distinct);
        }
        if (NativeDungeon != null && NativeDungeon.stampData != null && NativeDungeon.stampData.objectStamps != null)
            foreach (ObjectStampData stamp in NativeDungeon.stampData.objectStamps)
                AddPrefab(distinct, stamp != null ? stamp.objectReference : null);
        NativePrototypeCache = prototypes;
        NativePlaceableCache = new List<GameObject>(distinct.Values);
        return NativePlaceableCache;
    }

    private static void CollectPlaceablePrefabs(List<PrototypePlacedObjectData> placedObjects,
        SortedDictionary<string, GameObject> into)
    {
        if (placedObjects == null) return;
        foreach (PrototypePlacedObjectData placed in placedObjects)
        {
            if (placed == null) continue;
            // ① 直接挂在放置记录上的 prefab（实测：只走 `placeableContents` 时全场只有 55 个 prefab，
            //    连 `CursePotController` / `FireplaceController` 都没有；`PrototypePlacedObjectData`
            //    另有 `unspecifiedContents`（裸 GameObject）与 `nonenemyBehaviour`（直接给 behaviour））。
            AddPrefab(into, placed.unspecifiedContents);
            AddPrefab(into, placed.nonenemyBehaviour != null ? placed.nonenemyBehaviour.gameObject : null);
            // ② `DungeonPlaceable` 的各 variant。
            DungeonPlaceable placeable = placed.placeableContents;
            if (placeable == null || placeable.variantTiers == null) continue;
            foreach (DungeonPlaceableVariant tier in placeable.variantTiers)
                AddPrefab(into, tier != null ? tier.nonDatabasePlaceable : null);
        }
    }

    private static void AddPrefab(SortedDictionary<string, GameObject> into, GameObject candidate)
    {
        if (candidate == null || string.IsNullOrEmpty(candidate.name)) return;
        if (!into.ContainsKey(candidate.name)) into.Add(candidate.name, candidate);
    }

    // 每件 prefab 的组件类型表**只算一次**：`GetComponentInChildren(type, true)` 对每件 prefab ×
    // 每个被查类型都走一遍层级，几千件 prefab 会让用例卡在普查这一步。
    private static readonly Dictionary<string, List<Type>> PrefabComponentTypes = new Dictionary<string, List<Type>>();

    private static List<Type> ComponentTypesOf(GameObject prefab)
    {
        List<Type> cached;
        if (PrefabComponentTypes.TryGetValue(prefab.name, out cached)) return cached;
        List<Type> types = new List<Type>();
        foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            if (component != null && !types.Contains(component.GetType())) types.Add(component.GetType());
        PrefabComponentTypes[prefab.name] = types;
        return types;
    }

    private static string ComponentMatch(GameObject prefab, Type componentType, out string hitTypeName)
    {
        hitTypeName = "none";
        foreach (Type candidate in ComponentTypesOf(prefab))
        {
            if (!componentType.IsAssignableFrom(candidate)) continue;
            hitTypeName = candidate.Name;
            return candidate.Name;
        }
        return null;
    }

    // 诅咒罐的原生给源：`CursePotChallengeModifier.CursePot`（`decompiled/CursePotChallengeModifier.cs:7`
    // 的 `public DungeonPlaceable CursePot;`）。它是**挑战模式**资产，不在任何房间原型的
    // `placedObjects`/装饰层/stamp 里（实测：走遍 1788 间原型、69 件 prefab 都没有 `CursePotController`）。
    //
    // 因此这里把**五路**取源全部走一遍，并把每一路**各自**的读数写进 report（取到时是命中读数，
    // 取不到时就是"哪一路为什么空"的证据）：
    //   ① 场景里的 `ChallengeManager` 实例（挑战模式开着才有）的 `PossibleChallenges`/`BossChallenges`；
    //   ② 已加载资产里的 `CursePotChallengeModifier`（`FindObjectsOfTypeAll`，同时查基类 `ChallengeModifier`）；
    //   ③ 挑战管理器的 **prefab 资产**（`Global Prefabs/_ChallengeManager` / `_ChallengeMegaManager`，
    //      `BraveResources.Load` 只加载资产、**不 Instantiate** ⇒ 不会把挑战模式打开）的同一两张表；
    //   ④ `brave_resources_001` 的**资产名清单**（`AssetBundle.GetAllAssetNames()`，按名字里含 "cursepot"
    //      找 prefab 并验证组件）；
    //   ⑤ 原生房间原型路径（`NativePlaceablePrefabs`，与 `NativeComponentCensus` 同一份读数）。
    public static GameObject CursePotPrefab(out string report)
    {
        List<CursePotChallengeModifier> found = new List<CursePotChallengeModifier>();
        ChallengeManager manager = null;
        try { manager = ChallengeManager.Instance; } catch (Exception) { manager = null; }
        int viaManager = CollectCursePotModifiers(manager, found);
        int viaResources = 0;
        try
        {
            foreach (UnityEngine.Object asset in UnityEngine.Resources.FindObjectsOfTypeAll(typeof(CursePotChallengeModifier)))
            {
                CursePotChallengeModifier candidate = asset as CursePotChallengeModifier;
                if (candidate != null && !found.Contains(candidate)) { found.Add(candidate); viaResources++; }
            }
            // 基类查询：`FindObjectsOfTypeAll` 只按**精确类型**过滤，挑战修改器资产挂在
            // `ChallengeModifier` 名下时上面那一遍会漏掉，这里补一遍。
            foreach (UnityEngine.Object asset in UnityEngine.Resources.FindObjectsOfTypeAll(typeof(ChallengeModifier)))
            {
                CursePotChallengeModifier candidate = asset as CursePotChallengeModifier;
                if (candidate != null && !found.Contains(candidate)) { found.Add(candidate); viaResources++; }
            }
        }
        catch (Exception) { }
        int viaPrefabAsset = 0;
        foreach (string path in new string[] { "Global Prefabs/_ChallengeManager", "Global Prefabs/_ChallengeMegaManager" })
        {
            GameObject prefab = null;
            try { prefab = BraveResources.Load<GameObject>(path); }
            catch (Exception) { prefab = null; }
            if (prefab == null) continue;
            ChallengeManager holder = prefab.GetComponent<ChallengeManager>();
            if (holder == null) holder = prefab.GetComponentInChildren<ChallengeManager>(true);
            if (holder == null) continue;
            viaPrefabAsset += CollectCursePotModifiers(holder, found);
        }
        found.Sort(delegate(CursePotChallengeModifier a, CursePotChallengeModifier b)
        { return string.CompareOrdinal(a.name, b.name); });
        List<string> prototypeHits = PrototypeCursePotPrefabs();
        StringBuilder text = new StringBuilder();
        text.Append("manager=").Append(manager != null)
            .Append(" viaManager=").Append(viaManager)
            .Append(" viaResources=").Append(viaResources)
            .Append(" viaPrefabAsset=").Append(viaPrefabAsset)
            .Append(" viaBundleScan=").Append(BundleCursePotMatches().Count)
            .Append(" prototypes=").Append(NativePrototypeCache != null ? NativePrototypeCache.Count : 0)
            .Append(" prefabs=").Append(NativePlaceablePrefabs().Count)
            .Append(" prototypeHits=").Append(prototypeHits.Count)
            .Append(" modifiers=").Append(found.Count);
        report = text.ToString();
        if (found.Count > 0)
        {
            DungeonPlaceable placeable = found[0].CursePot;
            report += " modifier=" + found[0].name;
            if (placeable == null) { report += " CursePot=null"; return null; }
            if (placeable.variantTiers != null)
                foreach (DungeonPlaceableVariant tier in placeable.variantTiers)
                {
                    GameObject candidate = tier != null ? tier.GetOrLoadPlaceableObject : null;
                    if (candidate == null) continue;
                    report += " pick=" + candidate.name;
                    return candidate;
                }
            report += " variants=0";
        }
        // ④ 资产名清单（最后一条退路）：名字里含 cursepot 的 prefab，加载后验证 `CursePotController`。
        List<string> assets = BundleCursePotMatches();
        foreach (string asset in assets)
        {
            GameObject candidate = null;
            try { candidate = LoadBundleAsset(asset); } catch (Exception) { candidate = null; }
            if (candidate == null || candidate.GetComponentInChildren<CursePotController>(true) == null) continue;
            report += " bundleAsset=" + asset;
            return candidate;
        }
        // ⑤ 原型路径（与 `native-component-census` 同一份读数；这里是它的逐条名字列表）。
        if (prototypeHits.Count > 0) report += " prototypeNames=" + string.Join(",", prototypeHits.ToArray());
        if (assets.Count > 0) report += " bundleNames=" + string.Join(",", assets.ToArray());
        return null;
    }

    // `PossibleChallenges`/`BossChallenges` 两张表里的诅咒罐修改器（去重后追加进 `into`），返回本次新增数。
    private static int CollectCursePotModifiers(ChallengeManager manager, List<CursePotChallengeModifier> into)
    {
        if (manager == null) return 0;
        int added = 0;
        if (manager.PossibleChallenges != null)
            foreach (ChallengeDataEntry entry in manager.PossibleChallenges)
            {
                if (entry == null || !(entry.challenge is CursePotChallengeModifier)) continue;
                CursePotChallengeModifier modifier = (CursePotChallengeModifier)entry.challenge;
                if (into.Contains(modifier)) continue;
                into.Add(modifier);
                added++;
            }
        if (manager.BossChallenges != null)
            foreach (BossChallengeData boss in manager.BossChallenges)
            {
                if (boss == null || boss.Modifiers == null) continue;
                foreach (ChallengeModifier modifier in boss.Modifiers)
                {
                    if (!(modifier is CursePotChallengeModifier) || into.Contains((CursePotChallengeModifier)modifier)) continue;
                    into.Add((CursePotChallengeModifier)modifier);
                    added++;
                }
            }
        return added;
    }

    // 原生房间原型里带 `CursePotController` 的 prefab 名字（去重、排序）——"第五路"的逐条证据。
    private static List<string> PrototypeCursePotPrefabs()
    {
        SortedDictionary<string, GameObject> hits = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
        foreach (GameObject prefab in NativePlaceablePrefabs())
            if (prefab.GetComponentInChildren<CursePotController>(true) != null) AddPrefab(hits, prefab);
        return new List<string>(hits.Keys);
    }

    private static string[] BundleAssetNames;
    private static List<string> BundleCursePotNames;

    // P5-23 收口（2026-09-20）：把"名字命中"这一步从 `ResourceManager.BundlePrereqs`
    // （`decompiled/ResourceManager.cs:12`）的六个基础包扩到**出厂的全部 bundle**
    // （`StreamingAssets/Assets` 下逐个文件，本机实测 38 个）。这样"这一类在本版资源里没有可摆的
    // prefab"这条结论是对**整个资源集**成立，而不是只对基础包成立；对六个基础包里已有的条目
    // （如 `shared_auto_001:.../npc_gunbermuncher_evil.prefab`）它仍是超集。
    private static string[] AllBundles;

    public static string[] AllBundleNames()
    {
        if (AllBundles != null) return AllBundles;
        List<string> names = new List<string>();
        try
        {
            string root = Path.Combine(Application.streamingAssetsPath, "Assets");
            if (Directory.Exists(root))
                foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Substring(root.Length).TrimStart('\\', '/');
                    if (relative.Length == 0 || relative.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    names.Add(relative.Replace('\\', '/'));
                }
        }
        catch (Exception) { }
        names.Sort(StringComparer.Ordinal);
        AllBundles = names.ToArray();
        return AllBundles;
    }

    // 逐个 bundle 读资产名清单，返回"按关键字命中的 prefab"（`bundle|asset`，已排序）。
    // **扫了什么**必须是读数：`report` 里带"实际读成功的包数 / 总包数 / 读到的资产条目数"。
    private static List<string> ScanBundlePrefabs(string[] keywords, out string report)
    {
        List<string> matches = new List<string>();
        string[] bundles = AllBundleNames();
        int loaded = 0;
        int assets = 0;
        foreach (string bundleName in bundles)
        {
            AssetBundle bundle;
            try { bundle = ResourceManager.LoadAssetBundle(bundleName); }
            catch (Exception) { continue; }
            if (bundle == null) continue;
            loaded++;
            string[] names = bundle.GetAllAssetNames();
            if (names == null) continue;
            assets += names.Length;
            foreach (string name in names)
            {
                if (name == null || !name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
                string lower = name.ToLowerInvariant();
                foreach (string keyword in keywords)
                    if (lower.IndexOf(keyword.ToLowerInvariant()) >= 0) { matches.Add(bundleName + "|" + name); break; }
            }
        }
        matches.Sort(StringComparer.Ordinal);
        report = "bundles=" + loaded + "/" + bundles.Length + " assets=" + assets;
        return matches;
    }

    // 2026-09-22（缺口清单 `W-3`）：把"这一版资源集里到底有没有 Veteran 变体的 prefab"变成**读数**。
    // 背景：`EnemyDatabase` 里按 prefab 名找不到任何含 "Veteran" 的条目（实测 `guid=none name=none`），
    // 所以先确认"是不是这一类 prefab 根本不在这套资源里"，再决定 `W-3` 的形态。
    public static string VeteranPrefabScan()
    {
        string scan;
        List<string> hits = ScanBundlePrefabs(new string[] { "veteran" }, out scan);
        StringBuilder text = new StringBuilder();
        text.Append(scan).Append(" hits=").Append(hits.Count);
        for (int i = 0; i < hits.Count && i < 12; i++) text.Append(' ').Append('[').Append(hits[i]).Append(']');
        return text.ToString();
    }

    // P5-23：把"名字像"这一步也变成可复核读数 —— 对每个类按关键字命中的 prefab **逐个加载**并验证
    // 组件（每类最多 `maxProbes` 件），输出 `asset=HAS-<Type> / no-<Type> / loadFailed`。
    // 这样"这类在这里到底有没有可摆的 prefab"不再依赖我读源码的推断：名字命中但组件不命中 ⇒ 只到"无给源"。
    public static string BundleComponentCandidates(string label, string[] keywords, Type componentType, int maxProbes)
    {
        string scan;
        List<string> hits = ScanBundlePrefabs(keywords, out scan);
        StringBuilder text = new StringBuilder();
        text.Append(label).Append(':').Append(scan).Append(" hits=").Append(hits.Count);
        int probed = 0;
        foreach (string hit in hits)
        {
            if (probed >= maxProbes) break;
            int split = hit.IndexOf('|');
            if (split <= 0) continue;
            string bundleName = hit.Substring(0, split);
            string assetName = hit.Substring(split + 1);
            probed++;
            GameObject prefab = null;
            try { prefab = ResourceManager.LoadAssetBundle(bundleName).LoadAsset<GameObject>(assetName); }
            catch (Exception) { prefab = null; }
            string verdict = prefab == null ? "loadFailed"
                : (prefab.GetComponentInChildren(componentType, true) != null
                    ? "HAS-" + componentType.Name : "no-" + componentType.Name);
            text.Append(" [").Append(bundleName).Append(':').Append(assetName).Append('=').Append(verdict).Append(']');
        }
        if (hits.Count > probed) text.Append(" unprobed=").Append(hits.Count - probed);
        return text.ToString();
    }

    // P5-23 收口：在**全部出厂 bundle** 里按关键字找 prefab 并**逐件加载验证组件**，返回第一件真的带
    // `componentType` 的 prefab（一件都没有 ⇒ null）。`report` 是完整的可复核读数（扫了多少包/资产、
    // 名字命中几件、每件的 `HAS-/no-` 判定）。它同时服务两件事：给 `simpleturret` 一份"整个资源集里
    // 确实没有"的结论，以及把 `gunberMuncher` 的真源（F.145）捞出来落地。
    public static GameObject BundlePrefabCarrying(Type componentType, string[] keywords, out string report)
    {
        string scan;
        List<string> hits = ScanBundlePrefabs(keywords, out scan);
        StringBuilder text = new StringBuilder();
        text.Append(scan).Append(" hits=").Append(hits.Count);
        GameObject found = null;
        foreach (string hit in hits)
        {
            int split = hit.IndexOf('|');
            if (split <= 0) continue;
            string bundleName = hit.Substring(0, split);
            string assetName = hit.Substring(split + 1);
            GameObject prefab = null;
            try { prefab = ResourceManager.LoadAssetBundle(bundleName).LoadAsset<GameObject>(assetName); }
            catch (Exception) { prefab = null; }
            bool carries = prefab != null && prefab.GetComponentInChildren(componentType, true) != null;
            text.Append(" [").Append(bundleName).Append(':').Append(assetName).Append('=')
                .Append(prefab == null ? "loadFailed" : (carries ? "HAS-" + componentType.Name : "no-" + componentType.Name))
                .Append(']');
            if (carries && found == null) found = prefab;
        }
        report = text.ToString();
        return found;
    }

    // `brave_resources_001` 的资产名清单（只读一次，约上万条；`GetAllAssetNames` 不加载资产本体）。
    private static string[] BundleAssetNameList()
    {
        if (BundleAssetNames != null) return BundleAssetNames;
        try
        {
            AssetBundle bundle = ResourceManager.LoadAssetBundle("brave_resources_001");
            BundleAssetNames = bundle == null ? new string[0] : bundle.GetAllAssetNames();
        }
        catch (Exception) { BundleAssetNames = new string[0]; }
        return BundleAssetNames;
    }

    // `brave_resources_001` 里名字含 cursepot 的资产（缓存一次）。
    private static List<string> BundleCursePotMatches()
    {
        if (BundleCursePotNames != null) return BundleCursePotNames;
        BundleCursePotNames = new List<string>();
        foreach (string name in BundleAssetNameList())
        {
            if (name == null) continue;
            string lower = name.ToLowerInvariant();
            if (lower.IndexOf("cursepot") < 0 && lower.IndexOf("curse_pot") < 0) continue;
            if (lower.EndsWith(".prefab")) BundleCursePotNames.Add(name);
        }
        BundleCursePotNames.Sort(StringComparer.Ordinal);
        return BundleCursePotNames;
    }

    private static GameObject LoadBundleAsset(string assetName)
    {
        AssetBundle bundle = ResourceManager.LoadAssetBundle("brave_resources_001");
        return bundle == null ? null : bundle.LoadAsset<GameObject>(assetName);
    }

    // P5-23：全部出厂 bundle 的资产名清单里，按关键字找 prefab（**不加载**，只报名字与数量）。
    // 这是"某类组件有没有静态给源"的最后一条可复核证据：名字里有、但清单里没有 ⇒ 不在整个资源集里。
    public static string BundlePrefabScan(string label, string[] keywords, int maxNames)
    {
        string scan;
        List<string> matches = ScanBundlePrefabs(keywords, out scan);
        StringBuilder text = new StringBuilder();
        text.Append(label).Append(':').Append(scan).Append(" matches=").Append(matches.Count);
        for (int i = 0; i < matches.Count && i < maxNames; i++)
            text.Append(' ').Append(matches[i].Replace('|', ':'));
        if (matches.Count > maxNames) text.Append(" +").Append(matches.Count - maxNames);
        return text.ToString();
    }

    // 按组件类型取**规范 prefab**。找不到时抛出带确切原因的异常（调用方决定硬失败还是降级）。
    public static GameObject NativeComponentPrefab(Type componentType, out string report)
    {
        List<GameObject> prefabs = NativePlaceablePrefabs();
        report = "walked=" + (NativePrototypeCache != null ? NativePrototypeCache.Count : 0)
            + " prefabs=" + prefabs.Count;
        foreach (GameObject candidate in prefabs)
        {
            string hitType;
            if (ComponentMatch(candidate, componentType, out hitType) == null) continue;
            report += " pick=" + candidate.name + ":" + hitType + "/" + ResourceFingerprint(candidate);
            return candidate;
        }
        throw new InvalidDataException("R1 native " + componentType.Name + " prefab missing (" + report + ")");
    }

    // P5-22/P5-23 探针：一次性报告这批组件类型各有没有可用的原生 prefab（四端同值）。
    public static string NativeComponentCensus(Type[] types)
    {
        List<GameObject> prefabs = NativePlaceablePrefabs();
        StringBuilder text = new StringBuilder();
        text.Append("prototypes=").Append(NativePrototypeCache != null ? NativePrototypeCache.Count : 0)
            .Append(" prefabs=").Append(prefabs.Count);
        foreach (Type type in types)
        {
            int matches = 0;
            string chosen = "none";
            foreach (GameObject candidate in prefabs)
            {
                string hitType;
                if (ComponentMatch(candidate, type, out hitType) == null) continue;
                matches++;
                if (chosen == "none") chosen = candidate.name + ":" + hitType;
            }
            text.Append(' ').Append(type.Name).Append('=').Append(matches).Append('[').Append(chosen).Append(']');
        }
        return text.ToString();
    }

    // P5-23 探针：`RobotDaveTraps` 资产里**每一个** variantTier 的真实 prefab 与组件类型。
    // `m_trapData` 是 `RobotDave` 的私有静态字段，先调一次公开 getter 保证它已加载。
    public static List<string> RobotDaveTrapTierReport()
    {
        List<string> rows = new List<string>();
        RobotDave.GetSpikesTrap();
        System.Reflection.FieldInfo field = typeof(RobotDave).GetField("m_trapData",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        DungeonPlaceable data = field != null ? field.GetValue(null) as DungeonPlaceable : null;
        if (data == null || data.variantTiers == null) { rows.Add("trapData=missing"); return rows; }
        for (int i = 0; i < data.variantTiers.Count; i++)
        {
            DungeonPlaceableVariant tier = data.variantTiers[i];
            GameObject prefab = tier != null ? tier.nonDatabasePlaceable : null;
            if (prefab == null) { rows.Add("tier" + i + "=none"); continue; }
            DungeonPlaceableBehaviour placeable = prefab.GetComponent<DungeonPlaceableBehaviour>();
            if (placeable == null) placeable = prefab.GetComponentInChildren<DungeonPlaceableBehaviour>(true);
            rows.Add("tier" + i + "=" + prefab.name + ":" + (placeable != null ? placeable.GetType().Name : "not-placeable")
                + "/basicTrap=" + (prefab.GetComponentInChildren<BasicTrapController>(true) != null ? 1 : 0)
                + "/hanging=" + (prefab.GetComponentInChildren<HangingObjectController>(true) != null ? 1 : 0));
        }
        return rows;
    }

    // P5-23 第二批：每个 tier 的 prefab 上**与本任务相关的组件族**到底有没有（`CartTurretController`
    // 在 tier11 的车上是**子物件**、`MineCartController` 是车体、`ConveyorBelt` 在 tier9/10、
    // `PathingTrapController` 在锯片/滚木/冰锯 tier）。这份读数让"某一类在本夹具里有没有可摆的 prefab"
    // 不再依赖我读源码的推断。
    public static List<string> RobotDaveTrapTierComponentReport()
    {
        List<string> rows = new List<string>();
        RobotDave.GetSpikesTrap();
        System.Reflection.FieldInfo field = typeof(RobotDave).GetField("m_trapData",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        DungeonPlaceable data = field != null ? field.GetValue(null) as DungeonPlaceable : null;
        if (data == null || data.variantTiers == null) { rows.Add("trapData=missing"); return rows; }
        for (int i = 0; i < data.variantTiers.Count; i++)
        {
            DungeonPlaceableVariant tier = data.variantTiers[i];
            GameObject prefab = tier != null ? tier.nonDatabasePlaceable : null;
            if (prefab == null) { rows.Add("tier" + i + "=none"); continue; }
            rows.Add("tier" + i + "=" + prefab.name
                + "[basicTrap=" + (prefab.GetComponentInChildren<BasicTrapController>(true) != null ? 1 : 0)
                + " pathing=" + (prefab.GetComponentInChildren<PathingTrapController>(true) != null ? 1 : 0)
                + " hanging=" + (prefab.GetComponentInChildren<HangingObjectController>(true) != null ? 1 : 0)
                + " mineCart=" + (prefab.GetComponentInChildren<MineCartController>(true) != null ? 1 : 0)
                + " pathMover=" + (prefab.GetComponentInChildren<PathMover>(true) != null ? 1 : 0)
                + " cartTurret=" + (prefab.GetComponentInChildren<CartTurretController>(true) != null ? 1 : 0)
                + " conveyor=" + (prefab.GetComponentInChildren<ConveyorBelt>(true) != null ? 1 : 0)
                + " simpleTurret=" + (prefab.GetComponentInChildren<SimpleTurretController>(true) != null ? 1 : 0)
                + " spinning=" + (prefab.GetComponentInChildren<SpinningTrapController>(true) != null ? 1 : 0)
                + " muncher=" + (prefab.GetComponentInChildren<GunberMuncherController>(true) != null ? 1 : 0)
                + " flamePipe=" + (prefab.GetComponentInChildren<ForgeFlamePipeController>(true) != null ? 1 : 0)
                + " trapSpawner=" + (prefab.GetComponentInChildren<TrapSpawnerController>(true) != null ? 1 : 0)
                + "]");
        }
        return rows;
    }

    public static GameObject ResolvePlaceable(Placeable item)
    {
        string kind = item.kind;
        if (kind == "chest")
        {
            // 宝箱不来自 objectStamps（测试地牢的 stamp 集里没有带 `Chest` 的 prefab，实测
            // `R1 native Chest stamp missing`），而是走**原生规范来源** `RewardManager`：
            // `D_Chest/C_Chest/B_Chest/A_Chest/S_Chest`。房间 JSON 的 `item` 用作**档位选择**
            // （1..5 = D/C/B/A/S；0/缺省 = C），同档位下 prefab 唯一 ⇒ 确定性成立。
            if (!GameManager.HasInstance || GameManager.Instance.RewardManager == null)
                throw new InvalidDataException("R1 RewardManager is unavailable (chest)");
            RewardManager rewards = GameManager.Instance.RewardManager;
            Chest provider;
            switch (item.item)
            {
                case 1: provider = rewards.D_Chest; break;
                case 3: provider = rewards.B_Chest; break;
                case 4: provider = rewards.A_Chest; break;
                case 5: provider = rewards.S_Chest; break;
                default: provider = rewards.C_Chest; break;
            }
            if (provider == null || provider.gameObject == null)
                throw new InvalidDataException("R1 RewardManager chest tier " + item.item + " is missing");
            ResourceBindings.Add("provider/chest\t" + item.item + "\t" + provider.name);
            return provider.gameObject;
        }
        if (kind == "chandelier" || kind == "sawblade" || kind == "log" || kind == "cavein")
        {
            // P5-23：其余陷阱种类的**规范来源**同样在 `RobotDave`（`decompiled/RobotDave.cs:87-160`）。
            // 这里只落地，**不在夹具里假设它们已被现有铰链覆盖** —— 运行时由用例探出真实组件类型。
            DungeonPlaceableBehaviour other = kind == "chandelier" ? RobotDave.GetChandelierPrefab()
                : kind == "sawblade" ? RobotDave.GetSawbladePrefab()
                : kind == "log" ? RobotDave.GetRollingLogHorizontal() : RobotDave.GetCaveInPrefab();
            if (other == null || other.gameObject == null)
                throw new InvalidDataException("R1 RobotDave provider is missing for kind " + kind);
            ResourceBindings.Add("provider/" + kind + "\t" + kind + "\t" + other.name
                + "\tcomponent=" + other.GetType().Name);
            return other.gameObject;
        }
        // P5-22/P5-23 夹具扩展：这几类的 prefab 没有静态给源，取自**原生房间原型**（见
        // `NativeComponentPrefab` 的注释）。`turretcart` 例外 —— 它在 `RobotDaveTraps` 的 tier 11。
        if (kind == "turretcart")
        {
            DungeonPlaceableBehaviour cartTurret = RobotDave.GetMineCartTurretPrefab();
            if (cartTurret == null || cartTurret.gameObject == null)
                throw new InvalidDataException("R1 RobotDave mine cart turret provider is missing");
            ResourceBindings.Add("provider/turretcart\tturretcart\t" + cartTurret.name
                + "\tcomponent=" + cartTurret.GetType().Name);
            return cartTurret.gameObject;
        }
        // P5-23 第二批：**整辆车**在本夹具里无法布防（`PathMover.Start` 在 `Path == null` 时自毁、
        // `MineCartController.Update` 首行就是 `if (!m_pathMover) return;`），但车上的**炮塔货物**
        // (`carriedCargo` → `CartTurretController`) 是一件独立的 prefab 子物件：它自己的 `Start()` 只按
        // 位置取房间并订阅 `room.Entered`，不需要路径 ⇒ 可以单独落地并读出它的 `Inactive` 状态。
        if (kind == "cartturret")
        {
            DungeonPlaceableBehaviour cart = RobotDave.GetMineCartTurretPrefab();
            if (cart == null || cart.gameObject == null)
                throw new InvalidDataException("R1 RobotDave mine cart turret provider is missing");
            CartTurretController turret = cart.gameObject.GetComponentInChildren<CartTurretController>(true);
            if (turret == null)
                throw new InvalidDataException("R1 mine cart turret prefab carries no CartTurretController ("
                    + cart.name + ")");
            ResourceBindings.Add("provider/cartturret\tcartturret\t" + turret.gameObject.name
                + "\tcomponent=CartTurretController\tfrom=" + cart.name);
            return turret.gameObject;
        }
        // P5-23 第二批：`ConveyorBelt`（tier9 = `Conveyor_Horizontal`）。原生给源同样是
        // `RobotDaveTraps` 的 variantTier（`RobotDave.GetHorizontalConveyorPrefab`）。
        if (kind == "conveyor")
        {
            DungeonPlaceableBehaviour belt = RobotDave.GetHorizontalConveyorPrefab();
            if (belt == null || belt.gameObject == null)
                throw new InvalidDataException("R1 RobotDave horizontal conveyor provider is missing");
            ResourceBindings.Add("provider/conveyor\tconveyor\t" + belt.name
                + "\tcomponent=" + belt.GetType().Name);
            return belt.gameObject;
        }
        // P5-23 第二批：`SimpleTurretController`（"其余种类"里唯一在资产名清单里**有名字候选**的类：
        // `bundle-prefab-scan` 命中 `assets/resourcesbundle/testturret.prefab`）。它默认
        // `ControlledByPlaymaker = true` ⇒ 没有 FSM 时**永远不会自己开火**，且它有两个公开的原生入口
        // `ActivateManual()` / `DeactivateManual()`（`decompiled/SimpleTurretController.cs:47-64`）⇒
        // 夹具能拿到真正的 before/after 状态翻转。
        // P5-23 收口（2026-09-20）：给源判定改成"**全部出厂 bundle** 逐件验证组件"——
        // 名字命中 9 件、逐件加载后**没有一件**带 `SimpleTurretController`（`bundle-component-candidates`
        // 的完整读数），因此这里如实失配 ⇒ 降到软种类降级
        // （`deferred-trap-diagnostics` 记下确切原因，三段式驱动代码保留，找到真 prefab 即生效）。
        if (kind == "simpleturret")
        {
            string turretScan;
            GameObject prefab = BundlePrefabCarrying(typeof(SimpleTurretController),
                new string[] { "turret" }, out turretScan);
            if (prefab == null)
                throw new InvalidDataException("R1 no shipped bundle prefab carries SimpleTurretController ("
                    + turretScan + ")");
            SimpleTurretController turret = prefab.GetComponentInChildren<SimpleTurretController>(true);
            if (turret == null)
                throw new InvalidDataException("R1 " + prefab.name + " carries no SimpleTurretController");
            ResourceBindings.Add("provider/simpleturret\tsimpleturret\t" + turret.gameObject.name
                + "\tcomponent=SimpleTurretController\tasset=" + prefab.name
                + "\tplaymaker=" + turret.ControlledByPlaymaker + "\t" + turretScan);
            return turret.gameObject;
        }
        if (kind == "cursepot")
        {
            string curseScan;
            GameObject cursePot = CursePotPrefab(out curseScan);
            if (cursePot == null)
                throw new InvalidDataException("R1 native CursePotController prefab missing (challenge modifier source: "
                    + curseScan + ")");
            if (cursePot.GetComponentInChildren<CursePotController>(true) == null)
                throw new InvalidDataException("R1 challenge-modifier curse pot has no CursePotController ("
                    + curseScan + ")");
            ResourceBindings.Add("provider/cursepot\tcursepot\t" + cursePot.name + "\t" + curseScan);
            return cursePot;
        }
        // P5-23 收口（F.145 的真源）：`GunberMuncherController` 在**原生房间原型**里 0 hit
        // （`native-component-census`：1788 间原型 / 69 件 placeable prefab 都没有），但它在出厂资源里
        // 确实有一件可摆的真身 —— `shared_auto_001` 的
        // `assets/data/prefabs/npcs/npc_gunbermuncher_evil.prefab`（`bundle-component-candidates`
        // 的逐件读数 `=HAS-GunberMuncherController`）。因此这一类走"全 bundle 逐件验证"这条给源，
        // 而不是原型路径；报告带的是完整的候选判定表（扫了多少包、几件名字命中、每件的组件判定）。
        if (kind == "muncher")
        {
            string muncherScan;
            GameObject muncher = BundlePrefabCarrying(typeof(GunberMuncherController),
                new string[] { "gunbermuncher", "muncher" }, out muncherScan);
            if (muncher == null)
                throw new InvalidDataException("R1 no shipped bundle prefab carries GunberMuncherController ("
                    + muncherScan + ")");
            ResourceBindings.Add("provider/muncher\tmuncher\t" + muncher.name
                + "\tcomponent=GunberMuncherController\t" + muncherScan);
            return muncher;
        }
        if (kind == "fireplace" || kind == "turret"
            || kind == "flamepipe" || kind == "spinfire")
        {
            Type componentType = kind == "fireplace" ? typeof(FireplaceController)
                : kind == "turret" ? typeof(SimpleTurretController)
                : kind == "flamepipe" ? typeof(ForgeFlamePipeController)
                : typeof(SpinningTrapController);
            string scan;
            GameObject prefab = NativeComponentPrefab(componentType, out scan);
            ResourceBindings.Add("provider/" + kind + "\t" + kind + "\t" + prefab.name
                + "\tcomponent=" + componentType.Name + "\t" + scan);
            return prefab;
        }
        if (kind == "spike" || kind == "pit" || kind == "flame")
        {
            // P5-23：陷阱 prefab 的**规范来源**是房间生成器 `RobotDave`
            // （`decompiled/RobotDave.cs:60-80`：`GetPitTrap/GetSpikesTrap/GetFloorFlameTrap`，
            // 内部从 `BraveResources.Load("RobotDaveTraps", ".asset")` 的 `DungeonPlaceable`
            // 按 variantTier 取 prefab）。`TrapController : DungeonPlaceableBehaviour`（`decompiled/TrapController.cs:4`）
            // ⇒ 可以正当地经 `room.placedObjects` 落地。
            // 反例记录：`stampData.objectStamps` 里没有陷阱，原生房间原型的 `placedObjects` 里也扫不到
            // （实测 `R1 native BasicTrapController stamp missing` / `prefab missing (scanned 300 prototypes)`）。
            DungeonPlaceableBehaviour trap = kind == "spike" ? RobotDave.GetSpikesTrap()
                : kind == "pit" ? RobotDave.GetPitTrap() : RobotDave.GetFloorFlameTrap();
            if (trap == null || trap.gameObject == null)
                throw new InvalidDataException("R1 RobotDave trap provider is missing for kind " + kind);
            if (trap.GetComponent<BasicTrapController>() == null && trap.GetComponent<TrapController>() == null)
                throw new InvalidDataException("R1 RobotDave trap kind " + kind + " is not a TrapController");
            ResourceBindings.Add("provider/" + kind + "\t" + kind + "\t" + trap.name);
            return trap.gameObject;
        }
        if (kind == "shrine")
        {
            // P5-7：神龛是**纯预制体**放置物（`ShrineController` 在 dump 里没有任何静态生成入口，
            // 也不被 `Dungeonator`/`RobotDave` 引用；实测按类型扫原生节点房只拿到 2 间、扫三张房表
            // 也找不到 - `R1 native ShrineController prefab missing (scanned 308 prototypes)`）。
            // 因此改用**反射遍历 flow 对象图**收集所有可达的房间原型，再按组件类型取 prefab。
            // 遍历规则：只走房间/房表/flow 节点/`ScriptableObject`（不追 MonoBehaviour/贴图图），
            // 带 `seen` 去环 + 深度上限 ⇒ 有界且确定；取值仍按（名字 + 指纹）排序取第一件。
            List<PrototypeDungeonRoom> prototypes = new List<PrototypeDungeonRoom>();
            HashSet<object> seen = new HashSet<object>();
            if (NativeDungeon != null && NativeDungeon.PatternSettings != null
                && NativeDungeon.PatternSettings.flows != null)
                foreach (DungeonFlow flow in NativeDungeon.PatternSettings.flows)
                    CollectRoomPrototypes(flow, prototypes, seen, 0);
            SortedDictionary<string, GameObject> shrines = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (PrototypeDungeonRoom prototype in prototypes)
            {
                if (prototype == null || prototype.placedObjects == null) continue;
                foreach (PrototypePlacedObjectData placed in prototype.placedObjects)
                {
                    DungeonPlaceable placeable = placed != null ? placed.placeableContents : null;
                    if (placeable == null || placeable.variantTiers == null) continue;
                    foreach (DungeonPlaceableVariant tier in placeable.variantTiers)
                    {
                        GameObject candidate = tier != null ? tier.nonDatabasePlaceable : null;
                        if (candidate == null) continue;
                        ShrineController shrine = candidate.GetComponent<ShrineController>();
                        if (shrine == null) shrine = candidate.GetComponentInChildren<ShrineController>(true);
                        if (shrine == null) continue;
                        string shrineKey = candidate.name + "/" + ResourceFingerprint(candidate);
                        if (!shrines.ContainsKey(shrineKey)) shrines.Add(shrineKey, candidate);
                    }
                }
            }
            foreach (GameObject candidate in shrines.Values) return candidate;
            throw new InvalidDataException("R1 native ShrineController prefab missing (walked " + prototypes.Count + " prototypes)");
        }
        if (kind == "pickup")
        {
            if (item.item <= 0) throw new InvalidDataException("R1 pickup placeable needs a positive item id");
            PickupObject source = PickupObjectDatabase.GetById(item.item);
            if (source == null || source.gameObject == null)
                throw new InvalidDataException("R1 pickup id " + item.item + " is unavailable");
            ResourceBindings.Add("provider/pickup\t" + source.PickupObjectId + "\t" + source.name);
            return source.gameObject;
        }
        if (kind == "door")
        {
            // P5-21②a-0：门的 prefab 来源尚未确定（需先确认能确定性拿到 `DungeonDoorController` 的 prefab），
            // 且锁门语义断言取决于 `P5-21①` 的裁定 ⇒ 这里**明确失败**，不要静默退化成别的物件。
            throw new InvalidDataException("R1 door placeables are not implemented yet (see plan P5-21 issue a-0)");
        }
        if (kind == "table")
        {
            FoldingTableItem source = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
                if (pickup is FoldingTableItem)
                {
                    if (source != null) throw new InvalidDataException("R1 ambiguous FoldingTableItem provider");
                    source = (FoldingTableItem)pickup;
                }
            if (source == null || source.TableToSpawn == null)
                throw new InvalidDataException("R1 native FoldingTableItem.TableToSpawn is missing");
            ResourceBindings.Add("provider/table\tpickup\t" + source.PickupObjectId + "\t" + source.name);
            return source.TableToSpawn.gameObject;
        }
        if (NativeDungeon == null || NativeDungeon.stampData == null || NativeDungeon.stampData.objectStamps == null)
            throw new InvalidDataException("R1 native dungeon object stamps missing");
        SortedDictionary<string, GameObject> candidates = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
        foreach (ObjectStampData stamp in NativeDungeon.stampData.objectStamps)
        {
            GameObject candidate = stamp.objectReference;
            if (candidate == null || candidate.GetComponent<MinorBreakable>() == null) continue;
            string key = candidate.name + "/" + ResourceFingerprint(candidate);
            if (!candidates.ContainsKey(key)) candidates.Add(key, candidate);
        }
        foreach (GameObject candidate in candidates.Values) return candidate;
        throw new InvalidDataException("R1 native MinorBreakable stamp missing");
    }

    public static string ResourceFingerprint(GameObject asset)
    {
        StringBuilder text = new StringBuilder(asset.name);
        foreach (Component component in asset.GetComponentsInChildren<Component>(true))
            if (component != null) text.Append('|').Append(component.gameObject.name).Append(':').Append(component.GetType().FullName);
        foreach (tk2dBaseSprite sprite in asset.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            text.Append("|sprite=").Append(sprite.Collection != null ? sprite.Collection.name : "<null>")
                .Append(':').Append(sprite.spriteId);
            if (sprite.renderer != null && sprite.renderer.sharedMaterial != null)
            {
                Material material = sprite.renderer.sharedMaterial;
                text.Append(':').Append(material.shader != null ? material.shader.name : "<null>");
                text.Append(':').Append(material.mainTexture != null ? material.mainTexture.name : "<null>");
            }
        }
        return Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }

    private static PrototypePlacedObjectData PlaceableObject(GameObject prefab, int x, int y, int size)
    {
        DungeonPlaceable placeable = ScriptableObject.CreateInstance<DungeonPlaceable>();
        Owned.Add(placeable);
        placeable.width = placeable.height = size;
        placeable.respectsEncounterableDifferentiator = true;
        placeable.variantTiers = new List<DungeonPlaceableVariant> { new DungeonPlaceableVariant {
            percentChance = 1f, nonDatabasePlaceable = prefab, prerequisites = new DungeonPrerequisite[0],
            materialRequirements = new DungeonPlaceableRoomMaterialRequirement[0] } };
        return new PrototypePlacedObjectData {
            contentsBasePosition = new Vector2(x, y), placeableContents = placeable, spawnChance = 1f,
            fieldData = new List<PrototypePlacedObjectFieldData>(), instancePrerequisites = new DungeonPrerequisite[0],
            linkedTriggerAreaIDs = new List<int>() };
    }

    public static PrototypePlacedObjectData EnemyObject(string guid, int x, int y)
    {
        if (EnemyDatabase.GetOrLoadByGuid(guid) == null) throw new InvalidDataException("R1 missing enemy asset " + guid);
        DungeonPlaceable placeable = ScriptableObject.CreateInstance<DungeonPlaceable>();
        Owned.Add(placeable);
        placeable.width = placeable.height = 1;
        placeable.respectsEncounterableDifferentiator = true;
        placeable.variantTiers = new List<DungeonPlaceableVariant> { new DungeonPlaceableVariant
        {
            percentChance = 1f, enemyPlaceableGuid = guid, prerequisites = new DungeonPrerequisite[0],
            materialRequirements = new DungeonPlaceableRoomMaterialRequirement[0]
        }};
        return new PrototypePlacedObjectData
        {
            contentsBasePosition = new Vector2(x, y), placeableContents = placeable, spawnChance = 1f,
            fieldData = new List<PrototypePlacedObjectFieldData>(), instancePrerequisites = new DungeonPrerequisite[0],
            linkedTriggerAreaIDs = new List<int>()
        };
    }
}
