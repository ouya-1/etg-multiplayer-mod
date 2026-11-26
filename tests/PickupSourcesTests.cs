using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

// #375 离线：三条来源（地面碎片 / 奖励台 / 商店）必须共用同一套判定口径。
// 被测真源是 src/EtgMultiplayerPickupSources.cs；本文件只提供它真正调用的那些成员的最小替身。
//
// 替身的类型按真实位置摆放：`DebrisObject`/`PickupObject`/`RewardPedestal`/`ShopItemController`/
// `tk2dBaseSprite`/`AccessTools` 都是全局命名空间，`Vector2`/`Renderer`/`Color` 在 `UnityEngine`。
// `PickupHighlightCandidate` 在真源里是 `EtgMultiplayerPlugin` 的私有嵌套结构，而
// `src/EtgMultiplayerPickupHighlight.cs` 整支依赖原生 UI 不能进这个编译集，所以这一支由替身补。
// 测试体按 #389 的 `tests/HudCornerTests.cs` 同样的写法放进 `EtgMultiplayerPlugin` 的 partial 里，
// 这样它调的是真源里那几个 private 成员本身，而不是替身复制品。

public class GameObject
{
    public bool activeInHierarchy = true;
}

// 原生 `Component` 的最小面：InstanceID / gameObject / transform / GetComponent。
public class UnityBehaviour
{
    private static int next = 100;
    private readonly int instanceId = ++next;
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    private readonly Dictionary<Type, object> parts = new Dictionary<Type, object>();

    public int GetInstanceID() { return instanceId; }
    public void Attach<T>(T part) where T : class { parts[typeof(T)] = part; }

    // 复刻原生语义：返回**可赋值给 T** 的那个组件，不是精确类型匹配。
    public T GetComponent<T>() where T : class
    {
        foreach (KeyValuePair<Type, object> part in parts)
            if (part.Value is T) return (T)part.Value;
        return null;
    }
}

// 不能继承 UnityBehaviour：基类的字段初始化器会再造一个 Transform，构造期直接无限递归。
public class Transform
{
    public List<Transform> children = new List<Transform>();
    private readonly Dictionary<Type, object> parts = new Dictionary<Type, object>();

    public int childCount { get { return children.Count; } }
    public Transform GetChild(int index) { return children[index]; }
    public void Attach<T>(T part) where T : class { parts[typeof(T)] = part; }

    public T GetComponent<T>() where T : class
    {
        foreach (KeyValuePair<Type, object> part in parts)
            if (part.Value is T) return (T)part.Value;
        return null;
    }
}

namespace UnityEngine
{
    public class Renderer
    {
        public bool enabled = true;
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public static class Mathf
    {
        public static float Abs(float value) { return value < 0f ? -value : value; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
}

namespace Dungeonator
{
    // 原生 decompiled/IPlayerInteractable.cs —— 房间可交互表里装的就是它的实现。
    // `src/EtgMultiplayerPickupSources.cs` 不能为此引入原生程序集，而重载解析也不需要更多成员。
    public interface IPlayerInteractable
    {
    }

    public class PlayerStub : IPlayerInteractable
    {
    }

    public class RoomHandler
    {
        public List<IPlayerInteractable> occupants = new List<IPlayerInteractable>();

        public System.Collections.ObjectModel.ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables()
        {
            return occupants.AsReadOnly();
        }
    }

    public static class StaticReferenceManager
    {
        public static List<DebrisObject> AllDebris = new List<DebrisObject>();
        public static RoomHandler defaultRoom;

        public static RoomHandler RoomAt(UnityEngine.Vector2 where) { return defaultRoom; }
    }

    // 原生 `Dungeonator.Vector3Extensions.GetAbsoluteRoom(this Vector2)`（decompiled/Vector3Extensions.cs:86）
    public static class PickupTestVectorExtensions
    {
        public static RoomHandler GetAbsoluteRoom(this UnityEngine.Vector2 vector)
        {
            return StaticReferenceManager.RoomAt(vector);
        }
    }
}

public class tk2dBaseSprite : UnityBehaviour
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public UnityEngine.Color color = new UnityEngine.Color(1f, 1f, 1f, 1f);
    public UnityEngine.Vector2 WorldCenter = new UnityEngine.Vector2();
}

public class PickupObject : UnityBehaviour, Dungeonator.IPlayerInteractable
{
    public tk2dBaseSprite sprite;
}

public class CurrencyPickup : PickupObject
{
}

public class DebrisObject : UnityBehaviour, Dungeonator.IPlayerInteractable
{
    public bool IsPickupObject = true;
    public tk2dBaseSprite sprite;
}

public class RewardPedestal : UnityBehaviour, Dungeonator.IPlayerInteractable
{
    public bool pickedUp;
    public PickupObject contents;
    private tk2dBaseSprite m_itemDisplaySprite;
    public void SetDisplay(tk2dBaseSprite sprite) { m_itemDisplaySprite = sprite; }
}

public class ShopItemController : UnityBehaviour, Dungeonator.IPlayerInteractable
{
    public PickupObject item;
    public tk2dBaseSprite sprite;
    public bool Acquired;
}

// 真源用 `AccessTools.Field` 读奖励台的私有显示 sprite；这里给真反射，私有字段也取得到。
public static class AccessTools
{
    public static System.Reflection.FieldInfo Field(Type type, string name)
    {
        return type.GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic);
    }
}

namespace EtgMultiplayer
{
    // 真源 src/EtgMultiplayerPickupHighlight.cs:110-119 的私有嵌套结构，字段逐个相同。
    public struct PickupHighlightCandidate
    {
        public PickupObject pickup;
        public tk2dBaseSprite sprite;
        public Dungeonator.IPlayerInteractable native;
        public float distanceSquared;
        public int instanceId;
    }

