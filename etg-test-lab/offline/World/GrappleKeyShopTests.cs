using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    class GrapplingHookItem : PlayerItem { }
    class GrappleModule { public GameObject sourceGameObject; }
    class CollisionData
    {
        public ShopItemController shelf;
        public CollisionData OtherRigidbody { get { return this; } }
        public T GetComponent<T>() where T : class { return shelf as T; }
    }
    class BaseShopController
    {
        public enum AdditionalShopType { NONE, KEY }
        public AdditionalShopType baseShopType;
        public bool IsCapableOfBeingStolenFrom;
        public int id = 47;
    }

    class ShopItemController
    {
        public enum ShopCurrencyType { COINS, KEYS }
        public ShopCurrencyType CurrencyType;
        public BaseShopController m_baseParentShop;
        public bool Locked, Acquired;
        public PickupObject item;
        public int CurrentPrice = 1, ModifiedPrice = 1;
        public Transform transform = new Transform();
        public Action<PlayerController> onInteract;
        public void Interact(PlayerController player) { onInteract(player); }
        public void ForceSteal(PlayerController player) { throw new Exception("use observed grant"); }
    }

    public partial class EtgMultiplayerPlugin
    {
        class NpcShopSlot { public Vector2 position; public int pickup = 67, currency, price = 1; public bool locked; }
        class NpcShopSlotRuntime { public NpcShopSlot saved = new NpcShopSlot(); public ShopItemController item; public Transform anchor; }
        class NpcShopRuntime { public BaseShopController shop; public List<NpcShopSlotRuntime> slots = new List<NpcShopSlotRuntime>(); }
        readonly Dictionary<BaseShopController, NpcShopRuntime> npcShopRuntimes = new Dictionary<BaseShopController, NpcShopRuntime>();
        static readonly FieldInfo SharedKeyShopParent = typeof(ShopItemController).GetField("m_baseParentShop");
        bool npcShopRebuilding;
        static int EnvironmentId(int kind, BaseShopController shop) { return shop.id; }
        bool HostVerifiedInfiniteKey(int slot) { return false; }
        bool recentShopKeyBuyer;
        bool IsRecentShopKeyBuyer(int slot, Vector2 requester, BaseShopController shop, Vector2 shelfPosition)
        {
            return slot > 0 && recentShopKeyBuyer;
        }
        bool ClientShopCreditReady() { return IsClient && myFloor == sharedKeyFloor; }
        bool IncomeApplicationReady() { return !ClientRecoveryBlocked; }
        static string MenuText(string english, string chinese) { return english; }
        void ShowLayoutNotice(string message, float seconds) { throw new Exception(message); }

        ShopItemController Stock()
        {
            var shop = new BaseShopController();
            var view = new ShopItemController { m_baseParentShop = shop, item = PickupObjectDatabase.GetById(67) };
            var shelf = new NpcShopSlotRuntime { item = view, anchor = new Transform() };
            view.transform.parent = shelf.anchor;
            npcShopRuntimes[shop] = new NpcShopRuntime { shop = shop, slots = { shelf } };
            sharedKeysLocalState.sharedKeyStocks[shelf.anchor] = new SharedKeyStock { view = view, generation = 2 };
            return view;
        }

        byte[] Hit(ShopItemController view, ShopItemController collision, GrapplingHookItem hook)
        {
            Instance = this;
            claim = null;
            SharedKeyShopHooks.GrappleImpactPostfix(new GrappleModule { sourceGameObject = hook.gameObject },
                new CollisionData { shelf = collision }, view, GameManager.Instance.PrimaryPlayer);
            return claim;
        }

        bool ShopAction(ShopItemController view, bool forced, bool delivered, bool paid = false,
            PlayerController recipient = null, KeyBulletPickup item = null)
        {
            Instance = this;
            var player = GameManager.Instance.PrimaryPlayer;
            object state;
            if (!SharedKeyShopHooks.SharedKeyShopPrefix(view, player,
                typeof(ShopItemController).GetMethod(forced ? "ForceSteal" : "Interact"), out state)) return false;
            directPrefabGrantDepth++;
            SharedKeyShopHooks.SharedKeyShopGrantPostfix(item ?? (view.item as KeyBulletPickup), recipient ?? player, delivered);
            directPrefabGrantDepth--;
            SharedKeyShopHooks.SharedKeyPurchasePrefix(view, paid);
            SharedKeyShopHooks.SharedKeyShopFinalizer(null, state);
            return true;
        }

        byte[] HandleShop(byte[] request)
        {
            Instance = this;
            claim = null;
            Check(TryHandleSharedKeyPacketFromClient(request, 0, request.Length, peers[manualPeer]), "shop request recognized");
            return claim;
        }

        static int FlyntReplay(bool playerStealth, bool shopDistracted)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true, holderPosition = new Vector2(1, 0) };
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 3);
            host.peers[host.manualPeer] = new Peer { participantId = client.participantId };
            host.Stock().m_baseParentShop.baseShopType = BaseShopController.AdditionalShopType.KEY;
            var player = GameManager.Instance.PrimaryPlayer;
            var view = client.Stock();
            var shop = view.m_baseParentShop;
            shop.baseShopType = BaseShopController.AdditionalShopType.KEY;
            view.item = new PassiveItem { PickupObjectId = 101 };
            view.CurrencyType = ShopItemController.ShopCurrencyType.KEYS;
            view.ModifiedPrice = 2;
            int nativeCalls = 0;
            view.onInteract = buyer => {
                bool theft = buyer.IsCapableOfStealing || shop.IsCapableOfBeingStolenFrom;
                if (client.ShopAction(view, false, false, !theft)) nativeCalls++;
            };

            Check(!client.ShopAction(view, false, false), "Flynt waits for a reservation");
            byte[] reserved = host.HandleShop(client.claim);
            Check(host.sharedKeyLedger.TotalReserved == 2, "Flynt reserved the original price");
            player.IsCapableOfStealing = playerStealth;
            shop.IsCapableOfBeingStolenFrom = shopDistracted;
            client.Confirm(reserved);
            client.Confirm(reserved);
            bool cancel = playerStealth || shopDistracted;
            SharedKeyPacket commit;
            Check(SharedKeyWire.TryDecode(client.claim, out commit) && commit.Phase == SharedKeyPhase.Commit
                && commit.Cost == 2 && commit.Flags == (cancel ? 0 : SharedKeyPaid),
                "Flynt payment result: cancel=" + cancel + ", calls=" + nativeCalls + ", phase=" + commit.Phase
                    + ", cost=" + commit.Cost + ", flags=" + commit.Flags);
            byte[] receipt = host.HandleShop(client.claim);
            host.HandleShop(client.claim);
            client.Confirm(receipt);
            int expectedBalance = cancel ? 3 : 1;
            Check(host.sharedKeyLedger.TotalReserved == 0 && host.sharedKeyLedger.SharedKeyCount == expectedBalance
                && client.sharedKeyBalance == expectedBalance && client.sharedKeyOrders.Count == 0,
                "Flynt settles once and releases the reservation");
            if (cancel)
                Check(client.ShopAction(view, false, false) && client.sharedKeyOrders.Count == 0, "fresh theft remains native");
            player.IsCapableOfStealing = false;
            return nativeCalls;
        }

        static void TestGrappleKeyShop()
        {
            {
                // Client buys an ordinary coin key and teleports away before Host verifies:
                // distant non-recent buyer is rejected, while recent pre-teleport/same-room buyer is credited.
                var tpClient = new EtgMultiplayerPlugin { IsClient = true };
                var tpHost = new EtgMultiplayerPlugin { hosting = true, holderPosition = new Vector2(40, 0) };
                tpHost.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
                tpHost.peers[tpHost.manualPeer] = new Peer { participantId = tpClient.participantId };
                tpHost.Stock();
                var tpView = tpClient.Stock();
                Check(tpClient.ShopAction(tpView, false, true, true), "client coin key purchase queued");
                Check(tpHost.HandleShop(tpClient.claim) == null && tpHost.sharedKeyLedger.SharedKeyCount == 0,
                    "distant buyer without recent shop presence must not credit");
                tpHost.recentShopKeyBuyer = true;
                byte[] ack = tpHost.HandleShop(tpClient.claim);
                Check(ack != null && tpHost.sharedKeyLedger.SharedKeyCount == 1,
                    "recent pre-teleport shop buyer must credit");
                tpClient.Confirm(ack);
                Check(tpClient.sharedKeyBalance == 1 && tpClient.sharedKeyOrders.Count == 0,
                    "client settled coin key credit after teleport");
            }
            Check(FlyntReplay(false, false) == 1, "one native interaction for a paid Flynt replay");
            int stealthCalls = FlyntReplay(true, false);
            int distractedCalls = FlyntReplay(false, true);
            Check(stealthCalls == 0 && distractedCalls == 0,
                "unexpected Flynt native replays: player=" + stealthCalls + ", shop=" + distractedCalls);
            Console.WriteLine("PASS Flynt: paid once, player stealth, shop distraction, unpaid release, fresh theft");

            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true, holderPosition = new Vector2(8, 0) };
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
            host.playerVitals[1].equipText = "250";
            var peer = host.peers[host.manualPeer] = new Peer { participantId = client.participantId };
            var view = client.Stock();
            var shelf = host.Stock();
            var hook = new GrapplingHookItem { PickupObjectId = 250 };
            var player = GameManager.Instance.PrimaryPlayer;
            player.activeItems.Add(hook);
            Check(client.Hit(view, shelf, hook) == null, "wrong collision");
            view.Locked = true;
            Check(client.Hit(view, view, hook) == null && !client.ShopAction(view, true, true), "locked shelf");
            view.Locked = false;
            byte[] hit = client.Hit(view, view, hook);
            client.sharedKeysLocalState.sharedKeyStocks[view.transform.parent].generation++;
            Check(!client.ShopAction(view, true, true), "stock replaced in flight");
            client.sharedKeysLocalState.sharedKeyStocks[view.transform.parent].generation--;
            hit = client.Hit(view, view, hook);
            Check(host.HandleShop(hit) == null && host.sharedKeyLedger.SharedKeyCount == 0, "impact is not delivery");
            client.claim = null;
            Check(client.ShopAction(view, true, false) && client.claim == null, "no grant no order");
            client.Hit(view, view, hook);
            client.ShopAction(view, true, true, false, new PlayerController());
            client.Hit(view, view, hook);
            client.ShopAction(view, true, true, false, player, new KeyBulletPickup { PickupObjectId = 147 });
            Check(client.sharedKeyOrders.Count == 0, "wrong buyer and wrong prefab");
            hit = client.Hit(view, view, hook);
            Check(client.ShopAction(view, true, true) && client.sharedKeyOrders.Count == 1, "delivered key queued");
            byte[] request = client.claim;
            Check(host.HandleShop(request) == null, "delivery cannot reuse previous hit");
            host.playerVitals[1].equipText = "558";
            host.HandleShop(hit);
            Check(host.HandleShop(request) == null, "missing holder evidence");
            host.playerVitals[1].equipText = "250";
            host.HandleShop(hit);
            SharedKeyPacket changed;
            Check(SharedKeyWire.TryDecode(request, out changed), "decode delivery");
            changed.StockGeneration++;
            Check(host.HandleShop(SharedKeyWire.Encode(changed)) == null, "wrong generation");
            changed.StockGeneration--;
            changed.Draw++;
            Check(host.HandleShop(SharedKeyWire.Encode(changed)) == null, "wrong shelf");
            changed.Draw--;
            changed.PlayerId = peer.participantId = Guid.NewGuid();
            Check(host.HandleShop(SharedKeyWire.Encode(changed)) == null, "wrong purchaser");
            peer.participantId = client.participantId;
            peer.loadedFloor = 2;
            Check(host.HandleShop(request) == null && host.sharedKeyLedger.SharedKeyCount == 0, "unsubmitted previous floor");
            peer.loadedFloor = 1;
            byte[] delayed = host.HandleShop(request);
            Check(host.sharedKeyLedger.SharedKeyCount == 1 && delayed != null, "8-unit grapple paid on delivery");
            host.holderPosition = new Vector2(6, 0);
            Check(host.HandleShop(request) != null, "retry at six");
            host.holderPosition = new Vector2(8, 0);
            client.Confirm(host.HandleShop(request));
            client.Confirm(delayed);
            Check(host.credits == 1 && client.sharedKeyOrders.Count == 0 && client.sharedKeyBalance == 1, "late ACK, one credit");
            player.IsCapableOfStealing = true;
            client.ShopAction(view, false, false);
            Check(client.sharedKeyOrders.Count == 0, "failed stealth");
            player.IsCapableOfStealing = false;
            client.sharedKeysLocalState.sharedKeyStocks[view.transform.parent].generation++;
            client.ShopAction(view, false, true, true);
            request = client.claim;
            Check(host.HandleShop(request) == null && host.credits == 1, "ordinary still requires six");
            host.holderPosition = new Vector2(6, 0);
            client.Confirm(host.HandleShop(request));
            Check(host.credits == 2, "ordinary at six");
            host.ShopAction(shelf, true, true);
            Check(host.sharedKeyLedger.SharedKeyCount == 3, "host direct steal");
            shelf.CurrencyType = ShopItemController.ShopCurrencyType.KEYS;
            shelf.m_baseParentShop.baseShopType = BaseShopController.AdditionalShopType.KEY;
            host.ShopAction(shelf, false, false, true);
            Check(host.sharedKeyLedger.SharedKeyCount == 2 && host.sharedKeyLedger.TotalReserved == 0, "paid Flynt reservation");
            Console.WriteLine("PASS grapple shop: 8/6/8, actual shelf, buyer, stock, grant, replay, late ACK, floor, ordinary, host, Flynt");
        }
    }
}