    public partial class EtgMultiplayerPlugin
    {
        private const float PickupHighlightRadius = 2.5f;
        private const float PickupHighlightMinAlpha = 0.01f;
        private const bool PickupHighlightIncludeCurrency = false;
        private readonly List<PickupHighlightCandidate> pickupHighlightCandidates =
            new List<PickupHighlightCandidate>();
        private long pickupHighlightDebrisSeen;

        // ---------------------------------------------------------------- #375 离线检查

        private const float PickupTestReach = PickupHighlightRadius * PickupHighlightRadius;

        private static int pickupTestChecks, pickupTestFailures;
        private static RoomHandler pickupTestRoom;
        private static EtgMultiplayerPlugin pickupTestPlugin;

        private static void PickupCheck(bool ok, string label)
        {
            pickupTestChecks++;
            if (!ok) { pickupTestFailures++; Console.WriteLine("FAIL " + label); }
        }

        private static tk2dBaseSprite PickupTestSprite(float x, float y, bool enabled, float alpha)
        {
            tk2dBaseSprite sprite = new tk2dBaseSprite();
            sprite.WorldCenter = new Vector2(x, y);
            sprite.renderer.enabled = enabled;
            sprite.color = new Color(1f, 1f, 1f, alpha);
            return sprite;
        }

        private static tk2dBaseSprite PickupTestSprite(float x, float y)
        {
            return PickupTestSprite(x, y, true, 1f);
        }

        private static PickupObject PickupTestItem(tk2dBaseSprite sprite)
        {
            PickupObject pickup = new PickupObject();
            pickup.sprite = sprite;
            return pickup;
        }

        private static void PickupTestFresh(bool sameRoom)
        {
            StaticReferenceManager.AllDebris = new List<DebrisObject>();
            pickupTestRoom = new RoomHandler();
            StaticReferenceManager.defaultRoom = sameRoom ? pickupTestRoom : new RoomHandler();
            pickupTestPlugin = new EtgMultiplayerPlugin();
        }

        private static int PickupTestGround()
        {
            int hits = 0;
            pickupTestPlugin.CollectGroundPickupCandidates(new Vector2(0f, 0f), pickupTestRoom,
                PickupTestReach, ref hits);
            return hits;
        }

        // 奖励台与商店共用一趟房间遍历，所以两者都走这一个入口；读的是命中的来源计数。
        private static void PickupTestRoomScan()
        {
            int hits = 0;
            pickupTestPlugin.CollectRoomPickupCandidates(new Vector2(0f, 0f), pickupTestRoom,
                PickupTestReach, ref hits);
        }

        private static int PickupTestPedestals()
        {
            PickupTestRoomScan();
            return (int)pickupTestPlugin.pickupHighlightPedestalHits;
        }

        private static int PickupTestShops()
        {
            PickupTestRoomScan();
            return (int)pickupTestPlugin.pickupHighlightShopHits;
        }

        public static int Main()
        {
            // ---------------- 地面 ----------------
            PickupTestFresh(true);
            DebrisObject ground = new DebrisObject();
            ground.sprite = PickupTestSprite(1f, 0f);
            ground.Attach(PickupTestItem(ground.sprite));
            StaticReferenceManager.AllDebris.Add(ground);
            PickupCheck(PickupTestGround() == 1, "ground pickup is a candidate");

            PickupTestFresh(true);
            DebrisObject hidden = new DebrisObject();
            hidden.sprite = PickupTestSprite(1f, 0f, false, 1f);
            hidden.Attach(PickupTestItem(hidden.sprite));
            StaticReferenceManager.AllDebris.Add(hidden);
            PickupCheck(PickupTestGround() == 0, "ground: disabled renderer is not a candidate");

            PickupTestFresh(true);
            DebrisObject faded = new DebrisObject();
            faded.sprite = PickupTestSprite(1f, 0f, true, 0f);
            faded.Attach(PickupTestItem(faded.sprite));
            StaticReferenceManager.AllDebris.Add(faded);
            PickupCheck(PickupTestGround() == 0, "ground: transparent sprite is not a candidate");

            PickupTestFresh(true);
            DebrisObject far = new DebrisObject();
            far.sprite = PickupTestSprite(9f, 0f);
            far.Attach(PickupTestItem(far.sprite));
            StaticReferenceManager.AllDebris.Add(far);
            PickupCheck(PickupTestGround() == 0, "ground: beyond the radius is not a candidate");

            PickupTestFresh(false);
            DebrisObject elsewhere = new DebrisObject();
            elsewhere.sprite = PickupTestSprite(1f, 0f);
            elsewhere.Attach(PickupTestItem(elsewhere.sprite));
            StaticReferenceManager.AllDebris.Add(elsewhere);
            PickupCheck(PickupTestGround() == 0, "ground: a different room is not a candidate");

            PickupTestFresh(true);
            DebrisObject junk = new DebrisObject();
            junk.IsPickupObject = false;
            junk.sprite = PickupTestSprite(1f, 0f);
            junk.Attach(PickupTestItem(junk.sprite));
            StaticReferenceManager.AllDebris.Add(junk);
            PickupCheck(PickupTestGround() == 0, "ground: non-pickup debris is not a candidate");

            PickupTestFresh(true);
            DebrisObject coin = new DebrisObject();
            coin.sprite = PickupTestSprite(1f, 0f);
            CurrencyPickup currency = new CurrencyPickup();
            currency.sprite = coin.sprite;
            coin.Attach(currency);
            StaticReferenceManager.AllDebris.Add(coin);
            PickupCheck(PickupTestGround() == 0, "ground: currency excluded by default");

            // #294：父级碎片本身不是拾取物，枪在子级。
            PickupTestFresh(true);
            DebrisObject thrown = new DebrisObject();
            thrown.sprite = PickupTestSprite(0.5f, 0f);
            Transform child = new Transform();
            child.Attach(PickupTestItem(PickupTestSprite(0.5f, 0f)));
            thrown.transform.children.Add(child);
            StaticReferenceManager.AllDebris.Add(thrown);
            PickupCheck(PickupTestGround() == 1, "#294 child Gun under a debris parent is a candidate");

            PickupTestFresh(true);
            DebrisObject darkThrown = new DebrisObject();
            darkThrown.sprite = PickupTestSprite(0.5f, 0f);
            Transform darkChild = new Transform();
            darkChild.Attach(PickupTestItem(PickupTestSprite(0.5f, 0f, false, 1f)));
            darkThrown.transform.children.Add(darkChild);
            StaticReferenceManager.AllDebris.Add(darkThrown);
            PickupCheck(PickupTestGround() == 0, "#294 child Gun with a disabled sprite is not a candidate");

            PickupTestFresh(true);
            DebrisObject twice = new DebrisObject();
            twice.sprite = PickupTestSprite(0.5f, 0f);
            Transform firstChild = new Transform();
            firstChild.Attach(PickupTestItem(PickupTestSprite(0.5f, 0f)));
            Transform secondChild = new Transform();
            secondChild.Attach(PickupTestItem(PickupTestSprite(0.6f, 0f)));
            twice.transform.children.Add(firstChild);
            twice.transform.children.Add(secondChild);
            StaticReferenceManager.AllDebris.Add(twice);
            PickupCheck(PickupTestGround() == 0, "#294 ambiguous two child pickups are not guessed");

            // ---------------- 奖励台 ----------------
            PickupTestFresh(true);
            RewardPedestal pedestal = new RewardPedestal();
            pedestal.contents = PickupTestItem(PickupTestSprite(1f, 0f));
            pedestal.SetDisplay(PickupTestSprite(1f, 0f));
            pickupTestRoom.occupants.Add(pedestal);
            PickupCheck(PickupTestPedestals() == 1, "pedestal contents are a candidate");

            PickupTestFresh(true);
            RewardPedestal taken = new RewardPedestal();
            taken.pickedUp = true;
            taken.contents = PickupTestItem(PickupTestSprite(1f, 0f));
            taken.SetDisplay(PickupTestSprite(1f, 0f));
            pickupTestRoom.occupants.Add(taken);
            PickupCheck(PickupTestPedestals() == 0, "pedestal already taken is not a candidate");

            PickupTestFresh(true);
            RewardPedestal unshown = new RewardPedestal();
            unshown.contents = PickupTestItem(PickupTestSprite(1f, 0f));
            pickupTestRoom.occupants.Add(unshown);
            PickupCheck(PickupTestPedestals() == 0,
                "pedestal whose display sprite was never created is not a candidate");

            PickupTestFresh(true);
            RewardPedestal faint = new RewardPedestal();
            faint.contents = PickupTestItem(PickupTestSprite(1f, 0f));
            faint.SetDisplay(PickupTestSprite(1f, 0f, true, 0f));
            pickupTestRoom.occupants.Add(faint);
            PickupCheck(PickupTestPedestals() == 0, "pedestal: transparent display sprite is not a candidate");

            PickupTestFresh(true);
            RewardPedestal distant = new RewardPedestal();
            distant.contents = PickupTestItem(PickupTestSprite(1f, 0f));
            distant.SetDisplay(PickupTestSprite(8f, 0f));
            pickupTestRoom.occupants.Add(distant);
            PickupCheck(PickupTestPedestals() == 0, "pedestal: beyond the radius is not a candidate");

            // ---------------- 商店 ----------------
            PickupTestFresh(true);
            ShopItemController shelf = new ShopItemController();
            shelf.item = PickupTestItem(PickupTestSprite(1f, 0f));
            shelf.sprite = PickupTestSprite(1f, 0f);
            pickupTestRoom.occupants.Add(shelf);
            PickupCheck(PickupTestShops() == 1, "shop shelf item is a candidate");

            PickupTestFresh(true);
            ShopItemController sold = new ShopItemController();
            sold.Acquired = true;
            sold.item = PickupTestItem(PickupTestSprite(1f, 0f));
            sold.sprite = PickupTestSprite(1f, 0f);
            pickupTestRoom.occupants.Add(sold);
            PickupCheck(PickupTestShops() == 0, "already acquired shop item is not a candidate");

            PickupTestFresh(true);
            ShopItemController distantShelf = new ShopItemController();
            distantShelf.item = PickupTestItem(PickupTestSprite(1f, 0f));
            distantShelf.sprite = PickupTestSprite(8f, 0f);
            pickupTestRoom.occupants.Add(distantShelf);
            PickupCheck(PickupTestShops() == 0, "shop: beyond the radius is not a candidate");

            PickupTestFresh(true);
            ShopItemController holed = new ShopItemController();
            holed.item = null;
            holed.sprite = PickupTestSprite(1f, 0f);
            pickupTestRoom.occupants.Add(holed);
            PickupCheck(PickupTestShops() == 0, "shop: a shelf with no item behind it is not a candidate");

            // 同一处被两条来源都看到时只留一条（描边与面板都只认一份选中）。
            PickupTestFresh(true);
            PickupObject shared = PickupTestItem(PickupTestSprite(1f, 0f));
            pickupTestPlugin.AddPickupHighlightCandidate(shared, shared.sprite, shared, 7001, 1f);
            pickupTestPlugin.AddPickupHighlightCandidate(shared, shared.sprite, shared, 7001, 1f);
            pickupTestPlugin.AddPickupHighlightCandidate(PickupTestItem(PickupTestSprite(2f, 0f)), null, null, 7002, 4f);
            pickupTestPlugin.DedupePickupHighlightCandidates();
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates.Count == 2,
                "the same source seen twice collapses to one candidate");

            // 同一件内容模板摆在两处（两格卖同款 / 两座台子同款）是两件候选，不能按模板身份合并。
            PickupTestFresh(true);
            PickupObject template = PickupTestItem(PickupTestSprite(1f, 0f));
            pickupTestPlugin.AddPickupHighlightCandidate(template, PickupTestSprite(1f, 0f), null, 8001, 1f);
            pickupTestPlugin.AddPickupHighlightCandidate(template, PickupTestSprite(2f, 0f), null, 8002, 4f);
            pickupTestPlugin.DedupePickupHighlightCandidates();
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates.Count == 2,
                "one template shown at two places stays two candidates");

            // 一次扫描中保留第一次出现的展示；相同 ID 在下一次扫描中可以换位置、换顺序。
            var candidates = pickupTestPlugin.pickupHighlightCandidates;
            var first = candidates[0];
            var second = candidates[1];
            var later = first;
            later.distanceSquared = 6f;
            var input = new[] { second, later, first };
            candidates.Clear();
            pickupTestPlugin.DedupePickupHighlightCandidates();
            PickupCheck(candidates.Count == 0, "empty scan after multiple candidates");
            candidates.Add(second);
            pickupTestPlugin.DedupePickupHighlightCandidates();
            PickupCheck(candidates.Count == 1 && candidates[0].instanceId == second.instanceId, "single scan after multiple candidates");
            candidates.Clear();
            candidates.AddRange(input);
            pickupTestPlugin.DedupePickupHighlightCandidates();
            PickupCheck(candidates.Count == 2 && candidates[0].instanceId == second.instanceId
                && candidates[1].distanceSquared == 6f, "new scan keeps the first observation for each source in current input order");
            long before = GC.GetAllocatedBytesForCurrentThread();
            int retained = 0;
            for (int scan = 0; scan < 1024; scan++)
            {
                candidates.Clear();
                for (int i = 0; i < input.Length; i++) candidates.Add(input[i]);
                pickupTestPlugin.DedupePickupHighlightCandidates();
                retained += candidates.Count;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("dedupe scans=1024 retained=" + retained + " allocated=" + bytes);
            PickupCheck(retained == 2048 && bytes == 0, "steady scans still deduplicate without allocating");

            // 候选记的是**实际展示**那个 sprite，不是内容模板的 sprite（奖励台/商店的核心判据）。
            PickupTestFresh(true);
            RewardPedestal shownPedestal = new RewardPedestal();
            // 模板自己的 sprite 摆在 0.1f（那是资料库里的模板位置），台上摆出来的在 2f。
            shownPedestal.contents = PickupTestItem(PickupTestSprite(0.1f, 0f));
            shownPedestal.SetDisplay(PickupTestSprite(2f, 0f));
            pickupTestRoom.occupants.Add(shownPedestal);
            PickupTestRoomScan();
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates.Count == 1,
                "pedestal candidate is queued");
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates[0].sprite != null
                && Mathf.Abs(pickupTestPlugin.pickupHighlightCandidates[0].sprite.WorldCenter.x - 2f) < 0.001f,
                "pedestal candidate measures the display sprite, not the template");
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates[0].native == shownPedestal,
                "pedestal candidate's native interactable is the pedestal itself");
            PickupCheck(pickupTestPlugin.pickupHighlightCandidates[0].pickup == shownPedestal.contents,
                "pedestal candidate's content is the pedestal contents");

            Console.WriteLine("PICKUP-SOURCES checks=" + pickupTestChecks + " failures=" + pickupTestFailures);
            return pickupTestFailures == 0 ? 0 : 1;
        }
    }
}
